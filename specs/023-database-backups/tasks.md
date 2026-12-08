# Tasks: Back Up the Production Database

**Input**: Design documents from `specs/023-database-backups/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md),
[contracts/blob-layout.md](contracts/blob-layout.md), [contracts/backup-job.md](contracts/backup-job.md),
[contracts/lifecycle-policy.json](contracts/lifecycle-policy.json), [quickstart.md](quickstart.md)

**Tests**: there is no C# code, so no unit tests. Each story is proven against the real services by its quickstart
section, and the script is checked with `shellcheck` (research R12).

**Who does what**:
- Tasks marked **(Roy)** are run by Roy on the server, in Azure, in Healthchecks or in his password manager. He pastes
  the output (never a SAS, key or ping URL), and Claude checks it and records it.
- All other tasks are files in the repository, written by Claude.

**Format**: `[ID] [P?] [Story] Description`. [P] means it can run in parallel (different files, no unfinished
dependency).

---

## Phase 1: Setup

- [ ] T001 On `feature/023-database-backups`, check that the baseline is green: run `dotnet build`, `dotnet test` and
  `dotnet format --verify-no-changes` from the repo root. Install `shellcheck` and `age` on the Mac
  (`brew install shellcheck age`) if missing.
- [X] T002 (Roy) Read the server facts and paste them:
  - `cat /etc/os-release`, `systemctl --version | head -1` and `timedatectl | grep "Time zone"`;
  - `command -v curl age`;
  - `docker exec postgres psql -U appuser -d appdb -Atc "SELECT extversion FROM pg_extension WHERE extname =
    'timescaledb'"` and `… -Atc "SHOW server_version"`;
  - `docker image inspect timescale/timescaledb:latest-pg17 --format '{{index .RepoDigests 0}}'`.

  Record them under "Server facts" in this task. They confirm research R1 (systemd, apt) and give the versions for
  T005 (the pin) and the restore (US2).

  **Server facts** (read 2026-12-08):
  - Ubuntu 24.04.5 LTS, amd64, systemd 255, time zone Etc/UTC, `curl` at `/usr/bin/curl`.
  - `age` not installed; `apt` offers 1.1.1, which is too old for the post-quantum key, so the release binary is
    used (BackupAndRestore.md section 5).
  - TimescaleDB 2.30.1, PostgreSQL 17.11.
  - Image digest `timescale/timescaledb@sha256:c79fa5891443d1cdf6de5258d4c2bdb8cde29052c45df2062b13d351e0202005`,
    the same as the `2.30.1-pg17` tag on Docker Hub.

---

## Phase 2: Foundational (blocks all stories)

**Purpose**: the key, the Azure side, the Healthchecks check and the pinned image. These exist before the first copy
is made, because the script needs them and a copy made without the key in the password manager would be useless
(FR-009).

- [X] T003 Create `BackupAndRestore.md` in the repo root (research R11), with these sections, filled in by the tasks
  that follow:
  1. Overview: what's backed up, where, when, how long it's kept, with links to spec 023 and its contracts.
  2. Keys and secrets.
  3. Azure setup.
  4. Healthchecks setup.
  5. Server setup.
  6. Checking it works.
  7. Restore.
  8. Renewing the upload credential.
  9. When something changes.
  10. Restore drills (a log).

  Fill in now:
  - **Overview.**
  - **Keys and secrets:**
    - `age-keygen -o ams-backup-key.txt` on the Mac;
    - the private key goes into a new password manager item, "AMS production secrets", **before** anything else,
      and the file is then deleted (`rm -P` or `shred`);
    - the public key (`age1…`) is written in the doc itself, since it's public;
    - the item's full contents, per data-model.md "Secrets entry".
- [X] T004 Fill in "Azure setup" in `BackupAndRestore.md`, as `az` commands with placeholders, following research
  R4–R6 and `contracts/blob-layout.md`:
  - **Group and account:** a resource group, and a StorageV2 LRS Hot account in Norway East with
    `--allow-blob-public-access false --min-tls-version TLS1_2 --https-only true`;
  - **Container:** `ams-db-backups`, created with `--auth-mode login`;
  - **Lifecycle policy:** `az storage account management-policy create --policy
    @specs/023-database-backups/contracts/lifecycle-policy.json`;
  - **Stored access policy:** `backup-writer`, permission `c`, expiry today + 1 year;
  - **The SAS:** `az storage container generate-sas --policy-name backup-writer`;
  - **`BACKUP_BLOB_CONTAINER_URL`:** how to build it from the container URL and the SAS, and that it goes only into
    `backup.env` and the password manager.
