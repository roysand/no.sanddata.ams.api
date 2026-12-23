# Feature Specification: The Car's Cost per Hour and per Day

**Feature Branch**: `feature/028-car-cost-per-hour`

**Created**: 2026-12-23

**Status**: Draft

**Input**: Roy, on the web Car page (frontend spec 024): "In the heater and Now pages I can choose to show the kWh used or
the price. Can this be done on the Car page too?" The usage chart's kr unit reads a cost per hour and per day from the
hourly and daily figures. The car's part of those figures carries kWh only, because spec 019 put the car's cost on the
monthly bill only (its decision: "not on the hourly or the daily figures"). User description: "Give the car's part of
the hourly and daily figures a cost, priced by the same rules as the bill's car cost (specs 019 and 027), so the Car
chart can switch between kWh and kr."

Roy decided on 2026-12-23: the Car page's chart gets the same kWh / kr choice as the other pages, and the separate
"Cost this month" row is dropped in favour of it (the clients are separate specs: frontend 024 is reworked, the iPhone
app follows). This spec is the API's part: the figures the chart needs.

## User Scenarios & Testing _(mandatory)_

### User Story 1 - Each hour's charging has a cost (Priority: P1)

For a location with a car charger, every hour in the hourly figures that has charging also says what that hour's car kWh
cost, in kroner including VAT. The price is the one the bill uses for the car (spec 019, with spec 027's grid and
taxes): on its own agreement the Norgespris rate plus the grid energy charge, the electricity tax and the Enova fee, with
VAT; counted with the house, the house's price per kWh in that hour, with the car's kWh after the house's in the hour and
past the Norgespris limit on spot terms.

**Why this priority**: The chart's kr view for a day, and for any period built from hours, needs it.

**Independent Test**: For an hour with 4 kWh of charging at Hjemme (setting off), the hourly figures give a car cost equal
to 4 × (Norgespris rate + grid energy charge + electricity tax + Enova fee) × (1 + VAT), within 0,01 kr.

**Acceptance Scenarios**:

1. **Given** the setting off and charging in an hour, **When** the hourly figures are read, **Then** the hour's car part
   has a cost equal to its kWh × the price of a kWh in that hour as the bill prices the car (spec 027).
2. **Given** the setting on, **When** the hourly figures are read, **Then** the cost is the car's kWh priced as house
   kWh used after the house's kWh of the hour, with the month's running kWh of house and car before it (spec 019, US2).
3. **Given** an hour that cannot be priced (a missing Norgespris rate, grid rate, tax or VAT, or with the setting on a
   missing spot price or exchange rate), **When** the hourly figures are read, **Then** the car part's cost is null,
   never zero and never a figure without the grid part.
4. **Given** an hour with no charging, **When** the hourly figures are read, **Then** the hour has no car part, as today.
5. **Given** the house's own cost fields, **When** the hourly figures are read, **Then** they, the total kWh and every
   other field are unchanged.

---

### User Story 2 - Each day's charging has a cost (Priority: P1)

In the daily figures a day with charging gives the sum of its hours' car costs, including the hours with charging but no
house reading (counted in `hoursWithoutMeterReading`), which the hourly list has no item for. If any of the day's hours
cannot be priced, the day's cost is null: a partial sum would understate it.

**Why this priority**: The week, month and year views of the chart are built from the daily figures.

**Independent Test**: For a day with three charging hours, one of them without a house reading, the day's car cost is the
sum of the three hours' costs; with one hour unpriceable it is null.

**Acceptance Scenarios**:

1. **Given** a day with charging in several hours, **When** the daily figures are read, **Then** the day's car cost is
   the sum of the hours' car costs.
2. **Given** charging in an hour with no house reading, **When** the daily figures are read, **Then** that hour is in
   the day's cost, priced as any other hour.
3. **Given** one unpriceable hour in the day, **When** the daily figures are read, **Then** the day's cost is null.
4. **Given** a day without charging, **When** the daily figures are read, **Then** it has no car part, as today.

---

### User Story 3 - The figures agree with the bill (Priority: P1)

The car's cost over a month is the same figure whether it is read from the bill or added up from the daily figures. So
the chart in kr and the bill's car cost can never disagree.

**Why this priority**: Roy checks the car's cost against the invoice; two figures for the same month would be wrong.

**Independent Test**: For one month at Hjemme, with the setting off and with it on, the sum of the daily car costs equals
the bill's car cost within 0,01 kr (for the same hours: the bill stops at the last full hour).

**Acceptance Scenarios**:

1. **Given** a month, **When** the daily car costs are added, **Then** the sum equals the bill's `evCharger.cost` for the
   same hours, to the øre, with the setting off and on.
