using Features.ElectricityCost.Services;

namespace Features.Tests.ElectricityCost;

/// <summary>The pure slot and averaging rules of spec 024 (data-model.md, "Aggregation rules").</summary>
public class PriceAveragesTests
{
    private static DateTime Utc(int y, int m, int d, int h) => new(y, m, d, h, 0, 0, DateTimeKind.Utc);

    private static DateTime Date(string date) => DateTime.Parse(date);

    // 2026-10-01 is a summer-time day: Oslo is UTC+2, so the day runs 2026-09-30 22:00Z to 2026-10-01 22:00Z.
    private static readonly PriceSlot Oct1 =
        new(new DateOnly(2026, 10, 1), Utc(2026, 9, 30, 22), Utc(2026, 10, 1, 22));

    private static IEnumerable<HourRate> HoursOf(PriceSlot slot, Func<int, decimal?> spot, Func<int, decimal?>? np = null)
    {
        int i = 0;
        for (DateTime h = slot.StartUtc; h < slot.EndUtc; h = h.AddHours(1), i++)
        {
            yield return new HourRate(h, spot(i), np?.Invoke(i));
        }
    }

    // ---- DaySlots ----

    [Fact]
    public void DaySlots_OnePerOsloDate_InOrder()
    {
        IReadOnlyList<PriceSlot> slots = PriceAverages.DaySlots(Date("2026-10-01"), Date("2026-10-07"));

        Assert.Equal(7, slots.Count);
        Assert.Equal(new DateOnly(2026, 10, 1), slots[0].Start);
        Assert.Equal(new DateOnly(2026, 10, 7), slots[6].Start);
        Assert.All(slots.Zip(slots.Skip(1)), p => Assert.Equal(p.First.EndUtc, p.Second.StartUtc));
    }

    [Fact]
    public void DaySlots_BoundsAreOsloMidnights()
    {
        PriceSlot summer = PriceAverages.DaySlots(Date("2026-10-01"), Date("2026-10-01")).Single();
        PriceSlot winter = PriceAverages.DaySlots(Date("2026-11-01"), Date("2026-11-01")).Single();

        Assert.Equal(Oct1, summer);
        Assert.Equal(Utc(2026, 10, 31, 23), winter.StartUtc);
        Assert.Equal(Utc(2026, 11, 1, 23), winter.EndUtc);
    }

    [Theory]
    [InlineData("2026-10-01", 24)]
    [InlineData("2026-03-29", 23)] // clocks go forward
    [InlineData("2026-10-25", 25)] // clocks go back
    public void DaySlots_HaveTheRealNumberOfHours(string date, int hours) =>
        Assert.Equal(hours, PriceAverages.DaySlots(Date(date), Date(date)).Single().Hours);

    // ---- MonthSlots ----

    [Fact]
    public void MonthSlots_AYear_GivesTwelveWholeMonths()
    {
        IReadOnlyList<PriceSlot> slots = PriceAverages.MonthSlots(Date("2026-01-01"), Date("2026-12-31"));

        Assert.Equal(12, slots.Count);
        Assert.Equal(
            Enumerable.Range(1, 12).Select(m => new DateOnly(2026, m, 1)),
            slots.Select(s => s.Start));
        Assert.All(slots.Zip(slots.Skip(1)), p => Assert.Equal(p.First.EndUtc, p.Second.StartUtc));
        Assert.Equal(Utc(2025, 12, 31, 23), slots[0].StartUtc);
        Assert.Equal(Utc(2026, 12, 31, 23), slots[11].EndUtc);
    }

