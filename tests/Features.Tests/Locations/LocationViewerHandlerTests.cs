using System.Linq.Expressions;
using Application.Common.Interfaces.Repositories;
using Domain.Common;
using Domain.Common.Entities;
using Domain.Common.ValueObjects;
using Features.Locations.Commands;
using Features.Locations.Handlers;
using Features.Locations.Queries;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Features.Tests.Locations;

/// <summary>Spec 025, FR-014: an owner adds and removes viewers; owners stay Admin-only.</summary>
public class LocationViewerHandlerTests
{
    private readonly ILocationRepository<Location> _locations = Substitute.For<ILocationRepository<Location>>();
    private readonly IUserLocationRepository<UserLocation> _links = Substitute.For<IUserLocationRepository<UserLocation>>();
    private readonly IUserRepository<User> _users = Substitute.For<IUserRepository<User>>();
    private readonly List<User> _accounts = [];
    private readonly List<UserLocation> _rows = [];
    private readonly Location _location = new(Guid.NewGuid(), "Hytta", "Addr", "SN1", "NO1", true, false);
    private readonly User _owner;
    private readonly User _viewer;
    private readonly User _kari;

    public LocationViewerHandlerTests()
    {
        _owner = Account("owner@example.com");
        _viewer = Account("viewer@example.com");
        _kari = Account("kari@example.com");
        _rows.Add(new UserLocation(_owner.Id, _location.Id, LocationRole.Owner));
        _rows.Add(new UserLocation(_viewer.Id, _location.Id, LocationRole.Viewer));

        _locations.GetByIdAsync(_location.Id, Arg.Any<CancellationToken>()).Returns(_location);
        _locations.IsUserAssociatedAsync(Arg.Any<Guid>(), _location.Id, Arg.Any<CancellationToken>())
            .Returns(call => _rows.Any(r => r.UserId == call.ArgAt<Guid>(0) && r.LocationId == _location.Id));
        _links.IsOwnerAsync(Arg.Any<Guid>(), _location.Id, Arg.Any<CancellationToken>())
            .Returns(call => _rows.Any(r =>
                r.UserId == call.ArgAt<Guid>(0) && r.LocationId == _location.Id && r.Role == LocationRole.Owner));
        _links.ExistsAsync(Arg.Any<Expression<Func<UserLocation, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(call => _rows.Any(call.Arg<Expression<Func<UserLocation, bool>>>().Compile()));
        _links.FindAsync(Arg.Any<Expression<Func<UserLocation, bool>>>(), Arg.Any<CancellationToken>(), Arg.Any<bool>())
            .Returns(call => Task.FromResult<IEnumerable<UserLocation?>>(
                _rows.Where(call.Arg<Expression<Func<UserLocation, bool>>>().Compile()).Cast<UserLocation?>().ToList()));
        _links.Insert(Arg.Do<UserLocation>(_rows.Add));
        _links.Delete(Arg.Do<UserLocation>(l => _rows.Remove(l)));
        _links.GetForLocationsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<IReadOnlyList<LocationUserInfo>>(_rows
                .Select(r => (r, u: _accounts.Single(a => a.Id == r.UserId)))
                .Select(x => new LocationUserInfo(
                    x.r.LocationId, x.u.Id, x.u.Email.Value, x.u.FirstName, x.u.LastName, x.r.Role))
                .ToList()));
        _users.FindAsync(Arg.Any<Expression<Func<User, bool>>>(), Arg.Any<CancellationToken>(), Arg.Any<bool>())
            .Returns(call => Task.FromResult<IEnumerable<User?>>(
                _accounts.Where(call.Arg<Expression<Func<User, bool>>>().Compile()).Cast<User?>().ToList()));
    }

    private User Account(string email, bool active = true)
    {
        var user = new User(Guid.NewGuid(), "First", email[..4], "hash", EmailAddress.Create(email).Value, active);
        _accounts.Add(user);
        return user;
    }

    private Task<Result<LocationMemberResponse>> Add(User caller, string email, bool isAdmin = false) =>
        new AddViewerCommandHandler(_locations, _links, _users, NullLogger<AddViewerCommandHandler>.Instance)
            .Handle(new AddViewerCommand(_location.Id, email, caller.Id, isAdmin), default);

