# Feature Specification: Excel Invoice of the Month's Bill

**Feature Branch**: `feature/026-excel-invoice-export`

**Created**: 2026-12-19

**Status**: Built and deployed 2026-12-19 (PR #102); manual checks on real data open (tasks.md T028)

**Input**: Roy asked for an Excel export from the frontend. After narrowing it down: a nice invoice-style workbook for
a location and month, with a bar chart of the money spent (not kWh), one colour per type (house, water heater, car),
summary lines for the cost, and the car handled differently when it is not part of the household. The API builds the
file; the frontend only offers the download (a separate spec in `no.sanddata.ams.frontend`).

The figures already exist: the monthly bill (spec 010) gives Strøm and Nettleie with their lines, the water heater's
kWh and cost (spec 012), and the car's kWh and cost with the setting "count the car charger with the house"
(specs 016, 019). This feature lays them out as a workbook; it works out no new price.

## User Scenarios & Testing _(mandatory)_

### User Story 1 - Download the month as an invoice workbook (Priority: P1)

A household member picks a location and a month and gets an .xlsx file that reads like the real invoice: the Strøm
part and the Nettleie part with their lines (quantity, unit price, VAT, amount), subtotals, the VAT and the total.

**Why this priority**: It is the feature. Without the invoice sheet there is nothing to download.

**Independent Test**: Download the file for a finished month and compare each line and the total with
`GET /api/electricity-cost/bill` for the same location and month. They match to the øre.

**Acceptance Scenarios**:

1. **Given** a location the caller is linked to and a month that has started, **When** the export is requested,
   **Then** an .xlsx file is returned that opens in Excel without a repair prompt.
2. **Given** the bill's lines, **When** the workbook is read, **Then** Strøm and Nettleie each list their lines in the
   bill's order, with subtotals, VAT and a grand total equal to the bill's.
3. **Given** a line that is not set (spec 010 `set: false`), **When** the workbook is read, **Then** the line shows
   "not set" and not 0, and the workbook says the total is incomplete.
4. **Given** the current month, **When** the workbook is read, **Then** it is marked "Estimate" and shows the amount
   so far and the projected rest; a finished month is marked "Final".
5. **Given** a location the caller is not linked to, or an unknown one, **When** the export is requested, **Then** the
   answer is the same as for the bill (404 `Location.NotFound`), and no file is returned.

---

### User Story 2 - A bar chart of what each type cost (Priority: P1)

The workbook has a bar chart of money spent in NOK, one bar per type and one colour per type: house, water heater
and car (when the car is in the household).

**Why this priority**: It is what makes it more than a table, and it is the specific thing Roy asked for.

**Independent Test**: Open the workbook in Excel. The chart is a real chart whose bars have the same values as the
summary lines, and each type has its own colour, also in the legend.

**Acceptance Scenarios**:

1. **Given** a location whose car is counted with the household, **When** the workbook is read, **Then** one chart
   shows three bars in three colours: house, water heater, car.
2. **Given** a location with no car charger, or no water heater, **When** the workbook is read, **Then** the chart
   shows only the types that exist, and no empty bar.
3. **Given** a type whose cost is unknown (no price in effect, spec 019 scenario 4), **When** the workbook is read,
   **Then** it is left out of the chart and marked "not priced" in the summary, never drawn as 0.
4. **Given** the chart, **When** it is read, **Then** its values are NOK, its title and axis say so, and the colours
   are the same in every file.

---

### User Story 3 - The car on its own agreement (Priority: P2)

When the car is not part of the household, its cost is not mixed into the household figures. It has its own chart and
its own summary line below the household total.

**Why this priority**: It is Hjemme's case today (the garages' agreement), but the invoice is useful without it.

**Independent Test**: With Hjemme's setting off, download the current month. The household total and chart contain no
car cost; a separate chart and a separate line below the total give the car's cost.

**Acceptance Scenarios**:

1. **Given** the setting off, **When** the workbook is read, **Then** the household total equals the bill's total and
   the household chart has house and water heater only.
2. **Given** the setting off, **When** the workbook is read, **Then** a separate chart shows the car's cost, and a
   line below the household total says "Car charging (own agreement)" with its kWh and cost, outside the total.
