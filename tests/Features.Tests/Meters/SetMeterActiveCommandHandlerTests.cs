using Application.Common.Interfaces.Repositories;
using Domain.Common;
using Domain.Common.Entities;
using Features.Meters.Commands;
using Features.Meters.Handlers;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Features.Tests.Meters;

/// <summary>Spec 025, FR-009: an owner turns a meter off and on; a viewer gets 403, anyone else 404.</summary>
public class SetMeterActiveCommandHandlerTests
{
    private readonly IMeterRepository<Meter> _meters = Substitute.For<IMeterRepository<Meter>>();
    private readonly ILocationRepository<Location> _locations = Substitute.For<ILocationRepository<Location>>();
    private readonly IUserLocationRepository<UserLocation> _links = Substitute.For<IUserLocationRepository<UserLocation>>();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Meter _meter = new(Guid.NewGuid(), Guid.NewGuid(), "dev1", null, isActive: true);

    public SetMeterActiveCommandHandlerTests() =>
        _meters.GetByIdAsync(_meter.Id, Arg.Any<CancellationToken>()).Returns(_meter);

    private void As(bool owner, bool viewer = false)
    {
        _links.IsOwnerAsync(_userId, _meter.LocationId, Arg.Any<CancellationToken>()).Returns(owner);
        _locations.IsUserAssociatedAsync(_userId, _meter.LocationId, Arg.Any<CancellationToken>())
            .Returns(owner || viewer);
    }

    private Task<Result<MeterResponse>> Set(bool isActive, bool isAdmin = false, Guid? meterId = null) =>
        new SetMeterActiveCommandHandler(_meters, _locations, _links, NullLogger<SetMeterActiveCommandHandler>.Instance)
            .Handle(new SetMeterActiveCommand(meterId ?? _meter.Id, _userId, isAdmin, isActive), default);

    [Fact]
    public async Task Owner_TurnsTheMeterOffAndOnAgain()
    {
        As(owner: true);

        Result<MeterResponse> off = await Set(false);
        Assert.True(off.IsSuccess);
        Assert.False(_meter.IsActive);

        Result<MeterResponse> on = await Set(true);
        Assert.True(on.IsSuccess);
        Assert.True(_meter.IsActive);
        await _meters.Received(2).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Viewer_IsForbiddenAndNothingChanges()
    {
        As(owner: false, viewer: true);

        Result<MeterResponse> result = await Set(false);

        Assert.Equal("Meter.Forbidden", result.Error.Code);
        Assert.True(_meter.IsActive);
        await _meters.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Stranger_AndMissingMeter_GetTheSameNotFound()
    {
        As(owner: false);

        Assert.Equal("Meter.NotFound", (await Set(false)).Error.Code);
        Assert.Equal("Meter.NotFound", (await Set(false, meterId: Guid.NewGuid())).Error.Code);
    }

    [Fact]
    public async Task Admin_MayChangeAnyMeter()
    {
        As(owner: false);

        Result<MeterResponse> result = await Set(false, isAdmin: true);

        Assert.True(result.IsSuccess);
        Assert.False(_meter.IsActive);
    }
}
