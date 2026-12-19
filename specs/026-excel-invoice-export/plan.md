# Implementation Plan: Excel Invoice of the Month's Bill

**Branch**: `feature/026-excel-invoice-export` | **Date**: 2026-12-19 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `/specs/026-excel-invoice-export/spec.md`

## Summary

A new endpoint `GET /api/electricity-cost/bill/export` returns the month's bill as an .xlsx. It lives in the
ElectricityCost slice and builds on the existing bill: the new query handler asks the dispatcher for the
`GetMonthlyBillQuery` result (same access check, same errors, same numbers), adds the location's name, and hands both
to a workbook writer. The writer uses the MIT-licensed Open XML SDK to produce one invoice sheet and native bar
charts. No price is computed a second time and nothing is stored.

## Technical Context

**Language/Version**: C# 14, .NET 11

**Primary Dependencies**: FastEndpoints 9, `DocumentFormat.OpenXml` 3.5.1 (new, MIT; see research.md)

**Storage**: None (read-only; no migration)

**Testing**: xUnit + NSubstitute in `tests/Features.Tests/ElectricityCost`; workbook checked by re-opening it with the
Open XML SDK (no Excel needed)

**Target Platform**: Linux container on a Hetzner VPS (no native dependencies are added)

**Project Type**: web-service (Features slice + endpoint)

**Performance Goals**: the file within 5 s (SC-003); the bill itself already takes under a second

**Constraints**: numbers from the bill only; amounts are numeric cells; no reflection, no mapper library

**Scale/Scope**: one file per request, a few KB; one new endpoint, one writer class, one handler

## Constitution Check

| Principle | Status |
|---|---|
| I Layering | Pass. Workbook writing is a Features-layer service; Domain and Application untouched. The package is referenced from `Features.csproj` only. |
| II Vertical slices | Pass. Everything under `Features/ElectricityCost/`. Reuses the bill through the dispatcher, not another slice's internals. |
| III Result over exceptions | Pass. Handler returns `Result<InvoiceFile>`; not found / not started pass through from the bill's result. |
| IV Validate once | Pass. A validator checks `month` as the bill's validator does; the handler trusts it. |
| V CQRS | Pass. A query that mutates nothing; the generator picks up the handler. |
| VI Logging | Pass. Two `LoggerMessage` entries in the ElectricityCost `LogMessages` (EventIds 1500-1599). No PII. |
| VII Manual mapping | Pass. A static mapper turns the bill into the sheet's rows. |
| VIII Minimal footprint | Pass. One package, no options, no template files, no per-language settings. |

No violations. Re-checked after design: unchanged.

## Project Structure

### Documentation (this feature)

```text
specs/026-excel-invoice-export/
├── plan.md, research.md, data-model.md, quickstart.md
├── contracts/endpoints.md
└── tasks.md   # /speckit-tasks
```

### Source Code

```text
Directory.Packages.props                                  # + DocumentFormat.OpenXml
src/Features/Features.csproj                              # + PackageReference
src/Features/ElectricityCost/
├── Queries/GetInvoiceExportQuery.cs                      # query + InvoiceFile result
├── Handlers/GetInvoiceExportQueryHandler.cs
├── Validators/GetInvoiceExportValidator.cs
├── Mappers/InvoiceMapper.cs                              # bill -> InvoiceModel (types, colours, totals)
├── Services/InvoiceWorkbookWriter.cs                     # InvoiceModel -> .xlsx bytes (sheet + charts)
├── Endpoints/GetInvoiceExportEndpoint.cs
└── Logging/LogMessages.cs                                # + 2 entries
tests/Features.Tests/ElectricityCost/
├── InvoiceMapperTests.cs
├── InvoiceWorkbookWriterTests.cs
└── GetInvoiceExportQueryHandlerTests.cs
```

**Structure Decision**: all in the existing ElectricityCost slice. The mapper holds every rule about the types (what
is in the household, the house slice, which are not priced); the writer only draws what the model says, so the rules
are testable without opening a file.

## Complexity Tracking

None.
