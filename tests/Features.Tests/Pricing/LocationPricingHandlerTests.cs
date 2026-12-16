using Application.Common.Interfaces.Repositories;
using Domain.Common;
using Domain.Common.Entities;
using Features.Pricing.Commands;
using Features.Pricing.Handlers;
using Features.Pricing.Queries;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Features.Tests.Pricing;

public class LocationPricingHandlerTests
{
    private static readonly Guid Admin = Guid.NewGuid();

    private readonly ILocationRepository<Location> _locations = Substitute.For<ILocationRepository<Location>>();
    private readonly FakePriceRateRepository _rates = new();
    private readonly IUserLocationRepository<UserLocation> _links = Substitute.For<IUserLocationRepository<UserLocation>>();

    private static Location LocationNamed(string name) =>
        new(Guid.NewGuid(), name, "Addr", "SN-" + name, "NO1", true, false);

    private SetLocationPricingCommandHandler SetHandler() =>
        new(_locations, _links, _rates, Substitute.For<ILogger<SetLocationPricingCommandHandler>>());

    private ListLocationPricingQueryHandler ListHandler() =>
        new(_locations, _rates, Substitute.For<ILogger<ListLocationPricingQueryHandler>>());

    // ---- set --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Set_StoresTheTariffTheMarkupAndTheFee_AndSavesOnce()
    {
        Location location = LocationNamed("Home");
        var tariff = new GridTariff(Guid.NewGuid(), "Elvia");
        _rates.Tariffs.Add(tariff);
        _locations.GetByIdAsync(location.Id, Arg.Any<CancellationToken>()).Returns(location);

        Result<LocationPricingResponse> result = await SetHandler().Handle(
            new SetLocationPricingCommand(location.Id, tariff.Id, 0.0250m, null, null, null, Admin, true, 27.20m),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(tariff.Id, location.GridTariffId);
        Assert.Equal(0.0250m, location.SupplierMarkupPerKwh);
        Assert.Equal(27.20m, location.SupplierMonthlyFee);
        Assert.Equal(27.20m, result.Value.SupplierMonthlyFee);
        Assert.Equal("Elvia", result.Value.GridTariffName);
        Assert.True(result.Value.IsComplete);
        await _locations.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Set_WithNullTariff_ClearsItAndMarksTheLocationIncomplete()
    {
        Location location = LocationNamed("Home");
        location.SetPricing(Guid.NewGuid(), 0.02m, false, false, false);
        _locations.GetByIdAsync(location.Id, Arg.Any<CancellationToken>()).Returns(location);

        Result<LocationPricingResponse> result = await SetHandler()
            .Handle(new SetLocationPricingCommand(location.Id, null, 0m, null, null, null, Admin, true), CancellationToken.None);

        Assert.Null(location.GridTariffId);
        Assert.False(result.Value.IsComplete);
        Assert.Null(result.Value.GridTariffName);
    }

    [Fact]
    public async Task Set_OnAnUnknownLocation_IsLocationNotFound()
    {
        Result<LocationPricingResponse> result = await SetHandler()
            .Handle(new SetLocationPricingCommand(Guid.NewGuid(), null, 0m, null, null, null, Admin, true), CancellationToken.None);

        Assert.Equal("Pricing.LocationNotFound", result.Error.Code);
        Assert.Equal(ErrorType.NotFound, result.Error.Type);
        await _locations.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Set_WithAnUnknownTariff_IsTariffNotFound_AndChangesNothing()
    {
        Location location = LocationNamed("Home");
        _locations.GetByIdAsync(location.Id, Arg.Any<CancellationToken>()).Returns(location);

        Result<LocationPricingResponse> result = await SetHandler()
            .Handle(new SetLocationPricingCommand(location.Id, Guid.NewGuid(), 0.02m, null, null, null, Admin, true), CancellationToken.None);

        Assert.Equal("Pricing.TariffNotFound", result.Error.Code);
        Assert.Null(location.GridTariffId);
        Assert.Equal(0m, location.SupplierMarkupPerKwh);
        await _locations.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // ---- list (user story 4) ----------------------------------------------------------------------------------

    [Fact]
    public async Task List_MarksLocationsWithoutATariffIncomplete_AndShowsTheOthers()
    {
        var tariff = new GridTariff(Guid.NewGuid(), "Elvia");
        _rates.Tariffs.Add(tariff);
        Location configured = LocationNamed("Cabin");
        configured.SetPricing(tariff.Id, 0.0300m, false, false, false);
        configured.SetSupplierMonthlyFee(27.20m);
        Location bare = LocationNamed("Home");
        _locations.GetAllWithKeyAsync(Arg.Any<CancellationToken>()).Returns([bare, configured]);

        Result<IReadOnlyList<LocationPricingResponse>> result =
            await ListHandler().Handle(new ListLocationPricingQuery(Admin), CancellationToken.None);

        Assert.Equal(["Cabin", "Home"], result.Value.Select(l => l.Name));
        LocationPricingResponse cabin = result.Value[0];
        Assert.True(cabin.IsComplete);
        Assert.Equal("Elvia", cabin.GridTariffName);
        Assert.Equal(0.0300m, cabin.SupplierMarkupPerKwh);
        LocationPricingResponse home = result.Value[1];
        Assert.False(home.IsComplete);
        Assert.Null(home.GridTariffId);
        Assert.Equal(0m, home.SupplierMarkupPerKwh);
    }

    [Fact]
    public async Task List_ReturnsEveryLocation_IncludingOnesTheAdminIsNotLinkedTo()
    {
        _locations.GetAllWithKeyAsync(Arg.Any<CancellationToken>())
            .Returns([LocationNamed("A"), LocationNamed("B"), LocationNamed("C")]);

        Result<IReadOnlyList<LocationPricingResponse>> result =
            await ListHandler().Handle(new ListLocationPricingQuery(Admin), CancellationToken.None);

        Assert.Equal(3, result.Value.Count);
    }

    // ---- exemption and holiday-home flags ---------------------------------------------------------------------

    [Fact]
    public async Task Set_StoresTheFlags_AndReturnsThem()
    {
        Location location = LocationNamed("Cabin");
        _locations.GetByIdAsync(location.Id, Arg.Any<CancellationToken>()).Returns(location);

        Result<LocationPricingResponse> result = await SetHandler().Handle(
            new SetLocationPricingCommand(location.Id, null, 0m, true, true, true, Admin, true), CancellationToken.None);

        Assert.True(location.ElectricityTaxExempt);
        Assert.True(location.VatExempt);
        Assert.True(location.IsHolidayHome);
        Assert.True(result.Value.ElectricityTaxExempt);
        Assert.True(result.Value.VatExempt);
        Assert.True(result.Value.IsHolidayHome);
    }

    [Fact]
    public async Task Set_AnOmittedFlag_KeepsItsValue()
    {
        Location location = LocationNamed("Cabin");
        location.SetPricing(null, 0m, true, false, true);
        _locations.GetByIdAsync(location.Id, Arg.Any<CancellationToken>()).Returns(location);

        await SetHandler().Handle(
            new SetLocationPricingCommand(location.Id, null, 0.01m, null, true, null, Admin, true), CancellationToken.None);

        Assert.True(location.ElectricityTaxExempt);
        Assert.True(location.VatExempt);
        Assert.True(location.IsHolidayHome);
        Assert.Equal(0.01m, location.SupplierMarkupPerKwh);
    }

    // ---- the supplier monthly fee (spec 010, user story 4) --------------------------------------------------------

    [Fact]
    public async Task Set_AnOmittedFee_KeepsTheCurrentFee()
    {
        Location location = LocationNamed("Cabin");
        location.SetSupplierMonthlyFee(27.20m);
        _locations.GetByIdAsync(location.Id, Arg.Any<CancellationToken>()).Returns(location);

        await SetHandler().Handle(
            new SetLocationPricingCommand(location.Id, null, 0.02m, null, null, null, Admin, true), CancellationToken.None);

        Assert.Equal(27.20m, location.SupplierMonthlyFee);
    }

    [Fact]
    public async Task Set_AZeroFee_IsAFeeThatIsSet()
    {
        var tariff = new GridTariff(Guid.NewGuid(), "Elvia");
        _rates.Tariffs.Add(tariff);
        Location location = LocationNamed("Cabin");
        _locations.GetByIdAsync(location.Id, Arg.Any<CancellationToken>()).Returns(location);

        Result<LocationPricingResponse> result = await SetHandler().Handle(
            new SetLocationPricingCommand(location.Id, tariff.Id, 0m, null, null, null, Admin, true, 0m),
            CancellationToken.None);

        Assert.Equal(0m, result.Value.SupplierMonthlyFee);
        Assert.True(result.Value.IsComplete);
    }

    [Fact]
    public async Task ATariffWithoutAFee_IsIncomplete()
    {
        var tariff = new GridTariff(Guid.NewGuid(), "Elvia");
        _rates.Tariffs.Add(tariff);
        Location location = LocationNamed("Cabin");
        _locations.GetByIdAsync(location.Id, Arg.Any<CancellationToken>()).Returns(location);

        Result<LocationPricingResponse> result = await SetHandler().Handle(
            new SetLocationPricingCommand(location.Id, tariff.Id, 0.02m, null, null, null, Admin, true),
            CancellationToken.None);

        Assert.Null(result.Value.SupplierMonthlyFee);
        Assert.False(result.Value.IsComplete);
    }

    [Fact]
    public async Task Set_LogsTheFeeWithTheActingUser()
    {
        ILogger<SetLocationPricingCommandHandler> logger = Substitute.For<ILogger<SetLocationPricingCommandHandler>>();
        logger.IsEnabled(Arg.Any<LogLevel>()).Returns(true);
        Location location = LocationNamed("Cabin");
        _locations.GetByIdAsync(location.Id, Arg.Any<CancellationToken>()).Returns(location);

        await new SetLocationPricingCommandHandler(_locations, _links, _rates, logger).Handle(
            new SetLocationPricingCommand(location.Id, null, 0.02m, null, null, null, Admin, true, 27.20m),
            CancellationToken.None);

        logger.Received(1).Log(
            LogLevel.Information,
            Arg.Is<EventId>(e => e.Id == 1706),
            Arg.Is<object>(state => state.ToString()!.Contains("27.2") && state.ToString()!.Contains(Admin.ToString())),
            null,
            Arg.Any<Func<object, Exception?, string>>());
    }

    // ---- owners (spec 025) ------------------------------------------------------------------------------------

    private static readonly Guid PowerUser = Guid.NewGuid();

    private Location OwnedBy(bool owner, bool viewer = false)
    {
        Location location = LocationNamed("Hytta");
        _locations.GetByIdAsync(location.Id, Arg.Any<CancellationToken>()).Returns(location);
        _links.IsOwnerAsync(PowerUser, location.Id, Arg.Any<CancellationToken>()).Returns(owner);
        _locations.IsUserAssociatedAsync(PowerUser, location.Id, Arg.Any<CancellationToken>()).Returns(owner || viewer);
        return location;
    }

    private Task<Result<LocationPricingResponse>> SetAsPowerUser(Location location) =>
        SetHandler().Handle(
            new SetLocationPricingCommand(location.Id, null, 0.03m, null, null, null, PowerUser, false),
            CancellationToken.None);

    private Task<Result<LocationPricingResponse>> GetAsPowerUser(Location location) =>
        new GetLocationPricingQueryHandler(_locations, _links, _rates)
            .Handle(new GetLocationPricingQuery(location.Id, PowerUser, false), CancellationToken.None);

    [Fact]
    public async Task Owner_SetsAndReadsTheirLocationsPricing()
    {
        Location location = OwnedBy(owner: true);

        Result<LocationPricingResponse> set = await SetAsPowerUser(location);
        Result<LocationPricingResponse> read = await GetAsPowerUser(location);

        Assert.True(set.IsSuccess);
        Assert.Equal(0.03m, location.SupplierMarkupPerKwh);
        Assert.Equal(0.03m, read.Value.SupplierMarkupPerKwh);
    }

    [Fact]
    public async Task Viewer_IsForbiddenAndNothingIsSaved()
    {
        Location location = OwnedBy(owner: false, viewer: true);

        Result<LocationPricingResponse> set = await SetAsPowerUser(location);
        Result<LocationPricingResponse> read = await GetAsPowerUser(location);

        Assert.Equal("Pricing.Forbidden", set.Error.Code);
        Assert.Equal("Pricing.Forbidden", read.Error.Code);
        Assert.Equal(0m, location.SupplierMarkupPerKwh);
        await _locations.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Stranger_GetsNotFound()
    {
        Location location = OwnedBy(owner: false);

        Assert.Equal("Pricing.LocationNotFound", (await SetAsPowerUser(location)).Error.Code);
        Assert.Equal("Pricing.LocationNotFound", (await GetAsPowerUser(location)).Error.Code);
    }

    [Fact]
    public async Task Admin_ReadsAnyLocation()
    {
        Location location = OwnedBy(owner: false);

        Result<LocationPricingResponse> read = await new GetLocationPricingQueryHandler(_locations, _links, _rates)
            .Handle(new GetLocationPricingQuery(location.Id, Admin, true), CancellationToken.None);

        Assert.True(read.IsSuccess);
    }
}
