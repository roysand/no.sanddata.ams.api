#!/usr/bin/env bash
# Nightly encrypted copy of the production database to Azure Blob storage (spec 023).
# Setup and restore: BackupAndRestore.md. Behaviour: specs/023-database-backups/contracts/backup-job.md.
# Exit codes: 0 uploaded, 1 configuration, 2 dump or encryption, 3 upload.
# Never add 'set -x': it would print the SAS and the ping URL to the journal.
set -euo pipefail
umask 077

readonly container=postgres
readonly db_user=appuser
readonly db_name=appdb

exit_code=1 # what a failure exits with; raised as the job moves on
tmp=''

log() {
    printf '%s\n' "$*"
    if [[ -n $tmp ]]; then
        printf '%s\n' "$*" >>"$tmp/job.log"
    fi
}

# The URLs hold secrets, so curl gets them on stdin: a command line is visible to every user on the server.
curl_url() {
    local url=$1
    shift
    printf 'url = "%s"\n' "$url" | curl --config - "$@"
}

# hc_ping <suffix> [body]. A ping that fails never changes the outcome of the job.
hc_ping() {
    [[ -n ${BACKUP_HEALTHCHECK_URL:-} ]] || return 0
    curl_url "$BACKUP_HEALTHCHECK_URL$1" -fsS -m 10 --retry 3 -o /dev/null --data-raw "${2:-}" 2>/dev/null ||
        log 'Healthchecks ping failed'
}

finish() {
    local status=$?
    trap - EXIT
    if ((status != 0)); then
        if [[ -s ${tmp:-}/err ]]; then
            while IFS= read -r line; do log "$line"; done <"$tmp/err"
        fi
        log "Backup failed (exit $exit_code)"
        local tail_of_log="Backup failed (exit $exit_code)"
        if [[ -n $tmp ]]; then
            tail_of_log=$(tail -n 20 "$tmp/job.log")
        fi
        hc_ping /fail "$tail_of_log"
        status=$exit_code
    fi
    if [[ -n $tmp ]]; then
        rm -rf "$tmp"
    fi
    exit "$status"
}

fail() {
    log "$*"
    exit 1
}

query() {
    docker exec "$container" psql -U "$db_user" -d "$db_name" -Atc "$1" 2>"$tmp/err"
}

# upload <kind>
upload() {
    local base=${BACKUP_BLOB_CONTAINER_URL%%\?*}
    local sas=${BACKUP_BLOB_CONTAINER_URL#*\?}
    local status
    status=$(curl_url "$base/$1/$name?$sas" -sS -o /dev/null -w '%{http_code}' -X PUT \
        -H 'x-ms-blob-type: BlockBlob' \
        -H 'x-ms-version: 2023-11-03' \
        -H 'Content-Type: application/octet-stream' \
        -H "x-ms-meta-pg: $pg_version" \
        -H "x-ms-meta-timescaledb: $ts_version" \
        --data-binary "@$tmp/$name" 2>"$tmp/err") || status="${status:-000}"
    if [[ $status != 201 ]]; then
        log "Upload to $1/$name failed: HTTP $status"
        exit 1
    fi
    log "Uploaded $1/$name"
}

trap finish EXIT
trap 'exit 143' INT TERM

tmp=$(mktemp -d)

for variable in BACKUP_BLOB_CONTAINER_URL BACKUP_AGE_RECIPIENT BACKUP_HEALTHCHECK_URL; do
    [[ -n ${!variable:-} ]] || fail "Configuration: $variable is not set (see backup.env)"
done
[[ $BACKUP_BLOB_CONTAINER_URL == *\?* ]] || fail 'Configuration: BACKUP_BLOB_CONTAINER_URL has no SAS'
for tool in age curl docker; do
    command -v "$tool" >/dev/null || fail "Configuration: $tool is not installed"
done
[[ $(docker inspect -f '{{.State.Running}}' "$container" 2>/dev/null) == true ]] ||
    fail "Configuration: the $container container is not running"

hc_ping /start
exit_code=2

pg_version=$(query 'SHOW server_version')
pg_version=${pg_version%% *} # "17.2 (Debian ...)" -> "17.2"
ts_version=$(query "SELECT extversion FROM pg_extension WHERE extname = 'timescaledb'")
[[ -n $pg_version && -n $ts_version ]] || fail 'Could not read the PostgreSQL and TimescaleDB versions'

# One clock reading, so the name and the weekly/monthly rules agree.
started=$(date +%s)
name="ams-appdb-$(date -u -d "@$started" +%Y-%m-%dT%H%MZ)-pg${pg_version%%.*}-ts$ts_version.dump.age"
log "Dumping $db_name (PostgreSQL $pg_version, TimescaleDB $ts_version) to $name"

docker exec "$container" pg_dump -U "$db_user" -d "$db_name" -Fc 2>"$tmp/err" |
    age -r "$BACKUP_AGE_RECIPIENT" >"$tmp/$name" 2>>"$tmp/err"
[[ -s $tmp/$name ]] || fail 'The encrypted copy is empty'
bytes=$(stat -c %s "$tmp/$name")
size_mb=$(awk -v b="$bytes" 'BEGIN { printf "%.1f", b / 1048576 }')
log "Encrypted copy is $size_mb MB"

exit_code=3
kinds=(daily)
if [[ $(TZ=Europe/Oslo date -d "@$started" +%u) == 7 ]]; then
    kinds+=(weekly)
fi
if [[ $(TZ=Europe/Oslo date -d "@$started" +%d) == 01 ]]; then
    kinds+=(monthly)
fi
for kind in "${kinds[@]}"; do
    upload "$kind"
done

seconds=$(($(date +%s) - started))
log "Backup done: $name, $size_mb MB, $seconds s, kept as ${kinds[*]}"
hc_ping '' "$name $bytes $seconds"
