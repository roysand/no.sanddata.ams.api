# Backlog: "Download invoice" button for the month's bill (frontend and iOS)

Status (2026-12-19): the API side (spec `specs/026-excel-invoice-export`, PR #102) and both clients are built. What is
left are Roy's checks on real data and on a phone, listed below. Remove this note when they are done.

## Taken up by

- **Web app**, `no.sanddata.ams.frontend` spec `023-invoice-download` (PR #88, deployed 2026-12-19): a "Download Excel"
  button in the **History tab's Bill card**, beside the month stepper. It downloads the month the card shows. (This
  note first suggested the Expected bill card on Now; the History Bill card has the month selection, so it went there.)
- **iPhone app**, `no.sanddata.ams.ios` spec `013-bill-excel-download` (PRs #15 to #19): the same button under the month
  stepper in the History tab's Bill card, with the file offered in the share sheet. Built and merged, not yet run on a
  device or shipped in a TestFlight build.

How a client calls the endpoint is in the contract:
[`specs/026-excel-invoice-export/contracts/endpoints.md`](../026-excel-invoice-export/contracts/endpoints.md). Both
clients send the bearer token (a plain link does not work), build the file name themselves from the location and the
month, and show the API's JSON error for a 400 or 404 instead of saving a file.

## Still open

- **The workbook in Excel** (API spec 026, T028): open a real production download. A repair prompt? A real chart, one
  colour per type, the legend? House + heater = `total.soFar` against a real invoice month? Hjemme's own-agreement car
  as its own line and chart? If the house slice is off, fix `InvoiceMapper`.
- **Web app** (frontend spec 023, T017 and T020): the button on an iPhone in Safari, the Bill card header at 375 px in
  light and dark, and the failure case with the network off.
- **iPhone app** (iOS spec 013, step 4): on a device with the real API, press the button, open the file in Numbers
  and in Excel for iOS and note how each draws the charts, and check that the API accepts the xlsx `Accept` type the
  app sends (only a stub has answered so far).
