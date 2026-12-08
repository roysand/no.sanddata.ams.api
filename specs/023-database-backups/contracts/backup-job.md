# Contract: The backup job on the server

## Files

| Path on the server | From the repo | Owner, mode | Purpose |
|---|---|---|---|
| `/opt/ams-api/backup/ams-db-backup.sh` | `scripts/backup/ams-db-backup.sh` | root, `700` | The job |
| `/etc/systemd/system/ams-db-backup.service` | `scripts/backup/ams-db-backup.service` | root, `644` | Runs the script once (`Type=oneshot`) |
| `/etc/systemd/system/ams-db-backup.timer` | `scripts/backup/ams-db-backup.timer` | root, `644` | `OnCalendar=*-*-* 03:15:00 Europe/Oslo`, `Persistent=true` |
| `/opt/ams-api/backup.env` | `scripts/backup/backup.env.example` (empty values) | root, `600` | The job's secrets |

The deploy pipeline does not copy these; they are copied by hand, like `compose.prod.yaml` (`DockerDeployment.md`).

Needs on the host: `docker` (exists), `curl` (exists), `age` 1.3.0 or newer from the release binary, because Ubuntu's `apt`
package is too old for the post-quantum key (`BackupAndRestore.md`, section 5).

## `backup.env`

| Variable | Example | Secret? |
|---|---|---|
| `BACKUP_BLOB_CONTAINER_URL` | `https://<account>.blob.core.windows.net/ams-db-backups?sv=…&si=backup-writer&sr=c&sig=…` | Yes |
| `BACKUP_AGE_RECIPIENT` | `age1…` | No (public key) |
| `BACKUP_HEALTHCHECK_URL` | `https://hc-ping.com/<uuid>` | Yes (anyone with it can ping) |

Fixed in the script, not configurable: container `postgres`, user `appuser`, database `appdb` (as in
`compose.prod.yaml`).

## Behaviour

1. Ping `<BACKUP_HEALTHCHECK_URL>/start`.
2. Read the PostgreSQL and TimescaleDB versions from the database.
3. Make a private temporary directory, removed on any exit.
4. `docker exec postgres pg_dump -U appuser -d appdb -Fc | age -r "$BACKUP_AGE_RECIPIENT" > <tmp>/<name>`, with
   `set -o pipefail`, so a failure anywhere in the pipe fails the job.
5. Check the file is not empty.
6. Upload to `daily/<name>`; on a Sunday (Oslo date) also to `weekly/<name>`; on the 1st also to `monthly/<name>`.
   Every upload must answer `201`.
7. On success: ping `<BACKUP_HEALTHCHECK_URL>` with the body `<name> <size in bytes> <seconds taken>`, and exit 0.
8. On any failure: ping `<BACKUP_HEALTHCHECK_URL>/fail` with the last 20 lines of the job's output, and exit non-zero.

A ping that fails never changes the outcome of the job.

## Output

To the journal (`journalctl -u ams-db-backup`): one line per step, with the copy's name, size and versions. Never the
SAS, the URL or the Healthchecks URL. No `set -x`.

## Exit codes

| Code | Meaning |
|---|---|
| 0 | Copy uploaded (all kinds due that day) |
| 1 | Configuration missing (`backup.env` incomplete, `age` not installed) |
| 2 | Dump or encryption failed |
| 3 | Upload failed |
