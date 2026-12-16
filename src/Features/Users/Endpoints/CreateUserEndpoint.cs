using Application.CQRS;
using Domain.Common;
using FastEndpoints;
using Features.Users.Commands;
using Features.Users.Mappers;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;

namespace Features.Users.Endpoints;

public class CreateUserEndpoint : Endpoint<CreateUserRequest, CreateUserResponse>
{
    private readonly IDispatcher _dispatcher;

    public CreateUserEndpoint(IDispatcher dispatcher) => _dispatcher = dispatcher;

    public override void Configure()
    {
        Post("/api/users");
        Tags("Users");
        Description(b => b.WithTags("Users"));
        AuthSchemes(JwtBearerDefaults.AuthenticationScheme);
        Roles(RoleNames.Admin);
        Summary(s =>
        {
            s.Summary = "Create a new user";
            s.Description = "Register a new user in the system. The user will be created with IsActive set to true. " +
                            "Role is User (default) or PowerUser (spec 025). The user must change the password " +
                            "at first sign-in.";
            s.ExampleRequest = new CreateUserRequest(
                "John", "Doe", "john.doe@example.com", "SecurePass123!", RoleNames.PowerUser);
            s.Response(201, "User created successfully");
            s.Response(401, "Not signed in");
            s.Response(403, "Administrator role required");
            s.Response(409, "User with this email already exists");
            s.Response(400, "Invalid request data");
        });
    }

    public override async Task HandleAsync(CreateUserRequest req, CancellationToken ct)
    {
        CreateUserCommand command = UserMapper.ToCreateCommand(req);
        Result<CreateUserResponse> result = await _dispatcher.Send(command, ct);

        if (!result.IsSuccess)
        {
            AddError(result.Error.Description, result.Error.Code);
            ThrowIfAnyErrors(result.Error.Type switch
            {
                ErrorType.Conflict => 409,
                ErrorType.Validation => 400,
                _ => 400
            });
        }

        // Set 201 Created status and Location header
        HttpContext.Response.StatusCode = 201;
        HttpContext.Response.Headers.Location = $"/api/users/{result.Value.Id}";

        Response = result.Value;
    }
}

public record CreateUserRequest(
    string FirstName,
    string LastName,
    string Email,
    string Password,
    string? Role = null
);
