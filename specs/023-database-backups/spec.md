# Feature Specification: Back Up the Production Database

**Feature Branch**: `feature/023-database-backups`

**Created**: 2026-12-03

**Status**: Draft

**Input**: User description: Back up the production database. Today production runs one Postgres (TimescaleDB)
container on one Docker volume on one Hetzner VPS, and nothing backs it up. Some of the data can't be fetched again:
OSO keeps no history, so the water heater samples are the only record, and the meter readings exist only here. Every
merge to `main` deploys and runs migrations on the live database. Decisions from Roy on 2026-12-03:
- **Destination:** Azure Blob storage, in a Storage Account on Roy's existing Azure account.
- **Retention:** 7 daily, 4 weekly and 6 monthly copies.
- **Acceptable data loss:** up to a day, so one nightly dump is enough. No point-in-time recovery.
- **Alerting:** a Healthchecks.io ping. If no ping arrives within about 25 hours, Roy gets an email or push.
- **Secrets and configuration:** the water heater key encryption key and the server's `.env` and `Caddyfile` are
  backed up separately.
- **Restore:** one real restore must be done and written down.
- **Upload credential:** it may only add copies, never read or delete them. The retention rules remove old copies,
  not the server.
- **Encryption (decided after the first draft):** the server encrypts each copy before upload, with a key only Roy
  holds, kept in his password manager. Separately, refresh tokens are to be stored hashed in the database; that
  is an API change with its own backlog note (`specs/_backlog/hash-refresh-tokens.md`), not part of this spec.
  Roy also decided not to use Azure Key Vault for the server's secrets: the API runs on Hetzner, where a vault
  credential would sit in `.env` anyway, and the secrets' copies belong outside the Azure account that holds the
  backups.

Mostly server and deployment work; no API code. Taken up from the backlog note `specs/_backlog/database-backups.md`,
which this spec replaces.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Every night a copy of the database lands off the server (Priority: P1)

Every night, without Roy doing anything, a complete copy of the production database is made and stored in Azure,
away from the Hetzner server. If the server, its disk or the database is lost, the copy from the night before is
still there.

**Why this priority**: It's the reason for the feature. Without a copy somewhere else, a lost server or a bad
migration loses the meter readings and water heater samples for good.

**Independent Test**: The morning after the job is set up, the Azure container holds a new copy from the night,
of a size that fits the database, named with the date, and it was made without anyone signing in to the server.

**Acceptance Scenarios**:

1. **Given** the job is set up, **When** the nightly time passes, **Then** a new, complete copy of the database is
   stored in Azure, named so that the date and time it was taken can be read from the name.
2. **Given** a copy is being taken, **When** the API keeps receiving readings, **Then** the copy is consistent (as of
   one moment) and the API keeps working as usual.
3. **Given** the copy can't be made or can't be stored, **When** the job ends, **Then** no incomplete copy is left
   looking like a good one, and the failure is reported (story 3).
4. **Given** the job has run, **When** the server is checked, **Then** no copy is left behind on the server's disk.

---

### User Story 2 - Roy can restore a copy and knows it works (Priority: P1)

Roy follows written steps to take a copy from Azure, decrypt it and restore it into a scratch database. He checks that the data
is all there. This has been done once for real, and the result is written down.

**Why this priority**: A backup that has never been restored proves nothing. Without tested steps, the day a restore
is needed is the day the problems are found.

**Independent Test**: On Roy's Mac (or a scratch container), follow the written steps on the latest copy. Compare
row counts and the newest reading with production at the time of the copy.

**Acceptance Scenarios**:

1. **Given** a copy in Azure, **When** Roy follows the written restore steps, **Then** a scratch database is running
   with the same tables, the same row counts as production had when the copy was taken, and the minute and hour
   consumption figures answer as in production.
2. **Given** the restored database, **When** the API is pointed at it locally, **Then** it starts, and the latest
   reading and a day's consumption for a location match what production showed for the same time.
3. **Given** the first real restore is done, **When** the result is recorded, **Then** the steps, the time it took
   and any problems are written down where Roy will find them again.

---

### User Story 3 - Roy hears about a failed or missing backup (Priority: P2)

If a night's backup fails, or doesn't run at all (the server is down, the job was switched off), Roy gets an email or
push notification. He doesn't have to look for it.

**Why this priority**: Backups that silently stop are found only when they're needed. It comes after stories 1 and 2
because there must be a backup before its failure can be reported.

**Independent Test**: Make the job fail on purpose (for example a wrong upload credential). Roy gets a notification.
Then stop the job from running. Roy gets a notification after the grace period.

**Acceptance Scenarios**:

1. **Given** a backup that succeeds, **When** it ends, **Then** the monitoring service is told it succeeded, along
   with the copy's size.
2. **Given** a backup that fails, **When** it ends, **Then** the monitoring service is told it failed, and Roy is
   notified right away.
3. **Given** no backup reports in for about 25 hours, **When** the grace period runs out, **Then** Roy is notified,
   even though nothing reported a failure.
