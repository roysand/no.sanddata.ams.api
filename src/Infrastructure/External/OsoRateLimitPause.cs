using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;

namespace Infrastructure.External;

/// <summary>
/// Stops the reads for an OSO subscription key for a while after OSO answered 429: as long as its <c>Retry-After</c>
/// says, at most an hour, or 30 seconds when it says nothing. OSO documents no limit. Per key, since two heaters can
/// share one. A singleton, because the client itself is transient; the key is kept only as a hash.
/// </summary>
public sealed class OsoRateLimitPause(TimeProvider timeProvider)
{
    public static readonly TimeSpan DefaultPause = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan MaxPause = TimeSpan.FromHours(1);

    private readonly ConcurrentDictionary<string, DateTimeOffset> _pausedUntil = new();

    public bool IsPaused(string subscriptionKey) =>
        _pausedUntil.TryGetValue(Hash(subscriptionKey), out DateTimeOffset until) && timeProvider.GetUtcNow() < until;

    /// <summary>Starts the pause, or lengthens one already running, and returns how long OSO's answer asks for.</summary>
    public TimeSpan Start(string subscriptionKey, RetryConditionHeaderValue? retryAfter)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        TimeSpan asked = retryAfter?.Delta ?? (retryAfter?.Date - now) ?? DefaultPause;
        TimeSpan pause = asked <= TimeSpan.Zero ? DefaultPause : asked > MaxPause ? MaxPause : asked;
        DateTimeOffset until = now + pause;
        _pausedUntil.AddOrUpdate(Hash(subscriptionKey), until, (_, current) => current > until ? current : until);
        return pause;
    }

    private static string Hash(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
}
