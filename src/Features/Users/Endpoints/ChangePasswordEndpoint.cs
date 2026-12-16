using Application.CQRS;
using Domain.Common;
using FastEndpoints;
using Features.Users.Commands;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;

namespace Features.Users.Endpoints;

public class ChangePasswordEndpoint : Endpoint<ChangePasswordRequest>
{
    private readonly IDispatcher _dispatcher;

    public ChangePasswordEndpoint(IDispatcher dispatcher) => _dispatcher = dispatcher;

    public override void Configure()
    {
        Put("/api/users/{id}/password");
        Tags("Users");
        Description(b => b.WithTags("Users"));
        AuthSchemes(JwtBearerDefaults.AuthenticationScheme);
        Summary(s =>
        {
            s.Summary = "Change user password";
            s.Description = "Change a password. Your own password requires the current password; an administrator can reset another account without it.";
            s.ExampleRequest = new ChangePasswordRequest(Guid.NewGuid(), "OldPassword123!", "NewSecurePass456!");
            s.Response(200, "Password changed successfully");
            s.Response(401, "Not signed in");
            s.Response(404, "User not found");
            s.Response(400, "Invalid request or current password incorrect");
        });
    }

    public override async Task HandleAsync(ChangePasswordRequest req, CancellationToken ct)
    {
        var command = new ChangePasswordCommand(req.Id, req.CurrentPassword, req.NewPassword, Caller.From(User));
        Result<ChangePasswordResponse> result = await _dispatcher.Send(command, ct);

        if (!result.IsSuccess)
        {
            AddError(result.Error.Description, result.Error.Code);
            ThrowIfAnyErrors(result.Error.Code == "User.AdminPasswordReset" ? 403 : result.Error.Type switch
            {
                ErrorType.NotFound => 404,
                ErrorType.Validation => 400,
                _ => 400
            });
        }

        // Success - FastEndpoints will automatically send 200 OK
    }
}

public record ChangePasswordRequest(
    Guid Id,
    string? CurrentPassword,
    string NewPassword
);
