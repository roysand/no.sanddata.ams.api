# Tasks: The Car's Cost per Hour and per Day

**Input**: Design documents from `/specs/028-car-cost-per-hour/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md) (R1–R6),
[data-model.md](data-model.md), [contracts/endpoints.md](contracts/endpoints.md), [quickstart.md](quickstart.md)

**Tests**: Included (xUnit + NSubstitute). Each test task comes before the code it covers and should fail until that
code exists.

## Facts from the code that the tasks rely on

- `src/Application/EvChargers/EvChargerShare.cs`: `EvChargerHour(HourStartUtc, Kwh, Estimated, Included)` and
  `EvChargerTotal(Kwh, Estimated, Included, HoursWithoutMeterReading, FirstHourUtc, LastHourUtc)` are positional
  records; `EvChargerShare.Sum(onMeterHours, withoutMeterReading)` builds the total (null when there are no parts);
  `ForHour(energy, included)` builds a part.
- `src/Features/ElectricityCost/Services/HourlyCostProvider.cs`: `GetCoreAsync` reads the house's hours from the Oslo
  month's start, and (with the setting on, `carInCap`) the car's hours from there too; it returns `HourlyCosts(Hours,
  UnmatchedChargerHours)`; `HourCost(HourStart, ConsumptionKwh, Cost, WaterHeater, EvCharger)`; the loop keeps a running
  `monthKwh` (house + earlier car hours) that restarts at each Oslo month.
- `src/Features/ElectricityCost/Services/EvChargerCost.cs`: `PriceAsync(location, soFar, withoutMeterReading,
  calculator, ct)` returns `EvChargerCostResult(Cost, PricedAt)` and has two private walkers; the constants `HousePrice`
  and `NorgesPrisWithGrid`. `CostCalculator.NorgesPrisPriceWithGridAsync` and `CalculateAsync(location, hour, kwh,
  monthKwhBefore, ct)` exist.
- `src/Features/ElectricityCost/Mappers/CostMapper.cs`: `ToEvCharger(part)` builds `EvChargerHourResponse(Kwh,
  Estimated, Included)`; `ToDailyResponse` builds `EvChargerDayResponse(Kwh, Estimated, Included,
  HoursWithoutMeterReading)` from `EvChargerShare.Sum`.
- `src/Features/ElectricityCost/Handlers/GetMonthlyBillQueryHandler.cs` ~line 77–85: `evCharger =
  EvChargerShare.Sum(...)` then `EvChargerCost.PriceAsync(...)`; `BillMapper.ToResponse(..., evCharger, meterKwhSoFar,
  evChargerCost)` takes the cost from `evChargerCost?.Cost`.
- `src/Features/ElectricityCost/Handlers/GetCurrentHourCostQueryHandler.cs` ~line 46–60: `monthKwhBefore` includes the
  car's earlier kWh when counted; `chargerPart = EvChargerShare.ForHour(charger, included)`.
- Tests: `EvChargerCostTests` (hourly, daily, current hour; helpers `Meter`, `Charging`, `Hourly()`, `Daily()`; its
  location has no grid tariff, spot pricing; assertions like `new EvChargerHourResponse(3.2m, false, true)` compare the
  whole record, so a priced hour changes them); `EvChargerCostBillTests` (bill; helpers `Reading`, `Car`, `Use`,
  `BillResult`, `CarPart`; a tariff with grid 0.30/0.20, taxes 0.0813, VAT 25 %; constants `CarDayKwh`, `CarNightKwh`);
  `EvChargerShareTests`, `CostMapperPartsTests`, `MonthlyBillHandlerTests` (~line 499 compares the car part).

## Format: `[ID] [P?] [Story] Description`

[P] means it can run in parallel (different files, no unfinished dependency).

---

## Phase 1: Setup

- [X] T001 On `feature/028-car-cost-per-hour`, check the baseline is green from the repo root and note the test count:
      `dotnet build`, `dotnet test`, `dotnet format --verify-no-changes`. Baseline: 1499 tests pass, format clean, 3 build
      warnings (all existing).

---

## Phase 2: Foundational (blocks all stories)

**Purpose**: the records and sums that carry the cost, and the per-hour price.

- [X] T002 [P] Add tests to `tests/Features.Tests/EvChargers/EvChargerShareTests.cs` (write first): `Sum` gives the
      total's `Cost` as the sum of the parts' costs including the hours without a meter reading; null when any part's
      cost is null; null parts give no total, as before; existing constructor calls without a cost still compile.
- [X] T003 In `src/Application/EvChargers/EvChargerShare.cs` add `decimal? Cost = null` as the last parameter of
      `EvChargerHour` and `EvChargerTotal`, and make `Sum` fill it (null if any part's cost is null). T002 passes.
- [X] T004 [P] Add tests to `tests/Features.Tests/ElectricityCost/EvChargerCostBillTests.cs` for
      `EvChargerCost.PriceHourAsync` (write first): setting off is `kwh × (Norgespris + grid + taxes) × 1.25` by day and by
      night and ignores the running kWh; setting on at the cap boundary splits as the cost calculation does (10 kWh within,
      10 above, as `Included_TheCarPastTheLimit_…` expects); null when the grid rate, a tax rate, the VAT, the
      Norgespris rate or (setting on) the spot price is missing.
- [X] T005 [P] Add tests for `EvChargerCost.PriceHoursAsync` (same file, write first): returns a cost per car hour from
      `fromUtc`; the running kWh count earlier house and car hours and restart at an Oslo month start; an hour with no
      house reading is priced in its place and counts toward the cap after it; hours before `fromUtc` are counted but not
      priced; the same hour gets the same cost whichever `fromUtc` is asked for.
- [X] T006 In `src/Features/ElectricityCost/Services/EvChargerCost.cs` add `PriceHourAsync` and `PriceHoursAsync`
      (plan Design 1 and 2; the setting-off rule stays in `NorgesPrisPriceWithGridAsync`, the setting-on rule in
      `CostCalculator.CalculateAsync`). T004 and T005 pass. Do not remove `PriceAsync` yet.

**Checkpoint**: `dotnet test --filter "FullyQualifiedName~EvCharger"` passes.

---

## Phase 3: User Story 1 - Each hour's charging has a cost (Priority: P1) 🎯 MVP

**Goal**: the hourly and current-hour car part carries `cost`.

**Independent Test**: an hour with 4 kWh at Hjemme (setting off) gives a car cost within 0,01 kr of
`4 × (Norgespris + grid + taxes) × 1.25`.

- [X] T007 [US1] Add tests (built in `EvChargerCostBillTests.cs`, which has the grid tariff the setting-off price needs; the
      whole-record assertions were updated in `EvChargerCostTests.cs`) (write first): the hourly
      figures' car part has the cost per setting (give the test location a grid tariff or use a stub as the bill tests
      do); null for an unpriceable hour; an hour without charging has no part; the house's `Actual`, `Comparison`,
      `ConsumptionKwh` and `TotalKwh` are the same with and without the cost; the current-hour figures' car part has the
      cost for the hour so far. Update the existing whole-record assertions (`new EvChargerHourResponse(3.2m, …)`) to the
      new `Cost`.
- [X] T008 [US1] Add `decimal? Cost = null` last to `EvChargerHourResponse` (`Queries/GetHourlyCostQuery.cs`) and map it
      in `CostMapper.ToEvCharger`.
- [X] T009 [US1] In `HourlyCostProvider.GetCoreAsync` call `EvChargerCost.PriceHoursAsync` when `withEvCharger` (the
      house's hours by hour from the month's start, the car's hours from the month's start when counted and from
      `fromUtc` otherwise) and attach each hour's cost to its `EvChargerHour` part, matched and unmatched. T007's hourly
      cases pass.
- [X] T010 [US1] In `GetCurrentHourCostQueryHandler` set the part's cost with `PriceHourAsync(location, hourStart,
      charger.Kwh, monthKwhBefore + kwh)`. T007's current-hour case passes.

**Checkpoint**: the hourly and current-hour figures carry the car's cost.

---

## Phase 4: User Story 2 - Each day's charging has a cost (Priority: P1)

**Goal**: the daily car part carries the sum of its hours' costs.

- [X] T011 [US2] Add tests to `EvChargerCostTests.cs` (write first): the day's cost is the sum of its hours' costs;
      a charging hour without a house reading is in it (`hoursWithoutMeterReading` is 1 and the cost includes it); one
      unpriceable hour makes the day's cost null; a day without charging has no part. Update the existing day
      assertions (`new EvChargerDayResponse(7m, true, true, 1)`) to the new `Cost`.
- [X] T012 [US2] Add `decimal? Cost = null` last to `EvChargerDayResponse` (`Queries/GetDailyCostQuery.cs`) and map the
      total's `Cost` in `CostMapper.ToDailyResponse`. T011 passes.

**Checkpoint**: the daily figures carry the car's cost.

---

## Phase 5: User Story 3 - The figures agree with the bill (Priority: P1)

**Goal**: one price, one total.

- [X] T013 [US3] Add tests to `EvChargerCostBillTests.cs` (write first): for a month with charging by day and by night,
      the bill's `evCharger.cost` equals the sum of the daily figures' `evCharger.cost` for the same hours (add a
      `Daily()` helper next to `BillResult`), with the setting off, on within the limit, on with the car crossing the
      limit, and on with a charging hour that has no house reading; when one hour is unpriceable both are null. The
      existing bill cost tests stay as they are.
- [X] T014 [US3] In `GetMonthlyBillQueryHandler` take the car's cost from `evCharger.Cost` (the total of the parts) and
      `pricedAt` from the setting, building `EvChargerCostResult` there or in a small `EvChargerCost.ResultFor(location,
      total)`; remove `EvChargerCost.PriceAsync` and its two private walkers (their logic is now in `PriceHoursAsync`).
      T013 and the existing bill tests pass.

**Checkpoint**: bill, hours and days agree.

---

## Phase 6: User Story 4 and polish

- [X] T015 [P] [US2] Add a JSON-shape check to `tests/Features.Tests/Http/` (next to `MonthlyBillHttpTests` or in
      `CostHandlerTests` if that is where the hourly and daily answers are serialised): `evCharger.cost` is in the
      hourly and the daily answer, null when not priced.
- [X] T016 [P] Add a note to `specs/019-ev-charger-cost/contracts/endpoints.md` and `specs/027-car-cost-grid-fees/
      contracts/endpoints.md` that the hourly, daily and current-hour figures carry the cost since spec 028.
- [X] T017 Run `dotnet build`, `dotnet test`, `dotnet format --verify-no-changes`: green (1528 tests pass, 29 new), no new
      warnings.
- [ ] T018 (not done) Local run (quickstart): seed a month of car charging, check an hour, a day and the month against the bill with
      the setting off and on, and with the grid tariff removed; look at the bill's response time before and after.
      Remove the seed afterwards.
- [ ] T019 Roy: after deploy, Hjemme's daily car costs add up to the bill's car cost. The web and iPhone charts are their
      own specs.

---

## Dependencies & Execution Order

- T001; then T002 and T004/T005 in parallel; T003 after T002; T006 after T004, T005 (and T003 for the part's `Cost`).
- US1 (T007–T010) after Phase 2; US2 (T011–T012) after T009 (the provider attaches the costs the day sums); US3
  (T013–T014) after T012.
- T014 removes `PriceAsync`: do it only when T013 passes against the new path.
- Polish last.

## Implementation Strategy

MVP is Phases 2 to 4 (hour and day carry the cost), which is all the Car chart needs. Phase 5 makes the bill use the same
price and must ship with it: two prices for one month would be wrong. Deploy once the whole branch is green; the clients
are separate specs.
