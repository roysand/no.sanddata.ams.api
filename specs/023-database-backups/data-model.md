# Data Model: Back Up the Production Database (spec 023)

There is no change to the application's database: no entity, no migration. The "data" of this feature is the copies
in Azure, the settings that produce them, and the secrets that keep them usable. Formats are in `contracts/`.

## Backup copy (a blob in Azure)

One night's encrypted, complete copy of `appdb`.

| Field | Where | Example | Rule |
|---|---|---|---|
| Kind | name prefix | `daily/`, `weekly/`, `monthly/` | `daily/` every night; also `weekly/` on Sundays and `monthly/` on the 1st (Oslo date) |
| Taken at | in the name | `2026-12-04T0215Z` | UTC, when the dump started, to the minute |
| PostgreSQL major | in the name and `x-ms-meta-pg` | `17` | From `SHOW server_version` |
| TimescaleDB version | in the name and `x-ms-meta-timescaledb` | `2.17.2` | From `pg_extension`; a restore needs this exact version |
| Content | blob body | `age`-encrypted `pg_dump -Fc` | Never readable without Roy's private key |
| Size | blob property; also sent to Healthchecks | `38 MB` | Grows with the database |

Full name: `<kind>/ams-appdb-<taken at>-pg<major>-ts<version>.dump.age`, see `contracts/blob-layout.md`.

**Life of a copy**: made on the server in a private temporary directory → uploaded in one request (it exists in Azure
only once the whole file has arrived) → deleted from the server → kept until its kind's age limit → deleted by Azure.
It's never changed after upload, and the server can't read, list, overwrite or delete it.

## Retention rule (Azure lifecycle policy)

| Kind | Deleted when older than | Copies kept | Spec |
|---|---|---|---|
| `daily/` | 7 days | 7 (8 until the next clean-up) | FR-006 |
| `weekly/` | 28 days | 4 (5 until the next clean-up) | FR-006 |
| `monthly/` | 183 days | 6 (7 until the next clean-up) | FR-006 |

Enforced by Azure only: `contracts/lifecycle-policy.json`.

## Upload credential (SAS on a stored access policy)

| Field | Value | Rule |
|---|---|---|
| Scope | container `ams-db-backups` | Nothing else in the account |
| Permission | create (`c`) only | No read, list, write (overwrite) or delete (FR-005) |
| Expiry | 1 year after it's made, set on the stored access policy | Written in `BackupAndRestore.md`; renewed before it runs out |
| Revocation | delete or change the stored access policy | No account key rotation needed |
| Where | `BACKUP_BLOB_CONTAINER_URL` in `/opt/ams-api/backup.env` | Root-only file, never in git, never printed |

## Monitoring check (Healthchecks.io)

| Field | Value |
|---|---|
| Period | 1 day |
| Grace | 1 hour (alert about 25 h after the last success) |
| Pings | `/start`; success, with the copy's name and size as the body; `/fail`, with the end of the script's output as the body |
| Notifies | Roy, by email or push (set up in Healthchecks) |
| Where the URL lives | `BACKUP_HEALTHCHECK_URL` in `backup.env` |

## Backup encryption key (age key pair)

| Part | Where | Who can use it |
|---|---|---|
| Public key (`age1…`) | `BACKUP_AGE_RECIPIENT` in `backup.env`; also in `BackupAndRestore.md` is fine, it's public | The server, to encrypt |
| Private key (`AGE-SECRET-KEY-1…`) | Roy's password manager only | Roy, to decrypt in a restore |

If the key is replaced, the old private key stays in the password manager for 6 months, until the last monthly copy
made with it has aged out.

## Secrets entry (password manager)

One item that holds everything a restore on a new server needs and that isn't in the copies:

- the backup private key;
- `WATER_HEATER_KEY_ENCRYPTION_KEY` (without it, the OSO keys in a copy can't be decrypted);
- the full `/opt/ams-api/.env`, `/opt/ams-api/backup.env` and `/opt/ams-api/Caddyfile`;
- the SAS expiry date and the Storage Account's name.

Updated whenever one of those files changes on the server (FR-011).
