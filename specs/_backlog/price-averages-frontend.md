# Backlog: average prices for the Week, Month and Year views (frontend)

Status: the API side is built (spec `specs/024-price-averages`) and not yet deployed. Update this line when it is.
Remove this note once the frontend's spec has taken it up.

This note is the handover for the price tile's Week, Month and Year views in `no.sanddata.ams.frontend`. Until now
they had to fetch the day prices one day at a time, and they compared every period with today's Norgespris rate. One
request now gives the whole period, with the Norgespris rate that applied in each day or month.

## For the frontend

Full shape, fields and errors:
[`specs/024-price-averages/contracts/endpoints.md`](../024-price-averages/contracts/endpoints.md).

- **The request:** `GET /api/electricity-cost/price-averages?locationId=…&from=…&to=…&granularity=…`, JWT only.
  `from` and `to` are Oslo dates, both included.
- **Which granularity:**
  - the Week and Month views use `day`, giving one item per Oslo day;
  - the Year view uses `month`, giving one item per calendar month. A month item always covers the whole month,
    even if `from` is mid-month.
  - The **Day view** keeps using `GET /api/electricity-cost/prices`. Nothing changes there.
- **What an item gives:**
  - `averageSpotRatePerKwh`: the plain average of the hourly spot-terms rate, all included. Each hour's figure is
    the day prices' `spotRatePerKwh`, so a day's average matches the Day view.
  - `lowest` and `highest`: the cheapest and dearest hour (`hourStart` in UTC, so show it in Oslo time).
  - `ratedHours` and `hours`: when `ratedHours < hours`, the slot is partial, for example today, or a month the data
    starts partway into. Say so, for example "average of 14 of 24 hours".
  - `averageNorgesprisRatePerKwh`: the Norgespris rate within the cap over the same hours. **Use it for the Norgespris
    line instead of today's rate**, and to count the days the price was below it. It's the same for spot and
    Norgespris locations, and doesn't depend on consumption or the cap.
- **Empty slots:** days or months without prices (the future, or before the data starts) come back with
  `ratedHours: 0` and nulls. Draw them as gaps, not as zero.
- **Amounts aren't rounded.** Round for display.
- **Limits:** at most 400 days by day, and 36 months by month. Beyond that, or with a missing date, `to` before
  `from`, or another granularity, the answer is 400. A location the user can't see is 404, as for the day prices.
- **Model and zone:** `pricingModel` (`NorgesPris` or `Spot`) and `zone` are in the answer, as in the day prices.

## Not covered by the API

- Averages weighted by consumption (what the user paid on average). This is the market's average, not the bill's.
- Week or year granularity: the frontend groups days or months itself if it needs to.
