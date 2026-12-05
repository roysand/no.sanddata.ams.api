using System.Security.Claims;
using Application.CQRS;
using Domain.Common;
using FastEndpoints;
using Features.ElectricityCost.Mappers;
using Features.ElectricityCost.Queries;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;

namespace Features.ElectricityCost.Endpoints;

/// <summary>Average prices per Oslo day or calendar month (spec 024, contracts/endpoints.md).</summary>
public class GetPriceAveragesEndpoint : Endpoint<GetPriceAveragesRequest, PriceAveragesResponse>
{
    private readonly IDispatcher _dispatcher;

    public GetPriceAveragesEndpoint(IDispatcher dispatcher) => _dispatcher = dispatcher;

    public override void Configure()
    {
        Get("/api/electricity-cost/price-averages");
        Tags("ElectricityCost");
        Description(b => b.WithTags("ElectricityCost"));
        AuthSchemes(JwtBearerDefaults.AuthenticationScheme);
        Summary(s =>
        {
            s.Summary = "Get average prices per day or per month";
            s.Description = "Returns one item per Oslo day (granularity=day, at most 400 days) or calendar month " +
                             "(granularity=month, at most 36 months) from 'from' to 'to', both included. Each item " +
                             "has the plain average of the hourly spot-terms rate per kWh (the same per-hour figure " +
                             "as the day prices' spotRatePerKwh), the cheapest and dearest hour, the rated hours " +
                             "against the real hours, and the average Norgespris-terms rate within the cap. Slots " +
                             "without prices are returned empty. Amounts are not rounded.";
            s.Response(200, "Price averages retrieved successfully");
            s.Response(400, "Missing dates, a reversed or too long range, or an unknown granularity");
            s.Response(404, "Location not found");
        });
    }

    public override async Task HandleAsync(GetPriceAveragesRequest req, CancellationToken ct)
    {
        var userId = Guid.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

        Result<PriceAveragesResponse> result = await _dispatcher.Send(PriceAveragesMapper.ToQuery(req, userId), ct);

        if (!result.IsSuccess)
        {
            AddError(result.Error.Description, result.Error.Code);
            ThrowIfAnyErrors(result.Error.Type == ErrorType.NotFound ? 404 : 400);
        }

        Response = result.Value;
    }
}

/// <param name="From">The first Oslo date, included.</param>
/// <param name="To">The last Oslo date, included.</param>
/// <param name="Granularity">"day" or "month", in any case.</param>
public record GetPriceAveragesRequest(
    Guid LocationId, DateTime? From = null, DateTime? To = null, string? Granularity = null);
