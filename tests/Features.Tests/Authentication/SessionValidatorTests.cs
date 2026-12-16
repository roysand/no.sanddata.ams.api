using System.Security.Claims;
using Infrastructure.Authentication;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Features.Tests.Authentication;

/// <summary>Spec 025, research R4: the check every access token goes through after it is validated.</summary>
public class SessionValidatorTests
{
    private static readonly DateTime ResetAt = new(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);
    private readonly ISessionStateReader _reader = Substitute.For<ISessionStateReader>();
    private readonly Guid _userId = Guid.NewGuid();

    private ClaimsPrincipal Principal() =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, _userId.ToString())], "Bearer"));

    private void State(bool mustChange, DateTime? revokedAt) =>
        _reader.GetAsync(_userId, Arg.Any<CancellationToken>()).Returns(new SessionState(mustChange, revokedAt));

    private Task<string?> Validate(ClaimsPrincipal principal, DateTime issuedAt) =>
        SessionValidator.ValidateAsync(principal, issuedAt, _reader, NullLogger.Instance, default);

    [Fact]
    public async Task TokenIssuedBeforeTheReset_IsRefused()
    {
        State(false, ResetAt);

        Assert.Equal("SessionRevoked", await Validate(Principal(), ResetAt.AddSeconds(-1)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(60)]
    public async Task TokenIssuedAtOrAfterTheReset_IsAccepted(int secondsAfter)
    {
        State(false, ResetAt);

        Assert.Null(await Validate(Principal(), ResetAt.AddSeconds(secondsAfter)));
    }

    [Fact]
    public async Task NeverReset_IsAccepted()
    {
        State(false, null);

        Assert.Null(await Validate(Principal(), DateTime.MinValue));
    }

    [Fact]
    public async Task MustChangePassword_AddsTheClaim()
    {
        State(true, ResetAt);
        ClaimsPrincipal principal = Principal();

        Assert.Null(await Validate(principal, ResetAt));
        Assert.True(principal.HasClaim(SessionValidator.PasswordChangeRequiredClaim, "true"));
    }

    [Fact]
    public async Task NoChangeRequired_AddsNoClaim()
    {
        State(false, null);
        ClaimsPrincipal principal = Principal();

        await Validate(principal, ResetAt);

        Assert.False(principal.HasClaim(c => c.Type == SessionValidator.PasswordChangeRequiredClaim));
    }

    [Fact]
    public async Task UnknownUser_IsRefused()
    {
        _reader.GetAsync(_userId, Arg.Any<CancellationToken>()).Returns((SessionState?)null);

        Assert.Equal("UserNotFound", await Validate(Principal(), ResetAt));
    }
}
