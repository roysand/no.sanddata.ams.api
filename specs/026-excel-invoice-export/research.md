# Research: Excel Invoice Export

## R1. Library for a workbook with native charts

**Decision**: `DocumentFormat.OpenXml` 3.5.1 (the Open XML SDK), referenced from `Features.csproj`, version in
`Directory.Packages.props`.

**Rationale**: MIT licence, a Microsoft package, only managed dependencies (nothing native to add to the Docker
image), and full control of the chart XML, so a fixed colour per type and the exact look are certain. It writes
numbers as numbers with a number format.

**Alternatives considered**:
- **NPOI 2.8.2**: has charts, but ships under a custom licence that must be accepted on install (OSMF EULA) and pulls
  in SkiaSharp (with Linux native assets), MathNet and others, which is heavy for one file.
- **EPPlus 8**: good charts, but the PolyForm Noncommercial licence; avoidable risk.
- **ClosedXML 0.105 / MiniExcel**: easy cell API, but no charts. ClosedXML plus hand-written chart parts would use
  the Open XML SDK anyway.
- **Generate in the frontend (ExcelJS)**: also no charts, and the numbers would be taken from the API twice.

**Cost**: more code than ClosedXML. It is contained in one writer class (about 250 lines): worksheet XML with
shared styles, a drawing part and chart parts.

## R2. Reuse of the bill

**Decision**: the export handler sends `GetMonthlyBillQuery` through `IDispatcher` and builds the sheet from the
`MonthlyBillResponse`. It loads the location only for its name.

**Rationale**: the access check, the month rules, the projection and the pricing are then the bill's, so FR-002 and
SC-001 hold by construction. Same slice, so no vertical-slice rule is bent.

**Alternative**: duplicate the bill handler's steps: rejected, it would drift.

## R3. What the chart shows

**Decision**: one series per type (house, water heater, car), one bar each, **so-far amounts including VAT**.
- House = `total.soFar` minus the water heater's cost (the heater is on the house meter, spec 012, so its cost is
  already in the total).
- Water heater = `waterHeater.cost` (hours so far, never projected).
- Car = `evCharger.cost` (hours so far, never projected, spec 019).

For a Final month `soFar` equals the amount, so the bars equal the invoice. For an estimate the chart uses so-far
values so all three bars cover the same hours; the sheet's table shows the projected rest next to them.

**Open point to verify in the quickstart**: the heater's cost is priced per kWh like the bill's per-kWh lines, so
subtracting it from `total.soFar` should leave the house's other usage plus the fixed lines. If the heater cost
excludes something the total includes (for example the Norgespris credit), the house slice is off by that. Check on
a finished month against the bill.

## R4. Household total and the car

**Decision**: car counted with the household (`evCharger.included`): the car is a series in the household chart and
the household total in the summary = house + heater + car. Not counted: the household total = the bill's total, and
a second chart plus a line "Car charging (own agreement)" below it.

A type with a null cost (not priced) is left out of its chart and shown as "not priced" in the summary. If the car is
unpriced and counted in, the household total is flagged incomplete.

## R5. File format details

- Sheets: "Invoice" (the table, summary, charts anchored to the right or below).
- Styles: NOK number format `#,##0.00`; bold headers; the colour of each type is one constant:
  house `1F4E79` (dark blue), water heater `ED7D31` (orange), car `70AD47` (green).
- Chart series colour is set per series, so the legend carries the type names and colours.
- File name: `ams-invoice-{location-slug}-{yyyy-MM}.xlsx`, via `Content-Disposition`; the slug keeps a-z, 0-9, `-`.
- Content type `application/vnd.openxmlformats-officedocument.spreadsheetml.sheet`.
- Language: line labels in Norwegian as on the invoice (Strøm, Nettleie, Månedlig fastbeløp, ...); one fixed map from
  line code to label in the mapper.

## R6. Testing

Re-open the produced bytes with the Open XML SDK: assert cell values, number formats, number and type of charts,
series colours and values. Opening in real Excel and LibreOffice is a manual step in the quickstart (SC-002).
