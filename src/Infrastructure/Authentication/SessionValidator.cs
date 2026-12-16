using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Domain.Common.Entities;
using Infrastructure.Database;
using Infrastructure.Logging;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Infrastructure.Authentication;

/// <summary>The two columns of a user the session check reads (spec 025, research R4).</summary>
public sealed record SessionState(bool MustChangePassword, DateTime? SessionsRevokedAt);

public interface ISessionStateReader
{
    /// <returns>Null when the user does not exist.</returns>
    Task<SessionState?> GetAsync(Guid userId, CancellationToken ct);
}

internal sealed class EfSessionStateReader(ApplicationDbContext db) : ISessionStateReader
{
    public Task<SessionState?> GetAsync(Guid userId, CancellationToken ct) =>
        db.Set<User>()
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new SessionState(u.MustChangePassword, u.SessionsRevokedAt))
            .FirstOrDefaultAsync(ct)!;
}

/// <summary>
/// Runs on every valid access token (spec 025, research R4–R5). A token issued before the user's last Admin password
/// reset is refused (401), and a user who must change their password gets the <see cref="PasswordChangeRequiredClaim"/>
/// claim, which <c>PasswordChangeGateMiddleware</c> acts on. Both are read from the database, so the same token works
/// again as soon as the password is changed.
/// </summary>
public static class SessionValidator
{
    public const string PasswordChangeRequiredClaim = "pwd_change_required";

    public static async Task OnTokenValidated(TokenValidatedContext context)
    {
        IServiceProvider services = context.HttpContext.RequestServices;
        DateTime issuedAt = context.SecurityToken switch
        {
            JsonWebToken jwt => jwt.IssuedAt,
            JwtSecurityToken jwt => jwt.IssuedAt,
            _ => DateTime.MinValue
        };

        string? failure = await ValidateAsync(
            context.Principal!,
            issuedAt,
            services.GetRequiredService<ISessionStateReader>(),
            services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(SessionValidator)),
            context.HttpContext.RequestAborted);
        if (failure is not null)
        {
            context.Fail(failure);
        }
    }

    /// <param name="issuedAtUtc">The token's iat; <see cref="DateTime.MinValue"/> when it has none.</param>
    /// <returns>Null when the token may be used, otherwise the reason code it is refused with.</returns>
    public static async Task<string?> ValidateAsync(
        ClaimsPrincipal principal, DateTime issuedAtUtc, ISessionStateReader reader, ILogger logger, CancellationToken ct)
    {
        if (!Guid.TryParse(principal.FindFirst(ClaimTypes.NameIdentifier)?.Value, out Guid userId))
        {
            return "NoUserId";
        }

        SessionState? state = await reader.GetAsync(userId, ct);
        if (state is null)
        {
            LogMessages.SessionRevoked(logger, userId, "UserNotFound");
            return "UserNotFound";
        }

        if (state.SessionsRevokedAt is { } revokedAt && issuedAtUtc < revokedAt)
        {
            LogMessages.SessionRevoked(logger, userId, "SessionRevoked");
            return "SessionRevoked";
        }

        if (state.MustChangePassword && principal.Identity is ClaimsIdentity identity)
        {
            identity.AddClaim(new Claim(PasswordChangeRequiredClaim, "true"));
        }

        return null;
    }
}
