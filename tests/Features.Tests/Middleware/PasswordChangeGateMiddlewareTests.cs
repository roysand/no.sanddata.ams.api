using System.Security.Claims;
using System.Text.Json;
using Infrastructure.Authentication;
using Infrastructure.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Logging;

namespace Features.Tests.Middleware;

/// <summary>Spec 025, research R5: while a password change is required only three calls get through.</summary>
public class PasswordChangeGateMiddlewareTests
{
    private static readonly Guid Me = Guid.NewGuid();

    private static async Task<(int Status, bool Passed, string Body, CapturedLogs Logs)> RunAsync(
        string method, string path, bool mustChange = true, bool signedIn = true, string? template = null)
    {
        (ILogger<PasswordChangeGateMiddleware>? logger, CapturedLogs logs) = CapturingLoggerProvider.CreateLogger<PasswordChangeGateMiddleware>();
        bool passed = false;
        var middleware = new PasswordChangeGateMiddleware(_ => { passed = true; return Task.CompletedTask; }, logger);

        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Path = path;
        context.Response.Body = new MemoryStream();
        if (signedIn)
        {
            List<Claim> claims = [new(ClaimTypes.NameIdentifier, Me.ToString())];
            if (mustChange)
            {
                claims.Add(new Claim(SessionValidator.PasswordChangeRequiredClaim, "true"));
            }

            context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer"));
        }

        if (template is not null)
        {
            context.SetEndpoint(new RouteEndpoint(
                _ => Task.CompletedTask, RoutePatternFactory.Parse(template), 0, EndpointMetadataCollection.Empty, null));
        }

        await middleware.InvokeAsync(context);
        context.Response.Body.Position = 0;
        string body = await new StreamReader(context.Response.Body).ReadToEndAsync();
        return (context.Response.StatusCode, passed, body, logs);
    }

    public static TheoryData<string, string> Allowed => new()
    {
        { "GET", "/api/auth/me" },
        { "POST", "/api/auth/refresh" },
        { "PUT", $"/api/users/{Me}/password" },
        { "PUT", $"/API/Users/{Me.ToString().ToUpperInvariant()}/password/" }
    };

    [Theory]
    [MemberData(nameof(Allowed))]
    public async Task TheThreeCalls_GetThrough(string method, string path) =>
        Assert.True((await RunAsync(method, path)).Passed);

    [Theory]
    [InlineData("PUT", "/api/users/{0}/password")]
    [InlineData("GET", "/api/locations")]
    [InlineData("GET", "/api/users/me-placeholder")]
    [InlineData("POST", "/api/auth/me")]
    public async Task EverythingElse_Is403(string method, string pathFormat)
    {
        string path = string.Format(pathFormat, Guid.NewGuid()).Replace("me-placeholder", Me.ToString());

        (int status, bool passed, string body, _) = await RunAsync(method, path);

        Assert.False(passed);
        Assert.Equal(403, status);
        using var json = JsonDocument.Parse(body);
        Assert.Equal("Auth.PasswordChangeRequired", json.RootElement.GetProperty("code").GetString());
        Assert.Equal(403, json.RootElement.GetProperty("statusCode").GetInt32());
    }

    [Fact]
    public async Task WithoutTheClaim_EverythingGetsThrough() =>
        Assert.True((await RunAsync("GET", "/api/locations", mustChange: false)).Passed);

    [Fact]
    public async Task Anonymous_GetsThrough() =>
        Assert.True((await RunAsync("POST", "/api/auth/login", signedIn: false)).Passed);

    [Fact]
    public async Task Refusal_LogsTheRouteTemplateNotThePath()
    {
        var locationId = Guid.NewGuid();

        (_, _, _, CapturedLogs logs) = await RunAsync(
            "GET", $"/api/locations/{locationId}?secret=1", template: "/api/locations/{id}");

        CapturedLog entry = Assert.Single(logs.All, l => l.EventId.Id == 1104);
        Assert.Equal("/api/locations/{id}", entry.Properties["RouteTemplate"]);
        Assert.False(logs.ContainsText(locationId.ToString()));
    }
}
