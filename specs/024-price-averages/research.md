# Research: Average Prices per Day and per Month (spec 024)

Written 2026-12-05 from the spec and the code: `GetDayPricesQueryHandler`, `CostCalculator`, `NorgesPrisCap`,
`CostTime`, `GetDailyCostValidator` and the existing tests.

## R1. Both rates come from one existing call: `CalculateAsync(location, hour, 1 kWh, monthKwhBefore: 0)`

**Decision**: for every hour, call `costCalculator.CalculateAsync(location, hourStart, consumptionKwh: 1m,
monthKwhBefore: 0m, ct)` once, and take:
- **the spot-terms rate:** the result for `PricingModel.Spot`. That's `Actual` for a spot location and `Comparison`
  for a Norgespris location, exactly as `GetDayPricesQueryHandler` picks it;
- **the Norgespris-terms rate:** the result for `PricingModel.NorgesPris`, the other one.

No new method on `CostCalculator`.

**Rationale**:
- **Spot terms ignore consumption.** `CalculateForModelAsync(Spot, …)` never looks at `monthKwhBefore` or the cap,
  so the spot-terms rate is the same number the day prices give per hour (FR-013).
- **Norgespris terms, within the cap.** With `monthKwhBefore = 0` and `consumptionKwh = 1`, `NorgesPrisCap.Split`
  puts the kWh within any real cap. A missing cap counts as no cap, which is also "within". So the Norgespris branch
  returns the Norgespris terms (`TermsAsync(NorgesPris, …)`), never the above-cap spot fallback. That's spec
  FR-007, with the same grid charge, taxes, VAT and markup as the spot terms.
- **No consumption reads** (FR-008). The handler doesn't need `IConsumptionRepository` or `IChargingSessionRepository`.
- **One code path for the rates.** If the pricing ever changes (a new fee, a new exemption), both endpoints follow
  automatically.

**Alternatives considered**:
- *A new public `RatePerKwhAsync(model, …)` on `CostCalculator`, exposing `TermsAsync`.* Cleaner on paper, but it's
  one more public API for the same numbers. The existing call gives them already (minimal footprint).
- *Reuse the day handler as it is, one day at a time.* That would read consumption and apply the cap, the opposite
  of the decision in the spec.

## R2. Speed: one preload, then in-memory work

**Decision**:
- **One preload:** call `costCalculator.PreloadAsync(location, rangeStartUtc, rangeEndUtc, ct)` once for the whole
  range, then price every hour in a loop.
- **Range limits** (R5): at most 400 days by day (about 9,600 hours) and 36 months by month (about 26,300 hours).
- **No caching now.**

**Rationale**:
- **The queries:** `PreloadAsync` loads the zone's spot prices for the range in one query, and the EURNOK rates (with
  a 7-day look-back) in another. The rate book and the Norgespris rates are loaded once per request, since the
  calculator is scoped. After that, each hour is dictionary lookups and arithmetic.
- **Hours without a price** (the future, or before the data starts) are inside the preloaded range. They give `null`
  from the preloaded dictionary without a query, as `GetPriceAsync` shows.
- **The estimate:** at 36 months that's about 26,000 hours × two models, all in memory: well within SC-002 (a year
  under 2 s), though it must be measured (quickstart §4). The likely cost is the price query itself, which is about
  8,760 rows a year per zone on an indexed `(PriceRegion, HourStartUtc)`.

**Alternatives considered**:
- *A response cache or `Cache-Control` for past ranges.* The spec allows it, but the computation is cheap and a cache
  adds invalidation questions: prices for today and tomorrow arrive during the day. Left out (constitution VIII).
  Revisit if quickstart §4 shows a year is slow.
- *Computing averages in SQL.* The rate depends on the tariff, taxes, exemptions, VAT and the day/night grid
  period, all of which live in `CostCalculator`. SQL would duplicate the pricing rules.

## R3. Slots and hour counts in Oslo time

**Decision**:
- **Slot starts:** with `day`, every Oslo date from `from` to `to`. With `month`, the 1st of every Oslo month from
  `from`'s month to `to`'s month.
- **A slot's UTC range:** `CostTime.LocalDayStartUtc(slotStart)` up to `CostTime.LocalDayStartUtc(nextSlotStart)`.
  `hours` is the whole number of hours between the two.
- **Which slot an hour belongs to:** `CostTime.LocalDateOf(hourStartUtc)`, truncated to the 1st of the month for
  `month`.

**Rationale**: these are the same helpers the day prices and cost endpoints use. The UTC difference gives 23 or 25
hours on daylight-saving days, and the right count for March and October, without any special cases (FR-006, SC-006).

**Alternatives considered**: 24 × days (wrong on daylight-saving days); `TimeZoneInfo` arithmetic in the handler
(duplicates `CostTime`).

## R4. Aggregation as a pure function

