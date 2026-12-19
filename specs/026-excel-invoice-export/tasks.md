# Tasks: Excel Invoice of the Month's Bill

**Input**: Design documents from `specs/026-excel-invoice-export/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md),
[contracts/endpoints.md](contracts/endpoints.md), [quickstart.md](quickstart.md)

**Tests**: the repo writes them first. Each test task comes before the code it covers and should fail until that code
exists. Re-open the produced bytes with the Open XML SDK to check cells and charts; no Excel is needed in tests.

**Format**: `[ID] [P?] [Story] Description`. [P] means it can run in parallel (different files, no unfinished
dependency).

---

## Phase 1: Setup

- [X] T001 On `feature/026-excel-invoice-export`, check that the baseline is green from the repo root, and note the
  test count: `dotnet build`, `dotnet test`, `dotnet format --verify-no-changes`.
- [X] T002 Add `<PackageVersion Include="DocumentFormat.OpenXml" Version="3.5.1" />` to `Directory.Packages.props`
  and `<PackageReference Include="DocumentFormat.OpenXml" />` to `src/Features/Features.csproj`. Run `dotnet restore`;
  the test project reaches it through Features.

---

## Phase 2: Foundational (blocks all stories)

**Purpose**: the model, the query and its plumbing. Every story fills in more of the same workbook.

- [X] T003 Create `src/Features/ElectricityCost/Queries/GetInvoiceExportQuery.cs`: `GetInvoiceExportQuery(Guid UserId,
  Guid LocationId, DateOnly? Month) : IQuery<Result<InvoiceFile>>` and `InvoiceFile(string FileName, byte[] Content)`.
- [X] T004 [P] Create `src/Features/ElectricityCost/Services/InvoiceModel.cs` with the records from data-model.md:
  `InvoiceModel`, `InvoicePart`, `InvoiceLine`, `InvoiceCostType` (Kind House/WaterHeater/Car, Label, Kwh, nullable
  Cost, Colour hex), `InvoiceTotals`. Plain records, no logic.
- [X] T005 Create `src/Features/ElectricityCost/Validators/GetInvoiceExportValidator.cs`: `month` optional, `yyyy-MM`,
  error code `Validation.InvalidMonth`, copied from `GetMonthlyBillValidator.cs` (duplicate, per the slice rule).
  Add a case to `tests/Features.Tests/ElectricityCost/ValidatorTests.cs` first (bad month fails, null and
  `2026-11` pass).
- [X] T006 Add two entries to `src/Features/ElectricityCost/Logging/LogMessages.cs`, EventIds 1506 `InvoiceExported`
  (user id, location id, month) and 1507 `InvoiceExportFailed` (reason code only). Both in the existing 1500-1599
  range, no new range to document.

**Checkpoint**: the project builds; nothing is wired yet.

---

## Phase 3: User Story 1 - Download the month as an invoice workbook (Priority: P1) MVP

**Goal**: an .xlsx with the invoice table, totals and status, equal to the bill.

**Independent Test**: quickstart.md step 1 and 5: the grand total equals the bill's `total.amount`; a stranger gets
404; a future month gets 400.

### Tests for User Story 1 (write first, they must fail)

- [X] T007 [P] [US1] `tests/Features.Tests/ElectricityCost/InvoiceMapperTests.cs`: from a `MonthlyBillResponse` the
  model has Strøm then Nettleie lines in the bill's order, Norwegian labels per line code, the bill's totals, status
  and `IsComplete`; a line with `Set=false` has null amounts.
- [X] T008 [P] [US1] `tests/Features.Tests/ElectricityCost/InvoiceWorkbookWriterTests.cs`: re-open the bytes with
  `SpreadsheetDocument.Open`: the file opens, amounts are numeric cells with the `#,##0.00` format, a not-set line
  shows the text "not set", the grand total cell equals the model's total, the header shows month and
  Estimate/Final.
- [X] T009 [P] [US1] `tests/Features.Tests/ElectricityCost/GetInvoiceExportQueryHandlerTests.cs`: a bill 404 and a
  bill `Bill.MonthNotStarted` pass through unchanged; a success gives a file name `ams-invoice-{slug}-{yyyy-MM}.xlsx`
  (slug keeps a-z, 0-9, `-`; "Hjemme" gives `hjemme`) and non-empty bytes starting with `PK`.

