# Quickstart: Validate Average Prices (spec 024)

How to prove the feature works. The contract is in `contracts/endpoints.md`.

## 1. Automated checks

```bash
dotnet build
dotnet test --filter "FullyQualifiedName~PriceAverages|FullyQualifiedName~ValidatorTests"
dotnet test
dotnet format --verify-no-changes
```

**Expect**: everything green. Which test proves which success criterion is in research R8: SC-003 (each day agrees
with the day prices), SC-004 (the Norgespris rate stays within the cap), SC-005 (validation and "not found") and
SC-006 (daylight saving).

## 2. Locally, against your dev database

Run the API (`dotnet run --project src/api/api.csproj`), sign in, and use Scalar
(`http://localhost:5231/scalar/v1`) or curl with a bearer token.

1. **A week by day:** `…/price-averages?locationId=<id>&from=<Monday>&to=<Sunday>&granularity=day`.
   - **Expect**: 7 items.
   - Check one day against `…/prices?locationId=<id>&date=<that day>`: the average of its `spotRatePerKwh` values,
     the cheapest and dearest hour, and the count of non-null hours all match.
2. **A daylight-saving day:** `from=to=2026-10-25`.
   - **Expect**: `hours: 25`, and `ratedHours` equal to the number of hours with prices.
3. **A year by month:** `from=2026-01-01&to=2026-12-31&granularity=month`.
   - **Expect**: 12 items. Months before the local price data starts have `ratedHours: 0` and nulls. March shows
     743 hours and October 745.
4. **The future:** `from` a week from now.
   - **Expect**: 200, with empty slots, not an error.
5. **Refusals:**
   - **Expect a 400 for each of:**
     - `to` before `from`;
     - `granularity=week`;
     - `from=2025-01-01&to=2026-02-05&granularity=day`, which is 401 days (400 days is accepted);
     - 37 months by month;
     - a missing `to`.
   - **Expect a 404:** a location you're not linked to.

## 3. In production, after the deploy

Roy runs these against production in Scalar, signed in as himself, and pastes the answers.

1. **Hjemme, last week by day.** Compare one day with that day's prices, as in step 2.1 (**SC-003**).
2. **The holiday home (Norgespris), November 2026 by day.** `averageNorgesprisRatePerKwh` is about the Norgespris
   rate plus grid, taxes and VAT on every day, also after the cap was passed. It does not drop to spot (**SC-004**).
3. **Hjemme, 2026 by month.** 12 items, with the months before production's prices start shown as empty slots.

## 4. Speed (SC-002)

In production, time the year request, for example with the browser's network tab or
`curl -w '%{time_total}\n' -o /dev/null -H "Authorization: Bearer …" "<url>"`.

- **Expect**: a year by month in under 2 seconds, and a month by day in under 1 second.
- **Record**: the times in the tasks. If a year is slower, revisit caching (research R2).

## 5. Frontend handover

Once deployed, the frontend spec in `no.sanddata.ams.frontend` uses `contracts/endpoints.md` as it is. The tasks
end with a handover note in `specs/_backlog/`, as for earlier features.