**Decision**: a static `PriceAverages` class in `src/Features/ElectricityCost/Services/PriceAverages.cs`. It takes
the slot starts with their UTC bounds, and the list of `(hourStartUtc, spotRate?, norgesPrisRate?)`, and returns
one item per slot:
- `averageSpotRatePerKwh`: the sum of the non-null spot rates ÷ their count, or null;
- `lowest` / `highest`: the first hour with the strictly lowest or highest spot rate, so ties go to the earliest;
- `ratedHours`: the count of non-null spot rates;
- `hours`: from the slot bounds (R3);
- `averageNorgesprisRatePerKwh`: the sum of the non-null Norgespris rates ÷ their count, or null.

**Rationale**:
- **Testable without a database.** The rules can be unit-tested with hand-made hours: daylight saving, gaps,
  negatives, ties, a month that's partly empty.
- **The handler stays small:** access, preload, loop, aggregate, map.
- **No rounding** (spec Assumptions), and plain, unweighted averages.
- **The Norgespris average** is taken over the same hours as the spot average (FR-007): the rated hours that
  also have a Norgespris rate. The Norgespris rate doesn't need a spot price, so without this rule a slot with no
  prices yet (the future, or before the data starts) would show a Norgespris average and no spot average. It
  stays an empty slot instead. When the Norgespris rate is missing for some rated hours (spec edge case), it's
  averaged over the rated hours that have one.

**Alternatives considered**: putting the aggregation in the mapper (mappers convert shapes; the rules belong in a
service, as with `ConsumptionProjection` and `MonthlyBillBuilder`).

## R5. Request shape and validation

**Decision**:
- **Route:** `GET /api/electricity-cost/price-averages`.
- **Request:** `GetPriceAveragesRequest(Guid LocationId, DateTime? From, DateTime? To, string? Granularity)`. The
  dates bind as in `GetDailyCostRequest`; the granularity is a string.
- **`GetPriceAveragesValidator`**, all failing with a 400 before the handler:

  | Rule | Error code |
  |---|---|
  | `from` and `to` are required | `Validation.Required` |
  | `to` ≥ `from` | `Validation.InvalidRange` |
  | granularity is `day` or `month` (any case) | `Validation.InvalidGranularity` |
  | `day`: `(to − from) + 1` ≤ 400 days | `Validation.RangeTooLong` |
  | `month`: months from `from`'s month to `to`'s, inclusive, ≤ 36 | `Validation.RangeTooLong` |

- **The mapper** turns the string into a `PriceGranularity` enum (`Day`, `Month`) for the query.

**Rationale**:
- **Dates:** `DateTime?` matches the other cost requests and `CostTime.LocalDate`, so a date-only value is read as
  an Oslo date.
- **Granularity as a string:** an explicit, case-insensitive check with a clear message is more predictable than
  enum binding from the query string. The enum keeps the handler typed.
- **Limits:** the numbers come from the backlog note (a bit over a year by day, three years by month), and fit
  SC-002.
- **Validated once, at the boundary** (constitution IV).

**Alternatives considered**: `DateOnly` request fields (not used by the other cost requests); separate endpoints per
granularity (more code for the same logic).

## R6. Access, model and zone

**Decision**: the same steps as `GetDayPricesQueryHandler`:
1. `IsUserAssociatedAsync` (which also requires the location to be active), or `Location.NotFound` and a
   `LocationAccessDenied` log;
2. `GetByIdAsync`;
3. `zone = location.Zone`;
4. `pricingModel` = `NorgesPris` when `HasNorgesPriceAgreement`, else `Spot`.

**Rationale**: FR-011 says "exactly as for the day prices". The enrolled model is what `CostResult.PricingModel`
gives, so it can be read without pricing an hour.

## R7. Logging

**Decision**: reuse `LogMessages.CostQueried` (event 1503) after a successful answer, and `LocationAccessDenied` on a
refusal. No new EventId.

**Rationale**: FR-015 asks for the same logging as the other price and cost reads, and the day prices handler logs
`CostQueried`. The "Who uses the API" KQL query in `ApplicationInsightsQueries.md` counts `CostQueried`, so the new
endpoint shows up there with no change.

## R8. Testing

**Decision**, tests first, as the repo does:
- **`PriceAveragesTests`** (unit, pure):
  - a 24-hour day;
  - 23- and 25-hour days;
  - a month with a gap;
  - a slot with no prices;
  - ties (the earliest wins);
  - negative rates;
  - a Norgespris rate missing for some hours.
- **`GetPriceAveragesQueryHandlerTests`** (the handler with a real `CostCalculator` on substitutes, as in
  `GetDayPricesQueryHandlerTests`):
  - each day agrees with `GetDayPricesQueryHandler` for the same day (SC-003);
  - a Norgespris location above its cap still gets the Norgespris-terms rate (SC-004);
  - no consumption repository is used;
  - the `month` slots cover whole months;
  - a future range gives empty slots;
  - "not found" when the user isn't associated.
- **`ValidatorTests`** (the existing file): every rule in R5, including both limits exactly at and one past.
- **`PriceAveragesHttpTests`** (the in-process FastEndpoints host):
  - 401 without a token;
  - 400 for an invalid range;
  - the JSON field names and shape of `contracts/endpoints.md`.

**Rationale**: SC-003 and SC-004 are the risky claims, and they're best proven against the real calculator. The
pure aggregation covers the edge cases cheaply.
