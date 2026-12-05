# Implementation Plan: Average Prices per Day and per Month

**Branch**: `feature/024-price-averages` | **Date**: 2026-12-05 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/024-price-averages/spec.md`

## Summary

A new endpoint, `GET /api/electricity-cost/price-averages`, returns one item per Oslo day (`granularity=day`) or
calendar month (`month`) for a location and an Oslo date range (contracts/endpoints.md).

**How the handler works** (research R1–R6):
1. It does the same access and location checks as the day prices.
2. It preloads the range's spot prices and exchange rates once.
3. It prices every hour with the existing `CostCalculator.CalculateAsync(location, hour, 1 kWh, monthKwhBefore: 0)`.
   - The `Spot` result is the spot-terms rate, the same figure the day prices give per hour.
   - The `NorgesPris` result is the Norgespris-terms rate within the cap, whatever the consumption.
4. A pure `PriceAverages` service turns the hours into slots: the average, the cheapest and dearest hour, the rated
   hours against the real hours, and the Norgespris average.

**Nothing else changes:** no consumption is read, nothing is stored, no migration, no new configuration and no new
EventId (it reuses `CostQueried`). Validation refuses missing dates, a reversed range, an unknown granularity, and
ranges over 400 days or 36 months.

## Technical Context

**Language/Version**: C# / .NET 10

**Primary Dependencies**: ASP.NET Core, FastEndpoints, FluentValidation, the custom CQRS with
`Cqrs.SourceGenerator`, and the existing `CostCalculator` (Application) and `CostTime` (Features)

**Storage**: none new. Reads spot prices, EURNOK rates, the rate book and the Norgespris rates through
`CostCalculator`.

**Testing**: xUnit + NSubstitute:
- the pure `PriceAverages` service;
- the handler with a real `CostCalculator` on substituted repositories, as `GetDayPricesQueryHandlerTests` does;
- the validator, in `ValidatorTests`;
- the HTTP pipeline, with the in-process FastEndpoints host (`FastEndpointsHostCollection`).

**Target Platform**: Linux container on the Hetzner VPS (production)

**Project Type**: web service (REST API)

**Performance Goals** (SC-002): a year by month in under 2 s, and a month by day in under 1 s. The plan is one price
query and one exchange-rate query for the range, then in-memory pricing (research R2).

**Constraints**:
- The rates must equal those of the day prices exactly (FR-013).
- No consumption is read (FR-008).
- At most 400 days by day, or 36 months by month.
- Oslo days and months, with daylight saving (R3).

**Scale/Scope**: a few users, and one request per view change. A year is about 8,760 hours; the biggest allowed
range is about 26,000 hours.

## Constitution Check

_GATE: Must pass before Phase 0 research. Re-check after Phase 1 design._

| Principle | How the plan meets it | Status |
|---|---|---|
| I. Clean layering | Everything new is in `Features/ElectricityCost`. It uses `CostCalculator` (Application) and repository interfaces only. Domain, Application and Infrastructure are unchanged. | ✅ |
| II. Vertical slices | Query, handler, endpoint, validator, mapper and the `PriceAverages` service all live in the ElectricityCost slice. No other slice is touched. | ✅ |
| III. Results over exceptions | The handler returns `Result<PriceAveragesResponse>`. "Not found" is `Error.NotFound("Location.NotFound", …)`, as in the day prices. Missing price data is a null in the answer, not an error. | ✅ |
| IV. Validate at the boundary | `GetPriceAveragesValidator` checks presence, order, granularity and both limits before the handler. The handler checks only access, a business rule. | ✅ |
| V. CQRS | `GetPriceAveragesQuery` reads only and returns `Result<T>`. Its handler is registered by the generator. | ✅ |
| VI. Logging | It reuses `LoggerMessage` events `CostQueried` (1503) and `LocationAccessDenied`, with ids only. No new range is needed. | ✅ |
| VII. Manual mapping | `PriceAveragesMapper` maps request → query (including the granularity string → enum) and slots → response. | ✅ |
| VIII. Minimal footprint | No new `CostCalculator` API (R1), no cache (R2), no stored data. A single pure service holds the averaging rules. | ✅ |
| Stack: migrations | No schema change. | ✅ |
| Workflow | `dotnet build` with no new warnings, `dotnet test` and `dotnet format --verify-no-changes` before the PR. | ✅ |

**Gate: pass.** **After Phase 1 design:** still a pass. The contract and data model add only response types and one
service in the slice.

## Project Structure

### Documentation (this feature)

```text
specs/024-price-averages/
├── plan.md              # This file
├── research.md          # Phase 0: R1–R8
├── data-model.md        # Phase 1: query, internal types, aggregation rules, response
├── quickstart.md        # Phase 1: automated, local, production and speed checks
├── contracts/
│   └── endpoints.md     # GET /api/electricity-cost/price-averages
├── checklists/requirements.md
└── tasks.md             # Phase 2 (/speckit-tasks)
```

### Source Code (repository root)

```text
src/Features/ElectricityCost/
├── Queries/GetPriceAveragesQuery.cs          # Query, PriceGranularity, response records (new)
├── Handlers/GetPriceAveragesQueryHandler.cs  # Access, preload, price each hour, aggregate (new)
├── Services/PriceAverages.cs                 # Pure: HourRate, PriceSlot, slots for a range, Aggregate (new)
├── Mappers/PriceAveragesMapper.cs            # Request → query, slots → response (new)
├── Validators/GetPriceAveragesValidator.cs   # Required, order, granularity, limits (new)
└── Endpoints/GetPriceAveragesEndpoint.cs     # GET route, JWT, 400/404 mapping, request record (new)

tests/Features.Tests/
├── ElectricityCost/PriceAveragesTests.cs                   # Pure aggregation and slots (new)
├── ElectricityCost/GetPriceAveragesQueryHandlerTests.cs    # With the real CostCalculator (new)
├── ElectricityCost/ValidatorTests.cs                       # New validator's rules (extended)
└── Http/PriceAveragesHttpTests.cs                          # Pipeline: 401, 400, shape (new)
```

**Structure Decision**: one more read endpoint in the existing `ElectricityCost` slice, laid out like `GetDayPrices`
and `GetDailyCost`. The aggregation rules go in `Services/`, next to `ConsumptionProjection` and
`MonthlyBillBuilder`. The validator is registered by FastEndpoints' assembly scan (`Validator<T>`), as the others
are.

## Complexity Tracking

No constitution violations to justify.
