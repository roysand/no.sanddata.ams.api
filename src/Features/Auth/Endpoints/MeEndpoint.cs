using System.Security.Claims;
using FastEndpoints;
using Infrastructure.Authentication;
using Microsoft.AspNetCore.Http;

namespace Features.Auth.Endpoints;

public class MeEndpoint : EndpointWithoutRequest<MeResponse>
{
    public override void Configure()
    {
        Get("/api/auth/me");
        Tags("Auth");
        Description(b => b.WithTags("Auth"));
        Summary(s =>
        {
            s.Summary = "Get current user";
            s.Description = "Returns the email and roles of the authenticated user, and whether they must change " +
                            "their password before anything else (spec 025)";
        });
    }

    public override Task HandleAsync(CancellationToken ct)
    {
        string email = User.FindFirst(ClaimTypes.Email)?.Value ?? string.Empty;
        string[] roles = User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToArray();

        bool mustChangePassword = User.HasClaim(c => c.Type == SessionValidator.PasswordChangeRequiredClaim);

        Response = new MeResponse(email, roles, mustChangePassword);
        return Task.CompletedTask;
    }
}

public record MeResponse(string Email, string[] Roles, bool MustChangePassword);