3. **Given** the setting on, **When** the workbook is read, **Then** there is no separate car chart or line outside
   the total; the car is one of the types in the household chart and summary (User Story 2).

## Requirements _(mandatory)_

### Functional Requirements

- **FR-001**: The API MUST return an .xlsx file for a location and a month (`yyyy-MM`, the current Oslo month when
  omitted), with the same access rules and the same errors as the monthly bill (spec 010).
- **FR-002**: Every amount in the workbook MUST come from the same calculation as the bill, so the invoice sheet and
  the bill never disagree. Nothing is priced a second time.
- **FR-003**: The invoice sheet MUST list Strøm and Nettleie lines in the bill's order, with quantity, unit price,
  VAT rate, amount excluding VAT, VAT and amount, then subtotals per part, total VAT and the grand total.
- **FR-004**: The sheet MUST show the location name, the month, the pricing model, the status (Estimate or Final) and
  the date the file was made.
- **FR-005**: Lines that are not set, and amounts that are unknown, MUST read "not set" or "not priced", never 0, and
  an incomplete total MUST be flagged (spec 010 `isComplete`).
- **FR-006**: A summary block MUST give the cost per type: house (the bill's total minus the water heater's cost),
  water heater, and, when the car is counted with the household, car. The household total is their sum.
- **FR-007**: When the car is not counted with the household, the car MUST NOT be in the household total or chart.
  A separate line below the household total and a separate chart give its kWh and cost.
- **FR-008**: The workbook MUST contain native Excel bar charts (not pictures), in NOK, with one fixed colour per
  type and a legend.
- **FR-009**: Amounts MUST be stored as numbers with a NOK format (two decimals), not text, so they can be summed in
  Excel. Text is Norwegian where the invoice is (Strøm, Nettleie), numbers use the reader's own locale.
- **FR-010**: The response MUST be a download: the right Excel content type and a file name with the location and
  month, for example `ams-invoice-hjemme-2026-11.xlsx`.
- **FR-011**: A month that has not started MUST be refused as the bill does (400 `Bill.MonthNotStarted`).

### Key Entities

- **Invoice workbook**: One file for one location and month, with an invoice sheet and the charts. It stores nothing.
- **Cost type**: House, water heater, car. Has a cost (or "not priced"), a kWh quantity and a fixed colour.
- **Household**: What the bill's total covers, plus the car when the setting counts it in (spec 016).

## Success Criteria _(mandatory)_

- **SC-001**: For any location and month, the workbook's grand total equals the bill's total to the øre.
- **SC-002**: The file opens in current Excel and in LibreOffice without a repair or error message, charts included.
- **SC-003**: Roy can download the file and have it on screen within 5 seconds for any month.
- **SC-004**: With the car setting flipped, the car moves between "inside the household chart" and "own chart and own
  line" and no other figure changes.
- **SC-005**: The chart's bar values equal the summary lines in every case, including missing types.

## Assumptions

- **Chart granularity**: one bar per type for the whole month. A per-day chart would need daily water heater and car
  costs, which the bill does not give; it is left for a later spec if wanted.
- **Water heater**: it is on the house meter (spec 012), so its cost is already inside the bill's total. The summary
  shows house and heater as two slices of that total (house = total minus heater), so nothing is counted twice.
- **Car counted with the household**: the bill's own total stays the house's (spec 019: the car adds to no sum), but
  this workbook's household total adds the car's cost, as Roy asked. This is a change of presentation only, and the
  sheet says which lines the total includes.
- **Car cost**: taken as spec 019 gives it (measured so far, never projected), including its pricing rule for the
  not-counted case.
- **Currency**: NOK only; amounts include VAT as on the bill, with the excluding-VAT figures beside them.
- **Frontend**: the download button and the file save are a separate spec in `no.sanddata.ams.frontend`. A backlog
  note for it is added when this one is built.
- **Library**: a library that writes native Excel charts and has a licence that fits a private project is chosen in
  `/speckit-plan` and recorded in research; this spec fixes only the result.

## Out of Scope

- Per-day or per-hour charts, other file formats (PDF, CSV), several months in one file, other currencies.
- Emailing the file or storing it on the server.
- Invoice numbers, due dates or payment details: this is a view of the estimate, not a supplier invoice.
