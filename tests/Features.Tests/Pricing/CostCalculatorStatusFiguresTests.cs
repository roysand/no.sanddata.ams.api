using System.Globalization;
using Application.Common.Interfaces.Repositories;
using Application.ElectricityCost;
using Domain.Common;
using Domain.Common.Entities;
using Features.Tests.NorgesPris;
using NSubstitute;

namespace Features.Tests.Pricing;

/// <summary>
/// The calculator's public figures for spec 018: the Norgespris cap, the Norgespris price including VAT and the spot
/// energy price including VAT. Spot 100 EUR/MWh at 10 NOK per EUR is 1.00 NOK per kWh; VAT 25 percent.
/// </summary>
public class CostCalculatorStatusFiguresTests
{
    private static readonly DateTime Hour = Utc("2026-12-02T13:00:00Z");

    private readonly IElectricityPriceRepository<ElectricityPrice> _prices =
        Substitute.For<IElectricityPriceRepository<ElectricityPrice>>();
    private readonly IExchangeRateRepository<ExchangeRate> _fx = Substitute.For<IExchangeRateRepository<ExchangeRate>>();
    private decimal? _eurPerMwh = 100m;

    public CostCalculatorStatusFiguresTests()
    {
        _prices.GetByRegionAndHourAsync("NO1", Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(call => _eurPerMwh is { } eur
                ? new ElectricityPrice(Guid.NewGuid(), "NO1", call.ArgAt<DateTime>(1), eur)
                : null);
        _fx.GetByDateAsync("EURNOK", Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(call => new ExchangeRate(Guid.NewGuid(), "EURNOK", call.ArgAt<DateOnly>(1), 10m));
    }

    private static DateTime Utc(string iso) =>
        DateTime.Parse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);

    private static Location Location(bool holidayHome = false, bool vatExempt = false)
    {
        var location = new Location(Guid.NewGuid(), "Cabin", "Addr", "SN1", "NO1", true, true);
        location.SetPricing(null, 0.05m, false, vatExempt, holidayHome);
        return location;
    }

    private CostCalculator Calculator(INorgesPrisRateRepository? norgesPris = null) => new(
        _prices,
        _fx,
        norgesPris ?? NorgesPrisRates.Seeded(),
        PriceRateStubs.Repository(
            PriceRateStubs.National2026()
                .Append(PriceRateStubs.Rate(PriceRateKind.NorgesPrisCapHolidayHome, "2025-10-01", 1000m))
                .Append(PriceRateStubs.Rate(PriceRateKind.NorgesPrisCapHome, "2025-10-01", 5000m))
                .Append(PriceRateStubs.Rate(PriceRateKind.NorgesPrisCapHome, "2027-01-01", 6000m)),
            []));

    [Theory]
    [InlineData(true, "2026-12-31T22:00:00Z", 1000)]
    [InlineData(false, "2026-12-31T22:00:00Z", 5000)]
    [InlineData(false, "2026-12-31T23:00:00Z", 6000)] // 00:00 Oslo on 1 January: the new month's limit
    public async Task TheCap_IsTheLimitOfTheLocationKindForTheOsloMonth(bool holidayHome, string instant, int expected) => Assert.Equal(expected, await Calculator().NorgesPrisCapAsync(
            Location(holidayHome), Utc(instant), CancellationToken.None));

    [Fact]
    public async Task TheNorgesPrisPrice_IsTheRateWithVat() => Assert.Equal(0.50m, await Calculator().NorgesPrisPriceWithVatAsync(Location(), Hour, CancellationToken.None));

    [Fact]
    public async Task TheNorgesPrisPrice_HasNoVatForAnExemptLocation() => Assert.Equal(0.40m, await Calculator().NorgesPrisPriceWithVatAsync(
            Location(vatExempt: true), Hour, CancellationToken.None));

    [Fact]
    public async Task TheNorgesPrisPrice_IsTheRateInEffectNow_NotOneStartingTomorrow()
    {
        CostCalculator calculator = Calculator(NorgesPrisRates.Repository(
            NorgesPrisRates.Rate("2020-01-01", 0.40m), NorgesPrisRates.Rate("2026-12-03", 0.48m)));

        Assert.Equal(0.50m, await calculator.NorgesPrisPriceWithVatAsync(Location(), Hour, CancellationToken.None));
        Assert.Equal(0.60m, await calculator.NorgesPrisPriceWithVatAsync(
            Location(), Utc("2026-12-02T23:00:00Z"), CancellationToken.None));
    }

    // ---- Spec 027: the Norgespris price with the grid owner's per-kWh charges ----------------------------------------
    // Norgespris 0.40, grid 0.30 by day and 0.20 by night, electricity tax 0.0713, Enova fee 0.0100, VAT 25 percent.
    // The location's markup (0.05) is never part of it.

    private static readonly Guid Tariff = Guid.NewGuid();
    private static readonly DateTime NightHour = Utc("2026-12-02T01:00:00Z"); // 02:00 in Oslo

    private CostCalculator GridCalculator(IEnumerable<GridTariffRate>? gridRates = null, bool withTaxes = true) => new(
        _prices,
        _fx,
        NorgesPrisRates.Seeded(),
        PriceRateStubs.Repository(
            withTaxes ? PriceRateStubs.National2026() : [PriceRateStubs.Rate(PriceRateKind.Vat, "2020-01-01", 0.25m)],
            gridRates ?? [PriceRateStubs.Grid(Tariff, "2026-01-01", 0.30m, 0.20m)]));

    private static Location GridLocation(
        Guid? tariff, bool electricityTaxExempt = false, bool vatExempt = false)
    {
        var location = new Location(Guid.NewGuid(), "Cabin", "Addr", "SN1", "NO1", true, true);
        location.SetPricing(tariff, 0.05m, electricityTaxExempt, vatExempt, false);
        return location;
    }

    [Fact]
    public async Task ThePriceWithGrid_IsRateGridTaxesAndEnovaWithVat_ButNoMarkup() =>
        Assert.Equal((0.40m + 0.30m + 0.0713m + 0.0100m) * 1.25m, await GridCalculator().NorgesPrisPriceWithGridAsync(
            GridLocation(Tariff), Hour, CancellationToken.None));

    [Fact]
    public async Task ThePriceWithGrid_UsesTheNightRateAtNight() =>
        Assert.Equal((0.40m + 0.20m + 0.0713m + 0.0100m) * 1.25m, await GridCalculator().NorgesPrisPriceWithGridAsync(
            GridLocation(Tariff), NightHour, CancellationToken.None));

    [Fact]
    public async Task ThePriceWithGrid_LeavesOutTheElectricityTaxForAnExemptLocation_ButNotTheEnovaFee() =>
        Assert.Equal((0.40m + 0.30m + 0.0100m) * 1.25m, await GridCalculator().NorgesPrisPriceWithGridAsync(
            GridLocation(Tariff, electricityTaxExempt: true), Hour, CancellationToken.None));

    [Fact]
    public async Task ThePriceWithGrid_HasNoVatForAnExemptLocation() =>
        Assert.Equal(0.40m + 0.30m + 0.0713m + 0.0100m, await GridCalculator().NorgesPrisPriceWithGridAsync(
            GridLocation(Tariff, vatExempt: true), Hour, CancellationToken.None));

    [Fact]
    public async Task ThePriceWithGrid_IsNullWithoutATariff_NeverThePriceWithoutTheGridPart() =>
        Assert.Null(await GridCalculator().NorgesPrisPriceWithGridAsync(
            GridLocation(null), Hour, CancellationToken.None));

    [Fact]
    public async Task ThePriceWithGrid_IsNullWhenTheTariffHasNoRateInEffectYet() =>
        Assert.Null(await GridCalculator([PriceRateStubs.Grid(Tariff, "2027-01-01", 0.30m, 0.20m)])
            .NorgesPrisPriceWithGridAsync(GridLocation(Tariff), Hour, CancellationToken.None));

    [Fact]
    public async Task ThePriceWithGrid_IsNullWhenATaxRateIsMissing() =>
        Assert.Null(await GridCalculator(withTaxes: false).NorgesPrisPriceWithGridAsync(
            GridLocation(Tariff), Hour, CancellationToken.None));

    [Fact]
    public async Task ThePriceWithGrid_IsNullWithoutANorgesPrisRate() =>
        Assert.Null(await new CostCalculator(_prices, _fx,
                NorgesPrisRates.Repository(NorgesPrisRates.Rate("2026-12-05", 0.48m)),
                PriceRateStubs.Repository(PriceRateStubs.National2026(),
                    [PriceRateStubs.Grid(Tariff, "2026-01-01", 0.30m, 0.20m)]))
            .NorgesPrisPriceWithGridAsync(GridLocation(Tariff), Hour, CancellationToken.None));

    [Fact]
    public async Task TheSpotEnergyPrice_IsTheSpotPriceWithVatAndNothingElse()
    {
        Assert.Equal(1.25m, await Calculator().SpotEnergyWithVatAsync(Location(), Hour, CancellationToken.None));
        Assert.Equal(1.00m, await Calculator().SpotEnergyWithVatAsync(
            Location(vatExempt: true), Hour, CancellationToken.None));
    }

    [Fact]
    public async Task TheSpotEnergyPrice_StaysNegative()
    {
        _eurPerMwh = -20m;

        Assert.Equal(-0.25m, await Calculator().SpotEnergyWithVatAsync(Location(), Hour, CancellationToken.None));
    }

    [Fact]
    public async Task TheSpotEnergyPrice_IsNullWithoutAPrice()
    {
        _eurPerMwh = null;

        Assert.Null(await Calculator().SpotEnergyWithVatAsync(Location(), Hour, CancellationToken.None));
    }
}