- [X] T005 [P] Pin the TimescaleDB image in `compose.prod.yaml`: replace `timescale/timescaledb:latest-pg17` with the
  exact tag for the version T002 found (`timescale/timescaledb:<version>-pg17`).
  - Add a comment: a copy must be restored with the version it was taken with (spec 023, research R9), and the pin
    changes only on purpose, in a pull request.
  - Check the tag exists on Docker Hub before pinning. If T002's digest differs from the pinned tag's digest, stop
    and ask Roy.
- [ ] T006 (Roy) Run "Keys and secrets" (T003) and "Azure setup" (T004). Paste:
  - the public key;
  - the account and container names;
  - the output of `az storage account management-policy show`;
  - the stored access policy's expiry date.

  Do **not** paste the SAS. Claude records the expiry date here and in the doc's "Renewing the upload credential".
- [X] T007 Fill in "Healthchecks setup" in `BackupAndRestore.md` (research R7):
  - a check named "AMS database backup", period 1 day, grace 1 hour, time zone Europe/Oslo;
  - email (and the app or push) set as the notification;
  - the ping URL goes only into `backup.env` and the password manager.
- [ ] T008 (Roy) Create the Healthchecks check and its notification as T007 describes. Then copy the changed
  `compose.prod.yaml` (T005) to the server and run `docker compose -f compose.prod.yaml up -d postgres`. Check that
  the API still answers, and that `SELECT extversion …` gives the same version as before.
  - The database restarts for a few seconds when the image tag changes, so do it at a quiet time.

**Checkpoint**: the key is in the password manager, Azure is ready, the check exists, and the image is pinned.

---

## Phase 3: User Story 1 - Every night a copy of the database lands off the server (Priority: P1) 🎯 MVP

**Goal**: a nightly, encrypted, complete copy is stored in Azure, with nothing left on the server.

**Independent Test**: quickstart §1. A manual run stores a correctly named blob, exits 0, logs no secrets and leaves
no file behind; the timer shows the next run at 03:15 Oslo time.

- [X] T009 [US1] Write `scripts/backup/ams-db-backup.sh`, following `contracts/backup-job.md` and
  `contracts/blob-layout.md`:
  - **Shell settings:** `#!/usr/bin/env bash` and `set -euo pipefail`, with no `set -x`.
  - **Configuration check (exit 1):** the three `BACKUP_*` variables are present, `age` and `curl` exist, and the
    `postgres` container is running.
  - **Healthchecks:** a `ping` helper (`curl -fsS -m 10 --retry 3`) that never fails the job. `/start` first; the
    plain URL on success, with `<name> <bytes> <seconds>` as the body; `/fail` on any error, with the last 20 lines
    of the job's own output (kept in a temp log), from an `ERR`/`EXIT` trap that also sets the exit code.
  - **Versions:** read with `docker exec postgres psql -U appuser -d appdb -Atc …`.
  - **The copy's name:** the UTC time to the minute, `pg<major>` and `ts<version>`.
  - **Temp directory:** `mktemp -d`, removed on every exit.
  - **Dump (exit 2):** `docker exec postgres pg_dump -U appuser -d appdb -Fc | age -r "$BACKUP_AGE_RECIPIENT" >
    "$tmp/$name"`, then check the file isn't empty.
  - **Upload (exit 3):** an `upload <prefix>` function that builds the blob URL by inserting `/<prefix>/<name>`
    before the `?` of `BACKUP_BLOB_CONTAINER_URL`, then sends `curl -sS -o /dev/null -w '%{http_code}' -X PUT` with
    the headers from blob-layout.md and the file as the body. Anything but `201` fails, and the URL is never
    printed.
  - **Which uploads:** always `daily`; also `weekly` when `TZ=Europe/Oslo date +%u` is `7`; also `monthly` when
    `TZ=Europe/Oslo date +%d` is `01`.
  - **Journal:** one line per step, with the name, size in MB and versions.
- [X] T010 [P] [US1] Write `scripts/backup/ams-db-backup.service`:
  - `Type=oneshot`, `EnvironmentFile=/opt/ams-api/backup.env`, `ExecStart=/opt/ams-api/backup/ams-db-backup.sh`;
  - `After=docker.service` and `Requires=docker.service`;
  - `Nice=10` and `IOSchedulingClass=idle`, so the API keeps priority (FR-012).