2. **Given** an hour that is unpriceable, **When** the bill and the daily figures are read, **Then** both are null for
   it.

---

### User Story 4 - The current hour has it too (Priority: P2)

The current-hour figures carry the same car part as an hour in the hourly figures, so it has the same cost. (The Now
page does not show the car's cost today; this keeps one meaning for the car part wherever it appears.)

**Acceptance Scenarios**:

1. **Given** a session that ended in the running hour, **When** the current-hour figures are read, **Then** the car
   part has a cost for the hour so far, priced as in US1.

---

### Edge Cases

- **A past month**: priced with the rates and the grid tariff in effect in each hour, and the setting as it is when read
  (spec 019).
- **Estimated car kWh** (`estimated`): priced the same way; the part still says the kWh are estimated.
- **The Norgespris limit with the setting on**: an hour's cost depends on the month's running kWh before it, so an hour
  has the same cost whatever range it is read in (the range starts the running count at the month's start, as the house's
  hours do).
- **A range across months**: the running count starts again in the new month.
- **A day with no house reading at all** has no daily item (as for the car's kWh since spec 016), so its charging is in
  the bill but in no daily figure. The meter reads every hour in practice; FR-006 compares the days that have an item.
- **No charger**: no car part, as today.
- **Access**: the same as the figures it is part of (owner, viewers, Admin; others get 404).

## Requirements _(mandatory)_

### Functional Requirements

- **FR-001**: The car part of an hour in the hourly figures MUST carry `cost`: NOK including VAT, not rounded, or null
  when the hour cannot be priced.
- **FR-002**: The car part of a day in the daily figures MUST carry `cost`: the sum of the day's charging hours' costs,
  including hours without a house reading, or null when any of them cannot be priced.
- **FR-003**: The car part of the current-hour figures MUST carry `cost` as in FR-001, for the hour so far.
- **FR-004**: The price MUST be the one the bill uses for the car (spec 019, spec 027): with the setting off the
  Norgespris rate plus the grid energy charge, the electricity tax and the Enova fee, with VAT, without the supplier
  markup, the capacity charge or the monthly fees; with the setting on the house's price per kWh as the cost
  calculation prices house kWh used after the house's kWh of the hour, with no capacity charge and no monthly fees.
- **FR-005**: A missing part of the price MUST make the cost null; it MUST NOT be worked out without that part.
- **FR-006**: Over any month, the sum of the daily car costs MUST equal the bill's car cost for the same hours, within
  0,01 kr, with either setting, for the days that have a daily item.
- **FR-007**: The cost MUST NOT be added to any cost, total or sum of the figures it is in, and MUST NOT change any
  existing field's value or meaning (additions only).
- **FR-008**: The rule for a car on its own agreement MUST stay in one place (spec 019 FR-005), shared by the bill and
  these figures, so they cannot drift apart.
- **FR-009**: Access follows the figures' existing rules; the hourly, daily and current-hour answers are no slower than
  today at the 95th percentile (within 10 %).

### Key Entities

- **Car charging cost** (specs 019, 027): now also on the car part of an hour, a day and the current hour: NOK including
  VAT or null. Derived from the car's kWh, the setting and the rates; nothing new is stored.

## Success Criteria _(mandatory)_

### Measurable Outcomes

- **SC-001**: For an hour at Hjemme with the setting off, the car cost equals kWh × (Norgespris rate + grid + taxes) ×
  (1 + VAT) within 0,01 kr.
- **SC-002**: For the current and the previous month at Hjemme, the sum of the daily car costs equals the bill's car
  cost for the same hours within 0,01 kr, with the setting off and on.
- **SC-003**: With the setting on and the house over its Norgespris limit, the car's hours past the limit are priced on
  spot terms, as on the bill.
- **SC-004**: Every existing field of the hourly, daily, current-hour and bill answers is unchanged to the øre.
- **SC-005**: The chart on the Car page can show a day, week, month and year in kr from these figures without any price
  worked out in the app.

## Assumptions

- The hourly and daily figures already carry the car part with `kwh`, `estimated`, `included` (and for a day
  `hoursWithoutMeterReading`); `cost` is added beside them, as the water heater's part carries its own `cost`.
- The rule value `pricedAt` stays on the bill only. A client that needs to say what the cost includes derives the rule
  from `included` (setting on is the house's price, off is Norgespris with grid and taxes), or reads the bill.
- The week, month and year views are built from the daily figures by the clients; no new endpoint is added.
- Prices for hours before spec 027 was deployed are the same as today's: the rule is the current one for all months,
  as the bill's already is.

## Out of Scope

- The web app's and the iPhone app's chart (frontend spec 024 is reworked; the iPhone app follows).
- Any change to the bill, its totals or the Excel invoice.
- A capacity charge, monthly fees or markup for the car.