### Implementation for User Story 1

- [X] T010 [US1] Create `src/Features/ElectricityCost/Mappers/InvoiceMapper.cs`: static `ToModel(MonthlyBillResponse
  bill, string locationName, DateOnly madeOn)` for the header, parts, lines and totals. The line-code to Norwegian
  label map lives here (Månedlig fastbeløp, Strømpris, Påslag, Energiledd dag, Energiledd natt og helg, Fastledd,
  Elavgift, Energifondet, Norgespris-kreditt). Cost types come in later phases.
- [X] T011 [US1] Create `src/Features/ElectricityCost/Services/InvoiceWorkbookWriter.cs`: static
  `Write(InvoiceModel) : byte[]` with the Open XML SDK. One sheet "Invoice": header block, Strøm and Nettleie tables
  (columns as in contracts/endpoints.md), part subtotals, totals, an "incomplete" note when `IsComplete` is false.
  Shared styles: bold header, `#,##0.00` for amounts, `0 %` for VAT, column widths. Amounts are numeric cells; null
  amounts are the text "not set".
- [X] T012 [US1] Create `src/Features/ElectricityCost/Handlers/GetInvoiceExportQueryHandler.cs`: send
  `GetMonthlyBillQuery` through `IDispatcher`, pass a failure through, load the location name with
  `ILocationRepository` (the bill handler has already checked access), build the model, write the file, log
  `InvoiceExported`. Registration is generated; add nothing by hand.
- [X] T013 [US1] Create `src/Features/ElectricityCost/Endpoints/GetInvoiceExportEndpoint.cs`: `GET
  /api/electricity-cost/bill/export`, JWT only, request `(Guid LocationId, string? Month)`, same user-id and month
  parsing as `GetMonthlyBillEndpoint.cs`, the same 404/400 mapping, and on success send the bytes with the Excel
  content type and `Content-Disposition: attachment` (`SendBytesAsync`). Fill in `Summary` with the response codes.
- [X] T014 [US1] Run T007-T009 and T005's case: all green. Then `dotnet build` with no new warnings.

**Checkpoint**: a downloadable invoice table that equals the bill. Shippable alone.

---

## Phase 4: User Story 2 - A bar chart of what each type cost (Priority: P1)

**Goal**: a native bar chart, one bar and one colour per type, from the same figures as the summary lines.

**Independent Test**: quickstart.md steps 2 and 3: the chart is a real chart in Excel and LibreOffice, bar values
equal the summary lines.

### Tests for User Story 2 (write first)

- [X] T015 [P] [US2] Extend `InvoiceMapperTests.cs`: house cost = `Total.SoFar` minus the heater's cost; heater and
  car as given; a null heater or null car gives no type; a null cost stays null (not priced) and is not turned into 0;
  a car with `Included=true` is in `HouseholdTypes` and the household total is the sum of the priced types; the
  colours are the fixed constants (house `1F4E79`, heater `ED7D31`, car `70AD47`).
- [X] T016 [P] [US2] Extend `InvoiceWorkbookWriterTests.cs`: the file has one chart part; its series count equals the
  priced household types; each series has its type's colour and its value equals the summary cell; an unpriced type
  has no series and reads "not priced" in the summary; the summary block lists house, heater, car and the household
  total.

### Implementation for User Story 2

- [X] T017 [US2] Extend `InvoiceMapper.cs`: build `Types`, `HouseholdTypes` and `HouseholdTotal` (data-model.md
  rules, R3 and R4). Only the counted-in case here; the own-agreement car is T020.
