# Feature Specification: Grid Fees and Taxes in the Car's Cost

**Feature Branch**: `feature/027-car-cost-grid-fees`

**Created**: 2026-12-23

**Status**: Draft

**Input**: Roy, on the iPhone app's Car tab ("Cost this month"): the cost is only the electricity; it leaves out what the
grid owner and the state charge per kWh. User description: "The car's cost on the bill, when the car is not counted
with the house, should include the grid owner's per-kWh charges: the grid energy charge, the electricity tax and the
Enova fee, with VAT, on top of the Norgespris energy price. We do not know the tariff peak, so the capacity charge is
left out. Say in text what is added and what is not."

Spec 019 priced a car on its own agreement at the Norgespris price including VAT, energy only (its FR-005 kept the rule
in one place so that this change could be made later). Roy decided on 2026-12-23:

- **Added**: the location's grid energy charge (the day or night rate of the tariff in effect in the hour), the
  electricity tax and the Enova fee, with VAT, on top of the Norgespris energy price.
- **Not added**: the capacity charge (its step depends on the month's peak, which is not known for the car), the fixed
  monthly fees, and the supplier markup (the garages' agreement is separate from the house's supplier).
- The apps **say in text what is included and what is not**, and the **web app's Car page shows the cost too**, like
  the iPhone app's Car tab (spec 019 had kept it on the bill only; the web app's own spec follows this one).
- Confirmed by Roy on 2026-12-23: "grid owner taxes" means the electricity tax and the Enova fee, on top of the grid
  energy charge.

## User Scenarios & Testing _(mandatory)_

### User Story 1 - The car's cost includes the grid owner's per-kWh charges (Priority: P1)

For a location whose car is on its own agreement, the bill's car cost is each charged hour's kWh × the price of a kWh
in that hour: the Norgespris energy price, the grid energy charge, the electricity tax and the Enova fee, all with VAT.

**Why this priority**: It is Hjemme's case today (the garages' agreement), and it is the figure Roy asked for.

**Independent Test**: With Hjemme's setting off, read the current month's bill. The car's cost equals the sum over its
hours of the hour's car kWh × (Norgespris rate + grid energy charge + electricity tax + Enova fee) × (1 + VAT), within
0,01 kr, and is higher than before this spec by the grid and tax part.

**Acceptance Scenarios**:

1. **Given** the setting off and car kWh in the month, **When** the bill is read, **Then** the car's cost is the sum
   over its hours of the hour's kWh × (Norgespris rate in effect + grid energy charge in effect + electricity tax +
   Enova fee) × (1 + VAT rate).
2. **Given** a grid tariff with a day and a night rate, **When** the car charged at night, **Then** that hour uses the
   night rate, as the house's hours do.
3. **Given** a location that is exempt from the electricity tax or from VAT, **When** the bill is read, **Then** the
   exempt part is left out as it is for the house; the Enova fee applies everywhere.
4. **Given** a supplier markup on the location, **When** the bill is read, **Then** the markup is **not** in the car's
   cost, and neither are the capacity charge and the monthly fees.
5. **Given** an hour where the location has no grid tariff or no grid rate in effect, or where the Norgespris rate, a
   tax rate or the VAT is missing, **When** the bill is read, **Then** the car's cost is null ("not priced"), never a
   cost without the grid part.
6. **Given** the location's own pricing model and whether it is over its own limit, **When** the bill is read,
   **Then** neither changes the car's cost: the car is not on the house's agreement.

---

### User Story 2 - The bill says which rule priced the car (Priority: P1)

The car part names the rule that priced it with a **new value**, so an app can tell that the cost now includes the
grid owner's charges, and can say in text what is in it and what is not. The old value keeps its meaning; it is no
longer sent for a car on its own agreement.

**Why this priority**: Without it an app cannot say what the number is made of, and an app built before this change
would show "at the Norgespris price" next to a figure that is more than that.

**Independent Test**: Read the bill with the setting off and with it on. The car part names the new rule in the first
case and `HousePrice` in the second.

**Acceptance Scenarios**:

1. **Given** the setting off, **When** the bill is read, **Then** the car part's rule is the new value.
2. **Given** the setting on, **When** the bill is read, **Then** the rule is `HousePrice`, as before.
3. **Given** an app that does not know the new value, **When** it reads the bill, **Then** it still reads the cost and
   every other field as before; at worst it shows no rule text.

---

### User Story 3 - The apps say what is included (Priority: P1)

Next to the car's cost the app says, in plain words, what is added and what is not. For a car on its own agreement:
included are the Norgespris price, the grid energy charge, the electricity tax, the Enova fee and VAT; not included are
the capacity charge, the fixed monthly fees and the supplier markup. For a car counted with the house: the house's
price per kWh (energy, markup, grid energy charge, taxes and VAT); the capacity charge and the fixed fees are not in
the car's cost.

**Why this priority**: Roy asked for it: the number is only useful when its limits are known.

**Independent Test**: Open the Car tab (iPhone app, a separate change) and the bill's car note for each setting; the
text lists what is and is not included.

