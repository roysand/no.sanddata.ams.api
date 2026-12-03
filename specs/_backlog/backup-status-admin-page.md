# Backlog: Backup status on the Admin page

Status: idea, not specified yet. Roy asked on 2026-12-03, while spec 023 (database backups) was being planned,
whether there would be an admin page for the backup status. Spec 023 has none on purpose: it adds no API or frontend
code, and the status lives in Healthchecks.io. Decide after spec 023 has run for a few weeks whether Healthchecks'
own page and notifications are enough. Discuss before running `speckit-specify`. Needs spec 023 to be implemented.

## What Roy would see

A small tile on the frontend's Admin page, for example "Backups: OK · last 03:15 · 38 MB", red when a backup failed
or is late. With a link to Healthchecks for the details.

## How it could work

1. **The API reads the status from Healthchecks**, not from Azure.
   - Healthchecks.io has a management API, with project API keys that can be **read-only**. A read-only key can read
     a check's status and timings but can't change or ping it.
   - The API holds that key in the server's `.env`, for example `Healthchecks__ReadOnlyApiKey` and
     `Healthchecks__CheckId`.
   - Check the current API docs for the exact endpoint, the fields a read-only key gets, and how a check is
     identified with one (it may be a "unique key" rather than the check's UUID).
2. **A new Admin endpoint**, for example `GET /api/admin/backup-status`, `Roles(Admin)`. It answers with:
   - the status: up, late, down, paused or not configured;
   - the time of the last success, and the next expected run;
   - if it's available, the last copy's name and size, from the success ping's body (spec 023's job sends
     `<name> <bytes> <seconds>`). The body may need a separate call, or may not be available with a read-only key.

   Without the key, the answer says "not configured" instead of failing, like the Zaptec integration without a
   login.
3. **A short cache** (a few minutes), so the Admin page doesn't call Healthchecks on every load.
4. **The frontend tile** is a separate spec in `no.sanddata.ams.frontend`. This note covers only the API side and
   the handover.

## Why not read Azure directly

The API would need a credential that can at least list the container. Spec 023 gives the server only an add-only
credential, so that a server that is taken over can't see or harm the backups (FR-005). Healthchecks already knows
the outcome of every run, so the page needs nothing from Azure.

## Things to settle in the spec

- **Which fields to show:** is "last success, size, status" enough, or a short history of the last 7 runs?
- **Logs:** a new feature area needs its own EventId range in `CLAUDE.md`'s table (for example "Backups", 2100–2199),
  or the logs go under Infra/Logging (2000–2099).
- **Secrets:** the read-only key is a secret (it reveals the check's timings and names). It goes in `.env` and in the
  password manager item from spec 023.
- **Healthchecks is down or the key is wrong:** the endpoint answers "unknown" with a reason code, never a 500.
