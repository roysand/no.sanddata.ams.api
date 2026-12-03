# Contract: Backup copies in Azure Blob storage

What the backup script writes and what the restore steps and the lifecycle policy rely on. A change here needs a
change in all three: `scripts/backup/ams-db-backup.sh`, `BackupAndRestore.md` and `lifecycle-policy.json`.

## Container

- Storage Account: Roy's choice when he creates it (research R6). Written down in `BackupAndRestore.md` and the
  password manager entry.
- Container: `ams-db-backups`, private (no anonymous access).

## Blob names

```
<kind>/ams-appdb-<yyyy-MM-ddTHHmmZ>-pg<major>-ts<timescaledb version>.dump.age
```

| Part | Values | Example |
|---|---|---|
| `<kind>` | `daily`, `weekly`, `monthly` | `daily` |
| `<yyyy-MM-ddTHHmmZ>` | UTC time the dump started | `2026-12-04T0215Z` |
| `pg<major>` | PostgreSQL major version | `pg17` |
| `ts<version>` | TimescaleDB extension version | `ts2.17.2` |

Example: `daily/ams-appdb-2026-12-04T0215Z-pg17-ts2.17.2.dump.age`.

- Names sort by time within a kind, so the newest is the last one listed.
- On a Sunday (Oslo date) the same file is also uploaded as `weekly/…`, and on the 1st as `monthly/…`, with the same
  name after the prefix.
- A name that already exists is refused by Azure (create-only SAS); the script reports it as a failure.

## Blob properties and metadata

| Header sent | Value |
|---|---|
| `x-ms-blob-type` | `BlockBlob` |
| `x-ms-version` | `2023-11-03` (a version that allows single uploads up to about 5,000 MiB) |
| `Content-Type` | `application/octet-stream` |
| `x-ms-meta-pg` | PostgreSQL version, e.g. `17.2` |
| `x-ms-meta-timescaledb` | TimescaleDB version, e.g. `2.17.2` |

## Content

```
age (X25519 recipient = BACKUP_AGE_RECIPIENT)
  └─ pg_dump -Fc of database appdb (as user appuser)
```

To read it: `age -d -i <private key file> <blob> > appdb.dump`, then `pg_restore` (see `BackupAndRestore.md`).

## Upload credential

A service SAS on the container, linked to a stored access policy:

| Policy field | Value |
|---|---|
| Name | `backup-writer` |
| Permissions | `c` (create) only |
| Expiry | 1 year from creation |

`BACKUP_BLOB_CONTAINER_URL` = `https://<account>.blob.core.windows.net/ams-db-backups?<SAS with si=backup-writer>`.
The script inserts `/<blob name>` before the `?`.

Expected answers to the server's requests:

| Request with the SAS | Answer |
|---|---|
| `PUT` a new blob | `201 Created` |
| `PUT` a name that exists | refused (`403` or `409`) |
| `GET` a blob, list the container, `DELETE` a blob | `403` |
