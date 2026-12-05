# Feature Specification: Average Prices per Day and per Month

**Feature Branch**: `feature/024-price-averages`

**Created**: 2026-12-05

**Status**: Draft

**Input**: User description: Average prices per day and per month, from the backlog note
`specs/_backlog/price-averages.md`, agreed with Roy on 2026-12-05. The frontend is waiting for it; this spec takes up
the note and replaces it.

The frontend's price tile ("Today's price by hour") now has Day, Week and Month views, with arrows to step back in
time. Week and Month show one bar per day, with the day's average price. Roy also wants a Year view, with one bar
per month. Today the API gives prices for one Oslo day per request, so the frontend asks for every day on its own: 7
requests for a week, up to 31 for a month, and a year would take 365. This feature adds one request that returns
the averages for a whole range: one item per Oslo day or calendar month.

Each item holds:
- the plain average of the hourly spot-terms rate (the same rate the day prices give per hour);
- the cheapest and the dearest hour;
- how many hours had a price, out of how many the slot has;
- the average Norgespris rate over the same hours.

Days and months without prices yet are returned as empty slots. Access is the same as for the day prices, and
ranges have a maximum length. The frontend's own change is a separate spec in `no.sanddata.ams.frontend`.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - The Week and Month views get the daily averages in one go (Priority: P1)

A user opens the price tile's Week or Month view and steps back through earlier weeks and months. Each view loads
with one request that gives one average per day, with the day's cheapest and dearest hour. The frontend no longer
makes one request per day.

**Why this priority**: the Week and Month views exist today and are slow and chatty. This makes them one request
each, and it's the base the Year view builds on.

**Independent Test**: ask for a week and for a calendar month by day, for a location the user may see. Compare each
day's average, cheapest and dearest hour with the day prices for the same day, worked out by hand from its hourly
spot-terms rates.

**Acceptance Scenarios**:

1. **Given** a location with prices for the whole of last week, **When** the user asks for those 7 days by day,
   **Then** the answer has 7 items in date order. Each item's average is the plain average of that day's hourly
   spot-terms rates, and its cheapest and dearest hours are the ones the day prices show for that day.
2. **Given** a calendar month by day, **When** the answer comes, **Then** it has one item per day of the month
   (28–31), each starting on its Oslo date.
3. **Given** today, with prices only up to the evening, **When** today is part of the range, **Then** today's item
   counts only the hours that have a price, and shows how many of its hours that is.
4. **Given** days later than the last known price, **When** they're part of the range, **Then** each has an item
   with no average, no cheapest or dearest hour and zero rated hours. They are not an error.

---

### User Story 2 - The Year view gets one average per month (Priority: P1)

A user opens the new Year view and steps back through years. One request gives one item per calendar month, with
the month's average, cheapest and dearest hour.

**Why this priority**: it's the view Roy asked for, and it can't be built at all with one request per day (365).

**Independent Test**: ask for a calendar year by month. Check one month's average against the plain average of all
its rated hours, and its cheapest and dearest hours against the whole month.

**Acceptance Scenarios**:

1. **Given** a year with prices for every hour, **When** the user asks for it by month, **Then** the answer has 12
   items, January to December. Each average is the plain average over all the month's rated hours, not the average
   of its daily averages.
2. **Given** a month with daylight-saving time, **When** its item is read, **Then** its hour count is the month's real
   number of hours (one less in March, one more in October).
3. **Given** a year in which prices start partway through, **When** it's asked for by month, **Then** the months
   before the first price are empty slots, and the first month with prices shows its partial count.

---

### User Story 3 - Earlier periods compare against the Norgespris rate that applied then (Priority: P2)

Week, Month and Year views draw a Norgespris line and say on how many days the price was below it. Today the frontend
can only get today's Norgespris rate, so earlier periods are compared with the wrong rate. Each item now carries the
average Norgespris rate over the same hours.

**Why this priority**: the averages are useful without it, but without it the comparison text is wrong for past
periods whenever the Norgespris rate or a tariff has changed.

**Independent Test**: pick a range that spans a change in the Norgespris rate or the grid tariff. Each item's
Norgespris average follows the rate that applied in its own hours.

**Acceptance Scenarios**:

