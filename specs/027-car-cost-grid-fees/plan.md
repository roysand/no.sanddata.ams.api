# Implementation Plan: Grid Fees and Taxes in the Car's Cost

**Spec**: [spec.md](spec.md) · **Branch**: `feature/027-car-cost-grid-fees` · **Date**: 2026-12-23

## Summary

One rule changes: the car on its own agreement (`IncludeEvChargerInTotals` false) is priced per kWh at the Norgespris
rate **plus** the grid energy charge, the electricity tax and the Enova fee, with VAT, no supplier markup. It is the
one place spec 019 kept for this (`EvChargerCost.SeparateAgreementCostAsync`). The result names itself with a new
`pricedAt` value, `NorgesPrisWithGrid`. Nothing else in the bill changes. No migration, no new endpoint, no new field.

## Technical Context

Same stack as spec 019 (C# on .NET 11, EF Core, xUnit + NSubstitute). Touched: `Application/ElectricityCost`
(`CostCalculator`), `Features/ElectricityCost` (`EvChargerCost`, `GetMonthlyBillQuery` doc, `BillMapper` fallback).

## Constitution check (CLAUDE.md)

- Domain/Application/Features layering kept; the new price is a `CostCalculator` method like
  `NorgesPrisPriceWithVatAsync`. Failure is a value: a missing part makes the cost null, never an exception or a zero.
- Reuses the one price formula (`PriceCalculation.Calculate` with markup 0) instead of a second sum of the parts.
- No new package, no new log message (spec 019 logs nothing for the cost).

## Design

1. **`CostCalculator.NorgesPrisPriceWithGridAsync(location, instantUtc, ct)`** (new, public): the Norgespris rate of the
   instant, the grid energy charge (`GridRate`, day or night), the electricity tax (0 when the location is exempt), the
   Enova fee and the VAT (0 when exempt) → `PriceCalculation.Calculate(rate, markup: 0, grid, tax, enova, vat).Total`.
   Null when any part is missing, **including the grid rate** (no tariff, or none in effect), so the cost is never
   worked out without the grid part (FR-003). The exemption and missing-value handling of `TermsAsync` is moved into
   one private helper both use, so the two cannot drift.
2. **`EvChargerCost`**: `SeparateAgreementCostAsync` uses the new method; the rule constant `NorgesPrisPrice` becomes
   `NorgesPrisWithGrid` (the old value is no longer sent, FR-005); `HousePriceCostAsync` is untouched (FR-006).
3. **`BillMapper`**: the fallback for a car without a cost result uses the new constant.
4. **Docs**: `GetMonthlyBillQuery`'s `PricedAt` doc and `contracts/endpoints.md` (this spec) describe the rule and what
   is and is not in it (FR-010). Spec 019's contract keeps its history; a note there points here.
5. **Tests** (first, red): `CostCalculatorStatusFiguresTests` (the new price: day and night, tax exempt, VAT exempt,
   no markup, missing grid rate / tariff / rate parts → null), `EvChargerCostBillTests` (cost = Σ kWh × price, rule
   value, null on a missing grid rate, house setting unchanged, bill sums unchanged), `MonthlyBillHttpTests` and
   `InvoiceTestData` (the new value in the JSON the apps read).

## Out of scope

The iPhone and web apps (their own specs). The capacity charge, fixed fees and markup (spec FR-004).

## Risks

- The garages may be on another grid tariff than the location (spec assumption). If so a later spec changes the rule;
  it stays in one place (FR-009).
- An app built before this change shows no rule text for the new value, and its cost figure is the new, higher one.
