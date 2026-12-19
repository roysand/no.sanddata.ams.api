using Application.CQRS;
using Domain.Common;

namespace Features.ElectricityCost.Queries;

/// <param name="Month">A day in the Oslo calendar month, or null for the current month.</param>
public record GetInvoiceExportQuery(Guid UserId, Guid LocationId, DateOnly? Month) : IQuery<Result<InvoiceFile>>;

/// <summary>The month's bill as an Excel workbook (spec 026).</summary>
public record InvoiceFile(string FileName, byte[] Content);
