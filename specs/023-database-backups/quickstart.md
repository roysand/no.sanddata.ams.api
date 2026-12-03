# Quickstart: Validate the Production Database Backups (spec 023)

How to prove the feature works end to end. The setup itself (commands to create the Azure resources, install the job
and make the keys) is in `BackupAndRestore.md`, written as part of the tasks. This guide only checks the result.
Roy runs the server and Azure steps; Claude can compare pasted output.

## 0. Prerequisites

- `BackupAndRestore.md` setup done: Storage Account and container, lifecycle policy, stored access policy and SAS,
  Healthchecks check, age key pair, `backup.env`, the systemd timer installed and enabled.
- The private key is in the password manager **before** the first upload (spec story 5).
- On Roy's Mac: `az` (signed in), `age`, Docker.

## 1. A copy is made and lands in Azure (story 1, FR-001 to FR-004)

1. On the server: `sudo systemctl start ams-db-backup.service`, then `journalctl -u ams-db-backup -n 30`.
   - **Expect**: the steps logged, ending with the copy's name and size; exit 0. No URL or SAS anywhere in the output.
2. On the Mac: `az storage blob list --account-name <account> --container-name ams-db-backups --auth-mode login
   --prefix daily/ -o table`.
   - **Expect**: one blob named as in `contracts/blob-layout.md`, size about the journal's size.
3. On the server: `ls -la /tmp` (and the script's temporary directory).
   - **Expect**: no copy left behind.
4. `systemctl list-timers ams-db-backup.timer`.
   - **Expect**: the next run at 03:15 Oslo time.

## 2. The credential can only add (story 4, FR-005, SC-004)

With the SAS from `backup.env`, on the server (do not paste the SAS anywhere):

| Try | Expect |
|---|---|
| List the container (`GET …?restype=container&comp=list&<SAS>`) | 403 |
| Read the blob from step 1 (`GET <blob URL>?<SAS>`) | 403 |
| Upload to the same name again (`PUT`) | refused (403 or 409) |
| Delete the blob (`DELETE`) | 403 |

Record the four answers in the tasks. **SC-004 passes with 4 of 4 refused.**

## 3. Failures are reported (story 3, FR-007, FR-008, SC-003)

1. **Success ping**: after step 1, Healthchecks shows the check "up", with the body (name, size, seconds).
2. **Forced failure**: in `backup.env`, break the SAS (change one character of `sig`), run the service, then restore
   the value.
   - **Expect**: exit 3, a `/fail` ping, and a notification to Roy **within 15 minutes**.
3. **Missing run** (optional, takes a day): disable the timer for one night.
   - **Expect**: a notification about 25 h after the last success (**SC-003: within 26 h**). Re-enable it.

## 4. Restore drill (story 2, FR-010, SC-002, SC-008)

On the Mac, in a scratch folder. Steps in full in `BackupAndRestore.md`, "Restore"; checks here.

1. Download the newest `daily/` copy with `--auth-mode login`.
2. Try to read it without the key: `pg_restore -l <file>`.
   - **Expect**: it fails, because the file is encrypted (**SC-008, first half**).
3. Decrypt it with the private key from the password manager; start a scratch
   `timescale/timescaledb:<ts version from the name>-pg17` container; restore between `timescaledb_pre_restore()`
   and `timescaledb_post_restore()`. Time it.
   - **Expect**: done in **under 30 minutes** (SC-002). Note any warnings.
4. **Row counts**: in the restored database, and in production, count every table's rows with
   `"CreatedAt" <= '<dump start time>'`. Tables without `CreatedAt` (if any) are counted in full and compared with
   the journal's time in mind.
   - **Expect**: identical counts (**SC-002**).
5. **Aggregates**: query `measurement_hour` for one day in the restored database.
   - **Expect**: the same kWh as production for that day.
6. **The API on the copy**: run the API locally against the restored database (connection string in
   `local.settings.json`; set `RunMigrationsAtStartup` to `false`). Ask for the latest reading and one day's
   consumption for Hjemme.
   - **Expect**: they match production for the time of the copy.
7. **Record** the date, the copy's name, the time taken, the counts and any problems in `BackupAndRestore.md`
   ("Restore drills") and in the tasks.

## 5. Retention (story 4, FR-006, SC-005), after the fact

- **After 8 days**: `daily/` has 7 blobs (8 until Azure's next daily run).
- **After 5 weeks**: `weekly/` has at most 4 (5 until the next run), and `monthly/` has one per 1st of the month
  since setup.
- `az storage account management-policy show` matches `contracts/lifecycle-policy.json`.

## 6. Seven nights in a row (SC-001) and cost (SC-007)

- **SC-001**: Healthchecks' log shows 7 successful runs on 7 nights, with no one signing in to the server.
- **SC-007**: after the first full month, check the Storage Account's cost in Azure Cost Management.
  - **Expect**: below 1 kr.

## 7. Secrets entry (story 5, FR-011)

- Open the password manager item, and compare it with the server:
  - **Expect**: the backup private key, `WATER_HEATER_KEY_ENCRYPTION_KEY`, `.env`, `backup.env` and the `Caddyfile`
    all match the server.
- Check the SAS expiry date is recorded, with a calendar reminder a month before it.
