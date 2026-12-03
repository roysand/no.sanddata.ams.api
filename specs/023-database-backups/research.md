# Research: Back Up the Production Database (spec 023)

Written 2026-12-03 from the spec, the repository (`compose.prod.yaml`, `DockerDeployment.md`) and general knowledge of
PostgreSQL, TimescaleDB, Azure Blob storage, `age` and Healthchecks.io. Points marked **verify** are checked for real
by the quickstart before the feature counts as done; none of them blocks writing the tasks.

## R1. Where the job runs: a systemd timer on the host, `pg_dump` through `docker exec`

**Decision**: a shell script, `scripts/backup/ams-db-backup.sh`, run nightly by a systemd timer on the Hetzner host.
It calls `docker exec postgres pg_dump …`, so the dump is made by the `pg_dump` inside the database's own container.

**Rationale**:
- `pg_dump` from the same container always matches the server's PostgreSQL and TimescaleDB versions. Nothing has to be
  installed or kept in step on the host apart from `age` and `curl`.
- A systemd timer can run at a time given in Oslo time (`OnCalendar=*-*-* 03:15:00 Europe/Oslo`), whatever the
  server's own time zone. With `Persistent=true` it runs a missed job when the server comes back up. Output goes to the
  journal (`journalctl -u ams-db-backup`).
- No change to `compose.prod.yaml`, the API or the deploy pipeline. A deploy can't break the backup, and the backup
  can't break a deploy.

**Alternatives considered**:
- *A backup container in `compose.prod.yaml`* (for example one with cron inside): its `pg_dump` would have to match
  the server's version, and image updates would bring a second moving part into every deploy. More to maintain.
- *Plain cron*: Debian/Ubuntu cron has no per-job time zone, and it doesn't run missed jobs. systemd does both.
- *A background service in the API*: the API would need database superuser-like dump rights, Azure credentials and
  the encryption tool. It goes against "no API code" and puts the backup in the process it should protect.

## R2. The dump: custom format, consistent, and TimescaleDB-aware

**Decision**: `pg_dump -U appuser -d appdb -Fc` (custom format, compressed). Before it, the script reads the
TimescaleDB and PostgreSQL versions (`SELECT extversion FROM pg_extension WHERE extname = 'timescaledb'`,
`SHOW server_version`) and puts them in the copy's name and metadata (R4).

**Rationale**:
- `pg_dump` takes a consistent snapshot of the whole database. The API keeps writing while it runs (spec story 1,
  scenario 2). It holds only light locks; the one thing it delays is a migration (DDL) started during the dump,
  which waits until the dump finishes. At today's size the dump takes seconds.
- The custom format is compressed and lets `pg_restore` restore selectively.
- TimescaleDB's own guidance for `pg_dump`/`pg_restore`: restore into a database where the **same** extension version
  is installed, and wrap the restore in `SELECT timescaledb_pre_restore();` and `SELECT timescaledb_post_restore();`.
  `pg_dump` may print warnings about circular foreign keys in Timescale's catalog; they are expected. **Verify** in the
  restore drill.

**Alternatives considered**: a plain SQL dump (bigger, slower to restore); a physical copy of the data volume or
`pg_basebackup` (needs the same major version, and is the base for point-in-time recovery, which the spec leaves out).

## R3. Encryption: `age`, with only the public key on the server

**Decision**: the dump is piped through `age -r <public key>`. Roy makes the key pair once on his Mac with
`age-keygen`. The public key (`age1…`) goes on the server; the private key goes in his password manager and nowhere
else.

**Rationale**:
- The server can encrypt but never decrypt (FR-009). A copy, or a leaked upload credential, is useless without Roy's
  private key.
- `age` is one small binary with no configuration or key rings, packaged for Debian/Ubuntu (`apt install age`) and
  Homebrew (`brew install age`). The restore adds one command (`age -d -i key.txt`).
- Encryption streams, so it adds no extra copy on disk.

**Alternatives considered**: GnuPG with a public key (works the same, but key rings and trust settings add steps that
can go wrong in a restore years later); a symmetric password (the server would hold the secret that decrypts every
copy, against FR-009); Azure's own encryption only (option B, not chosen by Roy).

## R4. Upload: one `curl` PUT with an add-only SAS

**Decision**:
- The encrypted dump is written to a private temporary directory, then uploaded with a single REST `Put Blob` request
  (`curl -X PUT -H "x-ms-blob-type: BlockBlob" -H "x-ms-version: 2023-11-03" --data-binary @file`). The temporary
  file is removed on any exit (`trap`).
