# Contracts: Excel Invoice Export

## GET /api/electricity-cost/bill/export (new)

Auth: JWT (same as the bill). The caller must be linked to the location.

| Query | Rule |
|---|---|
| `locationId` | Required GUID |
| `month` | Optional `yyyy-MM`; the current Oslo month when omitted |

| Status | When | Error code |
|---|---|---|
| 200 | File returned | |
| 400 | `month` not `yyyy-MM` | `Validation.InvalidMonth` |
| 400 | The month has not started | `Bill.MonthNotStarted` |
| 401 | Not signed in | |
| 404 | Unknown location, or the caller is not linked to it | `Location.NotFound` |

200 response: body is the .xlsx bytes.

| Header | Value |
|---|---|
| `Content-Type` | `application/vnd.openxmlformats-officedocument.spreadsheetml.sheet` |
| `Content-Disposition` | `attachment; filename="ams-invoice-hjemme-2026-11.xlsx"` |

The browser frontend must send the bearer token, so it fetches the file with `Authorization` and saves the blob; a
plain link will not work. CORS must expose `Content-Disposition` if the UI reads the name from it (the frontend may
build the name itself).

## Workbook layout (sheet "Invoice")

1. Header: location, month, status (Estimate/Final), pricing model, date made, "total incomplete" note if so.
2. Strøm table, then Nettleie table: label, unit, quantity, unit price, VAT %, amount excl. VAT, VAT, amount (incl.
   VAT). Not-set lines read "not set". Part subtotals.
3. Totals: excl. VAT, VAT, grand total (equal to the bill's `total`).
4. Cost per type (so far, incl. VAT): house, water heater, car (when counted in), **household total**.
5. Below it, only when the car is not counted in: "Car charging (own agreement)": kWh and cost, outside the total.
6. Charts: "Cost per type (NOK)" with one bar and one colour per household type; a second chart "Car charging (NOK)"
   only for a car on its own agreement.
