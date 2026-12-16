using System.Security.Claims;
using Application.CQRS;
using Domain.Common;
using FastEndpoints;
using Features.Meters.Commands;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;

namespace Features.Meters.Endpoints;

public class SetMeterActiveEndpoint : Endpoint<SetMeterActiveRequest, MeterResponse>
{
    private readonly IDispatcher _dispatcher;

    public SetMeterActiveEndpoint(IDispatcher dispatcher) => _dispatcher = dispatcher;

    public override void Configure()
    {
        Put("/api/meters/{id}/active");
        Tags("Meters");
        Description(b => b.WithTags("Meters"));
        AuthSchemes(JwtBearerDefaults.AuthenticationScheme);
        Roles(RoleNames.PowerUser, RoleNames.Admin);
        Summary(s =>
        {
            s.Summary = "Turn a reader off or on (owner or admin)";
            s.Description = "An inactive reader's measurements are refused; the ones already stored are kept.";
            s.ExampleRequest = new SetMeterActiveRequest(Guid.NewGuid(), false);
            s.Response(200, "Changed");
            s.Response(400, "isActive missing");
            s.Response(401, "Not signed in");
            s.Response(403, "PowerUser or Administrator role required, or a viewer of the location (Meter.Forbidden)");
            s.Response(404, "Reader not found");
        });
    }

    public override async Task HandleAsync(SetMeterActiveRequest req, CancellationToken ct)
    {
        var userId = Guid.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

        Result<MeterResponse> result = await _dispatcher.Send(
            new SetMeterActiveCommand(req.Id, userId, User.IsInRole(RoleNames.Admin), req.IsActive!.Value), ct);

        if (!result.IsSuccess)
        {
            AddError(result.Error.Description, result.Error.Code);
            ThrowIfAnyErrors(result.Error.Code == "Meter.Forbidden" ? 403
                : result.Error.Type == ErrorType.NotFound ? 404 : 400);
        }

        Response = result.Value;
    }
}

/// <param name="IsActive">Required; a missing value is rejected rather than read as false.</param>
public record SetMeterActiveRequest(Guid Id, bool? IsActive);