- The URL carries a **service SAS** on the container, linked to a **stored access policy** that grants only **create
  (`c`)**. The expiry is set in the policy: 1 year.
- Name: `daily/ams-appdb-<UTC yyyy-MM-ddTHHmmZ>-pg<major>-ts<version>.dump.age`. The same versions are also sent as
  blob metadata (`x-ms-meta-pg`, `x-ms-meta-timescaledb`).

**Rationale**:
- **Create-only.** With only `c`, the credential can write a **new** blob but can't list, read, overwrite or delete
  one (FR-005, SC-004). A name that already exists is refused, which covers the "same name twice" edge case.
  **Verify** with SC-004's four attempts.
- **Revocable.** The stored access policy can be removed or changed without touching the account keys.
- **Atomic.** A `Put Blob` is all or nothing: a copy that fails partway never appears (FR-004).
- **Size.** One `Put Blob` takes up to about 5,000 MiB with a recent `x-ms-version`; that's why the header is set
  explicitly. Older versions stop at much smaller sizes. An encrypted, compressed dump is well under 100 MB today.
  When a copy nears a few GB, move to block uploads (out of scope).
- `curl` is on every server already. `azcopy` would also need to list or read blobs to check for existing ones,
  which the create-only SAS refuses.

**Alternatives considered**: `azcopy` or `rclone` (more tools, and they want list/read rights); an account SAS (can't
be revoked without rotating account keys); a user-delegation SAS (lasts at most 7 days, too short for a server job).

## R5. Keeping 7 daily, 4 weekly and 6 monthly copies with Azure lifecycle rules

**Decision**:
- **What the script uploads:** every night it uploads to `daily/`. On Sundays (Oslo date) it uploads the same
  encrypted file a second time, to `weekly/`. On the 1st of the month it uploads it again, to `monthly/`. A copy is
  under 100 MB, so the extra uploads cost nothing worth counting.
- **What Azure deletes:** one lifecycle management policy on the Storage Account deletes, by name prefix:
  - in `daily/`, blobs older than 7 days;
  - in `weekly/`, blobs older than 28 days;
  - in `monthly/`, blobs older than 183 days.

  All three count from the blob's last modification, which is the same as its creation here, because blobs are
  never changed. The policy is in `contracts/lifecycle-policy.json`.

**Rationale**:
- Lifecycle rules count only by age and prefix, and the server can't delete (R4). Separate prefixes per kind turn
  "7 daily, 4 weekly, 6 monthly" into three age limits.
- Azure runs lifecycle rules about once a day, and a run can take up to a day to finish. So for a while there may
  be one more copy of each kind than the target. Spec SC-005 allows for this.

**Alternatives considered**:
- *Deleting with a second credential from Roy's Mac:* manual, and it gets forgotten.
- *Blob index tags with tag-based rules:* setting tags needs a further permission, and the result is no simpler.

## R6. Storage Account settings

**Decision**:
- **Account:** a new StorageV2 account, LRS, **Hot** tier, in Norway East (or the region the frontend already uses).
- **Container:** `ams-db-backups`, private.
- **Account settings:** blob public access off, minimum TLS 1.2, HTTPS only.
- **Shared key access** stays on, because service SAS tokens are signed with it.

**Rationale**:
- **Hot, not Cool.** At under 2 GB the Hot price is a few øre a month. Cool and Archive charge for early deletion
  (30/180 days), and every daily copy is deleted after 7 days, so they would cost more, not less.
- **Encryption at rest** is always on in Azure Storage.

**Alternatives considered**: reusing a frontend Storage Account. That's possible, but a separate account keeps the
backup's keys, policies and costs apart. Roy decides when he creates it; the plan works either way.

## R7. Alerting: Healthchecks.io start, success and fail pings

**Decision**:
- **One check** on Healthchecks.io: period 1 day, grace 1 hour, so it alerts about 25 h after the last success.
- **Pings from the script:**
  - `…/start` when it begins;
  - the plain URL on success, with the copy's size and name as the body;
  - `…/fail` on any error, with the last lines of the script's own output as the body.
- **How it pings:** `curl -fsS -m 10 --retry 3`.
- **Where the URL lives:** in the backup's environment file (R8), not in the repository.

**Rationale**:
- **Every case is covered:** a failure alerts at once (SC-003 asks for within 15 minutes), and a job that never runs
  alerts after the grace period.
