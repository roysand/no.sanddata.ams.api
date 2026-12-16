using System.Security.Claims;
using Application.CQRS;
using Domain.Common;
using FastEndpoints;
using Features.Locations.Commands;
using Features.Locations.Handlers;
using Features.Locations.Queries;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;

namespace Features.Locations.Endpoints;

/// <summary>Spec 025, FR-014: an owner (a PowerUser) or an Admin manages who may see a location.</summary>
public class GetLocationMembersEndpoint : EndpointWithoutRequest<IReadOnlyList<LocationMemberResponse>>
{
    private readonly IDispatcher _dispatcher;

    public GetLocationMembersEndpoint(IDispatcher dispatcher) => _dispatcher = dispatcher;

    public override void Configure()
    {
        Get("/api/locations/{id}/members");
        Tags("Locations");
        Description(b => b.WithTags("Locations"));
        AuthSchemes(JwtBearerDefaults.AuthenticationScheme);
        Roles(RoleNames.PowerUser, RoleNames.Admin);
        Summary(s =>
        {
            s.Summary = "List who has access to a location (owner or admin)";
            s.Description = "Owners first, then viewers. role is owner or viewer.";
            s.Response(200, "Members found");
            s.Response(401, "Not signed in");
            s.Response(403, "PowerUser or Administrator role required, or a viewer of the location (Location.Forbidden)");
            s.Response(404, "Location not found");
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var userId = Guid.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

        Result<IReadOnlyList<LocationMemberResponse>> result = await _dispatcher.Send(
            new GetLocationMembersQuery(Route<Guid>("id"), userId, User.IsInRole(RoleNames.Admin)), ct);

        if (!result.IsSuccess)
        {
            AddError(result.Error.Description, result.Error.Code);
            ThrowIfAnyErrors(LocationMemberAccess.StatusOf(result.Error));
        }

        Response = result.Value;
    }
}

/// <param name="Id">The location, from the route.</param>
/// <param name="Email">The e-mail address of an existing account.</param>
public record AddViewerRequest(Guid Id, string Email)
{
    public override string ToString() => $"AddViewerRequest(Id={Id})";
}

public class AddViewerValidator : Validator<AddViewerRequest>
{
    public AddViewerValidator() => RuleFor(x => x.Email)
            .NotEmpty().WithMessage("Email is required")
            .EmailAddress().WithMessage("A valid email is required")
            .MaximumLength(255).WithMessage("Email must not exceed 255 characters");
}

public class AddViewerEndpoint : Endpoint<AddViewerRequest, LocationMemberResponse>
{
    private readonly IDispatcher _dispatcher;

    public AddViewerEndpoint(IDispatcher dispatcher) => _dispatcher = dispatcher;

    public override void Configure()
    {
        Post("/api/locations/{id}/viewers");
        Tags("Locations");
        Description(b => b.WithTags("Locations"));
        AuthSchemes(JwtBearerDefaults.AuthenticationScheme);
        Roles(RoleNames.PowerUser, RoleNames.Admin);
        Summary(s =>
        {
            s.Summary = "Let an existing account see a location (owner or admin)";
            s.Description = "Adds the account with this e-mail address as viewer: it can see the location's data, " +
                            "usage and cost, and change nothing.";
            s.Response(201, "Viewer added");
            s.Response(400, "Missing or invalid e-mail address");
            s.Response(401, "Not signed in");
            s.Response(403, "PowerUser or Administrator role required, or a viewer of the location (Location.Forbidden)");
            s.Response(404, "Location not found, or no active account has that e-mail address (User.NotFound)");
            s.Response(409, "The account already has access to the location (Location.AlreadyLinked)");
        });
    }

    public override async Task HandleAsync(AddViewerRequest req, CancellationToken ct)
    {
        var userId = Guid.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

        Result<LocationMemberResponse> result = await _dispatcher.Send(
            new AddViewerCommand(req.Id, req.Email, userId, User.IsInRole(RoleNames.Admin)), ct);

        if (!result.IsSuccess)
        {
            AddError(result.Error.Description, result.Error.Code);
            ThrowIfAnyErrors(LocationMemberAccess.StatusOf(result.Error));
        }

        HttpContext.Response.StatusCode = StatusCodes.Status201Created;
        Response = result.Value;
    }
}

public class RemoveViewerEndpoint : EndpointWithoutRequest
{
    private readonly IDispatcher _dispatcher;

    public RemoveViewerEndpoint(IDispatcher dispatcher) => _dispatcher = dispatcher;

    public override void Configure()
    {
        Delete("/api/locations/{id}/viewers/{userId}");
        Tags("Locations");
        Description(b => b.WithTags("Locations"));
        AuthSchemes(JwtBearerDefaults.AuthenticationScheme);
        Roles(RoleNames.PowerUser, RoleNames.Admin);
        Summary(s =>
        {
            s.Summary = "Take a viewer's access to a location away (owner or admin)";
            s.Response(204, "Viewer removed");
            s.Response(401, "Not signed in");
            s.Response(403, "PowerUser or Administrator role required, a viewer of the location (Location.Forbidden), " +
                            "or the account is an owner (Location.OwnerLinkAdminOnly)");
            s.Response(404, "Location not found, or the account has no access (Location.MemberNotFound)");
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var userId = Guid.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

        Result<ViewerRemoved> result = await _dispatcher.Send(
            new RemoveViewerCommand(
                Route<Guid>("id"), Route<Guid>("userId"), userId, User.IsInRole(RoleNames.Admin)), ct);

        if (!result.IsSuccess)
        {
            AddError(result.Error.Description, result.Error.Code);
            ThrowIfAnyErrors(LocationMemberAccess.StatusOf(result.Error));
        }

        HttpContext.Response.StatusCode = StatusCodes.Status204NoContent;
    }
}