**Acceptance Scenarios**:

1. **Given** the new rule, **When** the app shows the cost, **Then** its text lists what is included and what is not,
   as above.
2. **Given** `HousePrice`, **When** the app shows the cost, **Then** its text says the capacity charge and the fixed
   fees are not in the car's cost.
3. **Given** a rule value the app does not know, **When** it shows the cost, **Then** it shows the cost without
   claiming what is in it.

This story is the apps' work (the iPhone app, `no.sanddata.ams.ios`, and the web app's Car page,
`no.sanddata.ams.frontend`, which gains a cost row); this repository supplies the rule value and the figures.

---

### Edge Cases

- **No charging in the month**: the car part stays null, as in spec 016; no zero cost is invented.
- **A past month**: the same rules, with the rates and the grid tariff in effect in each hour. The setting is read as
  it is when the bill is read, as in spec 019.
- **Estimated car kWh** (spec 016's `estimated`): priced the same way; the part still says the kWh are estimated.
- **Grid rate set only for part of the month**: the hours without a rate make the whole cost null, not a lower figure.
- **The house's own bill, lines and totals**: unchanged; the car's cost adds to no sum.
- **The Excel invoice** (spec 026): its separate car line shows this cost, so it rises by the same amount for a car on
  its own agreement.
- **Negative energy prices**: not applicable on the Norgespris rate; the rate is never negative.

## Requirements _(mandatory)_

### Functional Requirements

- **FR-001**: With the location's "count the car with the house" setting off, each charged hour MUST be priced at the
  Norgespris rate in effect + the grid energy charge in effect (day or night) + the electricity tax + the Enova fee,
  all × (1 + VAT rate), exactly as the one price formula combines them for a house kWh, but without the supplier
  markup.
- **FR-002**: The electricity tax and the VAT MUST be left out for a location that is exempt from them, as for the
  house; the Enova fee MUST always be added.
- **FR-003**: The cost MUST be null when any part of any hour's price is missing (Norgespris rate, grid tariff or its
  rate, electricity tax, Enova fee or VAT). It MUST NOT be worked out without the missing part.
- **FR-004**: The capacity charge, the monthly fixed fees and the supplier markup MUST NOT be part of the car's cost,
  with either setting.
- **FR-005**: The bill's car part MUST name the rule with a new value for a car on its own agreement. `HousePrice`
  keeps its meaning; the old value `NorgesPrisPrice` MUST NOT be sent for a priced car any more.
- **FR-006**: With the setting on, the car's cost MUST be unchanged by this spec.
- **FR-007**: The cost MUST NOT be added to any bill line, part or total and MUST NOT be projected (spec 019 FR-006).
- **FR-008**: No existing field MAY change meaning; the new value is an addition to the rule's values. Access follows
  the bill's existing rules.
- **FR-009**: The rule for a car on its own agreement MUST stay in one place, so that a later change to the garages'
  agreement touches nothing else.
- **FR-010**: The apps MUST state in text what the car's cost includes and what it does not (user story 3); the API
  contract documents the same, so the text matches the figure.

### Key Entities

- **Car charging cost** (spec 019): on the bill's car part: the cost so far in NOK including VAT, and the rule that
  priced it. The rule gains one value; nothing new is stored.

## Success Criteria _(mandatory)_

### Measurable Outcomes

- **SC-001**: With the setting off, the car's cost equals Σ (hour's car kWh × (Norgespris rate + grid energy charge +
  electricity tax + Enova fee) × (1 + VAT)) within 0,01 kr for the current and the previous month at Hjemme.
- **SC-002**: For the same month and car kWh, the new cost is higher than the old (energy-only) cost by exactly
  Σ (kWh × (grid energy charge + electricity tax + Enova fee) × (1 + VAT)), within 0,01 kr.
- **SC-003**: With the setting on, the cost is identical to before this spec, to the øre.
- **SC-004**: The bill's lines and total are unchanged by this spec, to the øre, for every month.
- **SC-005**: The Car tab and the bill's car note list what is and is not included, without a person having to read
  this spec to know.
- **SC-006**: The bill is answered no slower than today at the 95th percentile (within 10 %).

## Assumptions

- The garages' meter is read by the same grid owner and on the same tariff as the location's, so the location's grid
  tariff is the right one for the car's hours. If the garages turn out to be on another tariff, a later spec changes
  the rule (FR-009).
- The supplier markup is left out because the garages' agreement is separate from the house's supplier; the markup field
  on the location is the house's.
- The capacity charge is left out because its step depends on the month's highest hours, which are not known for the
  car; the monthly fixed fees are the house's and do not grow per kWh.
- "Grid owner taxes" means the electricity tax and the Enova fee, which the grid owner collects on the grid bill, with
  VAT; the price formula already keeps them together with the grid energy charge.
- Apps treat an unknown rule value as "no rule text".
- The iPhone app's text and the web app's Car page cost row are separate changes, after this one is deployed.
- The new rule value is `NorgesPrisWithGrid`.
