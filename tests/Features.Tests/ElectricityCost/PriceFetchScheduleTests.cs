using Features.ElectricityCost.Services;

namespace Features.Tests.ElectricityCost;

public class PriceFetchScheduleTests
{
    private static readonly TimeSpan SixHours = TimeSpan.FromHours(6);

    private static DateTime Utc(int year, int month, int day, int hour, int minute = 0) =>
        new(year, month, day, hour, minute, 0, DateTimeKind.Utc);

    [Fact]
    public void Morning_WakesAtThirteenOsloRatherThanAfterTheFullInterval()
    {
        // 09:00 Oslo in winter (UTC+1); 13:00 Oslo is 12:00 UTC, four hours away.
        TimeSpan delay = PriceFetchSchedule.NextDelay(Utc(2026, 12, 9, 8), tomorrowStored: false, SixHours);

        Assert.Equal(TimeSpan.FromHours(4), delay);
    }

    [Fact]
    public void EarlyMorning_WaitsTheIntervalWhenThirteenIsFurtherAway()
    {
        // 02:00 Oslo: 13:00 is eleven hours away.
        TimeSpan delay = PriceFetchSchedule.NextDelay(Utc(2026, 12, 9, 1), tomorrowStored: false, SixHours);

        Assert.Equal(SixHours, delay);
    }

    [Fact]
    public void Afternoon_TomorrowMissing_RetriesInThirtyMinutes()
    {
        // 13:00 Oslo exactly, and 17:57 Oslo.
        Assert.Equal(TimeSpan.FromMinutes(30),
            PriceFetchSchedule.NextDelay(Utc(2026, 12, 9, 12), tomorrowStored: false, SixHours));
        Assert.Equal(TimeSpan.FromMinutes(30),
            PriceFetchSchedule.NextDelay(Utc(2026, 12, 9, 16, 57), tomorrowStored: false, SixHours));
    }

    [Fact]
    public void Afternoon_TomorrowStored_GoesBackToTheInterval()
    {
        TimeSpan delay = PriceFetchSchedule.NextDelay(Utc(2026, 12, 9, 13), tomorrowStored: true, SixHours);

        Assert.Equal(SixHours, delay);
    }

    [Fact]
    public void LateEvening_TomorrowStored_WakesAtThirteenTheNextDay()
    {
        // 22:00 Oslo; the next 13:00 is fifteen hours away, so the interval wins.
        Assert.Equal(SixHours,
            PriceFetchSchedule.NextDelay(Utc(2026, 12, 9, 21), tomorrowStored: true, SixHours));
        // 08:30 Oslo the next day: 13:00 is 4.5 hours away.
        Assert.Equal(TimeSpan.FromHours(4.5),
            PriceFetchSchedule.NextDelay(Utc(2026, 12, 10, 7, 30), tomorrowStored: true, SixHours));
    }

    [Fact]
    public void Summer_ThirteenOsloIsElevenUtc()
    {
        // 10:00 Oslo in summer (UTC+2).
        TimeSpan delay = PriceFetchSchedule.NextDelay(Utc(2026, 6, 10, 8), tomorrowStored: false, SixHours);

        Assert.Equal(TimeSpan.FromHours(3), delay);
    }

    [Fact]
    public void TomorrowUtc_IsTheNextOsloDay_With23HoursWhenClocksGoForward()
    {
        // Saturday 28 March 2026 in Oslo; clocks go forward on Sunday 29 March.
        (DateTime from, DateTime to) = PriceFetchSchedule.TomorrowUtc(Utc(2026, 3, 28, 12));

        Assert.Equal(Utc(2026, 3, 28, 23), from);
        Assert.Equal(Utc(2026, 3, 29, 22), to);
    }
}