1. **Given** any location, Norgespris or spot, **When** an item has rated hours, **Then** it has an average
   Norgespris rate over the same hours, on the same terms as the spot-terms rate (same grid charge, taxes, VAT and
   markup), so the two can be compared directly.
2. **Given** a Norgespris location that passed its monthly cap, **When** its items are read, **Then** the Norgespris
   average is still the Norgespris rate (what a kWh within the cap costs), not the spot rate the location paid
   above the cap.
3. **Given** the Norgespris rate or the grid tariff changed partway through a month, **When** that month's item is
   read, **Then** its Norgespris average reflects the rates of each of its hours.

---

### User Story 4 - Only what the user may see, and no overly long ranges (Priority: P1)

A user only gets averages for locations they may see, and a range that's too long or in the wrong order is refused
with a clear message.

**Why this priority**: access rules are not optional, and the limit protects the API from one request that covers
decades.

**Independent Test**: ask as a user without access to the location, with `to` before `from`, and with a range just
over each limit.

**Acceptance Scenarios**:

1. **Given** a location the user isn't linked to, or an inactive one, **When** they ask for its averages, **Then**
   they get "not found", the same as for the day prices.
2. **Given** `to` earlier than `from`, **When** the request is made, **Then** it's refused as invalid before anything
   is calculated.
3. **Given** a range longer than 400 days by day, or more than 36 months by month, **When** the request is made,
   **Then** it's refused as invalid, with a message that says the limit.
4. **Given** a granularity other than day or month, or a missing `from` or `to`, **When** the request is made,
   **Then** it's refused as invalid.

---

### Edge Cases

- **Daylight-saving days.** The last Sunday in March has 23 hours and the last Sunday in October 25. Their items have
  `hours` of 23 and 25, and the average is over the real hours.
- **A range by month that doesn't start on the 1st** (for example from 15 January). Each item covers its whole
  calendar month: every month the range touches, from `from`'s month to `to`'s. The answer echoes the `from` and
  `to` that were asked for.
- **Missing data for some hours** (a gap in spot prices, the exchange rate, the grid tariff or a national rate). Those
  hours aren't rated. They lower `ratedHours`, and are never counted as 0 in the average.
- **Missing data for the Norgespris rate only** (for example before the Norgespris rate was set). The spot-terms
  average is still given, and the Norgespris average is null if none of the slot's hours could be priced on
  Norgespris terms. If only some could, it's averaged over the hours that could.
- **Negative spot prices.** Hours with a negative spot price are averaged as they are. The cheapest hour can have a
  negative rate.
- **Equal cheapest or dearest hours.** When two hours share the lowest or highest rate, the earliest one is given.
- **A location that changes pricing model or settings** (Norgespris agreement, grid tariff, markup, exemptions).
  Averages are worked out with the location's settings as they are now, as the day prices do. Dated national rates
  and tariffs still follow each hour's date.
- **A range entirely in the future.** Every item is an empty slot. It isn't an error.
- **Today, still in progress.** Hours later today that already have a price count, as in the day prices; hours
  without a price yet don't.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The system MUST offer one request that, for a location, an Oslo date range (`from` and `to`, both
  included) and a granularity (`day` or `month`), returns the averages for the whole range in a single answer.
- **FR-002**: With `day`, the answer MUST have exactly one item per Oslo calendar day from `from` to `to`, in date
  order. With `month`, it MUST have exactly one item per Oslo calendar month from the month of `from` to the month
  of `to`, in order, each covering the whole month.
- **FR-003**: Each item MUST give the first Oslo date of its day or month.
- **FR-004**: Each item MUST give the plain average (not weighted by consumption) of the spot-terms rate per kWh of
  every hour in the slot that has one. The spot-terms rate is the same per-hour figure the day prices give: spot
  energy plus markup, grid charge, taxes and VAT, with the location's exemptions. Null when no hour has one.
- **FR-005**: Each item MUST give the cheapest and the dearest rated hour of the slot, with each hour's start in UTC
  and its spot-terms rate. When several hours share the rate, the earliest is given. Null when no hour is rated.
- **FR-006**: Each item MUST give how many of its hours have a spot-terms rate (`ratedHours`) and how many hours the
  slot really has in Oslo time (`hours`), including daylight-saving days and months.
