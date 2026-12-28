# Tasks: Grid Fees and Taxes in the Car's Cost

**Spec**: [spec.md](spec.md) · **Plan**: [plan.md](plan.md)

## Phase 1: Tests first (red)

- [X] T001 [P] [US1] `tests/Features.Tests/Pricing/CostCalculatorStatusFiguresTests.cs`: `NorgesPrisPriceWithGridAsync` is
      (rate + grid + tax + Enova) × (1 + VAT) with no markup; night rate at night; no tax for a tax-exempt location, no
      VAT for a VAT-exempt one; null with no tariff, no rate in effect, or a missing Norgespris rate / tax / VAT.
- [X] T002 [US1] `tests/Features.Tests/ElectricityCost/EvChargerCostBillTests.cs`: the not-included cost is Σ kWh × that
      price (day and night hour), per-hour rates, exempt location, `pricedAt` is `NorgesPrisWithGrid`, null cost with a
      missing grid rate, the house's model and limit do not matter, the included cost is unchanged.
- [X] T003 [P] [US2] `MonthlyBillHttpTests.cs` and `InvoiceTestData.cs`: the new value in the JSON and the sample.

## Phase 2: Implementation

- [X] T004 [US1] `CostCalculator.cs`: `NorgesPrisPriceWithGridAsync` and the shared tax/VAT helper used by `TermsAsync`.
- [X] T005 [US1][US2] `EvChargerCost.cs`, `BillMapper.cs`: price with it, rename the rule to `NorgesPrisWithGrid`.
- [X] T006 [US2] `GetMonthlyBillQuery.cs`: the `PricedAt` doc; `specs/019-ev-charger-cost/contracts/endpoints.md`: a note
      that spec 027 replaced the value.

## Phase 3: Checks

- [X] T007 `dotnet build`, `dotnet test`, `dotnet format --verify-no-changes`: green (1499 tests pass). The build shows 2 existing CS8602 warnings in `InvoiceWorkbookWriterTests.cs` (spec 026), not touched here.
- [X] T008 Local run, 2026-12-28: seed a month of car charging for a location with the setting off and a grid tariff; read the bill:
      the cost equals Σ kWh × price within 0,01 kr, `pricedAt` is `NorgesPrisWithGrid`, bill sums unchanged. Remove the
      seed afterwards.
      _Done on the local database with made-up data: Norgespris 0,40, grid 0,40 day and 0,20 night, electricity tax
      0,0713, Enova fee 0,01, VAT 25 %; November 2026, 10 kWh on a weekday day hour, 8 kWh on a weekday night hour and
      5 kWh on a Saturday (night). Expected (0,40 + grid + 0,0713 + 0,01) × 1,25 per kWh, worked out by hand before the
      bill was read: 22,087375 kr. The bill gave `cost` 22,087375 (difference 0), `pricedAt` `NorgesPrisWithGrid`, and
      Strøm, Nettleie, total, capacity, `totalKwh` and `isComplete` equal to the bill read before the charging was
      added. Not run: the null case (no grid rate), which the unit tests cover. The seed, the API and the database
      container were removed or stopped afterwards. Not a check against a real invoice (T009)._
- [ ] T009 Roy: after deploy, Hjemme's cost is higher by the grid and tax part; the iPhone and web text follow in their
      own specs.
