# Implementation Plan: The Car's Cost per Hour and per Day

**Spec**: [spec.md](spec.md) · **Branch**: `feature/028-car-cost-per-hour` · **Date**: 2026-12-23

## Summary

The car's part of the hourly, daily and current-hour figures gains `cost`. The price of a car hour is worked out in **one
place**, `EvChargerCost`, now per hour (research R1). `HourlyCostProvider` prices the car's hours with it and attaches
the cost to each car part (matched and unmatched hours). The daily figures sum their hours' costs, and the **monthly
bill sums the same parts instead of pricing the car on its own**, so the bill, the hours and the days cannot disagree
(R2). No migration, no new endpoint, no new package; every existing field keeps its value and meaning.

## Technical Context

C# on .NET 11, EF Core (not touched), xUnit + NSubstitute. Touched:

- `Application/EvChargers/EvChargerShare.cs`: `EvChargerHour` and `EvChargerTotal` gain `Cost` (research R3).
- `Features/ElectricityCost/Services/EvChargerCost.cs`: the per-hour price (the one rule), the total for the bill.
- `Features/ElectricityCost/Services/HourlyCostProvider.cs`: prices the car's hours and attaches the cost.
- `Features/ElectricityCost/Mappers/CostMapper.cs`, `Queries/GetHourlyCostQuery.cs`, `GetDailyCostQuery.cs`,
  `GetCurrentHourCostQuery.cs`: the `Cost` field on the responses.
- `Handlers/GetMonthlyBillQueryHandler.cs`: the bill's car cost is the sum of the parts' costs.
- `Handlers/GetCurrentHourCostQueryHandler.cs`: prices the one hour with the same function.

## Constitution check (CLAUDE.md)

- Layering kept: the pure sums are in `Application` (`EvChargerShare`), pricing with repositories in `Features`.
- Failure as a value: an unpriceable hour is a null cost, never an exception or a zero.
- Vertical slice: all inside `Features/ElectricityCost`; nothing shared across features.
- No reflection, no new log message (the figures log only `CostQueried`), package versions untouched.

## Design

1. **`EvChargerCost.PriceHourAsync(location, hourStartUtc, carKwh, monthKwhBeforeCar, calculator, ct)`** → `decimal?`.
   Setting off: `carKwh × NorgesPrisPriceWithGridAsync(...)` (spec 027; the running kWh do not matter). Setting on:
   `calculator.CalculateAsync(location, hour, carKwh, monthKwhBeforeCar, ct).Actual?.Cost`: priced as house kWh after the
   house's kWh of the hour (spec 018 R9), so kWh past the Norgespris limit are on spot terms. Null when any part is
   missing. This is the only place with the rule (FR-008).
2. **`EvChargerCost.PriceHoursAsync(location, houseKwhByHour, carHours, fromUtc, calculator, ct)`** → a dictionary hour →
   cost: walks the month's hours in order with a running kWh (house and car, restarting at each Oslo month start, as the
   provider's does), calls `PriceHourAsync` for each car hour at or after `fromUtc`. Car hours with no house reading are
   priced in their place in the walk, so they count in the running kWh and in the day's cost.
3. **`HourlyCostProvider`**: after its loop it calls `PriceHoursAsync` (only when `withEvCharger`), then puts each cost on
   the matched `HourCost.EvCharger` part and on the unmatched parts (`HourlyCosts.UnmatchedChargerHours`). It already
   reads the house's hours and, with the setting on, the car's hours from the month's start; with it off it needs only
   the range's car hours.
4. **Sums**: `EvChargerShare.Sum` adds `Cost` to `EvChargerTotal`: the sum of the parts' costs, null when any part's is
   null. `CostMapper` puts `Cost` on `EvChargerHourResponse` and `EvChargerDayResponse`.
5. **Bill**: `GetMonthlyBillQueryHandler` no longer calls `EvChargerCost.PriceAsync`; it takes `evCharger.Cost` (the
   sum over `soFar` parts and the unmatched hours) and `pricedAt` from the setting. `EvChargerCost.PriceAsync` and its
   two private walkers are removed (their logic is `PriceHoursAsync`). FR-006 holds by construction.
6. **Current hour**: the handler prices the hour with `PriceHourAsync(location, hourStart, charger.Kwh,
   monthKwhBefore + kwh)` (its `monthKwhBefore` already holds the car's earlier kWh when counted).
7. **Docs**: spec 019's and 027's contracts get a note that the figures carry the cost from spec 028; this spec's
   `contracts/endpoints.md` is the field description.

## Tests (first, red)

- `EvChargerCostTests` (hourly, daily, current hour; the file already has the helpers): the part's cost per setting;
  null for an unpriceable hour; the day's cost is the sum including a charging hour without a house reading; a day with
  one unpriceable hour is null; a day without charging has no part; the house's fields and `TotalKwh` unchanged.
- `EvChargerCostBillTests`: the bill's car cost equals the sum of the daily costs for the same hours, with the setting
  off and on, with the house over its limit and across the Norgespris limit; the existing cost tests keep passing.
- The same hour read in two different ranges has the same cost (the running count starts at the month's start).
- A range across two months restarts the running count.
- `MonthlyBillHttpTests` / the hourly and daily HTTP shape: `cost` is in the JSON.

## Out of scope

The web and iPhone charts; the bill's totals; the Excel invoice (its car line already uses the bill's cost, unchanged in
value).

## Risks

- **Setting on with a Norgespris limit**: the order of kWh inside an hour matters. The walk keeps spec 018's order (house
  then car) and is checked against the bill by the sum test.
- **Range cost**: the provider already reads from the month's start; pricing adds one calculator call per car hour from a
  preloaded price set. FR-009's 10 % budget is not measured by the tests; a car has a few charging hours a day, so the added work is
  small, and it is to be looked at on the local run (quickstart).
- **A client that stored `cost: undefined`**: fields are additive; an old client ignores `cost`.
