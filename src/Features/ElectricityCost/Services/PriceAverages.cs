namespace Features.ElectricityCost.Services;

/// <summary>The spot-terms and Norgespris-terms rates of one hour, in NOK per kWh; null when it can't be priced.</summary>
public record HourRate(DateTime HourStartUtc, decimal? SpotRatePerKwh, decimal? NorgesPrisRatePerKwh);

/// <summary>An Oslo day or calendar month, with its bounds in UTC (end exclusive).</summary>
public record PriceSlot(DateOnly Start, DateTime StartUtc, DateTime EndUtc)
{
    /// <summary>The real number of hours: 23, 24 or 25 for a day.</summary>
    public int Hours => (int)(EndUtc - StartUtc).TotalHours;
}

/// <summary>The averages of one slot (spec 024, data-model.md "Aggregation rules").</summary>
public record PriceSlotAverage(
    PriceSlot Slot,
    decimal? AverageSpotRatePerKwh,
    HourRate? Lowest,
    HourRate? Highest,
    int RatedHours,
    decimal? AverageNorgesPrisRatePerKwh);

/// <summary>
/// Builds the Oslo day and month slots of a range and averages hourly rates into them (spec 024). Pure: no
/// repositories, no rounding. The rules are in data-model.md, "Aggregation rules".
/// </summary>
public static class PriceAverages
{
    /// <summary>One slot per Oslo calendar day from <paramref name="fromLocalDate"/> to <paramref name="toLocalDate"/>, both included.</summary>
    public static IReadOnlyList<PriceSlot> DaySlots(DateTime fromLocalDate, DateTime toLocalDate)
    {
        var slots = new List<PriceSlot>();
        for (DateTime day = fromLocalDate.Date; day <= toLocalDate.Date; day = day.AddDays(1))
        {
            slots.Add(Slot(day, day.AddDays(1)));
        }

        return slots;
    }

    /// <summary>
    /// One slot per Oslo calendar month from the month of <paramref name="fromLocalDate"/> to the month of
    /// <paramref name="toLocalDate"/>, each covering the whole month.
    /// </summary>
    public static IReadOnlyList<PriceSlot> MonthSlots(DateTime fromLocalDate, DateTime toLocalDate)
    {
        var slots = new List<PriceSlot>();
        var last = new DateTime(toLocalDate.Year, toLocalDate.Month, 1);
        for (var month = new DateTime(fromLocalDate.Year, fromLocalDate.Month, 1); month <= last; month = month.AddMonths(1))
        {
            slots.Add(Slot(month, month.AddMonths(1)));
        }

        return slots;
    }

    /// <summary>
    /// The averages of each slot, over the hours with <c>StartUtc ≤ hour &lt; EndUtc</c>; hours outside every slot are
    /// ignored. Plain averages, no rounding; ties for the cheapest and dearest hour go to the earliest.
    /// </summary>
    public static IReadOnlyList<PriceSlotAverage> Aggregate(IReadOnlyList<PriceSlot> slots, IReadOnlyList<HourRate> hours)
    {
        var ordered = hours.OrderBy(h => h.HourStartUtc).ToList();
        var result = new List<PriceSlotAverage>(slots.Count);
        foreach (PriceSlot slot in slots)
        {
            decimal spotSum = 0m;
            int rated = 0;
            HourRate? lowest = null;
            HourRate? highest = null;
            decimal norgesPrisSum = 0m;
            int norgesPrisHours = 0;

            foreach (HourRate hour in ordered.Where(h => h.HourStartUtc >= slot.StartUtc && h.HourStartUtc < slot.EndUtc))
            {
                if (hour.SpotRatePerKwh is not { } rate)
                {
                    continue;
                }

                spotSum += rate;
                rated++;

                // Over the same hours as the spot average (FR-007), so a slot without prices stays empty.
                if (hour.NorgesPrisRatePerKwh is { } norgesPris)
                {
                    norgesPrisSum += norgesPris;
                    norgesPrisHours++;
                }

                if (lowest is null || rate < lowest.SpotRatePerKwh)
                {
                    lowest = hour;
                }

                if (highest is null || rate > highest.SpotRatePerKwh)
                {
                    highest = hour;
                }
            }

            result.Add(new PriceSlotAverage(
                slot,
                rated == 0 ? null : spotSum / rated,
                lowest,
                highest,
                rated,
                norgesPrisHours == 0 ? null : norgesPrisSum / norgesPrisHours));
        }

        return result;
    }

    private static PriceSlot Slot(DateTime localStart, DateTime localEnd) => new(
        DateOnly.FromDateTime(localStart),
        CostTime.LocalDayStartUtc(localStart),
        CostTime.LocalDayStartUtc(localEnd));
}
