using System.Net;
using System.Text.Json;
using Domain.Common;
using Features.ElectricityCost.Queries;
using NSubstitute;

namespace Features.Tests.Http;

/// <summary>The real pipeline for the price averages endpoint (spec 024): sign-in, validation and the answer's shape.</summary>
[Collection(FastEndpointsHostCollection.Name)]
public class PriceAveragesHttpTests
{
    private static readonly Guid LocationId = Guid.NewGuid();

    private static string Url(string from = "2026-01-01", string to = "2026-12-31", string granularity = "month") =>
        $"/api/electricity-cost/price-averages?locationId={LocationId}&from={from}&to={to}&granularity={granularity}";

    private static readonly PriceAveragesResponse Averages = new(
        new DateOnly(2026, 1, 1),
        new DateOnly(2026, 12, 31),
        "month",
        "NO1",
        "Spot",
        [
            new PriceAverageItemResponse(
                new DateOnly(2026, 1, 1),
                1.2341m,
                new PriceHourResponse(new DateTime(2026, 1, 14, 2, 0, 0, DateTimeKind.Utc), 0.512m),
                new PriceHourResponse(new DateTime(2026, 1, 20, 16, 0, 0, DateTimeKind.Utc), 3.8713m),
                744,
                744,
                0.921m),
            new PriceAverageItemResponse(new DateOnly(2026, 12, 1), null, null, null, 0, 744, null),
        ]);

    private static Task<EndpointHost> StartHost(
        HostCaller caller = HostCaller.User, Result<PriceAveragesResponse>? result = null) =>
        EndpointHost.StartAsync(
            dispatcher => dispatcher.Send(Arg.Any<GetPriceAveragesQuery>(), Arg.Any<CancellationToken>())
                .Returns(result ?? Result.Success(Averages)),
            caller);

    [Fact]
    public async Task ASignedInUser_GetsTheContractShape()
    {
        await using EndpointHost host = await StartHost();

        HttpResponseMessage response = await host.Client.GetAsync(Url());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        JsonElement root = json.RootElement;
        Assert.Equal("2026-01-01", root.GetProperty("from").GetString());
        Assert.Equal("2026-12-31", root.GetProperty("to").GetString());
        Assert.Equal("month", root.GetProperty("granularity").GetString());
        Assert.Equal("NO1", root.GetProperty("zone").GetString());
        Assert.Equal("Spot", root.GetProperty("pricingModel").GetString());

        JsonElement full = root.GetProperty("items")[0];
        Assert.Equal("2026-01-01", full.GetProperty("start").GetString());
        Assert.Equal(1.2341m, full.GetProperty("averageSpotRatePerKwh").GetDecimal());
        Assert.Equal(0.512m, full.GetProperty("lowest").GetProperty("ratePerKwh").GetDecimal());
        Assert.True(full.GetProperty("lowest").TryGetProperty("hourStart", out _));
        Assert.Equal(3.8713m, full.GetProperty("highest").GetProperty("ratePerKwh").GetDecimal());
        Assert.Equal(744, full.GetProperty("ratedHours").GetInt32());
        Assert.Equal(744, full.GetProperty("hours").GetInt32());
        Assert.Equal(0.921m, full.GetProperty("averageNorgesprisRatePerKwh").GetDecimal());

        JsonElement empty = root.GetProperty("items")[1];
        Assert.Equal(JsonValueKind.Null, empty.GetProperty("averageSpotRatePerKwh").ValueKind);
        Assert.Equal(JsonValueKind.Null, empty.GetProperty("lowest").ValueKind);
        Assert.Equal(0, empty.GetProperty("ratedHours").GetInt32());
    }

    [Fact]
    public async Task TheGranularity_ReachesTheQuery_InAnyCase()
    {
        await using EndpointHost host = await StartHost();

        await host.Client.GetAsync(Url(granularity: "Month"));

        await host.Dispatcher.Received(1).Send(
            Arg.Is<GetPriceAveragesQuery>(q => q.Granularity == PriceGranularity.Month && q.LocationId == LocationId),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task NotSignedIn_IsA401()
    {
        await using EndpointHost host = await StartHost(HostCaller.Anonymous);

        HttpResponseMessage response = await host.Client.GetAsync(Url());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("2026-12-31", "2026-01-01", "month")] // to before from
    [InlineData("2026-01-01", "2026-12-31", "week")]
    [InlineData("2025-01-01", "2026-02-05", "day")] // 401 days
    public async Task AnInvalidRequest_IsA400_AndNeverReachesTheHandler(string from, string to, string granularity)
    {
        await using EndpointHost host = await StartHost();

        HttpResponseMessage response = await host.Client.GetAsync(Url(from, to, granularity));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await host.Dispatcher.DidNotReceive().Send(Arg.Any<GetPriceAveragesQuery>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AMissingTo_IsA400()
    {
        await using EndpointHost host = await StartHost();

        HttpResponseMessage response = await host.Client.GetAsync(
            $"/api/electricity-cost/price-averages?locationId={LocationId}&from=2026-01-01&granularity=day");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("'to' is required", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AnUnknownLocation_IsA404()
    {
        await using EndpointHost host = await StartHost(
            result: Result.Failure<PriceAveragesResponse>(Error.NotFound("Location.NotFound", "Location not found")));

        HttpResponseMessage response = await host.Client.GetAsync(Url());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
