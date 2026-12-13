using System.Net;
using System.Text;

namespace Features.Tests.WaterHeaters;

/// <summary>
/// Answers OSO calls by the last path segment, and records what was asked. The High Demand switch (spec 022) is
/// keyed "HighDemand/": its path ends with a slash, and <c>Segments[^1]</c> keeps it.
/// </summary>
internal sealed class OsoStubHandler : HttpMessageHandler
{
    private readonly Dictionary<string, (HttpStatusCode Status, string Body)> _answers = new(StringComparer.Ordinal)
    {
        ["Status"] = (HttpStatusCode.OK, OsoSamples.Status),
        ["CurrentTemperature"] = (HttpStatusCode.OK, OsoSamples.CurrentTemperature),
        ["ActualLoad"] = (HttpStatusCode.OK, OsoSamples.ActualLoad),
        ["TappingCapacityKwh"] = (HttpStatusCode.OK, OsoSamples.TappingCapacityKwh),
        ["HighDemand/"] = (HttpStatusCode.OK, ""),
    };

    public List<(string Path, string? Key, HttpMethod Method, long? ContentLength)> Requests { get; } = [];
    public Exception? Throw { get; set; }
    public string? RetryAfter { get; set; }
    public TimeSpan Delay { get; set; } = TimeSpan.Zero;

    public OsoStubHandler Answer(string call, HttpStatusCode status, string body = "{}")
    {
        _answers[call] = (status, body);
        return this;
    }

    public HttpClient CreateClient(TimeSpan? timeout = null) => new(this)
    {
        BaseAddress = new Uri("https://api.osoenergy.no/water-heater-api/"),
        Timeout = timeout ?? TimeSpan.FromSeconds(10)
    };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        string? key = request.Headers.TryGetValues("Ocp-Apim-Subscription-Key", out IEnumerable<string>? values)
            ? values.Single()
            : null;
        lock (Requests)
        {
            Requests.Add((request.RequestUri!.AbsolutePath, key, request.Method,
                request.Content?.Headers.ContentLength));
        }

        if (Delay > TimeSpan.Zero)
        {
            await Task.Delay(Delay, ct);
        }

        if (Throw is not null)
        {
            throw Throw;
        }

        string call = request.RequestUri!.Segments[^1];
        (HttpStatusCode status, string body) = _answers[call];
        var response = new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        if (RetryAfter is not null)
        {
            response.Headers.Add("Retry-After", RetryAfter);
        }

        return response;
    }
}
