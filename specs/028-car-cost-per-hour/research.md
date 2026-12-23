# Research: The Car's Cost per Hour and per Day

## R1 — One per-hour price, shared

**Decision**: Move the car's price into a per-hour function in `EvChargerCost` (`PriceHourAsync`) and a walk over hours
(`PriceHoursAsync`). The bill, the hourly, the daily and the current-hour figures all use it.

**Why**: Spec 019 put the rule in `EvChargerCost` (one place for the setting-off rule, FR-005), but it priced the whole
month in one walk. The figures need the same price per hour; two implementations would drift (spec FR-008). The bill's
walk and the provider's running-kWh loop already follow the same order (house then car, running kWh restarting each
month), so one function covers both.

**Alternatives**: price in the mappers (no repositories there); price each endpoint's hours separately (three copies).

## R2 — The bill sums the parts

**Decision**: The bill's car cost becomes the sum of its hours' costs (null if any is null), not a separate pricing run.

**Why**: SC-002 and FR-006 (month's daily costs = the bill's cost) then hold by construction, and the bill saves its own
pricing pass. `pricedAt` is still chosen from the setting.

**Alternatives**: keep both and test that they agree (a second computation to keep in step, for no benefit).

## R3 — Where the cost lives in the model

**Decision**: `EvChargerHour` gets `decimal? Cost = null` (a defaulted last parameter) and `EvChargerTotal` gets `decimal?
Cost`; the responses get `decimal? Cost = null` last.

**Why**: Existing constructors and tests keep compiling; the water heater's part carries its `Cost` the same way (spec
012). `Sum` returns null for the total when any part's cost is null: a partial sum would understate it, as the day's
house cost already does (`CostMapper.SumCost`).

## R4 — The running kWh for car hours without a house reading

**Decision**: Such hours are priced in the same walk, in time order, with the house's kWh of that hour taken as 0.

**Why**: With the setting on the car counts toward the Norgespris limit and its price depends on the running kWh before
it. The bill already walked the union of house and car hours; the walk keeps that and returns each hour's cost.

## R5 — The setting-off price ignores the running kWh

**Decision**: `NorgesPrisPriceWithGridAsync` is the whole price; no limit, no model.

**Why**: Spec 019 US1 AC5 and spec 027: the car is not on the house's agreement.

## R6 — No `pricedAt` on the figures

**Decision**: Not added. A client derives the rule from `included` (on: the house's price; off: Norgespris with grid and
taxes) or reads the bill.

**Why**: Keeps the part small; the rule is a function of the setting the part already carries. If a rule is ever added
beyond those two, `pricedAt` can be added then.
