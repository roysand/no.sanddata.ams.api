# Contract change: `GET /api/electricity-cost/bill`, the car part's rule

Only the **value of `evCharger.pricedAt`** and the **meaning of `cost`** for a car on its own agreement change. No field
is added, removed or renamed. Spec 019's contract applies for everything else.

- **`pricedAt`: `NorgesPrisWithGrid`** (new) when `included` is false. It replaces `NorgesPrisPrice`, which is no
  longer sent. Each hour's kWh × (the Norgespris rate in effect + the grid energy charge in effect, day or night + the
  electricity tax + the Enova fee) × (1 + VAT). No VAT for an exempt location, no electricity tax for an exempt one.
  **Not in it:** the capacity charge, the monthly fixed fees and the supplier markup.
- **`pricedAt`: `HousePrice`** (unchanged) when `included` is true: the house's price per kWh; no capacity charge and no
  monthly fees.
- **`cost`** is null when any part of any hour's price is missing, the grid rate included. The other fields are still
  set.
- An app that does not know `NorgesPrisWithGrid` reads the cost as before and shows no rule text.

```json
"evCharger": { "kwh": 212.7, "estimated": false, "included": false, "hoursWithoutMeterReading": 0,
  "firstHour": "2026-11-01T06:00:00Z", "lastHour": "2026-11-20T21:00:00Z", "cost": 150.20,
  "pricedAt": "NorgesPrisWithGrid" }
```

> **Since spec 028** the hourly, daily and current-hour figures carry the same price per hour as `evCharger.cost` (see
> `specs/028-car-cost-per-hour/contracts/endpoints.md`).