- **Run times:** `start` lets Healthchecks show how long each run took.
- **Sizes on the dashboard:** the success body shows the size and name of each copy on Healthchecks' page (story 3,
  scenario 4).
- **If Healthchecks is down,** the ping fails quietly. The backup itself has already succeeded, and the edge case
  in the spec allows for this.

**Alternatives considered**: email from the server (needs mail set up, and can't tell when the job didn't run at all);
Application Insights (the API's logs, not the host's; alerts there cost more to set up).

## R8. Secrets on the server: a separate `backup.env`, readable by root only

**Decision**: `/opt/ams-api/backup.env`, mode `600`, owned by root, holding:
- `BACKUP_BLOB_CONTAINER_URL`, the container's URL **with** the SAS;
- `BACKUP_AGE_RECIPIENT`, the public key;
- `BACKUP_HEALTHCHECK_URL`.

The systemd service reads it with `EnvironmentFile=`. The repository has `scripts/backup/backup.env.example` with
empty values.

**Rationale**:
- **Apart from the API's `.env`.** The API never sees these values, and changing one doesn't touch the API's
  configuration.
- **Root-only.** The `deploy` user that GitHub Actions uses can't read the SAS.
- **No secrets in output.** The script never prints the URL (no `set -x`), and curl's error messages don't contain
  it.

**Alternatives considered**: adding the values to the API's `.env` (the API container would get them as environment
variables it doesn't need); Azure Key Vault (decided against in the spec).

## R9. Pin the TimescaleDB image

**Decision**: change `compose.prod.yaml` from `timescale/timescaledb:latest-pg17` to the exact tag production runs
today, `timescale/timescaledb:<version>-pg17`. Roy reads the version on the server first. Upgrades then happen only
when the tag is changed on purpose, in a pull request.

**Rationale**:
- **The tag decides the version.** A restore needs the TimescaleDB version the copy was taken with, and with
  `latest-pg17` that version changes whenever the image is pulled again: a server move, a `docker compose pull`, a
  prune.
- **Changes are visible.** Pinning makes every version change show up in git history. The version recorded with
  each copy (R2) is the fallback.

**Alternatives considered**: leaving the floating tag and relying only on the recorded version. That still works for
restores, but production could upgrade by surprise.

## R10. The restore drill

**Decision**:
- **Where:** a one-off container on Roy's Mac, `timescale/timescaledb:<the copy's version>-pg17`. It runs next to
  the local development database (`compose.db.yaml`, PostgreSQL 16), which can't be used for this and isn't touched.
- **Download:** Roy downloads the copy with his own Azure sign-in (`az storage blob download --auth-mode login`).
- **Restore:**
  1. decrypt it with the private key from the password manager;
  2. create the database with the same extension version;
  3. run `pg_restore` between `timescaledb_pre_restore()` and `timescaledb_post_restore()`.
- **Check:**
  - compare each table's row count with production's count of rows created before the dump started (every table
    has `CreatedAt`), so rows added since then don't count;
  - query the minute and hour aggregates;
  - point the API at the restored database locally and compare the latest reading and a day's consumption with
    production.

**Rationale**: this proves FR-010 and SC-002 and SC-008 on a real copy. Filtering on `CreatedAt` gives exact numbers
to compare, even though production keeps growing.

**Alternatives considered**: restoring on the server into a second database (it shares the disk and the risk with
production); restoring into Azure (a new service for one test).

## R11. Where the docs live

**Decision**: a new guide, `BackupAndRestore.md`, in the repository root, next to `DockerDeployment.md` and
`DatabaseMigrations.md`. It covers:
- setup: Azure, the server, the Healthchecks check and the password manager entry;
- the restore steps;
- renewing the SAS before it expires;
- what to update when `.env` or the `Caddyfile` changes.

`DockerDeployment.md`'s secrets checklist links to it, and `CLAUDE.md`'s "Related Documentation" lists it.

**Rationale**: the backup is operations work, like deployment. One guide holds both halves (taking a copy and
restoring one), so they stay in step.

## R12. Testing

**Decision**:
- **The script:** `shellcheck` locally, plus the quickstart run against a real container in Azure. That run includes
  a forced failure, an attempt to overwrite or delete with the SAS, a missing ping, and the restore drill.
- **CI:** no automated tests. The repository has no shell scripts in CI today, and adding a `shellcheck` step is
  optional (left to the tasks).
- **The API:** unchanged, so the existing test suite is unaffected.

**Rationale**: the risks are in the real Azure permissions, the real TimescaleDB restore and the real notifications.
Only an end-to-end run against the real services tests those.
