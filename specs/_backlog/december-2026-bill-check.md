# Backlog: Check the December 2026 bill against the invoice in production

Status: waiting for the December invoices (early January 2027). Replaces the July 2026 check (written 2026-11-19),
which can't be done: see "Why not July". It is the last open part of spec 010: task T040 in
`specs/010-monthly-bill-estimate/tasks.md`. Remove this note, and mark T040 done, when the check is done.

## Why

The bill endpoint is proven on synthetic data (a unit test that rebuilds the July invoice, and a check on a scratch
copy of the local database, T038). It has not yet been compared with a real invoice on real readings.

## Why not July

The July 2026 Fjordkraft/Elvia invoice for the holiday home (673,55 kr, lines in
`specs/010-monthly-bill-estimate/spec.md`, "Reference data for the tests") was the planned reference. On 2026-12-03
the earliest reading in production's `Measurement` was **10 Nov 2026**, and the holiday home (Hytta – Sjusjøen) had
readings only from **28 Nov 2026**. There are no July readings to bill, so the check would only test the fixed lines.
The July invoice stays useful as the reference for the unit test.

## Which month

**December 2026** is the first month that can have readings for every hour at both locations: Hjemme from 10 Nov
(with a gap on 11 Nov) and the holiday home from 28 Nov. Check both if both invoices arrive; the holiday home matters
most, because it has Norgespris with the holiday-home cap and the supplier terms spec 010 was built for.

November is only partly usable: Hjemme is missing 1–10 Nov and 17 hours on 11 Nov, and the holiday home 1–27 Nov.
When Hjemme's November invoice arrives, the hours we have can still be compared line by line (kWh and price per hour),
but not the total.

## Steps

1. **Compare kWh with Elhub first.** Download each location's hourly values for December from Elhub (Måleverdier, CSV)
   and compare them with production's hourly figures, as was done for Hjemme in November (see
   `specs/002-electricity-cost-tracking/research.md`, "Checked against Elhub"). This separates missing readings from
   pricing errors before the money is compared. List any hours with no or few readings (fewer than about 1,400 at one
   reading every 2.5 s).
2. **Set the supplier terms in production** from the December invoice (Admin,
   `PUT /api/admin/location-pricing/{locationId}`, or the Admin pricing page): `supplierMonthlyFee` and
   `supplierMarkupPerKwh`, both excluding VAT, the markup with at most 4 decimals. In July they were 27.20 (34,00 kr
   incl. VAT) and 0.0319 (3,99 øre incl. VAT); check whether they have changed. `GET /api/admin/location-pricing`
   should then show the location with `isComplete: true`.
3. **Confirm the rest of December's data is in production** (read-only): spot prices for the zone and EURNOK rates
   for every day, Elvia's grid rates and capacity steps valid in December, the Norgespris rate and the holiday-home
   cap (1,000 kWh). Note what is missing; a gap explains a difference rather than blocking the check.
4. **Compare** `GET /api/electricity-cost/bill?locationId={id}&month=2026-12` with the invoice, line by line, as in
   `specs/010-monthly-bill-estimate/quickstart.md` step 6, with the same tolerances as were set for July:

   | Check | Tolerance |
   |---|---|
   | `total.amount` | ± 0,10 kr |
   | Fee, markup, grid day and night, capacity, electricity tax, Enova fee lines | ± 0,02 kr each |
   | `SpotEnergy`, `NorgesPrisCredit`, Strøm and Nettleie subtotals | ± 1,00 kr each |
   | `SpotEnergy + NorgesPrisCredit` | ± 0,02 kr |
   | Quantities `GridEnergyDay` / `GridEnergyNight` | 0,01 kWh |

   `hours.withReadings` should be 744. A gap in the kWh quantities points at missing readings (step 1); a gap in the
   spot lines only, at a different spot source or exchange rate (on Norgespris below the cap the total does not
   depend on spot).
5. **Record the result** in T040 of `specs/010-monthly-bill-estimate/tasks.md` and in
   `specs/010-monthly-bill-estimate/checklists/requirements.md`. SC-001 in `specs/010-monthly-bill-estimate/spec.md`
   still names July 2026; reword it to the month actually checked. Then remove this note.

## Access

Production needs an Admin sign-in for steps 2 and 4, and the database is reachable only through an SSH tunnel
(`DockerDeployment.md`, section 6 "Looking into the production database") or `docker exec` on the server. When this
is picked up, decide first who runs which step: Roy in Scalar with Claude comparing the pasted JSON, or Claude with a
short-lived token (and the tunnel for step 3). For step 1, Roy exports the hourly figures on the server, as on
2026-12-03 (one row per location and Oslo hour, with the kWh and the number of readings).
