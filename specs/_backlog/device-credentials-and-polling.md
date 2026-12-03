# Backlog: Shared device credentials and polling

Status: idea, not specified yet. Found on 2026-12-03 while reviewing what the API needs before more home devices are
connected: the Toshiba heat pump next, then perhaps the car battery (`car-battery-level.md`). Roy asked for this
note. Discuss the open questions below before running `speckit-specify`. This should come before the heat pump spec,
so the heat pump is built on it instead of becoming a fourth hand-made copy.

## Why

Each integration so far was built on its own, so every new one repeats the same plumbing in a slightly different way.

### Credentials: three different patterns

| Integration | Where the secret lives | Per location? | Expiry known? |
|---|---|---|---|
| OSO water heater (011) | `WaterHeater.ProtectedSubscriptionKey`, AES-GCM via `ISecretProtector` (`AesGcmSecretProtector`) | Yes | Yes, `SubscriptionKeyExpiresOn` (reminders in spec 015) |
| Zaptec charger (016) | `Zaptec__Username` / `Zaptec__Password` in the server's `.env` (`ZaptecOptions`) | No, one global login | No |
| ENTSO-E prices | `EntsoE__SecurityToken` in `.env` | No (shared data, which is fine) | No |

- Zaptec only works for Roy's own account. A second location with another owner can't connect its own charger.
- The encryption key is named `WaterHeater:KeyEncryptionKey`, even though it would protect any device secret.
- The Toshiba cloud (and Audi's) signs in with a username and password, like Zaptec. Today the only way to add it
  is a second global login in `.env`.

### Polling: three hand-written background services

`WaterHeaterSamplingService` (every 60 s), `EvChargerReadService` (every 15 min) and `PriceFetchService` (every 6 h)
each have their own:

- `PeriodicTimer` loop with a last-resort `catch` (an exception escaping a `BackgroundService` stops the host);
- per-run scope and "every device at an active location" loop;
- rate-limited failure logging: `SampleFailureTracker` (WaterHeaters) and `ReadFailureTracker` (EvChargers) are
  near-copies;
- "not configured" handling.

## What a first version could be

Keep it small. The project prefers vertical slices and a minimal footprint, so this is **not** a generic device
framework or a plugin system. Each device feature keeps its own entity, client, data tables and endpoints.

1. **One way to store a device secret.**
   - Encrypted with the existing `ISecretProtector`, tied to the location (or device) row as associated data, the
     same way OSO does it today.
   - Has an optional expiry date that the spec 015 reminders can read.
   - Is never returned by any endpoint and never logged.
   - Holds either a single key (OSO) or a username and password (Zaptec, Toshiba). Settle the shape in the spec:
     a small owned type or a shared `DeviceCredential` table.
   - Rename the encryption key setting to something neutral, such as `Devices:KeyEncryptionKey`, and keep reading
     the old name so production isn't broken.
2. **Move Zaptec onto it.** The login is entered per location through an admin or owner endpoint instead of `.env`.
   Production needs a one-time move: on startup, if the env login is set and no stored login exists, store it, or
   do it by hand. `ZaptecTokenCache` then caches one token per login instead of one in total.
3. **One small polling helper** that the three services (and the heat pump) use: the timer, the guard around each
   run, the scope, and one shared failure tracker. The device's own read-and-store logic stays in its feature. Is
   this an Application interface plus an Infrastructure base class, or a helper in each feature? Decide in the plan,
   keeping the layer rules in `CLAUDE.md`.
4. **Record the last successful read per device** (time and maybe the last failure reason). It's cheap to add here,
   and it's what a later "device health" status and alerting would be built on.

## Out of scope for this note

- The Toshiba integration itself (its own spec; first check which way of reading it works today).
- Health endpoint and alerts (a separate idea, built on item 4).
- Retention or hypertables for sample tables (a separate idea).

## Open questions for Roy

- Should each location have its own Zaptec login, or is one login per user (shared across that user's locations)
  closer to how Zaptec and Toshiba accounts actually work?
- Who may enter or replace a device login: Admin only, or the location's owner too (as in spec 006)?
- Move Zaptec in the same spec, or do the shared pieces first and move Zaptec in a follow-up?
- Should the OSO key be moved to the new storage now (a data migration), or only new devices use it?