- [X] T018 [US2] Extend `InvoiceWorkbookWriter.cs`: the "Cost per type" summary block (numbers, NOK format, "not
  priced" text) and a `DrawingsPart` with a clustered bar chart "Cost per type (NOK)": one series per priced
  household type, colour from the model, legend on, value axis titled NOK, numbers read from the summary cells.
  Anchor it below the totals.
- [X] T019 [US2] Run T015-T016: green. Open a generated file in LibreOffice (`soffice --headless --convert-to pdf`)
  to confirm the chart renders; note the result in quickstart.md.
  _Done in part: LibreOffice is not installed here, so the file is checked against the Open XML schema in
  `InvoiceWorkbookWriterTests` instead. How it looks in Excel is still T028._

**Checkpoint**: invoice plus chart, with the car counted in.

---

## Phase 5: User Story 3 - The car on its own agreement (Priority: P2)

**Goal**: with `evCharger.included = false` the car leaves the household figures and gets its own chart and line.

**Independent Test**: quickstart.md step 4 on Hjemme.

### Tests for User Story 3 (write first)

- [X] T020 [P] [US3] Extend `InvoiceMapperTests.cs`: with `Included=false` the car is `OwnCar` and not in
  `HouseholdTypes`; `HouseholdTotal` equals the bill's total so far; flipping `Included` changes nothing else
  (SC-004); an unpriced own-agreement car stays "not priced".
- [X] T021 [P] [US3] Extend `InvoiceWorkbookWriterTests.cs`: with an own car there are two charts, the second with one
  series in the car colour; the line "Car charging (own agreement)" sits below the household total with kWh and cost
  and is not summed into it; with the car counted in there is only one chart and no such line.

### Implementation for User Story 3

- [X] T022 [US3] Extend `InvoiceMapper.cs`: set `OwnCar` and keep the car out of `HouseholdTypes` and
  `HouseholdTotal` when `Included` is false.
- [X] T023 [US3] Extend `InvoiceWorkbookWriter.cs`: the own-agreement line below the household total and the second
  chart "Car charging (NOK)", anchored beside the first. Reuse the chart-building helper from T018 with one series.
- [X] T024 [US3] Run T020-T021: green.

**Checkpoint**: all three stories work.

---

## Phase 6: Polish and Cross-Cutting

- [X] T025 Add a handler-level test in `GetInvoiceExportQueryHandlerTests.cs` for a Final month with heater and car
  both present (end-to-end through mapper and writer; totals equal the bill's, SC-001 and SC-005).
- [X] T026 [P] Document the endpoint: a short section in `DevelopmentGuide.md` or the existing bill docs (where the
  bill endpoint is described, find it with grep), and the backlog note `specs/_backlog/invoice-export-frontend.md`
  for the frontend (fetch with the bearer token and save the blob; CORS must expose `Content-Disposition` if used).
  _Done in part: only the backlog note was written. No bill endpoint is documented in `DevelopmentGuide.md` or the
  other root guides, so there was no section to extend; the endpoint's Scalar summary and `contracts/endpoints.md`
  are its documentation._
- [X] T027 `dotnet format`, then `dotnet build`, `dotnet test`: all green with no new warnings.
- [ ] T028 Roy's manual checks from quickstart.md, on a running API: step 1 on a finished month (**including the
  house-slice check from research.md R3: house + heater = `total.soFar`**), step 2 in Excel and LibreOffice, step 4 on
  Hjemme, step 6 on the current month. If R3 fails, fix the house slice before merging.
  _Open. The merge and deploy went ahead first (T029), so this is now checked on production: if R3 fails, fix the
  house slice in `InvoiceMapper` with a follow-up PR. A local run on made-up seeded data (since removed) gave
  house + heater = `total.soFar` and plausible per-kWh prices, but that is not a check against a real invoice._
- [X] T029 Merge and deploy. PR #102 merged to `main` on 2026-12-19 (merge commit `7448ff9`) with the PR check
  "Build, test & format" green. The push to `main` ran `docker-publish.yml` (run 50542497248): image built and
  pushed, deployed to Hetzner, success. No migration. Production answers: `GET /api/electricity-cost/bill/export`
  gives 401 without a token (a made-up route next to it gives 404).

---

## Dependencies and Order

- Phase 1 then Phase 2, then US1. US2 and US3 extend the same mapper and writer, so they follow US1 in order (US2
  before US3 because the chart helper is built in US2).
- T004 and T007-T009 are different files and can run in parallel; T005 and T006 are independent of T003.
- MVP is Phase 1-3 (T001-T014): an invoice table equal to the bill. Add US2 for the chart Roy asked for, then US3.

## Parallel example (US1 tests)

```text
T007 InvoiceMapperTests.cs   T008 InvoiceWorkbookWriterTests.cs   T009 GetInvoiceExportQueryHandlerTests.cs
```
