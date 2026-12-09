using Application.Common.Interfaces.External;
using Application.Common.Interfaces.Repositories;
using Domain.Common;
using Domain.Common.Entities;
using Features.ElectricityCost.Logging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Features.ElectricityCost.Services;

/// <summary>
/// Fetches day-ahead spot prices (per distinct Location.Zone) and the EUR/NOK rate.
/// Runs at start-up, every PriceFetch:IntervalHours, and at 13:00 Oslo time, then every 30 minutes until
/// tomorrow's prices are stored (see <see cref="PriceFetchSchedule"/>).
/// Idempotent: rows that already exist are skipped, so every cycle can safely re-fetch today and tomorrow.
/// Expected failures are returned as <see cref="Result"/> values and logged; they never escape a cycle.
/// </summary>
public class PriceFetchService(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<PriceFetchService> logger) : BackgroundService
{
    private const string EurNok = "EURNOK";
    private const string TokenMissingCode = "SpotPrice.TokenMissing";
    private static readonly TimeSpan DefaultInterval = TimeSpan.FromHours(6);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromHours(configuration.GetValue("PriceFetch:IntervalHours", 6.0));
        if (interval <= TimeSpan.Zero)
        {
            interval = DefaultInterval; // a zero or negative setting would otherwise fetch in a tight loop
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            bool tomorrowStored = false;

            // Last-resort guard only: an unhandled exception in a BackgroundService stops the whole API host.
            // Expected failures (HTTP, parsing, missing data) are Results and never reach this catch.
            try
            {
                tomorrowStored = await FetchAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogMessages.PriceFetchFailed(logger, "Unexpected", ex);
            }

            TimeSpan delay = PriceFetchSchedule.NextDelay(DateTime.UtcNow, tomorrowStored, interval);
            try
            {
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <returns>
    /// Whether nothing is left to wait for: tomorrow's (Oslo) prices are stored for every zone that can be fetched.
    /// </returns>
    private async Task<bool> FetchAsync(CancellationToken ct)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        IServiceProvider sp = scope.ServiceProvider;
        ILocationRepository<Location> locations = sp.GetRequiredService<ILocationRepository<Location>>();
        IElectricityPriceRepository<ElectricityPrice> prices = sp.GetRequiredService<IElectricityPriceRepository<ElectricityPrice>>();
        IExchangeRateRepository<ExchangeRate> rates = sp.GetRequiredService<IExchangeRateRepository<ExchangeRate>>();
        ISpotPriceClient spotClient = sp.GetRequiredService<ISpotPriceClient>();
        IExchangeRateClient fxClient = sp.GetRequiredService<IExchangeRateClient>();

        DateTime today = DateTime.UtcNow.Date;
        DateTime to = today.AddDays(2);

        var zones = (await locations.FindAsync(_ => true, ct, noTrack: true))
            .Where(l => l is not null)
            .Select(l => l!.Zone)
            .Distinct()
            .ToList();

        var awaited = new List<string>();
        foreach (string zone in zones)
        {
            Result<int> stored = await StoreSpotPricesAsync(zone, today, to, spotClient, prices, ct);
            LogIfFailed(stored);
            if (!CanNeverSucceed(stored))
            {
                awaited.Add(zone);
            }
        }

        Result exchangeRate = await StoreExchangeRateAsync(DateOnly.FromDateTime(today), rates, fxClient, ct);
        LogIfFailed(exchangeRate);

        return await TomorrowStoredAsync(awaited, prices, ct);
    }

    private static async Task<bool> TomorrowStoredAsync(
        List<string> zones,
        IElectricityPriceRepository<ElectricityPrice> prices,
        CancellationToken ct)
    {
        // Tomorrow counts as stored once its last hour is: ENTSO-E may leave out hours whose price repeats,
        // so requiring every hour could keep the service retrying until midnight.
        (_, DateTime toUtc) = PriceFetchSchedule.TomorrowUtc(DateTime.UtcNow);
        DateTime lastHourUtc = toUtc.AddHours(-1);

        foreach (string zone in zones)
        {
            IReadOnlyList<ElectricityPrice> stored =
                await prices.GetByRegionAndHourRangeAsync(zone, lastHourUtc, toUtc, ct);
            if (stored.Count == 0)
            {
                return false;
            }
        }

        return true;
    }

    private async Task<Result<int>> StoreSpotPricesAsync(
        string zone,
        DateTime from,
        DateTime to,
        ISpotPriceClient spotClient,
        IElectricityPriceRepository<ElectricityPrice> prices,
        CancellationToken ct)
    {
        Result<IReadOnlyList<SpotPrice>> fetched = await spotClient.GetPricesAsync(zone, from, to, ct);
        if (fetched.IsFailure)
        {
            return Result.Failure<int>(fetched.Error);
        }

        if (fetched.Value.Count == 0)
        {
            return Result.Success(0);
        }

        // ENTSO-E returns whole local (CET/CEST) days, so the fetched hours start before 'today'
        // in UTC - look up existing rows over the fetched span, not the requested one.
        DateTime fetchedFrom = fetched.Value.Min(p => p.HourStartUtc);
        DateTime fetchedTo = fetched.Value.Max(p => p.HourStartUtc).AddHours(1);
        IReadOnlyList<ElectricityPrice> existing =
            await prices.GetByRegionAndHourRangeAsync(zone, fetchedFrom, fetchedTo, ct);
        var known = existing.Select(p => p.HourStartUtc).ToHashSet();

        int added = 0;
        foreach (SpotPrice price in fetched.Value.Where(p => !known.Contains(p.HourStartUtc)))
        {
            prices.Insert(new ElectricityPrice(Guid.NewGuid(), zone, price.HourStartUtc, price.PriceEurPerMwh));
            added++;
        }

        if (added > 0)
        {
            await prices.SaveChangesAsync(ct);
            LogMessages.SpotPricesStored(logger, zone, added);
        }

        return Result.Success(added);
    }

    private async Task<Result> StoreExchangeRateAsync(
        DateOnly date,
        IExchangeRateRepository<ExchangeRate> rates,
        IExchangeRateClient fxClient,
        CancellationToken ct)
    {
        if (await rates.GetByDateAsync(EurNok, date, ct) is not null)
        {
            return Result.Success();
        }

        Result<decimal> fetched = await fxClient.GetRateAsync(date, ct);
        if (fetched.IsFailure)
        {
            return Result.Failure(fetched.Error);
        }

        rates.Insert(new ExchangeRate(Guid.NewGuid(), EurNok, date, fetched.Value));
        await rates.SaveChangesAsync(ct);
        LogMessages.ExchangeRateStored(logger, date);
        return Result.Success();
    }

    // An unsupported zone or a missing ENTSO-E token fails on every attempt: retrying until midnight won't help.
    private static bool CanNeverSucceed(Result result) =>
        result.IsFailure && (result.Error.Type == ErrorType.Validation || result.Error.Code == TokenMissingCode);

    // NotFound means "not published / no data yet" - expected on a normal cycle, and the client already logged it.
    private void LogIfFailed(Result result)
    {
        if (result.IsFailure && result.Error.Type != ErrorType.NotFound)
        {
            LogMessages.PriceFetchFailed(logger, result.Error.Code, null);
        }
    }
}