4. **Given** the monitoring service's page, **When** Roy looks at it, **Then** he can see when the last backup
   succeeded and how big it was, without signing in to the server.

---

### User Story 4 - Old copies go away on their own (Priority: P2)

Azure keeps the last 7 daily, 4 weekly and 6 monthly copies, and removes older ones by itself. The server can add
copies but can never read, change or delete them.

**Why this priority**: Without it, copies pile up and cost grows slowly. Keeping deletion away from the server also
means that someone who takes over the server can't destroy the backups.

**Independent Test**: Check the Azure rules and the upload credential's permissions. With the credential, try to
list, read, overwrite and delete a copy. Each attempt is refused. After more than 7 days, the oldest daily copy is gone.

**Acceptance Scenarios**:

1. **Given** the rules are in place, **When** a daily copy is more than 7 days old, **Then** it's removed, unless it's
   also kept as a weekly or monthly copy.
2. **Given** the rules are in place, **When** the 5th weekly or the 7th monthly copy is stored, **Then** the oldest one
   of that kind is removed.
3. **Given** the server's upload credential, **When** it's used to list, read, overwrite or delete a copy, **Then**
   Azure refuses.

---

### User Story 5 - The secrets and settings that aren't in the database are kept too (Priority: P3)

The backup encryption key, the water heater key encryption key and the server's `.env` and `Caddyfile` are stored in
Roy's password manager, away from the database copies. Without the backup key no copy can be read at all; without the
water heater key the OSO keys in a copy can't be decrypted; and a new server can't be set up without the settings.

**Why this priority**: It's a one-time manual step, but without it a restore on a new server stops halfway. It is
P3 only because it is small: the backup key MUST be in the password manager before the first copy is uploaded
(FR-009), or the copies are useless.

**Independent Test**: Roy opens the password manager entry and checks that it holds the current key, `.env` and
`Caddyfile`, and that they match the server.

**Acceptance Scenarios**:

1. **Given** the password manager entry, **When** it's compared with the server, **Then** the backup key, the water
   heater key, `.env` and `Caddyfile` match.
2. **Given** a change to `.env` or the `Caddyfile` on the server, **When** the change is made, **Then** the written
   steps remind Roy to update the password manager entry.
3. **Given** the database copies in Azure, **When** they are checked, **Then** none of these secrets is stored in the
   same place as the copies.

---

### Edge Cases

- **The server restarts, or a deploy restarts the database, during a backup.** The copy fails and is reported as
  failed (story 3). The next night tries again. Nothing half-finished counts as a backup.
- **A deploy with a migration runs during a backup.** The copy is consistent as of the moment it started. The
  migration either is in it or isn't, never half.
- **The upload credential expires.** Uploads fail and story 3 reports it. The credential's expiry date is written
  down, and it is renewed before it runs out.
- **The TimescaleDB version changes.** Production uses a floating image tag (`latest-pg17`), so the version can change
  on any pull. A copy is restored with the TimescaleDB version it was taken with. That version is recorded with each
  copy, so the restore steps know which one to use. The local database runs PostgreSQL 16 (`compose.db.yaml`), so it
  can't be used for the restore as it is.
- **The server's disk is nearly full.** The copy goes straight to Azure, or is removed from the server right after
  upload. A failure to write is reported like any other.
- **The database grows** (about 4 GB a year today, more with each new location). The job and the restore still work.
  The copy size reported to the monitoring service shows the growth.
- **The backup encryption key is lost.** Every copy made with it is unreadable. The key goes into the password manager
  before the first upload, and the restore drill (story 2) proves that the stored key decrypts a real copy.
- **The backup encryption key is changed.** Copies made before the change still need the old key until they age
  out (at most 6 months). The old key is kept in the password manager until then.
- **Azure or the monitoring service is down.** If Azure is down, the night's copy fails and is reported. If the
  monitoring service is down, the copy is still stored. Neither stops the API.
- **The same copy name is used twice** (the job runs twice in a night). The second copy doesn't overwrite the first;
  it gets its own name, or it's refused.
- **The backup runs at the same time as the background services** (water heater sampling every minute, charger reads,
  price fetches). They keep working; the copy doesn't lock them out.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: A complete, consistent copy of the production database MUST be taken once a night, automatically,
  at a fixed time at night (Oslo time).
- **FR-002**: Each copy MUST be stored in Azure Blob storage in Roy's Azure account, outside the Hetzner server, and
  MUST NOT be left on the server's disk after the job ends.
- **FR-003**: Each copy's name MUST show the date and time it was taken, and the TimescaleDB version it was taken with
  MUST be recorded with it.
- **FR-004**: A copy that fails at any step MUST NOT be stored or kept as if it were a good copy.
- **FR-005**: The credential the server uses MUST only be able to add new copies. It MUST NOT be able to list, read,
  overwrite or delete copies. It MUST be kept with the server's other secrets, never in the repository.
- **FR-006**: Azure MUST keep the latest 7 daily, 4 weekly and 6 monthly copies, and remove older ones by itself,
  without the server taking part.
