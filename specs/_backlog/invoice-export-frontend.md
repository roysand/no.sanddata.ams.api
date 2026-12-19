# Backlog: "Download invoice" button for the month's bill (frontend)

Status: the API side is built, merged and deployed (spec `specs/026-excel-invoice-export`, PR #102, 2026-12-19).
Roy's check of a real download in Excel is still open. Remove this note once the frontend's spec has taken it up.

## For the frontend

- **Endpoint:** `GET /api/electricity-cost/bill/export?locationId={id}&month=yyyy-MM` (month optional, the current
  Oslo month when omitted). Contract: [`specs/026-excel-invoice-export/contracts/endpoints.md`](../026-excel-invoice-export/contracts/endpoints.md).
- **It needs the bearer token,** so a plain `<a href>` does not work. Fetch it with the `Authorization` header, read
  the body as a blob and save it (for example through a temporary object URL).
- **File name:** `ams-invoice-{location}-{yyyy-MM}.xlsx` comes in `Content-Disposition`. The browser only sees that
  header if CORS exposes it; building the name in the UI from the location and month is simpler.
- **Errors:** 400 `Bill.MonthNotStarted` and 404 `Location.NotFound` come as the usual JSON error, not as a file:
  check the status before saving.
- **Where:** next to the "Expected bill" card, with the same location and month selection as the bill.
- **What is in the file:** the bill's lines, the cost so far per type (house, water heater, car) and bar charts.
  A car on its own agreement is a separate line and chart outside the household total.
