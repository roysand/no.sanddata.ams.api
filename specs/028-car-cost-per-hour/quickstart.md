# Quickstart: checking the car's cost per hour and day

**Automated**: `dotnet build`, `dotnet test`, `dotnet format --verify-no-changes` pass (the new tests in
`EvChargerCostTests` and `EvChargerCostBillTests`).

**By hand** (local API with seeded charging, setting off, a grid tariff set):

1. `GET /api/electricity-cost/hourly?locationId=…&from=…&to=…`: an hour with charging has `evCharger.cost`; compare with
   `kwh × (Norgespris rate + grid + tax + Enova) × 1.25`.
2. `GET /api/electricity-cost/daily?…` over the month: add the days' `evCharger.cost`; it equals `GET …/bill`'s
   `evCharger.cost` for the same month to within 0,01 kr (the bill stops at the last full hour).
3. Switch the setting on (`PUT /api/locations/{id}/ev-charger/include`) and repeat 1 and 2: the figures follow the
   house's price per kWh; the sum still equals the bill's.
4. Remove the grid tariff from the location: the cost of every hour, day and the bill is null.
5. Remove the seed afterwards.