- **FR-007**: After each run, the job MUST tell the monitoring service whether it succeeded or failed. When it
  succeeds, it MUST include the copy's size.
- **FR-008**: Roy MUST be notified when a backup fails, and when no backup has reported success for about 25 hours.
- **FR-009**: Copies MUST be private: reachable only with Roy's Azure sign-in or a credential he creates, never public.
  Each copy MUST be encrypted on the server before it leaves it, with a key only Roy holds. The server MUST only be
  able to encrypt, never to decrypt (so a server that is taken over can't read old copies, which it can't download
  anyway, FR-005). The key MUST be in Roy's password manager before the first upload. (Reason: the database holds
  refresh tokens in plain text, until `specs/_backlog/hash-refresh-tokens.md` is done; a leaked copy could otherwise
  be used to sign in as a user for up to 14 days after it was taken.)
- **FR-010**: The restore steps MUST be written down, including decrypting the copy. Restoring the latest copy into a
  scratch database MUST work from those steps and the password manager entry alone, and MUST be done once for real, with the result recorded.
- **FR-011**: The backup encryption key, the water heater key encryption key, the server's `.env` and its
  `Caddyfile` MUST be stored in Roy's
  password manager, separate from the database copies. The written steps MUST say to update the entry whenever one
  of them changes.
- **FR-012**: The backup MUST NOT stop or noticeably slow the API and its background services while it runs.
- **FR-013**: The setup MUST be written down: the Azure resources, the server job, the monitoring check, the
  credential's expiry date and how to renew it. Setting it up again on a new server must be possible from the docs.

### Key Entities

- **Backup copy**: one night's complete copy of the database. Has a date and time, a size, the TimescaleDB version it
  was taken with, and a kind (daily, weekly, monthly) that decides how long it's kept.
- **Retention rule**: how long each kind of copy is kept (7 daily, 4 weekly, 6 monthly). Enforced by Azure.
- **Upload credential**: what the server uses to add copies. Add-only, with an expiry date.
- **Monitoring check**: expects a success report at least every ~25 hours. Notifies Roy on a reported failure or a
  missing report.
- **Backup encryption key**: the key that copies are encrypted with. The server holds only what it needs to
  encrypt; reading a copy needs the part Roy keeps in his password manager.
- **Secrets entry**: the password manager item that holds the backup encryption key, the water heater key
  encryption key, `.env` and `Caddyfile`.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: For 7 nights in a row after setup, a new copy is stored in Azure each night, with no one signing in to
  the server.
- **SC-002**: A restore of the latest copy, from the written steps alone, gives a database with the same row counts
  in every table as production at the time of the copy. It takes under 30 minutes at today's size (about 280 MB).
- **SC-003**: A failed backup that was forced on purpose leads to a notification within 15 minutes. A missing backup
  leads to a notification within 26 hours of the last success.
- **SC-004**: With the server's credential, 4 out of 4 attempts to list, read, overwrite or delete a copy are refused.
- **SC-005**: After 5 weeks, Azure holds no more than 7 daily and 4 weekly copies (and the monthly copies taken so
  far), with no manual clean-up. Azure clears old copies about once a day, so for up to a day there may be one more
  of each kind.
- **SC-006**: In the worst case, a lost server loses at most the readings since the last nightly copy (at most about
  24 hours).
- **SC-007**: The storage cost of the copies stays below 1 kr a month at today's size. Check against the Azure bill
  after the first full month.
- **SC-008**: A copy downloaded from Azure can't be read without the key from the password manager; with it, the
  restore drill (SC-002) succeeds.

## Assumptions

- Roy already has an Azure account (the frontend is hosted there). A new Storage Account (or a new container in an
  existing one) is created for the copies. Table storage is not used; copies are files.
- A nightly copy is enough (Roy's decision): readings since the last copy may be lost if the server dies. Prices,
  exchange rates and Zaptec sessions can be fetched again; meter readings and water heater samples since the last
  copy can't.
- Healthchecks.io's free plan is enough for one check. Its ping address is treated as a secret, kept in the server's
  `.env`.
- The job runs on the Hetzner server, next to the database (as a scheduled host job or a small container in
  `compose.prod.yaml`). The plan decides which. The API's code does not change.
- `compose.prod.yaml` is already in the repository, so it doesn't need a separate backup. `.env` and the `Caddyfile`
  exist only on the server.
- The encryption uses a public/private key pair (or an equivalent), so the server needs no secret that can decrypt.
  The plan picks the tool.
- Out of scope: hashing refresh tokens (its own backlog note), Azure Key Vault, point-in-time recovery, a copy before each deploy that has a migration, backups of the local
  development database, and automatic test restores. Each can be a later backlog item.
- Pinning the TimescaleDB image to a fixed version is not required by this spec. The plan should consider it, since a
  restore needs the version the copy was taken with.
- The restore drill runs on Roy's Mac or a scratch container with the same PostgreSQL and TimescaleDB versions as
  production, never against production itself.