- **FR-007**: Each item MUST give the plain average of the Norgespris-terms rate per kWh over the same hours: the
  Norgespris energy rate plus the same markup, grid charge, taxes and VAT as the spot-terms rate. This is the rate
  within the Norgespris cap, whatever the location's consumption, cap or pricing model. Null when no hour of the
  slot can be priced on Norgespris terms.
- **FR-008**: The figures MUST NOT depend on the location's consumption, readings, charging sessions or the
  Norgespris cap. The same request MUST give the same answer whatever was consumed.
- **FR-009**: The answer MUST also give the range asked for, the granularity, the location's price zone and its
  pricing model (Norgespris or Spot).
- **FR-010**: Slots without any price (before price data starts, or in the future) MUST still be returned, with null
  averages, null cheapest and dearest hours, and zero rated hours.
- **FR-011**: Only a user linked to the location, while the location is active, MAY get its averages. Anyone else
  MUST get "not found", exactly as for the day prices.
- **FR-012**: A request MUST be refused as invalid, before any calculation, when:
  - `from` or `to` is missing;
  - `to` is before `from`;
  - the granularity isn't `day` or `month`;
  - the range covers more than 400 days with `day`, or more than 36 calendar months with `month`.

  The message MUST say which rule was broken.
- **FR-013**: The rates MUST be exactly the rates the rest of the API uses for the same hour and location, so a day's
  item agrees with the day prices for that day to the last decimal.
- **FR-014**: The existing day prices request MUST keep working unchanged.
- **FR-015**: Each request MUST be logged like the other price and cost reads (who and which location), with no
  personal data beyond the ids already logged.

### Key Entities

- **Average slot**: one Oslo day or calendar month in the answer. It has:
  - its first date;
  - the average spot-terms rate;
  - the cheapest and dearest hour (start and rate);
  - the rated hours and real hours;
  - the average Norgespris-terms rate.
- **Spot-terms rate**: what a kWh costs in an hour on spot terms, all included. It is the existing per-hour figure
  of the day prices.
- **Norgespris-terms rate**: what a kWh within the Norgespris cap costs in an hour, on the same terms, all included.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A week, a month or a year of averages for a location comes back in **one** request, down from 7, up to
  31 and 365 one-day requests.
- **SC-002**: A full year by month comes back in under 2 seconds, and a month by day in under 1 second, with
  production's data and server.
- **SC-003**: For every day in a tested month, the day's average, cheapest and dearest hour and rated hours equal
  those worked out from the day prices for the same day, exactly.
- **SC-004**: For a Norgespris location that passed its cap in a tested month, every item's Norgespris average equals
  the Norgespris-terms rate worked out by hand, and is unaffected by the cap.
- **SC-005**: 100% of invalid requests (missing dates, wrong order, unknown granularity, too long a range) are
  refused before any calculation, and 100% of requests for a location the user can't see get "not found".
- **SC-006**: Daylight-saving days and months show their real hour counts (23, 25, and the months around them) in
  100% of tested cases.

## Assumptions

- **Which Norgespris rate.** The backlog note said to use the day handler's `Actual` (Norgespris location) or
  `Comparison` (spot location). Both of those switch to the spot rate once the location's month passes the
  Norgespris cap, so they depend on consumption. The note also wanted no consumption to be read (FR-008), and the
  frontend wants a line to compare spot against. This spec therefore uses the Norgespris-terms rate within the cap
  for every hour. For a location under its cap it is the same number the day handler gives. Roy confirmed this on
  2026-12-05.
- **Plain averages.** The averages are plain averages of hourly rates, as the note asked. They're used for comparing
  prices, not for working out what was paid; the cost endpoints and the monthly bill do that.
- **Current settings.** The location's current settings are used for every hour, the same as the day prices and cost
  endpoints do today. The location doesn't keep a history of its settings.
- **Both dates required.** Unlike the daily cost request, `from` and `to` are both required, because the views always
  know their range.
- **Rounding.** Amounts aren't rounded by the API, like the other cost endpoints. The frontend rounds for display.
- **Caching is optional.** Past days never change once their prices are in, so caching past ranges is allowed but not
  required. The plan decides.
- **Out of scope:**
  - the frontend's change (the Week, Month and Year views, using the new request, and the Norgespris line), which is
    a separate spec in `no.sanddata.ams.frontend`;
  - consumption-weighted averages;
  - a week granularity, since the frontend builds weeks from days;
  - other zones than the location's own.
