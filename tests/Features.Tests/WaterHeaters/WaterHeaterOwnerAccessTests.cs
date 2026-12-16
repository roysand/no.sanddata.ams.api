using Application.Common.Interfaces.External;
using Application.Common.Interfaces.Repositories;
using Application.Common.Interfaces.Security;
using Application.WaterHeaters;
using Domain.Common;
using Domain.Common.Entities;
using Features.Tests.NorgesPris;
using Features.WaterHeaters.Commands;
using Features.WaterHeaters.Handlers;
using Features.WaterHeaters.Queries;
using Features.WaterHeaters.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using static Features.Tests.WaterHeaters.WaterHeaterTestData;

namespace Features.Tests.WaterHeaters;

/// <summary>
/// Spec 025, US2: a PowerUser who owns the location may set up its water heater and switch High Demand; a viewer gets
/// 403 (WaterHeater.Forbidden) and anyone else 404, before anything is changed or OSO is called.
/// </summary>
public class WaterHeaterOwnerAccessTests
{
    private readonly ILocationRepository<Location> _locations = Substitute.For<ILocationRepository<Location>>();
    private readonly IUserLocationRepository<UserLocation> _links = Substitute.For<IUserLocationRepository<UserLocation>>();
    private readonly IWaterHeaterRepository<WaterHeater> _heaters = Substitute.For<IWaterHeaterRepository<WaterHeater>>();
    private readonly IWaterHeaterClient _client = Substitute.For<IWaterHeaterClient>();
    private readonly ISecretProtector _protector = Substitute.For<ISecretProtector>();
    private readonly FixedTimeProvider _now = new("2026-11-20T10:00:00Z");

    public WaterHeaterOwnerAccessTests()
    {
        _locations.GetByIdAsync(LocationId, Arg.Any<CancellationToken>()).Returns(Location());
        _heaters.GetByLocationAsync(LocationId, Arg.Any<CancellationToken>()).Returns(Heater());
        _protector.IsConfigured.Returns(true);
        _protector.Unprotect("v1:protected", LocationId).Returns(Result.Success(OsoSamples.Key));
        _client.SetHighDemandAsync(Arg.Any<WaterHeaterCredentials>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        _client.GetStateAsync(Arg.Any<WaterHeaterCredentials>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(Reading()));
    }

    public enum Caller { Owner, Viewer, Stranger }

    private void As(Caller caller)
    {
        _links.IsOwnerAsync(UserId, LocationId, Arg.Any<CancellationToken>()).Returns(caller == Caller.Owner);
        _locations.IsUserAssociatedAsync(UserId, LocationId, Arg.Any<CancellationToken>())
            .Returns(caller != Caller.Stranger);
    }

    private async Task<Error?> Run(string action)
    {
        Result result = action switch
        {
            "settings" => await new GetWaterHeaterSettingsQueryHandler(_locations, _links, _heaters)
                .Handle(new GetWaterHeaterSettingsQuery(LocationId, UserId, false), default),
            "remove" => await new RemoveWaterHeaterCommandHandler(_locations, _links, _heaters, StateCache(_client),
                    NullLogger<RemoveWaterHeaterCommandHandler>.Instance)
                .Handle(new RemoveWaterHeaterCommand(UserId, false, LocationId), default),
            "expiry" => await new SetWaterHeaterKeyExpiryCommandHandler(_locations, _links, _heaters, _now,
                    NullLogger<SetWaterHeaterKeyExpiryCommandHandler>.Instance)
                .Handle(new SetWaterHeaterKeyExpiryCommand(UserId, false, LocationId, new DateOnly(2027, 6, 1)), default),
            "highdemand" => await new SetWaterHeaterHighDemandCommandHandler(_locations, _links, _heaters, _client,
                    StateCache(_client), _protector, _now, NullLogger<SetWaterHeaterHighDemandCommandHandler>.Instance)
                .Handle(new SetWaterHeaterHighDemandCommand(UserId, false, LocationId, true), default),
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
        return result.IsSuccess ? null : result.Error;
    }

    [Theory]
    [InlineData("settings")]
    [InlineData("remove")]
    [InlineData("expiry")]
    [InlineData("highdemand")]
    public async Task Owner_MayDoWhatAnAdminMay(string action)
    {
        As(Caller.Owner);

        Assert.Null(await Run(action));
    }

    [Theory]
    [InlineData("settings")]
    [InlineData("remove")]
    [InlineData("expiry")]
    [InlineData("highdemand")]
    public async Task Viewer_IsForbiddenAndNothingChanges(string action)
    {
        As(Caller.Viewer);

        Assert.Equal(WaterHeaterErrors.Forbidden, await Run(action));
        _heaters.DidNotReceive().Delete(Arg.Any<WaterHeater>());
        await _heaters.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await _client.DidNotReceive()
            .SetHighDemandAsync(Arg.Any<WaterHeaterCredentials>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("settings")]
    [InlineData("remove")]
    [InlineData("expiry")]
    [InlineData("highdemand")]
    public async Task Stranger_GetsLocationNotFound(string action)
    {
        As(Caller.Stranger);

        Assert.Equal("Location.NotFound", (await Run(action))!.Code);
    }

    [Fact]
    public async Task Connect_ByAViewer_IsForbiddenBeforeOsoIsCalled()
    {
        As(Caller.Viewer);

        Result<WaterHeaterSettingsResponse> result = await new ConnectWaterHeaterCommandHandler(
                _locations, _links, _heaters, _client, StateCache(_client), _protector, _now,
                NullLogger<ConnectWaterHeaterCommandHandler>.Instance)
            .Handle(new ConnectWaterHeaterCommand(UserId, false, LocationId, OsoSamples.Key, OsoSamples.DeviceId),
                default);

        Assert.Equal(WaterHeaterErrors.Forbidden, result.Error);
        await _client.DidNotReceive().GetStateAsync(Arg.Any<WaterHeaterCredentials>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Admin_IsNotCheckedForALink()
    {
        Error? denied = await WaterHeaterAccess.CheckAsync(true, UserId, LocationId, _locations, _links, default);

        Assert.Null(denied);
        await _links.DidNotReceive().IsOwnerAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }
}
