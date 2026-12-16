using System.Net;
using NSubstitute;

namespace Features.Tests.Http;

/// <summary>
/// Spec 025, FR-006/FR-008: every route that changes a location needs PowerUser or Admin. A plain User is refused
/// before anything is sent to a handler; a PowerUser gets past the role check (the handler then checks ownership).
/// </summary>
[Collection(FastEndpointsHostCollection.Name)]
public class PowerUserRoutesHttpTests
{
    private static readonly Guid Id = Guid.NewGuid();

    public static TheoryData<string, string> OwnerRoutes => new()
    {
        { "POST", "/api/locations" },
        { "PUT", $"/api/locations/{Id}" },
        { "POST", "/api/meters" },
        { "PUT", $"/api/meters/{Id}" },
        { "PUT", $"/api/meters/{Id}/active" },
        { "PUT", $"/api/locations/{Id}/ev-charger/include" },
        { "GET", $"/api/locations/{Id}/water-heater/settings" },
        { "PUT", $"/api/locations/{Id}/water-heater" },
        { "DELETE", $"/api/locations/{Id}/water-heater" },
        { "PUT", $"/api/locations/{Id}/water-heater/key-expiry" },
        { "PUT", $"/api/locations/{Id}/water-heater/high-demand" },
        { "DELETE", $"/api/locations/{Id}/water-heater/high-demand" },
        { "GET", $"/api/locations/{Id}/pricing" },
        { "PUT", $"/api/locations/{Id}/pricing" },
        { "GET", "/api/grid-tariffs" },
        { "GET", $"/api/locations/{Id}/members" },
        { "POST", $"/api/locations/{Id}/viewers" },
        { "DELETE", $"/api/locations/{Id}/viewers/{Id}" }
    };

    private static async Task<(HttpStatusCode Status, int Calls)> SendAsync(
        HostCaller caller, string method, string url)
    {
        await using EndpointHost host = await EndpointHost.StartAsync(_ => { }, caller);
        var request = new HttpRequestMessage(new HttpMethod(method), url);
        if (method is "POST" or "PUT")
        {
            request.Content = JsonContent.Create(new { });
        }

        try
        {
            HttpResponseMessage response = await host.Client.SendAsync(request);
            return (response.StatusCode, host.Dispatcher.ReceivedCalls().Count());
        }
        catch (NullReferenceException)
        {
            // The substitute dispatcher answers null, and the test host has no exception handler: the endpoint got
            // past every check and read the handler's answer.
            return (HttpStatusCode.InternalServerError, host.Dispatcher.ReceivedCalls().Count());
        }
    }

    [Theory]
    [MemberData(nameof(OwnerRoutes))]
    public async Task PlainUser_IsForbiddenBeforeAnyHandler(string method, string url)
    {
        (HttpStatusCode status, int calls) = await SendAsync(HostCaller.User, method, url);

        Assert.Equal(HttpStatusCode.Forbidden, status);
        Assert.Equal(0, calls);
    }

    [Theory]
    [MemberData(nameof(OwnerRoutes))]
    public async Task PowerUser_GetsPastTheRoleCheck(string method, string url)
    {
        (HttpStatusCode status, _) = await SendAsync(HostCaller.PowerUser, method, url);

        Assert.NotEqual(HttpStatusCode.Forbidden, status);
        Assert.NotEqual(HttpStatusCode.Unauthorized, status);
        Assert.NotEqual(HttpStatusCode.NotFound, status);
    }
}
