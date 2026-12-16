using Application.Common.Interfaces.Repositories;
using Domain.Common;
using Domain.Common.Entities;
using Features.Users.Commands;
using Features.Users.Handlers;
using Infrastructure.Authentication;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Features.Tests.Users;

public class ChangePasswordCommandHandlerTests
{
    private readonly UserFixture _fx = new();
    private readonly IPasswordHasher _hasher = Substitute.For<IPasswordHasher>();
    private readonly ChangePasswordCommandHandler _handler;
    private readonly IRefreshTokenRepository _refreshTokens = Substitute.For<IRefreshTokenRepository>();
    private readonly TimeProvider _time = Substitute.For<TimeProvider>();
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 10, 30, 15, 700, TimeSpan.Zero);

    public ChangePasswordCommandHandlerTests()
    {
        _time.GetUtcNow().Returns(Now);
        _handler = new ChangePasswordCommandHandler(_fx.UserRepository, _hasher, _fx.RoleRepository,
            _fx.UserRoleRepository, _refreshTokens, _time, Substitute.For<ILogger<ChangePasswordCommandHandler>>());
        _hasher.VerifyPassword("current", Arg.Any<string>()).Returns(true);
        _hasher.VerifyPassword(Arg.Is<string>(p => p != "current"), Arg.Any<string>()).Returns(false);
        _hasher.HashPassword("NewPassw0rd!").Returns("new-hash");
    }

    [Fact]
    public async Task Handle_OwnPasswordWithCorrectCurrent_Succeeds()
    {
        User me = _fx.AddUser("me@example.com");

        Result<ChangePasswordResponse> result = await _handler.Handle(
            new ChangePasswordCommand(me.Id, "current", "NewPassw0rd!", new Caller(me.Id, false)), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("new-hash", me.PasswordHash);
    }

    [Fact]
    public async Task Handle_OwnPasswordWithoutCurrent_IsRejected()
    {
        User me = _fx.AddUser("me@example.com");

        Result<ChangePasswordResponse> result = await _handler.Handle(
            new ChangePasswordCommand(me.Id, null, "NewPassw0rd!", new Caller(me.Id, false)), CancellationToken.None);

        Assert.Equal("User.CurrentPasswordRequired", result.Error.Code);
        Assert.Equal("hash", me.PasswordHash);
    }

    [Fact]
    public async Task Handle_OwnPasswordWithWrongCurrent_IsRejected()
    {
        User me = _fx.AddUser("me@example.com");

        Result<ChangePasswordResponse> result = await _handler.Handle(
            new ChangePasswordCommand(me.Id, "wrong", "NewPassw0rd!", new Caller(me.Id, false)), CancellationToken.None);

        Assert.Equal("User.InvalidPassword", result.Error.Code);
    }

    [Fact]
    public async Task Handle_AdminResetsAnotherUsersPassword_NeedsNoCurrentPassword()
    {
        User admin = _fx.AddUser("admin@example.com", isAdmin: true);
        User other = _fx.AddUser("other@example.com");

        Result<ChangePasswordResponse> result = await _handler.Handle(
            new ChangePasswordCommand(other.Id, null, "NewPassw0rd!", new Caller(admin.Id, true)), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("new-hash", other.PasswordHash);
    }

    [Fact]
    public async Task Handle_AdminChangingOwnPassword_StillNeedsCurrentPassword()
    {
        User admin = _fx.AddUser("admin@example.com", isAdmin: true);

        Result<ChangePasswordResponse> result = await _handler.Handle(
            new ChangePasswordCommand(admin.Id, null, "NewPassw0rd!", new Caller(admin.Id, true)), CancellationToken.None);

        Assert.Equal("User.CurrentPasswordRequired", result.Error.Code);
    }

    [Fact]
    public async Task Handle_OtherAccountAsNonAdmin_ReturnsNotFound()
    {
        User me = _fx.AddUser("me@example.com");
        User other = _fx.AddUser("other@example.com");

        Result<ChangePasswordResponse> result = await _handler.Handle(
            new ChangePasswordCommand(other.Id, "current", "NewPassw0rd!", new Caller(me.Id, false)), CancellationToken.None);

        Assert.Equal("User.NotFound", result.Error.Code);
        Assert.Equal("hash", other.PasswordHash);
    }

    [Fact]
    public async Task Handle_InactiveAccount_IsRejected()
    {
        User admin = _fx.AddUser("admin@example.com", isAdmin: true);
        User inactive = _fx.AddUser("off@example.com", isActive: false);

        Result<ChangePasswordResponse> result = await _handler.Handle(
            new ChangePasswordCommand(inactive.Id, null, "NewPassw0rd!", new Caller(admin.Id, true)), CancellationToken.None);

        Assert.Equal("User.Inactive", result.Error.Code);
    }

    // ---- spec 025 ---------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AdminReset_RequiresAChangeAndEndsEverySession(bool targetIsPowerUser)
    {
        User admin = _fx.AddUser("admin@example.com", isAdmin: true);
        User other = _fx.AddUser("other@example.com", isPowerUser: targetIsPowerUser);

        Result<ChangePasswordResponse> result = await _handler.Handle(
            new ChangePasswordCommand(other.Id, null, "NewPassw0rd!", new Caller(admin.Id, true)), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(other.MustChangePassword);
        Assert.Equal(new DateTime(2026, 12, 16, 10, 30, 15, DateTimeKind.Utc), other.SessionsRevokedAt);
        await _refreshTokens.Received(1).RevokeAllUserTokensAsync(other.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AdminReset_OfAnotherAdmin_IsRefusedAndNothingChanges()
    {
        User admin = _fx.AddUser("admin@example.com", isAdmin: true);
        User otherAdmin = _fx.AddUser("admin2@example.com", isAdmin: true);

        Result<ChangePasswordResponse> result = await _handler.Handle(
            new ChangePasswordCommand(otherAdmin.Id, null, "NewPassw0rd!", new Caller(admin.Id, true)),
            CancellationToken.None);

        Assert.Equal("User.AdminPasswordReset", result.Error.Code);
        Assert.Equal("hash", otherAdmin.PasswordHash);
        Assert.False(otherAdmin.MustChangePassword);
        await _fx.UserRepository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await _refreshTokens.DidNotReceive().RevokeAllUserTokensAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SelfChange_ClearsTheFlagAndKeepsSessions()
    {
        User admin = _fx.AddUser("admin@example.com", isAdmin: true);
        User me = _fx.AddUser("me@example.com");
        await _handler.Handle(
            new ChangePasswordCommand(me.Id, null, "NewPassw0rd!", new Caller(admin.Id, true)), CancellationToken.None);
        DateTime? revokedAt = me.SessionsRevokedAt;
        _refreshTokens.ClearReceivedCalls();
        _hasher.VerifyPassword("current", "new-hash").Returns(true);

        Result<ChangePasswordResponse> result = await _handler.Handle(
            new ChangePasswordCommand(me.Id, "current", "NewPassw0rd!", new Caller(me.Id, false)), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.False(me.MustChangePassword);
        Assert.Equal(revokedAt, me.SessionsRevokedAt);
        await _refreshTokens.DidNotReceive().RevokeAllUserTokensAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }
}
