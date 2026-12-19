using System.Globalization;
using System.Security.Claims;
using Application.CQRS;
using Domain.Common;
using FastEndpoints;
using Features.ElectricityCost.Queries;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;

namespace Features.ElectricityCost.Endpoints;

/// <param name="Month">yyyy-MM; the current Oslo month when omitted.</param>
public record GetInvoiceExportRequest(Guid LocationId, string? Month = null);

public class GetInvoiceExportEndpoint : Endpoint<GetInvoiceExportRequest>
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private readonly IDispatcher _dispatcher;

    public GetInvoiceExportEndpoint(IDispatcher dispatcher) => _dispatcher = dispatcher;

    public override void Configure()
    {
        Get("/api/electricity-cost/bill/export");
        Tags("ElectricityCost");
        Description(b => b.WithTags("ElectricityCost"));
        AuthSchemes(JwtBearerDefaults.AuthenticationScheme);
        Summary(s =>
        {
            s.Summary = "Download the electricity bill of a month as an Excel invoice";
            s.Description = "An .xlsx with the same figures as GET /api/electricity-cost/bill: the Strom and Nettleie " +
                             "lines, subtotals and total, the cost so far per type (house, water heater and the car " +
                             "when it is counted with the house) and native bar charts, one colour per type. A car on " +
                             "its own agreement is a separate line and chart outside the household total. Send the " +
                             "bearer token and save the response body as a file.";
            s.Response(200, "The workbook");
            s.Response(400, "Malformed month, or a month that has not started");
            s.Response(401, "Not signed in");
            s.Response(404, "Location not found");
        });
    }

    public override async Task HandleAsync(GetInvoiceExportRequest req, CancellationToken ct)
    {
        var userId = Guid.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

        // The validator has checked the format; null means the current month, decided by the bill.
        DateOnly? month = req.Month is { } text
            ? DateOnly.ParseExact(text + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture)
            : null;

        Result<InvoiceFile> result =
            await _dispatcher.Send(new GetInvoiceExportQuery(userId, req.LocationId, month), ct);

        if (!result.IsSuccess)
        {
            AddError(result.Error.Description, result.Error.Code);
            ThrowIfAnyErrors(result.Error.Type == ErrorType.NotFound ? 404 : 400);
        }

        await Send.BytesAsync(result.Value.Content, result.Value.FileName, ContentType, cancellation: ct);
    }
}
