using System.Security.Claims;
using System.Text.Encodings.Web;
using Application.CQRS;
using FastEndpoints;
using Features.Users.Endpoints;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Features.Tests.Http;

/// <summary>
/// The real FastEndpoints pipeline (routing, binding, validation, authorisation) in memory, with a stubbed
/// dispatcher and a sign-in that succeeds as an administrator unless a test asks for another caller. Catches what handler tests cannot,
/// such as a request being refused before any handler runs.
/// </summary>
internal sealed class EndpointHost : IAsyncDisposable
{
    private readonly WebApplication _app;

    public IDispatcher Dispatcher { get; }
    public HttpClient Client { get; }

    private EndpointHost(WebApplication app, IDispatcher dispatcher)
    {
        _app = app;
        Dispatcher = dispatcher;
        Client = app.GetTestClient();
    }

    public static async Task<EndpointHost> StartAsync(Action<IDispatcher> arrange, HostCaller caller = HostCaller.Admin)
    {
        IDispatcher dispatcher = Substitute.For<IDispatcher>();
        arrange(dispatcher);

        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton(dispatcher);
        builder.Services.AddSingleton(new CallerSetting(caller));
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddScheme<AuthenticationSchemeOptions, AdminAuthHandler>(JwtBearerDefaults.AuthenticationScheme, null);
        builder.Services.AddAuthorization();
        builder.Services.AddFastEndpoints(options =>
            options.Assemblies = [typeof(CreateUserEndpoint).Assembly]);

        WebApplication app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseFastEndpoints();
        await app.StartAsync();

        return new EndpointHost(app, dispatcher);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }

    private sealed class AdminAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        CallerSetting setting) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        private readonly HostCaller caller = setting.Caller;

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (caller == HostCaller.Anonymous)
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                new(ClaimTypes.Role, Domain.Common.RoleNames.User)
            };
            if (caller == HostCaller.Admin)
            {
                claims.Add(new Claim(ClaimTypes.Role, Domain.Common.RoleNames.Admin));
            }
            else if (caller == HostCaller.PowerUser)
            {
                claims.Add(new Claim(ClaimTypes.Role, Domain.Common.RoleNames.PowerUser));
            }

            var identity = new ClaimsIdentity(claims, Scheme.Name);
            return Task.FromResult(
                AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }
    }
}

/// <summary>
/// Who the test host signs in as: an administrator (default), an ordinary user, a PowerUser (spec 025), or nobody.
/// Every signed-in caller holds User; Admin and PowerUser are added on top, as in the database.
/// </summary>
public enum HostCaller
{
    Admin,
    User,
    PowerUser,
    Anonymous
}

internal sealed record CallerSetting(HostCaller Caller);
