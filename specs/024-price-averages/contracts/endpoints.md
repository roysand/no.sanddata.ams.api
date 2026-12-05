# Contract: `GET /api/electricity-cost/price-averages`

Average prices for a location over a range of Oslo days or calendar months, in one request (spec 024). The frontend
uses it for the price tile's Week and Month views (`day`) and its Year view (`month`). The Day view keeps using
`GET /api/electricity-cost/prices`.

## Request

| | |
|---|---|
| Method and path | `GET /api/electricity-cost/price-averages` |
| Auth | JWT (`Authorization: Bearer …`), any signed-in user |
| Tag | `ElectricityCost` |

| Query parameter | Required | Example | Meaning |
|---|---|---|---|
| `locationId` | yes | `3f2c…` | The location |
| `from` | yes | `2026-01-01` | First Oslo date, included |
| `to` | yes | `2026-12-31` | Last Oslo date, included |
| `granularity` | yes | `month` | `day` or `month`, any case |

Example: `GET /api/electricity-cost/price-averages?locationId=…&from=2026-01-01&to=2026-12-31&granularity=month`

## Response `200 OK`

```json
{
  "from": "2026-01-01",
  "to": "2026-12-31",
  "granularity": "month",
  "zone": "NO1",
  "pricingModel": "Spot",
  "items": [
    {
      "start": "2026-01-01",
      "averageSpotRatePerKwh": 1.2341,
      "lowest":  { "hourStart": "2026-01-14T02:00:00Z", "ratePerKwh": 0.5120 },
      "highest": { "hourStart": "2026-01-20T16:00:00Z", "ratePerKwh": 3.8713 },
      "ratedHours": 744,
      "hours": 744,
      "averageNorgesprisRatePerKwh": 0.9210
    },
    {
      "start": "2026-12-01",
      "averageSpotRatePerKwh": null,
      "lowest": null,
      "highest": null,
      "ratedHours": 0,
      "hours": 744,
      "averageNorgesprisRatePerKwh": null
    }
  ]
}
```

### Fields

| Field | Type | Meaning |
|---|---|---|
| `from`, `to` | date | The range asked for, echoed. |
| `granularity` | `"day"` \| `"month"` | As asked, lower case. |
| `zone` | string | The location's price zone. |
| `pricingModel` | `"NorgesPris"` \| `"Spot"` | The location's enrolled model. |
| `items` | array | One per Oslo day (`day`) or calendar month (`month`), in order, with no gaps. |
| `items[].start` | date | First Oslo date of the day or month. With `month`, always the 1st, even if `from` isn't. |
| `items[].averageSpotRatePerKwh` | number \| null | Plain average of the rated hours' spot-terms rate, in NOK per kWh: spot energy + markup + grid charge + taxes + VAT, with the location's exemptions. Each hour's figure is the same as `SpotRatePerKwh` in the day prices. Null when `ratedHours` is 0. |
| `items[].lowest`, `items[].highest` | object \| null | The cheapest and dearest rated hour (`hourStart` in UTC, `ratePerKwh` its spot-terms rate). Ties go to the earliest hour. Null when `ratedHours` is 0. |
| `items[].ratedHours` | integer | Hours in the slot that have a spot-terms rate. |
| `items[].hours` | integer | Real hours in the slot in Oslo time: 23, 24 or 25 for a day, and the month's real count for a month. When `ratedHours < hours`, the average is partial. |
| `items[].averageNorgesprisRatePerKwh` | number \| null | Plain average of the Norgespris-terms rate over the same rated hours (those with a spot-terms rate and a Norgespris-terms rate): the rate **within the cap**, on the same terms as the spot-terms rate. It is the same for Norgespris and spot locations, and doesn't depend on consumption or the cap. Null when `ratedHours` is 0, or no rated hour has one. |

Amounts aren't rounded; round for display.

## Errors

| Status | When | Body |
|---|---|---|
| `400` | `from` or `to` missing (`Validation.Required`), `to` before `from` (`Validation.InvalidRange`), granularity not `day` or `month` (`Validation.InvalidGranularity`), more than 400 days with `day` or more than 36 months with `month` (`Validation.RangeTooLong`) | FastEndpoints' validation body (`statusCode`, `message`, `errors`), with a message naming the broken rule; the codes are the validator's |
| `401` | No or invalid token | — |
| `404` | The user isn't linked to the location, or it's inactive or doesn't exist (`Location.NotFound`) | As for the day prices |

## Unchanged

`GET /api/electricity-cost/prices` (day prices) and every other cost endpoint are unchanged.
