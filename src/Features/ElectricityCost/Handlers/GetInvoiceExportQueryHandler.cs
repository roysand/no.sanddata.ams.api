using System.Globalization;
using System.Text;
using Application.Common.Interfaces.Repositories;
using Application.CQRS;
using Domain.Common;
using Domain.Common.Entities;
using Features.ElectricityCost.Logging;
using Features.ElectricityCost.Mappers;
using Features.ElectricityCost.Queries;
using Features.ElectricityCost.Services;
using Microsoft.Extensions.Logging;

namespace Features.ElectricityCost.Handlers;

/// <summary>
/// The month's bill as an Excel workbook (spec 026). The bill itself comes from <see cref="GetMonthlyBillQuery"/>, so
/// access, month rules and every amount are the bill's; this handler only adds the location's name and writes the file.
/// </summary>
public class GetInvoiceExportQueryHandler(
    IDispatcher dispatcher,
    ILocationRepository<Location> locationRepository,
    TimeProvider timeProvider,
    ILogger<GetInvoiceExportQueryHandler> logger)
    : IQueryHandler<GetInvoiceExportQuery, Result<InvoiceFile>>
{
    public async Task<Result<InvoiceFile>> Handle(GetInvoiceExportQuery query, CancellationToken ct)
    {
        Result<MonthlyBillResponse> bill =
            await dispatcher.Send(new GetMonthlyBillQuery(query.UserId, query.LocationId, query.Month), ct);
        if (!bill.IsSuccess)
        {
            return Result.Failure<InvoiceFile>(bill.Error);
        }

        // The bill has checked that the caller is linked to the location, so it exists.
        Location? location = await locationRepository.GetByIdAsync(query.LocationId, ct);
        if (location is null)
        {
            return Result.Failure<InvoiceFile>(Error.NotFound("Location.NotFound", "Location not found"));
        }

        var today = DateOnly.FromDateTime(CostTime.LocalDateOf(timeProvider.GetUtcNow().UtcDateTime));
        InvoiceModel model = InvoiceMapper.ToModel(bill.Value, location.Name, today);
        var file = new InvoiceFile(
            $"ams-invoice-{Slug(location.Name)}-{bill.Value.Month}.xlsx", InvoiceWorkbookWriter.Write(model));

        LogMessages.InvoiceExported(logger, query.UserId, query.LocationId, bill.Value.Month);
        return Result.Success(file);
    }

    /// <summary>Lower-case a-z, 0-9 and single dashes, so the name is safe in a header and on any file system.</summary>
    public static string Slug(string name)
    {
        var text = new StringBuilder();
        foreach (char c in name.ToLower(CultureInfo.InvariantCulture))
        {
            switch (c)
            {
                case 'æ':
                    text.Append("ae");
                    break;
                case 'ø':
                    text.Append('o');
                    break;
                case 'å':
                    text.Append('a');
                    break;
                case >= 'a' and <= 'z':
                case >= '0' and <= '9':
                    text.Append(c);
                    break;
                default:
                    if (text.Length > 0 && text[^1] != '-')
                    {
                        text.Append('-');
                    }

                    break;
            }
        }

        string slug = text.ToString().Trim('-');
        return slug.Length == 0 ? "location" : slug;
    }
}
