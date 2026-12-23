# Contract change: the car part gains `cost`

No endpoint is added or changed except for the new field. Other fields keep their value and meaning.

## `GET /api/electricity-cost/hourly` and `GET /api/electricity-cost/current`: `evCharger`

```json
"evCharger": { "kwh": 4.4, "estimated": false, "included": false, "cost": 4.30 }
```

## `GET /api/electricity-cost/daily`: `evCharger`

```json
"evCharger": { "kwh": 12.6, "estimated": false, "included": false, "hoursWithoutMeterReading": 1, "cost": 12.31 }
```

- **`cost`**: NOK including VAT, not rounded; the cost of the hour's (or day's) car kWh. For a day it includes the hours
  with charging but no house reading. **Null** when the hour, or any hour of the day, cannot be priced.
- **Price**: the same as the bill's `evCharger.cost` (specs 019 and 027): `included` false is the Norgespris rate plus
  the grid energy charge, the electricity tax and the Enova fee, with VAT; `included` true is the house's price per kWh.
  No supplier markup (off), no capacity charge and no monthly fees (either).
- **Added to no sum**: `consumptionKwh`, every cost and `totalKwh` are unchanged.
- **The bill**: `GET /api/electricity-cost/bill` → `evCharger.cost` equals the sum of the daily `cost` values for the same
  hours (within rounding).
- **A day with no house reading at all** has no daily item (as for the car's kWh since spec 016), so charging on such
  a day is in the bill's cost but in no daily `cost`.
