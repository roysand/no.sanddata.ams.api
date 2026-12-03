# Backlog: Keep the measurement tables small (compression, indexes, retention)

Status: idea, not specified yet. Roy asked on 2026-12-03 whether raw readings in `Measurement` can be deleted once
the minute and hour aggregates have them. Decision for now: **don't delete; compress, trim indexes and add `count` to
the aggregates first.** Deleting stays a later option. Discuss the open questions below before running
`speckit-specify`. Best done after `database-backups.md`.

## The figures (production, 2026-12-03)

| Figure | Value |
|---|---|
| First reading | 2026-11-10 (23 days) |
| Rows a day | 39,313 (one reading about every 2.2 s; the Aidon meter reads every 2.5 s, 4 readings per API call) |
| `Measurement` table | 100.8 MB (about 111 bytes a row) |
| `Measurement` indexes | 166.2 MB (about 184 bytes a row, 62 % of the total) |
| `Measurement` total | 267 MB |
| Whole database | about 280 MB |
| Growth | about 11.6 MB a day, about **4.2 GB a year per location** |

From `SELECT count(*) / 23 FROM "Measurement"` and `hypertable_detailed_size('"Measurement"')`.

That fits the disk for years, so nothing is urgent, but every new location adds the same again.

## Where the bytes go

- **Each row** stores `Id` (uuid), `CreatedAt` and `UpdatedAt` from `Entity`, plus `LocationId`, `MeterId`,
  `Timestamp` and `PowerWatts`. `CreatedAt`/`UpdatedAt` are 16 bytes a row that say almost the same as `Timestamp`.
- **The indexes**, probably four (check with `\di` on the server):
  - the primary key `(Id, Timestamp)`;
  - `(LocationId, Timestamp)`;
  - `(MeterId, Timestamp)`;
  - TimescaleDB's default `("Timestamp" DESC)` from `create_hypertable`.
- Every query filters on the location first (`MeasurementEfRepository`: `GetLatestAsync` and `GetPagedAsync`; the
  aggregates group by location). `DesignDecisions.md` says one meter per location. So `(MeterId, Timestamp)` and
  `("Timestamp" DESC)` are likely not needed. Check the query plans before dropping them.

## Why not delete raw readings now

- **The aggregates keep only `avg(PowerWatts)`.** Columns such as `count` (readings in the bucket, which shows gaps
  where the meter was offline), `max` or `min` can only be added while the raw data exists. Changing a continuous
  aggregate means recreating it from the raw rows.
- **A `DELETE` wipes the aggregates too.** Deleting raw rows marks that time range as changed. The next refresh then
  recalculates it from empty data and empties the minute and hour buckets. If raw data is ever removed, use
  `add_retention_policy` (drops whole chunks), and never run a full manual `refresh_continuous_aggregate` over the
  dropped period afterwards. The refresh policies only look back 1 hour (minute) and 3 hours (hour), so a retention
  window of months is safe from them.
- **There are no backups yet.** See `database-backups.md`.
- Only two places read raw rows: the "right now" reading (`GetLatestAsync`, last few minutes) and spec 001's raw list
  (`GetPagedAsync`). Costs, the bill, Norgespris and the charts read the aggregates.

## What a first version could be

1. **Add `count("PowerWatts")` (and maybe `max`) to `measurement_minute` and `measurement_hour`.** Recreate both
   from the raw data in a migration, while it still all exists. Expose it only if a feature needs it.
2. **Turn on TimescaleDB compression** for chunks older than about 7 days: `segmentby` `"LocationId", "MeterId"`,
   `orderby` `"Timestamp" DESC`. Readings like these usually shrink by 90 % or more, and nothing is lost. Compressed
   chunks drop their row indexes, so the 184 bytes a row of indexes mostly go away for old data. Expect roughly
   400 MB a year per location instead of 4.2 GB.
3. **Drop the indexes no query needs** (likely `(MeterId, Timestamp)` and Timescale's `("Timestamp" DESC)`), after
   checking the plans of the latest and paged queries. This shrinks the recent, uncompressed chunks.
4. **Later, if ever:** a retention policy on raw `Measurement` (for example 1 year), with the aggregates kept for good.
   Note in spec 001's endpoint docs that raw readings older than that are gone.

## Also: `WaterHeaterPowerSample`

A plain table, not a hypertable: one row a minute per heater (`LocationId`, `SampledAtUtc`, `PowerKw`,
`AvailableLitres40`, plus `Id`, `CreatedAt`, `UpdatedAt`). OSO keeps no history, so these rows are the only record
and should never be deleted without a summary. Much smaller than `Measurement` (about 1,440 rows a day), so it
can wait. Decide whether it, and future sample tables (the heat pump), become hypertables with the same
compression rule, so each new device follows one pattern.

## Open questions for Roy

- Is "compress after 7 days, keep raw readings for good" enough for now, or should a retention period be set too?
- Add `count` only, or `count`, `min` and `max`?
- Should `WaterHeaterPowerSample` be converted to a hypertable in the same spec?
- `CreatedAt`/`UpdatedAt` on every reading: keep them (the `Entity` base sets them), or leave them out of
  `Measurement`? This saves 16 bytes a row but breaks from the shared base class.
