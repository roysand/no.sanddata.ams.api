using System.Linq.Expressions;
using Application.Common.Interfaces.Repositories;
using Domain.Common;
using Domain.Common.Entities;
using Features.Users.Commands;
using Features.Users.Handlers;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Features.Tests.Users;

/// <summary>Spec 025 US1: an Admin switches an account between User and PowerUser; an owner keeps PowerUser.</summary>
public class PowerUserRoleHandlerTests
{
    private readonly UserFixture _fx = new();
    private readonly IUserLocationRepository<UserLocation> _links = Substitute.For<IUserLocationRepository<UserLocation>>();
    private readonly HashSet<Guid> _owners = [];
    private readonly GrantPowerUserCommandHandler _grant;
    private readonly RevokePowerUserCommandHandler _revoke;
    private readonly RevokeAdminCommandHandler _revokeAdmin;
    private readonly User _admin;

    public PowerUserRoleHandlerTests()
    {
        _grant = new GrantPowerUserCommandHandler(_fx.UserRepository, _fx.RoleRepository, _fx.UserRoleRepository,
            Substitute.For<ILogger<GrantPowerUserCommandHandler>>());
        _revoke = new RevokePowerUserCommandHandler(_fx.UserRepository, _fx.RoleRepository, _fx.UserRoleRepository,
            _links, Substitute.For<ILogger<RevokePowerUserCommandHandler>>());
        _revokeAdmin = new RevokeAdminCommandHandler(_fx.UserRepository, _fx.RoleRepository, _fx.UserRoleRepository,
            _links, Substitute.For<ILogger<RevokeAdminCommandHandler>>());
        _fx.UserRepository.ExistsAsync(Arg.Any<Expression<Func<User, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(_fx.Users.Any(call.Arg<Expression<Func<User, bool>>>().Compile())));
        _links.OwnsAnyLocationAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(_owners.Contains(call.Arg<Guid>())));

        _admin = _fx.AddUser("admin@example.com", isAdmin: true);
    }

    private Caller AdminCaller => new(_admin.Id, true);

    [Fact]
    public async Task Grant_User_BecomesPowerUserAndKeepsUser()
    {
        User user = _fx.AddUser("user@example.com");

        Result<AdminRoleChangeResponse> result =
            await _grant.Handle(new GrantPowerUserCommand(user.Id, AdminCaller), CancellationToken.None);

        Assert.True(result.Value.Changed);
        Assert.True(_fx.IsPowerUser(user));
        Assert.Contains(_fx.UserRoles, ur => ur.UserId == user.Id && ur.RoleId == _fx.UserRole.Id);
    }

    [Fact]
    public async Task Grant_AlreadyPowerUser_IsIdempotent()
    {
        User user = _fx.AddUser("user@example.com", isPowerUser: true);
        int rows = _fx.UserRoles.Count;

        Result<AdminRoleChangeResponse> result =
            await _grant.Handle(new GrantPowerUserCommand(user.Id, AdminCaller), CancellationToken.None);

        Assert.False(result.Value.Changed);
        Assert.Equal(rows, _fx.UserRoles.Count);
    }

    [Fact]
    public async Task Grant_UnknownUser_ReturnsNotFound()
    {
        Result<AdminRoleChangeResponse> result =
            await _grant.Handle(new GrantPowerUserCommand(Guid.NewGuid(), AdminCaller), CancellationToken.None);

        Assert.Equal("User.NotFound", result.Error.Code);
    }

    [Fact]
    public async Task Revoke_PowerUserWithoutLocations_BecomesUser()
    {
        User user = _fx.AddUser("user@example.com", isPowerUser: true);

        Result<AdminRoleChangeResponse> result =
            await _revoke.Handle(new RevokePowerUserCommand(user.Id, AdminCaller), CancellationToken.None);

        Assert.True(result.Value.Changed);
        Assert.False(_fx.IsPowerUser(user));
        Assert.Contains(_fx.UserRoles, ur => ur.UserId == user.Id && ur.RoleId == _fx.UserRole.Id);
    }

    [Fact]
    public async Task Revoke_NotAPowerUser_SucceedsWithoutChange()
    {
        User user = _fx.AddUser("user@example.com");

        Result<AdminRoleChangeResponse> result =
            await _revoke.Handle(new RevokePowerUserCommand(user.Id, AdminCaller), CancellationToken.None);

        Assert.False(result.Value.Changed);
    }

    [Fact]
    public async Task Revoke_PowerUserWhoOwnsALocation_ReturnsOwnsLocationsConflict()
    {
        User user = _fx.AddUser("user@example.com", isPowerUser: true);
        _owners.Add(user.Id);

        Result<AdminRoleChangeResponse> result =
            await _revoke.Handle(new RevokePowerUserCommand(user.Id, AdminCaller), CancellationToken.None);

        Assert.Equal("User.OwnsLocations", result.Error.Code);
        Assert.Equal(ErrorType.Conflict, result.Error.Type);
        Assert.True(_fx.IsPowerUser(user));
    }

    [Fact]
    public async Task Revoke_AdminWhoOwnsALocation_MayLosePowerUser()
    {
        User other = _fx.AddUser("other@example.com", isAdmin: true, isPowerUser: true);
        _owners.Add(other.Id);

        Result<AdminRoleChangeResponse> result =
            await _revoke.Handle(new RevokePowerUserCommand(other.Id, AdminCaller), CancellationToken.None);

        Assert.True(result.Value.Changed);
    }

    [Fact]
    public async Task RevokeAdmin_OwnerWithoutPowerUser_ReturnsOwnsLocationsConflict()
    {
        User other = _fx.AddUser("other@example.com", isAdmin: true);
        _owners.Add(other.Id);

        Result<AdminRoleChangeResponse> result =
            await _revokeAdmin.Handle(new RevokeAdminCommand(other.Id, AdminCaller), CancellationToken.None);

        Assert.Equal("User.OwnsLocations", result.Error.Code);
        Assert.True(_fx.IsAdmin(other));
    }

    [Fact]
    public async Task RevokeAdmin_OwnerWithPowerUser_FallsBackToPowerUser()
    {
        User other = _fx.AddUser("other@example.com", isAdmin: true, isPowerUser: true);
        _owners.Add(other.Id);

        Result<AdminRoleChangeResponse> result =
            await _revokeAdmin.Handle(new RevokeAdminCommand(other.Id, AdminCaller), CancellationToken.None);

        Assert.True(result.Value.Changed);
        Assert.False(_fx.IsAdmin(other));
        Assert.True(_fx.IsPowerUser(other));
    }
}
