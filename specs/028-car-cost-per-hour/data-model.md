# Data Model: The Car's Cost per Hour and per Day

Nothing is stored. `cost` is derived from the car's kWh, the setting and the rates.

## Records (all additive)

| Record                 | New member       | Meaning                                                                          |
| ---------------------- | ---------------- | -------------------------------------------------------------------------------- |
| `EvChargerHour`        | `decimal? Cost`  | the hour's car cost, NOK incl. VAT, not rounded; null when it cannot be priced   |
| `EvChargerTotal`       | `decimal? Cost`  | the sum of the parts' costs; null when any part's is null                        |
| `EvChargerHourResponse`| `decimal? Cost`  | JSON `cost` on an hour of the hourly and the current-hour figures                |
| `EvChargerDayResponse` | `decimal? Cost`  | JSON `cost` on a day of the daily figures                                        |

`EvChargerBillResponse.Cost` and `PricedAt` keep their meaning; `Cost` now equals the total of the parts so far.

## Rules

- Setting off: `cost = kwh × (Norgespris rate + grid energy charge + electricity tax + Enova fee) × (1 + VAT)`.
- Setting on: `cost = CostCalculator.Calculate(kwh, running kWh before the car)`, the running kWh being the month's house
  and car kWh before this hour plus the house's kWh of this hour.
- Null when any part of the price is missing (never a cost without that part).
