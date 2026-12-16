using System.Linq.Expressions;
using Application.Common.Interfaces.Repositories;
using Domain.Common;
using Domain.Common.Entities;
using Domain.Common.ValueObjects;
using Features.Auth.Commands;
using Features.Auth.Handlers;
using Infrastructure.Authentication;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Features.Tests.Auth;

/// <summary>Spec 025: sign-in and the token refresh tell the client a password change is required.</summary>
public class MustChangePasswordResponseTests
{
    private readonly IUserRepository<User> _users = Substitute.For<IUserRepository<User>>();
    private readonly IRefreshTokenRepository _refreshTokens = Substitute.For<IRefreshTokenRepository>();
    private readonly IJwtTokenService _jwt = Substitute.For<IJwtTokenService>();
    private readonly IPasswordHasher _hasher = Substitute.For<IPasswordHasher>();
    private readonly User _user = new(
        Guid.NewGuid(), "Kari", "Nordmann", "hash", EmailAddress.Create("kari@example.com").Value, true);

    public MustChangePasswordResponseTests()
    {
        _users.FindAsync(Arg.Any<Expression<Func<User, bool>>>(), Arg.Any<CancellationToken>(), Arg.Any<bool>())
            .Returns(Task.FromResult<IEnumerable<User?>>([_user]));
        _hasher.VerifyPassword("pw", "hash").Returns(true);
        _jwt.GenerateToken(Arg.Any<User>(), Arg.Any<IEnumerable<Role>>()).Returns("access");
        _jwt.GenerateRefreshToken().Returns("refresh");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Login_AnswersMustChangePassword(bool mustChange)
    {
        if (mustChange)
        {
            _user.MarkCreatedByAdmin();
        }

        Result<LoginResponse> result = await new LoginCommandHandler(
                _users, _refreshTokens, _jwt, _hasher, NullLogger<LoginCommandHandler>.Instance)
            .Handle(new LoginCommand("kari@example.com", "pw"), default);

        Assert.Equal(mustChange, result.Value.MustChangePassword);
    }

    [Fact]
    public async Task Refresh_AnswersMustChangePassword()
    {
        _user.MarkCreatedByAdmin();
        var token = new RefreshToken
        {
            UserId = _user.Id, Token = "old", ExpiresAt = DateTime.UtcNow.AddDays(1), CreatedAt = DateTime.UtcNow
        };
        _refreshTokens.FindAsync(Arg.Any<Expression<Func<RefreshToken, bool>>>(), Arg.Any<CancellationToken>(), Arg.Any<bool>())
            .Returns(Task.FromResult<IEnumerable<RefreshToken?>>([token]));

        Result<RefreshTokenResponse> result = await new RefreshTokenCommandHandler(_refreshTokens, _users, _jwt)
            .Handle(new RefreshTokenCommand("old"), default);

        Assert.True(result.Value.MustChangePassword);
    }
}
