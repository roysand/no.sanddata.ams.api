# Backlog: Delete a location

Status: idea, not specified yet. Roy asked about it on 2026-12-03 and asked for this note. Discuss the open
questions below before running `speckit-specify`. Best done after `database-backups.md`: a delete that removes
history can't be undone without a backup.

## Today

There is no way to delete a location, and that was on purpose:

- Spec 004 (`specs/004-location-management/spec.md`, Assumptions) decided on 2026-10-03: "Locations cannot be deleted
  in this feature (out of scope); they can be deactivated instead. Deactivating stops readings and hides the
  location from regular users while keeping all history; Admins can still see it and reactivate it."
- Spec 006 lists "deleting locations or meters" as out of scope again.

What exists instead:

- An Admin (`UpdateLocation`) or an owner (`UpdateOwnLocation`) can set `IsActive`. Owners still see their inactive
  locations, so they can switch them on again.
- The sensor key can be switched off on its own (`SetLocationKeyActive`).
- The background services (water heater sampling, EV charger reads) skip inactive locations.

## What's missing

A way to get rid of a location for good: a test location, one created by mistake, or a home that was sold.
Deactivating hides it, but it still counts against the serial number's uniqueness, its data stays forever, and
Admins keep seeing it.

## What a delete runs into in the database

What happens to the rows that point at `Location` today (from `src/Infrastructure/Database/Configuration/`):

| Rows | On delete | Effect |
|---|---|---|
| `ApiKey` | Cascade | Deleted with the location |
| `EvCharger` | Cascade | Deleted with the location |
| `Meter` → `Measurement` | Cascade (EF default, required FK) | Every reading goes. `Measurement` is a TimescaleDB hypertable with continuous aggregates, so this can be a large, slow delete |
| `UserLocation` | Cascade (EF default) | User links go |
| `WaterHeater` | **Restrict** | The delete fails while a heater is connected |
| `WaterHeaterPowerSample` | **Restrict** | The delete fails while any sample exists |
| `ChargingSession` | **Restrict** | The delete fails while any session exists, even though `EvCharger` cascades |
| `ChargingSessionHour` | No FK to `Location` (only `LocationId` and an index) | Goes with its session (Cascade on `ChargingSessionId`) |

So a plain `DELETE` works only on a location that never had a heater or a charging session. The `Restrict` rules
were a safety choice. A real delete has to remove those rows on purpose, in the right order and in one transaction,
or change the rules in a migration.

Pricing settings live on the `Location` row itself (supplier fee, markup, grid tariff link, flags), so they go with it.

## Options

1. **Hard delete, Admin only.** Removes the location and all its data in one transaction. Simple to understand.
   History is lost. Needs a confirmation (for example the location's name or serial number typed back) and a log
   entry with who did it (reason code, no PII).
2. **Archive ("soft delete").** A `DeletedAt` (or an `Archived` state) on top of `IsActive`: hidden from everyone,
   including the Admin lists by default; the sensor key and device credentials are cleared; history is kept. The
   serial number could be freed for reuse. Nothing is lost, but every query has to filter it out (an EF global query
   filter, which interacts with the `AutoInclude` caveat in `AuthenticationGuide.md`).
3. **Both:** archive first, and hard delete only an archived location after a while, or only one without history
   (test locations).

## Open questions for Roy

- What is the real need: cleaning up test or mistaken locations, or leaving a home you no longer have?
- Delete all history, or keep it hidden (archive)?
- Admin only, or may an owner delete their own location? If owners can, what happens to the other owners and
  viewers (spec 006)?
- Should a location that still has a connected water heater or charger be refused until they're disconnected, or
  should the delete take them with it?
- Should a deleted location's serial number become free for a new location?
- Does this tie in with `unique-location-names.md` (deleting a duplicate as one way to clean up names)?
