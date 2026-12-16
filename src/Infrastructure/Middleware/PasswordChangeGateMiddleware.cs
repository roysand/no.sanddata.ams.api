using System.Security.Claims;
using System.Text.Json;
using Infrastructure.Authentication;
using Infrastructure.Logging;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;

namespace Infrastructure.Middleware;

/// <summary>
/// While a user must change their password (an Admin set it), only three calls get through (spec 025, research R5):
/// <c>GET /api/auth/me</c>, <c>POST /api/auth/refresh</c> and <c>PUT /api/users/{own id}/password</c>. Everything
/// else gets 403 <c>Auth.PasswordChangeRequired</c>. Anonymous calls and API-key calls never carry the claim.
/// </summary>
public sealed class PasswordChangeGateMiddleware(RequestDelegate next, ILogger<PasswordChangeGateMiddleware> logger)
{
    public const string ErrorCode = "Auth.PasswordChangeRequired";
    private const string Message = "You must change your password before you can do anything else";

    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.User.HasClaim(c => c.Type == SessionValidator.PasswordChangeRequiredClaim) || IsAllowed(context))
        {
            await next(context);
            return;
        }

        Guid.TryParse(context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out Guid userId);
        string template = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "unknown";
        LogMessages.PasswordChangeRequiredRefused(logger, userId, context.Request.Method, template);

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "application/problem+json";
        await context.Response.WriteAsync(JsonSerializer.Serialize(new
        {
            statusCode = StatusCodes.Status403Forbidden,
            message = Message,
            errors = new Dictionary<string, string[]> { ["generalErrors"] = [Message] },
            code = ErrorCode
        }));
    }

    private static bool IsAllowed(HttpContext context)
    {
        string method = context.Request.Method;
        string path = (context.Request.Path.Value ?? string.Empty).TrimEnd('/');

        if (HttpMethods.IsGet(method) && path.Equals("/api/auth/me", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (HttpMethods.IsPost(method) && path.Equals("/api/auth/refresh", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // PUT /api/users/{own id}/password
        string[] parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return HttpMethods.IsPut(method)
               && parts.Length == 4
               && parts[0].Equals("api", StringComparison.OrdinalIgnoreCase)
               && parts[1].Equals("users", StringComparison.OrdinalIgnoreCase)
               && parts[3].Equals("password", StringComparison.OrdinalIgnoreCase)
               && Guid.TryParse(parts[2], out Guid target)
               && Guid.TryParse(context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out Guid caller)
               && target == caller;
    }
}
