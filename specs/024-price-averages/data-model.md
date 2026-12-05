# Data Model: Average Prices per Day and per Month (spec 024)

Nothing is stored. There is no entity, no migration and no configuration. The endpoint reads existing data through
`CostCalculator`: spot prices, EURNOK rates, the rate book (national rates, VAT, grid tariffs) and the Norgespris
rates. Everything below is an in-memory or response type in `Features/ElectricityCost`.

## Query

`GetPriceAveragesQuery(Guid UserId, Guid LocationId, DateTime From, DateTime To, PriceGranularity Granularity)
: IQuery<Result<PriceAveragesResponse>>`, in `Queries/GetPriceAveragesQuery.cs`.

- `From` and `To` are Oslo dates (read with `CostTime.LocalDate`), already checked by the validator: both present,
  `To ≥ From`, within the limits.
- `PriceGranularity` is an enum `{ Day, Month }`, in the same file.

## Hour rate (internal)

`HourRate(DateTime HourStartUtc, decimal? SpotRatePerKwh, decimal? NorgesPrisRatePerKwh)`, one per UTC hour in the
range, in `Services/PriceAverages.cs`.

| Field | From |
|---|---|
| `SpotRatePerKwh` | `CalculateAsync(location, hour, 1m, 0m)`, taking the `Spot` model's `RatePerKwh` (research R1) |
| `NorgesPrisRatePerKwh` | The same call, taking the `NorgesPris` model's `RatePerKwh`. With `monthKwhBefore = 0` this is within the cap |

## Slot (internal)

`PriceSlot(DateOnly Start, DateTime StartUtc, DateTime EndUtc)`: an Oslo day or calendar month and its UTC bounds,
from `CostTime.LocalDayStartUtc` (research R3). `Hours = (EndUtc − StartUtc).TotalHours`.

## Aggregation rules (`PriceAverages.Aggregate`)

For each slot, over the hours with `StartUtc ≤ HourStartUtc < EndUtc`:

| Output | Rule |
|---|---|
| `RatedHours` | the count of hours with a `SpotRatePerKwh` |
| `AverageSpotRatePerKwh` | the sum ÷ `RatedHours`; null when 0 |
| `Lowest` / `Highest` | the first hour with the strictly lowest or highest `SpotRatePerKwh`, so ties go to the earliest; null when 0 |
| `Hours` | from the slot's UTC bounds (23, 24 or 25 for a day) |
| `AverageNorgesprisRatePerKwh` | over the rated hours (those with a `SpotRatePerKwh`) that also have a `NorgesPrisRatePerKwh`: their sum ÷ their count; null when there are none. An hour without a spot rate never counts, so an empty slot stays empty |

No rounding. Negative rates are averaged and ranked as they are.

## Response

In `Queries/GetPriceAveragesQuery.cs`, as JSON per `contracts/endpoints.md`:

```text
PriceAveragesResponse(DateOnly From, DateOnly To, string Granularity, string Zone, string PricingModel,
                      IReadOnlyList<PriceAverageItemResponse> Items)

PriceAverageItemResponse(DateOnly Start, decimal? AverageSpotRatePerKwh, PriceHourResponse? Lowest,
                         PriceHourResponse? Highest, int RatedHours, int Hours,
                         decimal? AverageNorgesprisRatePerKwh)

PriceHourResponse(DateTime HourStart, decimal RatePerKwh)
```

`Granularity` is written as `"day"` or `"month"`. `PricingModel` is `"NorgesPris"` or `"Spot"`, as in
`DayPricesResponse`.

## Request (endpoint)

`GetPriceAveragesRequest(Guid LocationId, DateTime? From = null, DateTime? To = null, string? Granularity = null)`,
in `Endpoints/GetPriceAveragesEndpoint.cs`. It is checked by `Validators/GetPriceAveragesValidator.cs` (research
R5), and mapped to the query by `Mappers/PriceAveragesMapper.cs`. The same mapper maps the aggregated slots to
`PriceAverageItemResponse`.