- [X] T011 [P] [US1] Write `scripts/backup/ams-db-backup.timer`: `OnCalendar=*-*-* 03:15:00 Europe/Oslo`,
  `Persistent=true`, `WantedBy=timers.target`.
- [X] T012 [P] [US1] Write `scripts/backup/backup.env.example`. It has the three variable names from
  `contracts/backup-job.md` with empty values, and comments that say what each holds, that the real file is
  `/opt/ams-api/backup.env` with mode 600, owned by root, and that it is never committed.
- [X] T013 [US1] Run `shellcheck scripts/backup/ams-db-backup.sh` and fix every finding. Then dry-run the
  name-building and upload-URL logic locally against a stub (for example `BACKUP_BLOB_CONTAINER_URL=
  'https://example.invalid/c?sig=x'`, with `curl` replaced by a function) to check the URL, the Sunday and 1st
  rules, and that no URL is printed.
- [X] T014 [US1] Fill in "Server setup" in `BackupAndRestore.md`:
  - install `age` from the release binary, not `apt` (1.3.0 or newer, for the post-quantum key);
  - `sudo mkdir -p /opt/ams-api/backup`;
  - `scp` the script and the units;
  - `install -m 700`, `-m 644`, and `/etc/systemd/system/`;
  - create `/opt/ams-api/backup.env` (mode 600, root);
  - `systemctl daemon-reload`, then `systemctl enable --now ams-db-backup.timer`;
  - how to run it by hand and read the journal.

  Also add a line to "When something changes": the deploy pipeline doesn't copy these files.
- [ ] T015 [US1] (Roy) Run "Server setup" (T014), then quickstart §1: a manual run, the journal, `az storage blob
  list`, the temp check and `systemctl list-timers`. Paste the journal and the blob list. Claude checks:
  - the name follows `contracts/blob-layout.md`;
  - there's no secret in the output;
  - the size is sensible;
  - nothing is left on the server.

  Record the first copy's name and size here.
- [ ] T016 [US1] The next morning, Roy pastes `journalctl -u ams-db-backup --since yesterday` and the newest
  `daily/` blob. Check the timer's first scheduled run worked and ran at 03:15 Oslo time.

**Checkpoint**: copies land in Azure every night. This is the MVP: the data is safe from a lost server.

---

## Phase 4: User Story 2 - Roy can restore a copy and knows it works (Priority: P1)

**Goal**: written restore steps, proven once on a real copy (FR-010, SC-002, SC-008).

**Independent Test**: quickstart §4, from download to the API running on the restored database.

- [X] T017 [P] [US2] Write `scripts/backup/restore-row-counts.sql`, for `psql -v cutoff='<ISO time>'`. It prints one
  row per table in `public`:
  - the table's name;
  - its row count where `"CreatedAt" <= :'cutoff'`;
  - or the full count, marked as such, for a table without `CreatedAt`. Use `information_schema.columns` and
    `query_to_xml` or a `DO` block.

  It's run on production and on the restored copy, and the two outputs are compared with `diff`.
