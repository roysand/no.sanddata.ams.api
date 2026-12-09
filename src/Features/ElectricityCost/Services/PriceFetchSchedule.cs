namespace Features.ElectricityCost.Services;

/// <summary>
/// When <see cref="PriceFetchService"/> runs next. Tomorrow's day-ahead prices are published around 13:00 Oslo
/// time, so the service always wakes at 13:00 and, until tomorrow's prices are stored, retries every 30 minutes.
/// </summary>
public static class PriceFetchSchedule
{
    private static readonly TimeZoneInfo Oslo = TimeZoneInfo.FindSystemTimeZoneById("Europe/Oslo");

    public static readonly TimeSpan PublishTimeLocal = TimeSpan.FromHours(13);
    public static readonly TimeSpan RetryInterval = TimeSpan.FromMinutes(30);

    public static TimeSpan NextDelay(DateTime nowUtc, bool tomorrowStored, TimeSpan interval)
    {
        DateTime localDate = CostTime.LocalDateOf(nowUtc);
        DateTime publishUtc = PublishUtc(localDate);

        if (nowUtc >= publishUtc)
        {
            if (!tomorrowStored)
            {
                return RetryInterval;
            }

            publishUtc = PublishUtc(localDate.AddDays(1));
        }

        TimeSpan untilPublish = publishUtc - nowUtc;
        return untilPublish < interval ? untilPublish : interval;
    }

    // Converted as a local clock time, so 13:00 stays 13:00 on the days the clocks change.
    private static DateTime PublishUtc(DateTime localDate) => DateTime.SpecifyKind(
        TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(localDate.Date + PublishTimeLocal, DateTimeKind.Unspecified), Oslo),
        DateTimeKind.Utc);

    /// <summary>The UTC span of the Oslo calendar day after the one <paramref name="nowUtc"/> falls on.</summary>
    public static (DateTime FromUtc, DateTime ToUtc) TomorrowUtc(DateTime nowUtc)
    {
        DateTime tomorrow = CostTime.LocalDateOf(nowUtc).AddDays(1);
        return (CostTime.LocalDayStartUtc(tomorrow), CostTime.LocalDayStartUtc(tomorrow.AddDays(1)));
    }
}
