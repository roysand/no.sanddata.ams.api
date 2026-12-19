# Quickstart: Excel Invoice Export

## Automated

```bash
dotnet test tests/Features.Tests --filter "FullyQualifiedName~Invoice"
dotnet build && dotnet format --verify-no-changes
```

Expected: mapper tests (types, household vs own car, unpriced types), writer tests (cells are numbers, chart count,
series colours and values), handler tests (404 pass-through, month not started).

## Manual (needs a running API and a JWT; contract in [contracts/endpoints.md](contracts/endpoints.md))

1. **Final month matches the bill.** Download a finished month and compare with the bill:
   ```bash
   curl -H "Authorization: Bearer $TOKEN" -o out.xlsx \
     "http://localhost:5231/api/electricity-cost/bill/export?locationId=$LOC&month=2026-11"
   curl -H "Authorization: Bearer $TOKEN" "http://localhost:5231/api/electricity-cost/bill?locationId=$LOC&month=2026-11"
   ```
   The grand total in the sheet equals `total.amount` (SC-001). Check the house slice: house + heater = `total.soFar`.
2. **Opens cleanly.** Open `out.xlsx` in Excel and in LibreOffice: no repair prompt, the chart is a real chart, one
   colour per type, legend names the types (SC-002, SC-005).
3. **Car counted in** (Hjemme's setting on): the car is a bar in the one chart and in the household total.
4. **Car on its own agreement** (setting off): no car in the household chart or total; a second chart and a line
   below the total (SC-004).
5. **Errors.** A month in the future gives 400 `Bill.MonthNotStarted`; another user's location gives 404.
6. **Current month** says Estimate and shows so-far and projected columns.

Hjemme's current setting is the garages' agreement, so step 4 is the live case.
