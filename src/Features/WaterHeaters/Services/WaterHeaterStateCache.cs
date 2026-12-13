using Application.Common.Interfaces.External;
using Application.WaterHeaters;
using Domain.Common;
using Features.WaterHeaters.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Features.WaterHeaters.Services;

/// <summary>
/// One OSO state read per heater, shared by everyone who asks: kept 2 minutes after a good read and 1 minute after a
/// failed one. A state is four OSO calls, and OSO answers 429 when it gets too many, so the number of open pages must
/// not decide how many we make. OSO's own figures change only every few minutes.
/// - When OSO is unavailable (429 included), the last good reading is given for up to 10 minutes after it was read. It
///   carries OSO's own reading time, so its age stays true. Other errors need someone to act, and are always shown.
/// - In memory, like the charger's cache: production is one container, and nothing is stored.
/// - The shared read never uses a caller's token, so one browser leaving doesn't cancel it for the others; the client
///   gives up after 10 seconds anyway.
/// - The client is a transient typed HttpClient client, so it is resolved per read rather than held by this singleton.
/// </summary>
public sealed class WaterHeaterStateCache(
    IServiceScopeFactory scopes,
    TimeProvider timeProvider,
    ILogger<WaterHeaterStateCache> logger)
{
    public static readonly TimeSpan GoodFor = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan FailedFor = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan LastGoodFor = TimeSpan.FromMinutes(10);

    private readonly object _lock = new();
    private readonly Dictionary<Guid, Entry> _entries = [];

    public async Task<Result<WaterHeaterReading>> GetAsync(WaterHeaterCredentials credentials, CancellationToken ct)
    {
        Entry entry;
        lock (_lock)
        {
            if (!_entries.TryGetValue(credentials.LocationId, out Entry? found)
                || found.Read.IsCompleted && UtcNow >= found.ExpiresAtUtc)
            {
                found = new Entry { LastGood = found?.LastGood };
                Entry started = found;
                // Task.Run keeps the client's synchronous start outside the lock.
                found.Read = Task.Run(() => ReadAsync(started, credentials), CancellationToken.None);
                _entries[credentials.LocationId] = found;
            }

            entry = found;
        }

        return await entry.Read.WaitAsync(ct);
    }

    /// <summary>
    /// The last good reading if it was read from OSO less than <paramref name="maxAge"/> ago, otherwise null. Never
    /// calls OSO and never waits.
    /// </summary>
    public WaterHeaterReading? Recent(Guid locationId, TimeSpan maxAge)
    {
        lock (_lock)
        {
            return _entries.TryGetValue(locationId, out Entry? entry)
                   && entry.Read.IsCompleted
                   && entry.LastGood is { } good
                   && UtcNow - good.ReadAtUtc < maxAge
                ? good.Reading
                : null;
        }
    }

    /// <summary>
    /// Forgets the heater, the last good reading included: after a High Demand switch, a new connection or a removal it
    /// is no longer true. A read already running is not kept either, since it may have started before the change.
    /// </summary>
    public void Forget(Guid locationId)
    {
        lock (_lock)
        {
            _entries.Remove(locationId);
        }
    }

    private DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;

    private async Task<Result<WaterHeaterReading>> ReadAsync(Entry entry, WaterHeaterCredentials credentials)
    {
        Result<WaterHeaterReading> result;
        try
        {
            await using AsyncServiceScope scope = scopes.CreateAsyncScope();
            IWaterHeaterClient client = scope.ServiceProvider.GetRequiredService<IWaterHeaterClient>();
            result = await client.GetStateAsync(credentials, CancellationToken.None);
        }
        catch (Exception)
        {
            // Last resort: the client returns results for every failure it knows. A faulted task is never kept.
            result = Result.Failure<WaterHeaterReading>(WaterHeaterErrors.Unavailable);
        }

        DateTime now = UtcNow;
        entry.ExpiresAtUtc = now + (result.IsSuccess ? GoodFor : FailedFor);
        if (result.IsSuccess)
        {
            entry.LastGood = new GoodRead(result.Value, now);
            return result;
        }

        if (result.Error == WaterHeaterErrors.Unavailable
            && entry.LastGood is { } good
            && now - good.ReadAtUtc <= LastGoodFor)
        {
            LogMessages.WaterHeaterLastGoodStateUsed(
                logger, credentials.LocationId, LogMessages.Reason(result.Error), (int)(now - good.ReadAtUtc).TotalSeconds);
            return Result.Success(good.Reading);
        }

        return result;
    }

    private sealed record GoodRead(WaterHeaterReading Reading, DateTime ReadAtUtc);

    /// <summary>Its fields are set before <see cref="Read"/> completes, so a caller that awaited it can read them.
    /// </summary>
    private sealed class Entry
    {
        public Task<Result<WaterHeaterReading>> Read { get; set; } = null!;
        public DateTime ExpiresAtUtc { get; set; }
        public GoodRead? LastGood { get; set; }
    }
}
