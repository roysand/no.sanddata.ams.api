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
- [ ] T008 (not done) Local run: seed a month of car charging for a location with the setting off and a grid tariff; read the bill:
      the cost equals Σ kWh × price within 0,01 kr, `pricedAt` is `NorgesPrisWithGrid`, bill sums unchanged. Remove the
      seed afterwards.
- [ ] T009 Roy: after deploy, Hjemme's cost is higher by the grid and tax part; the iPhone and web text follow in their
      own specs.
