using System.Net;
using Application.CQRS;
using Domain.Common;
using Features.Users.Commands;
using NSubstitute;

namespace Features.Tests.Http;

/// <summary>Spec 025 US1: only an Admin switches an account between User and PowerUser.</summary>
[Collection(FastEndpointsHostCollection.Name)]
public class PowerUserRoleHttpTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly string Url = $"/api/users/{UserId}/roles/power-user";

    private static Task<EndpointHost> StartHost(HostCaller caller) =>
        EndpointHost.StartAsync(dispatcher =>
            dispatcher
                .Send(Arg.Any<ICommand<Result<AdminRoleChangeResponse>>>(), Arg.Any<CancellationToken>())
                .Returns(Result.Success(new AdminRoleChangeResponse(true))), caller);

    private static async Task<HttpStatusCode> SendAsync(HostCaller caller, HttpMethod method)
    {
        await using EndpointHost host = await StartHost(caller);
        HttpResponseMessage response = await host.Client.SendAsync(new HttpRequestMessage(method, Url));
        return response.StatusCode;
    }

    [Fact]
    public async Task Put_AsAdmin_SendsGrantForTheUser()
    {
        await using EndpointHost host = await StartHost(HostCaller.Admin);

        HttpResponseMessage response = await host.Client.PutAsync(Url, null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        GrantPowerUserCommand command = host.Dispatcher.ReceivedCalls()
            .Select(call => call.GetArguments()[0]).OfType<GrantPowerUserCommand>().Single();
        Assert.Equal(UserId, command.UserId);
    }

    [Fact]
    public async Task Delete_AsAdmin_SendsRevoke()
    {
        await using EndpointHost host = await StartHost(HostCaller.Admin);

        HttpResponseMessage response = await host.Client.DeleteAsync(Url);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Single(host.Dispatcher.ReceivedCalls().Select(c => c.GetArguments()[0]).OfType<RevokePowerUserCommand>());
    }

    [Theory]
    [InlineData(HostCaller.User)]
    [InlineData(HostCaller.PowerUser)]
    public async Task NonAdmin_IsForbidden(HostCaller caller)
    {
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(caller, HttpMethod.Put));
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(caller, HttpMethod.Delete));
    }

    [Fact]
    public async Task Anonymous_IsUnauthorized() =>
        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(HostCaller.Anonymous, HttpMethod.Put));
}
