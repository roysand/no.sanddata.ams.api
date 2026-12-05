# Tasks: Average Prices per Day and per Month

**Input**: Design documents from `specs/024-price-averages/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md),
[contracts/endpoints.md](contracts/endpoints.md), [quickstart.md](quickstart.md)

**Tests**: the plan asks for them (research R8, quickstart §1), and the repo writes them first. Each test task comes
before the code it covers and should fail until that code exists.

**Format**: `[ID] [P?] [Story] Description`. [P] means it can run in parallel (different files, no unfinished
dependency).

---

## Phase 1: Setup

- [X] T001 On `feature/024-price-averages`, check that the baseline is green: run `dotnet build`, `dotnet test` and
  `dotnet format --verify-no-changes` from the repo root, and note the test count.

---

## Phase 2: Foundational (blocks all stories)

**Purpose**: the query and response types, and the internal types of the averaging service. No behaviour yet.

- [X] T002 [P] Create `src/Features/ElectricityCost/Queries/GetPriceAveragesQuery.cs`, per data-model.md:
  - the enum `PriceGranularity { Day, Month }`;
  - `GetPriceAveragesQuery(Guid UserId, Guid LocationId, DateTime From, DateTime To, PriceGranularity Granularity)
    : IQuery<Result<PriceAveragesResponse>>`;
  - `PriceAveragesResponse`, `PriceAverageItemResponse` and `PriceHourResponse`.

  Write the doc comments from the field table in `contracts/endpoints.md`. In particular:
  - `AverageSpotRatePerKwh` is the plain average of the same per-hour figure as `HourPriceResponse.SpotRatePerKwh`;
  - `AverageNorgesprisRatePerKwh` is the rate within the cap, for every location;
  - `Hours` is the real number of Oslo hours.
- [X] T003 [P] Create `src/Features/ElectricityCost/Services/PriceAverages.cs` with the types only:
  - `HourRate(DateTime HourStartUtc, decimal? SpotRatePerKwh, decimal? NorgesPrisRatePerKwh)`;
  - `PriceSlot(DateOnly Start, DateTime StartUtc, DateTime EndUtc)`, with an `Hours` property computed from the bounds;
  - `PriceSlotAverage(PriceSlot Slot, decimal? AverageSpotRatePerKwh, HourRate? Lowest, HourRate? Highest,
    int RatedHours, decimal? AverageNorgesPrisRatePerKwh)`;
  - an empty `public static class PriceAverages`, with a summary that points to data-model.md's aggregation rules.

**Checkpoint**: the project builds with the new types. No endpoint yet.

---

## Phase 3: User Story 1 - The Week and Month views get the daily averages in one go (Priority: P1) 🎯 MVP

**Goal**: `granularity=day` returns one item per Oslo day, with the average spot-terms rate, the cheapest and dearest
hour, and the rated hours against the real hours. Each item agrees exactly with the day prices.

**Independent Test**: quickstart §2.1 and §2.2. A week by day gives 7 items, and one day matches its day prices;
2026-10-25 shows 25 hours.

- [X] T004 [US1] Write `tests/Features.Tests/ElectricityCost/PriceAveragesTests.cs` (pure, no substitutes). These
  tests fail until T005.
  - **`DaySlots`:**
    - one slot per Oslo date from `from` to `to`, in order, each starting on its date;
    - `Hours` of 24, then 23 on 2026-03-29 and 25 on 2026-10-25;
    - the UTC bounds equal `CostTime.LocalDayStartUtc` of the date and the next date.
  - **`Aggregate`:**
    - the average is the plain mean of the non-null spot rates;
    - `RatedHours` counts them, and null hours are never counted as 0;
    - a slot without rates gives null average, null lowest and highest, and 0 rated hours;
    - with equal rates, `Lowest` and `Highest` are the earliest hour;
    - negative rates are averaged and can be the lowest;
    - hours outside every slot are ignored;
    - each slot only takes hours with `StartUtc ≤ hour < EndUtc`.
- [X] T005 [US1] Implement, in `src/Features/ElectricityCost/Services/PriceAverages.cs` (research R3, R4):
  - `DaySlots(DateTime fromLocalDate, DateTime toLocalDate)`, using `CostTime.LocalDayStartUtc`;
  - `Aggregate(IReadOnlyList<PriceSlot> slots, IReadOnlyList<HourRate> hours)` for the spot part: the average,
    `Lowest`/`Highest` replaced only on a strictly lower or higher rate, and `RatedHours`. No rounding.

  Make T004 pass.
- [X] T006 [US1] Write `tests/Features.Tests/ElectricityCost/GetPriceAveragesQueryHandlerTests.cs`. Use the same
  set-up as `GetDayPricesQueryHandlerTests`: a real `CostCalculator` over substituted price and rate repositories,
  `ServeRangesFromSingleHours`, `ServeRangesFromSingleDates`, `NorgesPrisRates.Seeded()` and `PriceRateStubs.Zero()`.
  These tests fail until T007.
  - **SC-003:** for three days (an ordinary day, 2026-03-29 and 2026-10-25), each day's item equals what you work
    out from `GetDayPricesQueryHandler` for the same day: the mean of its non-null `SpotRatePerKwh`, its cheapest
    and dearest hour, and its count of non-null hours. Give some hours a price and leave others without.
  - A range in the future gives a 200 with empty slots.
  - `Zone` is the location's zone, and `PricingModel` is `Spot` or `NorgesPris` as enrolled.
  - **Not found:** when `IsUserAssociatedAsync` is false, the answer is `Location.NotFound`.
- [X] T007 [US1] Implement `src/Features/ElectricityCost/Handlers/GetPriceAveragesQueryHandler.cs` (research R1, R2,
  R6, R7). The constructor takes `ILocationRepository<Location>`, `CostCalculator` and the logger, with no
  consumption or charging repositories (FR-008). The handler:
  1. checks access and loads the location exactly as `GetDayPricesQueryHandler` does;
  2. builds the slots (only `Day` for now; `Month` comes in T012);
  3. preloads once, from the first slot's `StartUtc` to the last slot's `EndUtc`;
  4. for each UTC hour, calls `CalculateAsync(location, hour, 1m, 0m, ct)` and takes the `Spot` model's
     `RatePerKwh` (`Actual` when enrolled on Spot, otherwise `Comparison`);
  5. aggregates, and logs `CostQueried`.

  Make T006 pass.
- [X] T008 [P] [US1] Create `src/Features/ElectricityCost/Mappers/PriceAveragesMapper.cs`:
  - `ToQuery(GetPriceAveragesRequest, Guid userId)`, which maps `day`/`month` in any case to `PriceGranularity`
    (the validator has already checked it);
  - `ToResponse(...)`, which builds the response from the slots and averages, with `Granularity` in lower case,
    `From`/`To`/`Start` as `DateOnly`, and `Lowest`/`Highest` as `PriceHourResponse`.
- [X] T009 [US1] Create `src/Features/ElectricityCost/Endpoints/GetPriceAveragesEndpoint.cs`, modelled on
  `GetDayPricesEndpoint`:
  - `Get("/api/electricity-cost/price-averages")`, tag `ElectricityCost`, JWT only;
  - a Summary with the 200, 400 and 404 responses;
  - the user id from `ClaimTypes.NameIdentifier`, dispatched through the mapper; on failure, `AddError` then
    `ThrowIfAnyErrors` with 404 for `NotFound`, else 400;
  - `GetPriceAveragesRequest(Guid LocationId, DateTime? From = null, DateTime? To = null, string? Granularity = null)`
    in the same file.
- [X] T010 [US1] Write `tests/Features.Tests/Http/PriceAveragesHttpTests.cs`, modelled on
  `NorgesPrisStatusHttpTests` (`[Collection(FastEndpointsHostCollection.Name)]`, `EndpointHost.StartAsync` with a
  substituted dispatcher):
  - a signed-in user gets a 200, with exactly the JSON field names of `contracts/endpoints.md` (`from`, `to`,
    `granularity`, `zone`, `pricingModel`, `items[].start`, `averageSpotRatePerKwh`, `lowest.hourStart`,
    `lowest.ratePerKwh`, `highest`, `ratedHours`, `hours`, `averageNorgesprisRatePerKwh`);
  - no token gives a 401;
  - `Location.NotFound` from the dispatcher gives a 404.

**Checkpoint**: Week and Month views can get daily averages in one request. This is the MVP.

---

## Phase 4: User Story 2 - The Year view gets one average per month (Priority: P1)

**Goal**: `granularity=month` returns one item per calendar month, each covering the whole month.

**Independent Test**: quickstart §2.3. A year gives 12 items, with 743 hours in March and 745 in October; months before
the data starts are empty slots.

- [X] T011 [US2] Add to `tests/Features.Tests/ElectricityCost/PriceAveragesTests.cs` (these fail until T012):
  - **`MonthSlots`:**
    - 12 slots for 2026-01-01..2026-12-31;
    - `from` = 2026-01-15 and `to` = 2026-02-03 give January and February, each whole, starting on the 1st;
    - March 2026 has 743 hours, October 745 and November 720.
  - **`Aggregate` over a month:** it's the mean over all of the month's rated hours, not the mean of its daily
    means. Prove it with two days that have different numbers of rated hours.

  Add to `GetPriceAveragesQueryHandlerTests`:
  - a year by month gives 12 items, in order;
  - a month where prices start partway shows its partial `RatedHours`;
  - the months before the first price are empty.
- [X] T012 [US2] Implement `PriceAverages.MonthSlots(DateTime fromLocalDate, DateTime toLocalDate)`: from the 1st of
  `from`'s month to the 1st of the month after `to`'s, using `CostTime.LocalDayStartUtc`. Then handle `Month` in the
  handler's slot step. Make T011 pass.

**Checkpoint**: Week, Month and Year all work.

---

## Phase 5: User Story 3 - Earlier periods compare against the Norgespris rate that applied then (Priority: P2)

**Goal**: each item carries the average Norgespris-terms rate within the cap, for every location, whatever the
consumption.

**Independent Test**: quickstart §3.2. On the holiday home in November 2026, the Norgespris average holds steady
after the cap was passed.

- [X] T013 [US3] Add tests (these fail until T014).
  - In `PriceAveragesTests`:
    - the Norgespris average is the mean of `NorgesPrisRatePerKwh` over the rated hours that have one;
    - it's null when every rated hour lacks it;
    - hours with a Norgespris rate but no spot rate don't count, so an empty slot stays empty (FR-007, "same
      hours").
  - In `GetPriceAveragesQueryHandlerTests`:
    - **SC-004:** for a Norgespris location, each hour's Norgespris rate equals the `NorgesPris` model's rate from
      `CalculateAsync(location, hour, 1m, 0m)`. It also equals the day prices' `RatePerKwh` for that day while the
      month is under the cap, with no consumption substitute in the handler.
    - A spot location and a Norgespris location with the same zone, tariff and exemptions get the same Norgespris
      average.
    - A range across a change in the Norgespris rate (a dated rate list, not `Seeded()`) gives each slot the
      rates of its own hours.
- [X] T014 [US3] Implement:
  - in the handler, take the `NorgesPris` model's `RatePerKwh` from the same `CalculateAsync` result into
    `HourRate.NorgesPrisRatePerKwh` (`Actual` when enrolled on Norgespris, otherwise `Comparison`);
  - in `Aggregate`, `AverageNorgesPrisRatePerKwh`;
  - in the mapper, map it to `AverageNorgesprisRatePerKwh`.

  Make T013 pass.

**Checkpoint**: the Norgespris line is right for past periods.

---

## Phase 6: User Story 4 - Only what the user may see, and no overly long ranges (Priority: P1)

**Goal**: an invalid request is refused with a 400 before any calculation, and a location the user may not see gets
a 404.

**Independent Test**: quickstart §2.5.

- [X] T015 [US4] Add to `tests/Features.Tests/ElectricityCost/ValidatorTests.cs` (these fail until T016):
  - a valid `day` request and a valid `month` request pass, and so do `DAY` and `Month` (any case);
  - a missing `From` or `To` fails, with `Validation.Required`;
  - `To` before `From` fails, with `Validation.InvalidRange`;
  - `To` equal to `From` passes;
  - `week` or an empty granularity fails, with `Validation.InvalidGranularity`;
  - by day, 400 days passes and 401 fails (`2025-01-01..2026-02-05`), with `Validation.RangeTooLong`;
  - by month, 36 months passes and 37 fails, with `Validation.RangeTooLong`.
- [X] T016 [US4] Implement `src/Features/ElectricityCost/Validators/GetPriceAveragesValidator.cs`
  (`Validator<GetPriceAveragesRequest>`) with the rules and error codes of research R5. Each message names the rule,
  for example "A range by day can cover at most 400 days". The length checks run only when the dates and the
  granularity are valid. Make T015 pass.
- [X] T017 [US4] Add to `tests/Features.Tests/Http/PriceAveragesHttpTests.cs`:
  - `to` before `from` gives a 400, and the dispatcher is never called (`DidNotReceive`);
  - `granularity=week` gives a 400.

**Checkpoint**: all four stories pass.

---

## Phase 7: Polish & Cross-Cutting Concerns

- [X] T018 [P] Write the frontend handover note `specs/_backlog/price-averages-frontend.md`, in the style of earlier
  handover notes. It covers:
  - the endpoint and a link to `contracts/endpoints.md`;
  - which views use `day` and which `month`;
  - that `averageNorgesprisRatePerKwh` replaces today's Norgespris rate for past periods;
  - `ratedHours < hours` means partial;
  - empty slots;
  - the limits;
  - that the Day view keeps using `/prices`.

  Remove the note once the frontend spec has taken it up.
- [ ] T019 Run quickstart §1: `dotnet build` with no new warnings, `dotnet test`, and
  `dotnet format --verify-no-changes`. Then run quickstart §2 against the local API, and note the answers for a
  week, a daylight-saving day, a year and the refusals.
  - **§1, 2026-12-05:** done. Build: 0 warnings, 0 errors. Tests: 1,287 passed, 0 failed (1,224 before, so 63
    new). Format: clean.
  - **§2:** still to do. It needs a signed-in user against the dev database, so Roy runs it.
- [X] T020 Commit on `feature/024-price-averages`, push, and open a pull request. Describe:
  - the endpoint;
  - that it reuses `CostCalculator` with no consumption read;
  - the Norgespris rate within the cap;
  - the limits;
  - that no migration or new configuration is needed.
- [ ] T021 (Roy) After the deploy, run quickstart §3 and §4 against production:
  - Hjemme, last week by day, against its day prices (**SC-003**);
  - the holiday home, November 2026 by day: the Norgespris average holds after the cap (**SC-004**);
  - Hjemme, 2026 by month;
  - the year request's time (**SC-002**: under 2 s), and a month by day (under 1 s).

  Record the results here. If the year is slow, write a follow-up for caching (research R2).
- [ ] T022 When T021 passes:
  - set the spec's Status to Implemented, with the date;
  - tick the checklist;
  - check that the handover note (T018) is in `specs/_backlog/`.

---

## Dependencies & Execution Order

- **Setup (T001)** comes first.
- **Foundational (T002, T003):** they run in parallel, and block every story.
- **US1 (T004–T010):**
  - T004 → T005 → T006 → T007;
  - T008 can be done alongside T004–T007;
  - T009 needs T007 and T008;
  - T010 needs T009.
- **US2 (T011, T012):** they need T005 and T007. T011 → T012.
- **US3 (T013, T014):** they need T005, T007 and T008. They're independent of US2.
- **US4 (T015–T017):**
  - T015 → T016;
  - T015 and T016 only need T009's request record, so they can be done alongside US2 and US3;
  - T017 needs T010 and T016.
- **Polish:**
  - T018 can be done at any time after the contract;
  - T019 needs every story;
  - T020 needs T019;
  - T021 needs a deploy, and T022 needs T021.

### Parallel opportunities

```text
Foundational: T002 ∥ T003
US1:          T008 ∥ (T004 → T005 → T006 → T007)
After US1:    US2 (T011–T012) ∥ US3 (T013–T014) ∥ US4 validator (T015–T016)
Polish:       T018 ∥ anything
```

## Implementation Strategy

- **MVP:** Phases 1–3. Week and Month views get one request each.
- **Then:** US2 (Year), US3 (the Norgespris line) and US4 (validation) are small and touch the same files, so ship
  everything in one PR (T020). US4's validation must be in before any deploy; it guards the endpoint.
- **After the deploy:** Roy's production checks (T021) confirm SC-002 to SC-004, and the handover note (T018) lets
  the frontend start.