    [Fact]
    public void MonthSlots_CoverWholeMonths_EvenWhenFromAndToAreMidMonth()
    {
        IReadOnlyList<PriceSlot> slots = PriceAverages.MonthSlots(Date("2026-01-15"), Date("2026-02-03"));

        Assert.Equal([new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1)], slots.Select(s => s.Start));
        Assert.Equal(31 * 24, slots[0].Hours);
        Assert.Equal(28 * 24, slots[1].Hours);
    }

    [Theory]
    [InlineData("2026-03-01", 743)] // clocks go forward
    [InlineData("2026-10-01", 745)] // clocks go back
    [InlineData("2026-11-01", 720)]
    public void MonthSlots_HaveTheRealNumberOfHours(string month, int hours) =>
        Assert.Equal(hours, PriceAverages.MonthSlots(Date(month), Date(month)).Single().Hours);

    [Fact]
    public void Aggregate_Month_IsTheMeanOfAllItsHours_NotOfItsDailyMeans()
    {
        PriceSlot october = PriceAverages.MonthSlots(Date("2026-10-01"), Date("2026-10-01")).Single();
        // Day 1 has three hours at 1; day 2 has one hour at 5. Mean of hours: 8 / 4 = 2; mean of daily means would be 3.
        DateTime day2 = october.StartUtc.AddDays(1);
        HourRate[] hours =
        [
            new(october.StartUtc, 1m, null),
            new(october.StartUtc.AddHours(1), 1m, null),
            new(october.StartUtc.AddHours(2), 1m, null),
            new(day2, 5m, null),
        ];

        PriceSlotAverage avg = PriceAverages.Aggregate([october], hours).Single();

        Assert.Equal(2m, avg.AverageSpotRatePerKwh);
        Assert.Equal(4, avg.RatedHours);
        Assert.Equal(745, avg.Slot.Hours);
    }

    // ---- Aggregate, spot part ----

    [Fact]
    public void Aggregate_AverageIsThePlainMeanOfTheRatedHours()
    {
        // Hours 0..3 rated 1, 2, 3, 6; the rest without a price.
        decimal?[] rates = [1m, 2m, 3m, 6m];
        HourRate[] hours = HoursOf(Oct1, i => i < rates.Length ? rates[i] : null).ToArray();

        PriceSlotAverage avg = PriceAverages.Aggregate([Oct1], hours).Single();

        Assert.Equal(3m, avg.AverageSpotRatePerKwh);
        Assert.Equal(4, avg.RatedHours);
        Assert.Equal(24, avg.Slot.Hours);
    }

    [Fact]
    public void Aggregate_SlotWithoutRates_IsEmpty()
    {
        PriceSlotAverage avg = PriceAverages.Aggregate([Oct1], HoursOf(Oct1, _ => null).ToArray()).Single();

        Assert.Null(avg.AverageSpotRatePerKwh);
        Assert.Null(avg.Lowest);
        Assert.Null(avg.Highest);
        Assert.Equal(0, avg.RatedHours);
        Assert.Null(avg.AverageNorgesPrisRatePerKwh);
    }

    [Fact]
    public void Aggregate_NoHoursAtAll_IsEmpty()
    {
        PriceSlotAverage avg = PriceAverages.Aggregate([Oct1], []).Single();

        Assert.Null(avg.AverageSpotRatePerKwh);
        Assert.Equal(0, avg.RatedHours);
    }

    [Fact]
    public void Aggregate_Ties_GoToTheEarliestHour()
    {
        // Hour 2 and hour 5 share the lowest rate; hour 1 and hour 7 share the highest.
        decimal?[] rates = [5m, 9m, 1m, 5m, 5m, 1m, 5m, 9m];
        HourRate[] hours = HoursOf(Oct1, i => i < rates.Length ? rates[i] : null).ToArray();

        PriceSlotAverage avg = PriceAverages.Aggregate([Oct1], hours).Single();

        Assert.Equal(Oct1.StartUtc.AddHours(2), avg.Lowest!.HourStartUtc);
        Assert.Equal(1m, avg.Lowest.SpotRatePerKwh);
        Assert.Equal(Oct1.StartUtc.AddHours(1), avg.Highest!.HourStartUtc);
        Assert.Equal(9m, avg.Highest.SpotRatePerKwh);
    }

    [Fact]
    public void Aggregate_NegativeRates_AreAveragedAndCanBeTheLowest()
    {
        decimal?[] rates = [-0.2m, 0.4m, 0.1m];
        HourRate[] hours = HoursOf(Oct1, i => i < rates.Length ? rates[i] : null).ToArray();

        PriceSlotAverage avg = PriceAverages.Aggregate([Oct1], hours).Single();

        Assert.Equal(0.1m, avg.AverageSpotRatePerKwh);
        Assert.Equal(-0.2m, avg.Lowest!.SpotRatePerKwh);
    }

    // ---- Aggregate, Norgespris part ----

    [Fact]
    public void Aggregate_NorgesPrisAverage_IsOverTheRatedHoursThatHaveOne()
    {
        // Hour 0: both; hour 1: both; hour 2: spot only; hour 3: Norgespris only (no spot price → not rated).
        decimal?[] spot = [1m, 2m, 3m, null];
        decimal?[] np = [0.4m, 0.6m, null, 9m];
        HourRate[] hours = HoursOf(Oct1, i => i < 4 ? spot[i] : null, i => i < 4 ? np[i] : null).ToArray();

        PriceSlotAverage avg = PriceAverages.Aggregate([Oct1], hours).Single();

        Assert.Equal(0.5m, avg.AverageNorgesPrisRatePerKwh);
        Assert.Equal(2m, avg.AverageSpotRatePerKwh);
        Assert.Equal(3, avg.RatedHours);
    }

    [Fact]
    public void Aggregate_NorgesPrisAverage_IsNullWhenNoRatedHourHasOne()
    {
        HourRate[] hours = HoursOf(Oct1, i => i < 3 ? 1m : null).ToArray();

        PriceSlotAverage avg = PriceAverages.Aggregate([Oct1], hours).Single();

        Assert.Null(avg.AverageNorgesPrisRatePerKwh);
        Assert.Equal(1m, avg.AverageSpotRatePerKwh);
    }

    [Fact]
    public void Aggregate_SlotWithOnlyNorgesPrisRates_StaysEmpty()
    {
        // The future: the Norgespris rate is known, the spot prices are not.
        HourRate[] hours = HoursOf(Oct1, _ => null, _ => 0.5m).ToArray();

        PriceSlotAverage avg = PriceAverages.Aggregate([Oct1], hours).Single();

        Assert.Equal(0, avg.RatedHours);
        Assert.Null(avg.AverageNorgesPrisRatePerKwh);
    }

    [Fact]
    public void Aggregate_EachSlotOnlyTakesItsOwnHours_AndIgnoresHoursOutside()
    {
        IReadOnlyList<PriceSlot> slots = PriceAverages.DaySlots(Date("2026-10-01"), Date("2026-10-02"));
        var hours = new List<HourRate>
        {
            new(slots[0].StartUtc.AddHours(-1), 100m, null), // before the range
            new(slots[0].StartUtc, 1m, null),
            new(slots[0].EndUtc.AddHours(-1), 3m, null), // last hour of day 1
            new(slots[1].StartUtc, 10m, null), // first hour of day 2
            new(slots[1].EndUtc, 100m, null), // after the range
        };

        IReadOnlyList<PriceSlotAverage> avgs = PriceAverages.Aggregate(slots, hours);

        Assert.Equal(2m, avgs[0].AverageSpotRatePerKwh);
        Assert.Equal(2, avgs[0].RatedHours);
        Assert.Equal(10m, avgs[1].AverageSpotRatePerKwh);
        Assert.Equal(1, avgs[1].RatedHours);
    }
}
