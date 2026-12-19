using Application.Common.Interfaces.Repositories;
using Application.CQRS;
using Domain.Common;
using Domain.Common.Entities;
using Features.ElectricityCost.Handlers;
using Features.ElectricityCost.Queries;
using Microsoft.Extensions.Logging;
using NSubstitute;
using static Features.Tests.ElectricityCost.InvoiceTestData;

namespace Features.Tests.ElectricityCost;

public class GetInvoiceExportQueryHandlerTests
{
    private readonly IDispatcher _dispatcher = Substitute.For<IDispatcher>();
    private readonly ILocationRepository<Location> _locations = Substitute.For<ILocationRepository<Location>>();
    private readonly GetInvoiceExportQueryHandler _handler;
    private readonly Guid _user = Guid.NewGuid();
    private readonly Guid _locationId = Guid.NewGuid();

    public GetInvoiceExportQueryHandlerTests() =>
        _handler = new GetInvoiceExportQueryHandler(
            _dispatcher, _locations,
            new FixedClock(),
            Substitute.For<ILogger<GetInvoiceExportQueryHandler>>());

    private GetInvoiceExportQuery Query => new(_user, _locationId, new DateOnly(2026, 11, 1));

    [Fact]
    public async Task BillNotFound_PassesThrough()
    {
        _dispatcher.Send(Arg.Any<GetMonthlyBillQuery>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<MonthlyBillResponse>(Error.NotFound("Location.NotFound", "Location not found")));

        Result<InvoiceFile> result = await _handler.Handle(Query, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal("Location.NotFound", result.Error.Code);
    }

    [Fact]
    public async Task MonthNotStarted_PassesThrough()
    {
        _dispatcher.Send(Arg.Any<GetMonthlyBillQuery>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<MonthlyBillResponse>(
                Error.Validation("Bill.MonthNotStarted", "The month has not started")));

        Result<InvoiceFile> result = await _handler.Handle(Query, CancellationToken.None);

        Assert.Equal("Bill.MonthNotStarted", result.Error.Code);
    }

    [Fact]
    public async Task Success_GivesANamedWorkbook()
    {
        _dispatcher.Send(Arg.Any<GetMonthlyBillQuery>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(Bill(heater: Heater(), car: Car(true))));
        _locations.GetByIdAsync(_locationId, Arg.Any<CancellationToken>())
            .Returns(new Location(_locationId, "Hjemme Øst", "Gate 1", "SN-1", "NO1", true, false));

        Result<InvoiceFile> result = await _handler.Handle(Query, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("ams-invoice-hjemme-ost-2026-11.xlsx", result.Value.FileName);
        Assert.Equal((byte)'P', result.Value.Content[0]);
        Assert.Equal((byte)'K', result.Value.Content[1]);
    }

    [Theory]
    [InlineData("Hjemme", "hjemme")]
    [InlineData("Hytta på Fjellet", "hytta-pa-fjellet")]
    [InlineData("  ../x ", "x")]
    [InlineData("???", "location")]
    public void Slug_IsSafeInAHeader(string name, string expected) =>
        Assert.Equal(expected, GetInvoiceExportQueryHandler.Slug(name));

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
    }
}