    private Task<Result<ViewerRemoved>> Remove(User caller, Guid userId, bool isAdmin = false) =>
        new RemoveViewerCommandHandler(_locations, _links, NullLogger<RemoveViewerCommandHandler>.Instance)
            .Handle(new RemoveViewerCommand(_location.Id, userId, caller.Id, isAdmin), default);

    private Task<Result<IReadOnlyList<LocationMemberResponse>>> Members(User caller, bool isAdmin = false) =>
        new GetLocationMembersQueryHandler(_locations, _links)
            .Handle(new GetLocationMembersQuery(_location.Id, caller.Id, isAdmin), default);

    [Fact]
    public async Task Members_ListsOwnersFirstThenViewers()
    {
        Result<IReadOnlyList<LocationMemberResponse>> result = await Members(_owner);

        Assert.Equal(["owner", "viewer"], result.Value.Select(m => m.Role));
        Assert.Equal(_owner.Id, result.Value[0].UserId);
        Assert.Equal("viewer@example.com", result.Value[1].Email);
    }

    [Fact]
    public async Task Members_ForAViewer_IsForbidden() =>
        Assert.Equal("Location.Forbidden", (await Members(_viewer)).Error.Code);

    [Fact]
    public async Task Members_ForAStranger_IsNotFound() =>
        Assert.Equal("Location.NotFound", (await Members(_kari)).Error.Code);

    [Fact]
    public async Task Add_ByEmail_LinksTheAccountAsViewer()
    {
        Result<LocationMemberResponse> result = await Add(_owner, " Kari@Example.com ");

        Assert.True(result.IsSuccess);
        Assert.Equal("viewer", result.Value.Role);
        Assert.Contains(_rows, r => r.UserId == _kari.Id && r.Role == LocationRole.Viewer);
    }

    [Fact]
    public async Task Add_UnknownOrInactiveEmail_IsUserNotFound()
    {
        Account("gone@example.com", active: false);

        Assert.Equal("User.NotFound", (await Add(_owner, "nobody@example.com")).Error.Code);
        Assert.Equal("User.NotFound", (await Add(_owner, "gone@example.com")).Error.Code);
        Assert.Equal(2, _rows.Count);
    }

    [Theory]
    [InlineData("owner@example.com")]
    [InlineData("viewer@example.com")]
    public async Task Add_SomeoneAlreadyLinked_IsAlreadyLinked(string email)
    {
        Result<LocationMemberResponse> result = await Add(_owner, email);

        Assert.Equal("Location.AlreadyLinked", result.Error.Code);
        Assert.Equal(ErrorType.Conflict, result.Error.Type);
    }

    [Fact]
    public async Task Add_ByAViewer_IsForbidden() =>
        Assert.Equal("Location.Forbidden", (await Add(_viewer, "kari@example.com")).Error.Code);

    [Fact]
    public async Task Remove_AViewer_RemovesTheLink()
    {
        Result<ViewerRemoved> result = await Remove(_owner, _viewer.Id);

        Assert.True(result.IsSuccess);
        Assert.DoesNotContain(_rows, r => r.UserId == _viewer.Id);
    }

    [Fact]
    public async Task Remove_AnOwner_IsAdminOnly()
    {
        Result<ViewerRemoved> result = await Remove(_owner, _owner.Id);

        Assert.Equal("Location.OwnerLinkAdminOnly", result.Error.Code);
        Assert.Contains(_rows, r => r.UserId == _owner.Id);
    }

    [Fact]
    public async Task Remove_SomeoneNotLinked_IsMemberNotFound() =>
        Assert.Equal("Location.MemberNotFound", (await Remove(_owner, _kari.Id)).Error.Code);

    [Fact]
    public async Task Admin_MayManageAnyLocation()
    {
        User admin = Account("admin@example.com");

        Assert.True((await Members(admin, isAdmin: true)).IsSuccess);
        Assert.True((await Add(admin, "kari@example.com", isAdmin: true)).IsSuccess);
        Assert.True((await Remove(admin, _kari.Id, isAdmin: true)).IsSuccess);
    }
}
