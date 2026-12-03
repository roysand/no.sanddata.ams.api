# Implementation Plan: Back Up the Production Database

**Branch**: `feature/023-database-backups` | **Date**: 2026-12-03 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/023-database-backups/spec.md`

## Summary

A shell script on the Hetzner host makes an encrypted copy of `appdb` every night and stores it in Azure Blob
storage. A systemd timer starts it at 03:15 Oslo time. Research R1–R12 explains each choice.

**What one run does**:
1. `docker exec postgres pg_dump -Fc` runs inside the database's own container, so the dump always matches the
   server's PostgreSQL and TimescaleDB versions (R1, R2).
2. The dump is piped through `age`. The server holds only the public key; Roy's private key is in his password
   manager (R3).
3. One `curl` `Put Blob` uploads the copy. Its SAS can only *create* blobs: it can't list, read, overwrite or delete
   them (R4).
4. On Sundays the same file also goes under `weekly/`, and on the 1st under `monthly/`. Azure lifecycle rules then
   delete each kind by age: 7, 28 and 183 days (R5).
5. Healthchecks.io gets a start ping, then a success ping with the copy's size, or a fail ping; a missing ping
   alerts after 25 h (R7).

**Around the job**:
- `compose.prod.yaml` pins the TimescaleDB image to the version production runs today (R9).
- A restore drill on Roy's Mac proves a copy can be restored (R10).
- A new guide, `BackupAndRestore.md`, holds the setup, the restore steps, SAS renewal and the secrets entry (R11).
- No API code, no migration, no change to the deploy pipeline.

## Technical Context

**Language/Version**: Bash (the script), systemd units, Azure CLI commands and JSON (the Azure setup). No C# changes.

**Primary Dependencies**:
- **On the server:** `pg_dump`, inside the existing `timescale/timescaledb` container; `age` (apt); `curl`; systemd.
- **Outside the server:** Azure Blob storage (REST `Put Blob`, a service SAS with a stored access policy, a lifecycle
  management policy) and Healthchecks.io.

**Storage**:
- **Reads:** production `appdb` (PostgreSQL 17 + TimescaleDB).
- **Writes:** encrypted copies to the Azure Blob container `ams-db-backups`.
- **No schema change.**

**Testing**:
- `shellcheck` on the script.
- The quickstart against the real Azure container, the real Healthchecks check and a real restore (R12).
- The existing .NET test suite is unaffected.

**Target Platform**: the Hetzner VPS (Linux with systemd; confirm the distribution with `cat /etc/os-release`) and
Roy's Mac for the restore drill.

**Project Type**: operations tooling for the existing web service (scripts and docs in the repository).

**Performance Goals**:
- The dump plus upload takes minutes at most at today's ~280 MB.
- A restore takes under 30 minutes (SC-002).
- The API is not noticeably slowed (FR-012). `pg_dump` uses a snapshot with light locks, and only a migration
  started during the dump waits for it to finish.

**Constraints**:
- The server can't decrypt, read, list, overwrite or delete copies (FR-005, FR-009).
- No copy is left on the server (FR-002).
- No secret is in the repository or in the job's output.
- A copy is restored with the TimescaleDB version it was taken with (R2, R9).

**Scale/Scope**:
- One database, one copy a night.
- About 17 copies kept: 7 daily, 4 weekly, 6 monthly.
- Copies under 100 MB today, growing with about 4 GB a year of raw data before compression.

## Constitution Check

_GATE: Must pass before Phase 0 research. Re-check after Phase 1 design._

The principles are written for the C# code. This feature adds none, so most of them aren't touched. The rest are
checked against the spirit of the rule.

| Principle | How the plan meets it | Status |
|---|---|---|
| I. Clean layering | No project, reference or layer changes. | ✅ n/a |
| II. Vertical slices | No feature slice is touched. | ✅ n/a |
| III. Results over exceptions | Not C#. The script's failures are explicit exit codes and a `/fail` ping, never silent (`contracts/backup-job.md`). | ✅ |
| IV. Validate at the boundary | No new endpoint. The script checks its own configuration once, at start (exit 1). | ✅ n/a |
| V. CQRS | No command or query. The dump only reads. | ✅ n/a |
| VI. Logging, no secrets | The journal gets one line per step with stable facts (name, size, versions). The SAS, the URLs and the keys are never printed, and there's no `set -x` (R8). The EventId table is unchanged. | ✅ |
| VII. Manual mapping | n/a | ✅ n/a |
| VIII. Minimal footprint | One script, two systemd units, one example env file, one guide and one pinned image tag. No new service or container, and no API dependency. The `weekly/` and `monthly/` uploads are the smallest way to get 7/4/6 retention without giving the server delete rights (R5). | ✅ |
| Stack: migrations only | No schema change. The restore goes to a scratch database, never to production. | ✅ |
| Workflow: `dotnet build` / `dotnet format` | Unaffected (no C# change); still run before the pull request. | ✅ |

**Gate: pass.** There's nothing to justify in Complexity Tracking.

**After Phase 1 design:** the contracts and the data model add no code or dependencies beyond the above. Still a pass.

## Project Structure

### Documentation (this feature)

```text
specs/023-database-backups/
├── plan.md              # This file
├── research.md          # Phase 0: R1–R12
├── data-model.md        # Phase 1: copies, retention, credential, check, keys, secrets entry
├── quickstart.md        # Phase 1: end-to-end validation
├── contracts/
│   ├── blob-layout.md         # Blob names, metadata, content, SAS answers
│   ├── backup-job.md          # Server files, backup.env, behaviour, exit codes
│   └── lifecycle-policy.json  # Azure lifecycle management policy
├── checklists/requirements.md
└── tasks.md             # Phase 2 (/speckit-tasks)
```

### Source Code (repository root)

```text
scripts/backup/
├── ams-db-backup.sh          # The job (new)
├── ams-db-backup.service     # systemd oneshot unit (new)
├── ams-db-backup.timer       # 03:15 Europe/Oslo, Persistent=true (new)
└── backup.env.example        # Variable names, empty values (new)

BackupAndRestore.md           # Setup, restore, SAS renewal, secrets entry, restore drills log (new)
compose.prod.yaml             # TimescaleDB image pinned to the production version (changed)
DockerDeployment.md           # Secrets checklist links to BackupAndRestore.md (changed)
CLAUDE.md                     # "Related Documentation" lists BackupAndRestore.md (changed)
```

**Structure Decision**: everything for the job goes under `scripts/backup/`, next to the existing
`scripts/clean-database-keep-owner.sql`. Its docs are a root-level guide, like `DockerDeployment.md` and
`DatabaseMigrations.md`. `src/` and `tests/` are not touched.

**What Roy does by hand** (none of it is in git, all of it is in `BackupAndRestore.md`):
- create the Azure resources;
- create the Healthchecks check;
- make the age key pair and the password manager entry;
- copy the script and units to the server, `apt install age`, and enable the timer;
- read the production TimescaleDB version for the pin (R9), then `scp` the changed `compose.prod.yaml`.

## Complexity Tracking

No constitution violations to justify.