- [X] T018 [US2] Fill in "Restore" in `BackupAndRestore.md` (research R10):
  1. find the newest copy (`az storage blob list --auth-mode login`);
  2. download it;
  3. show that `pg_restore -l` fails on the encrypted file;
  4. put the private key in a temp file from the password manager, and `age -d -i` it, then delete the key file;
  5. `docker run` a scratch `timescale/timescaledb:<ts version from the name>-pg17` on a free port;
  6. `createdb`, then `CREATE EXTENSION timescaledb VERSION '<version>'`;
  7. `SELECT timescaledb_pre_restore();`, then `pg_restore -Fc --no-owner -d …`, then
     `SELECT timescaledb_post_restore();`;
  8. the row-count comparison with T017 (the cutoff is the time in the copy's name), a `measurement_hour` check for
     one day, and running the API locally against it (`local.settings.json` connection string,
     `RunMigrationsAtStartup=false`);
  9. clean-up.

  Note the expected `pg_dump` and `pg_restore` warnings about Timescale's catalog, and that the local
  `compose.db.yaml` (PostgreSQL 16) is not used.
- [ ] T019 [US2] (Roy, with Claude) Run the restore drill on the newest copy, following quickstart §4. Time it, and
  paste:
  - the failing `pg_restore -l`;
  - both row-count outputs, from production and from the copy;
  - the `measurement_hour` comparison;
  - the API's latest reading and one day's consumption for Hjemme.

  Claude compares them against SC-002 (identical counts, under 30 minutes) and SC-008.
- [ ] T020 [US2] Record the drill under "Restore drills" in `BackupAndRestore.md`:
  - the date and the copy's name;
  - the time taken and the counts;
  - any warnings or problems, and how they were handled.

  Fix the "Restore" steps wherever the drill showed them to be wrong.

**Checkpoint**: a copy is proven restorable from the docs and the password manager alone.

---

## Phase 5: User Story 3 - Roy hears about a failed or missing backup (Priority: P2)

**Goal**: a failure alerts Roy at once, and a missing run alerts him within about 25 h (FR-007, FR-008, SC-003).

**Independent Test**: quickstart §3, a forced failure and, optionally, a skipped night.

- [X] T021 [US3] Fill in "Checking it works" in `BackupAndRestore.md`: where to see the last success, its size and
  the run time (Healthchecks' page and the journal), and how to force a failure safely (break one character of
  `sig` in `backup.env`, run the service, then put it back).
- [ ] T022 [US3] (Roy) Quickstart §3:
  - confirm the success ping's body from T015 is shown on Healthchecks;
  - force a failure as T021 describes;
  - note when the notification arrived (**SC-003: within 15 minutes**) and the exit code (expected 3).

  Paste the journal of the failed run, so the output can be checked for secrets too.
- [ ] T023 [US3] (Roy, optional) Disable the timer for one night (`systemctl disable --now ams-db-backup.timer`).
  Note when the "down" notification arrives (**SC-003: within 26 h of the last success**), then re-enable it.
  Record the result here, or "skipped".

**Checkpoint**: backups that fail or stop are noticed without looking.

---

## Phase 6: User Story 4 - Old copies go away on their own (Priority: P2)

**Goal**: Azure keeps 7/4/6 by itself, and the server's credential can only add (FR-005, FR-006, SC-004, SC-005).

**Independent Test**: quickstart §2 (four refused attempts) and §5 (counts over time).

- [X] T024 [US4] Add to "Checking it works" in `BackupAndRestore.md` the four SC-004 attempts, as `curl` commands
  that read the SAS from `backup.env` (`source` it in a subshell) so it is never typed or shown, and print only the
  status code: list the container, read a blob, `PUT` an existing name, delete a blob.
- [ ] T025 [US4] (Roy) Run the four attempts on the server. Paste the four status codes; **SC-004 passes with 4 of
  4 refused** (list, read and delete 403; overwrite 403 or 409). If any succeeds, stop: the stored access policy is
  wrong. Fix it and run them again.
- [ ] T026 [US4] (Roy, about 2026-12-12) Quickstart §5 after 8 days: count the blobs in `daily/` (expect 7, or 8
  before Azure's daily run), and check `weekly/` has one copy per Sunday since setup. Record it here.
- [ ] T027 [US4] (Roy, about 2027-01-08) Quickstart §5 after 5 weeks:
  - `weekly/` holds at most 4 copies (5 before Azure's daily run);
  - `monthly/` holds the copy from 2027-01-01;
  - `management-policy show` still matches `contracts/lifecycle-policy.json`.

  **SC-005.** Record it here.

**Checkpoint**: retention runs without the server and without Roy.

---

## Phase 7: User Story 5 - The secrets and settings that aren't in the database are kept too (Priority: P3)

**Goal**: a restore on a new server needs nothing that isn't in the password manager or Azure (FR-011).

**Independent Test**: quickstart §7, the password manager entry compared with the server.

- [X] T028 [P] [US5] Fill in "Renewing the upload credential" in `BackupAndRestore.md`:
  - extend the stored access policy's expiry (or create a new policy and SAS), update `backup.env` and the
    password manager, and run once by hand;
  - set a calendar reminder a month before the expiry recorded in T006;
  - if the credential leaks, delete the policy, which revokes it at once.
- [X] T029 [P] [US5] Fill in "When something changes" in `BackupAndRestore.md`:
  - `.env`, `backup.env` or the `Caddyfile` changes on the server → update the password manager item;
  - the backup key is replaced → keep the old private key for 6 months (data-model.md);
  - the TimescaleDB pin changes → the next copy's name shows the new version; older copies still need the old
    image;
  - a new server → the order to rebuild from the doc.
- [ ] T030 [US5] (Roy) Quickstart §7: complete the password manager item with:
  - the backup private key (from T006);
  - `WATER_HEATER_KEY_ENCRYPTION_KEY`;
  - the full `/opt/ams-api/.env`, `/opt/ams-api/backup.env` and `/opt/ams-api/Caddyfile`;
  - the Storage Account's name and the SAS expiry date.

  Compare it with the server, and set the calendar reminder. Confirm here (no contents).

**Checkpoint**: everything a rebuild needs is in two places Roy controls: Azure and the password manager.

---

## Phase 8: Polish & Cross-Cutting Concerns

- [X] T031 [P] In `DockerDeployment.md`, add to "Summary of secrets checklist" a line for the backups, linking to
  `BackupAndRestore.md`. In section 3, where `compose.prod.yaml` is copied by hand, note that the backup files are
  copied the same way.
- [X] T032 [P] In `CLAUDE.md`, add `BackupAndRestore.md` to "Related Documentation", with a one-line description.
- [X] T033 Run `dotnet build`, `dotnet test` and `dotnet format --verify-no-changes` (unchanged C#, but required by
  the constitution), and `shellcheck scripts/backup/ams-db-backup.sh`. Then commit on `feature/023-database-backups`,
  push, and open a pull request.
  - **PR description:** the new scripts and guide; the image pin and that it restarts the database for a few seconds
    when applied (T008); and that nothing in the API changes.
  - **Timing:** T005's pin can go in the same pull request, but T008 applies it on the server, so merge before T008
    or copy the file from the branch.
- [ ] T034 (Roy, about 2026-12-11) **SC-001**: Healthchecks shows 7 successful runs on 7 nights in a row, with no
  one signing in to the server. Record it here.
- [ ] T035 (Roy, early February 2027) **SC-007**: the Storage Account's cost for January 2027 in Azure Cost
  Management is below 1 kr. Record it here.
- [ ] T036 When T019–T030 and T034 pass:
  - set the spec's Status to Implemented, with the date;
  - tick the checklist;
  - leave T026, T027 and T035 open if their dates haven't come yet;
  - delete the `database-backups-in-progress` memory and its line in `MEMORY.md`.

---

## Dependencies & Execution Order

- **Setup:** T001 and T002 come first. T002 gives the versions for T005 and the restore.
- **Foundational (T003–T008):**
  - T003 comes before T006, because the private key goes into the password manager first;
  - T004 comes before T006;
  - T005 needs T002;
  - T007 comes before T008, and T005 comes before T008.
- **US1 (T009–T016):**
  - it needs T006 (the key and the SAS) and T008 (the check). The repository files T009–T013 can be written before
    then;
  - T010, T011 and T012 can run in parallel, and alongside T009;
  - T013 needs T009, and T014 needs T009–T012;
  - T015 needs T013 and T014, and T016 needs T015.
- **US2 (T017–T020):**
  - it needs a copy (T015);
  - T017 and T018 can be written alongside US1;
  - T019 needs T015, T017 and T018, and T020 needs T019.
- **US3 (T021–T023):** it needs T015. T022 needs T021.
- **US4 (T024–T027):**
  - T024 and T025 need T015;
  - T026 and T027 depend on the calendar, not on other work.
- **US5 (T028–T030):**
  - T028 and T029 can be written at any time after T003;
  - T030 needs T006 and T015, because `backup.env` must exist.
- **Polish:**
  - T031 and T032 can be done at any time;
  - T033 comes after the repository files (T003–T005, T007, T009–T014, T017, T018, T021, T024, T028, T029);
  - T034–T036 come after the stories.

### Parallel opportunities

```text
Foundational: T004 ∥ T005 (after T002)
US1:          T009 ∥ T010 ∥ T011 ∥ T012
US2 with US1: T017 ∥ T018 (written while US1 is being installed)
US5:          T028 ∥ T029
Polish:       T031 ∥ T032
```

## Implementation Strategy

- **One pull request for the repository files.** Claude writes every file task first: the guide's sections, the
  script, the units, the example env file, the row-count SQL, the pin, and the two doc links. That's T003–T005, T007,
  T009–T014, T017, T018, T021, T024, T028, T029, T031 and T032. Then it's one PR (T033), because these files mean
  nothing on their own.
- **Then Roy's steps, in order:**
  1. key and Azure (T006);
  2. the Healthchecks check and the pin (T008);
  3. install and the first run (T015) — **the MVP: copies are being made**;
  4. the restore drill (T019, T020);
  5. the failure test (T022);
  6. the credential test (T025);
  7. the password manager item (T030).

  A small follow-up PR records the results.
- **Calendar checks:** T016 the next morning, T034 after a week, T026 after 8 days, T027 after 5 weeks, T035 in
  February. Each is a one-line record in this file.
