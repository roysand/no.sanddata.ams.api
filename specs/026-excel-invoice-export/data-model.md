# Data Model: Excel Invoice Export

No stored data, no migration. In-memory shapes only (Features layer).

## InvoiceFile (query result)

| Field | Meaning |
|---|---|
| `FileName` | `ams-invoice-{slug}-{yyyy-MM}.xlsx` |
| `Content` | The workbook bytes |

## InvoiceModel (mapper output, writer input)

| Field | Meaning |
|---|---|
| `LocationName`, `Month`, `Status`, `PricingModel`, `IsComplete`, `CreatedOn` | Header block |
| `Parts` | Strøm and Nettleie: lines (label, unit, quantity, unit price, VAT rate, excl. VAT, VAT, amount, soFar, projected; null = "not set") and subtotals |
| `Total` | The bill's total (so far, projected, amount, excl. VAT, VAT) |
| `Types` | The cost types present: `Kind` (House, WaterHeater, Car), `Label`, `Kwh`, `Cost` (null = not priced), `Colour` |
| `HouseholdTypes` | Subset of `Types` in the household chart and total |
| `OwnCar` | The car as its own line and chart when it is not counted in; null otherwise |
| `HouseholdTotal` | Sum of the priced `HouseholdTypes`; flagged incomplete when one is unpriced |

## Rules (from the spec)

- House cost = `Total.SoFar` − water heater cost (when the heater has a cost); never negative-checked, shown as is.
- A type with `Cost` null is not drawn in a chart and reads "not priced".
- Car in `HouseholdTypes` only when `evCharger.included`; otherwise `OwnCar`, outside `HouseholdTotal`.
- A missing water heater or car (null in the bill) gives no type, no bar and no line.
