using Application.Common.Interfaces.Repositories;
using Application.ElectricityCost;
using Domain.Common;
using Domain.Common.Entities;
using Features.ElectricityCost.Handlers;
using Features.ElectricityCost.Queries;
using Features.Tests.NorgesPris;
using Features.Tests.Pricing;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Features.Tests.ElectricityCost;

/// <summary>The price averages handler (spec 024) with the real <see cref="CostCalculator"/>.</summary>
public class GetPriceAveragesQueryHandlerTests
{
    private readonly ILocationRepository<Location> _locations = Substitute.For<ILocationRepository<Location>>();
    private readonly IElectricityPriceRepository<ElectricityPrice> _prices =
        Substitute.For<IElectricityPriceRepository<ElectricityPrice>>();
    private readonly IExchangeRateRepository<ExchangeRate> _rates = Substitute.For<IExchangeRateRepository<ExchangeRate>>();
    private readonly Location _spot = new(Guid.NewGuid(), "Home", "Addr", "SN1", "NO1", true, false);
    private readonly Location _norgesPris = new(Guid.NewGuid(), "Cabin", "Addr", "SN2", "NO1", true, true);

    public GetPriceAveragesQueryHandlerTests()
    {
        _locations.IsUserAssociatedAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(true);
        _locations.GetByIdAsync(_spot.Id, Arg.Any<CancellationToken>()).Returns(_spot);
        _locations.GetByIdAsync(_norgesPris.Id, Arg.Any<CancellationToken>()).Returns(_norgesPris);
        _rates.GetByDateAsync("EURNOK", Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(call => new ExchangeRate(Guid.NewGuid(), "EURNOK", call.ArgAt<DateOnly>(1), 10m));
        _prices.ServeRangesFromSingleHours();
        _rates.ServeRangesFromSingleDates();
    }

    private CostCalculator Calculator(INorgesPrisRateRepository? norgesPrisRates = null) =>
        new(_prices, _rates, norgesPrisRates ?? NorgesPrisRates.Seeded(), PriceRateStubs.Zero());

    private GetPriceAveragesQueryHandler Handler(INorgesPrisRateRepository? norgesPrisRates = null) => new(
        _locations, Calculator(norgesPrisRates), Substitute.For<ILogger<GetPriceAveragesQueryHandler>>());

    private void Price(DateTime hourUtc, decimal eurPerMwh) =>
        _prices.GetByRegionAndHourAsync("NO1", hourUtc, Arg.Any<CancellationToken>())
            .Returns(new ElectricityPrice(Guid.NewGuid(), "NO1", hourUtc, eurPerMwh));

    private static DateTime Utc(int y, int m, int d, int h) => new(y, m, d, h, 0, 0, DateTimeKind.Utc);

    private Task<Result<PriceAveragesResponse>> Ask(
        Location location, string from, string to, PriceGranularity granularity = PriceGranularity.Day,
        INorgesPrisRateRepository? norgesPrisRates = null) =>
        Handler(norgesPrisRates).Handle(
            new GetPriceAveragesQuery(Guid.NewGuid(), location.Id, DateTime.Parse(from), DateTime.Parse(to), granularity),
            CancellationToken.None);

    /// <summary>The day prices for the same day, from a handler that sees no consumption.</summary>
    private async Task<DayPricesResponse> DayPrices(Location location, string date)
    {
        IConsumptionRepository consumption = Substitute.For<IConsumptionRepository>();
        consumption.GetHourlyAsync(
                Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<HourConsumption>>([]));
        var handler = new GetDayPricesQueryHandler(
            _locations, consumption, Calculator(), Substitute.For<ILogger<GetDayPricesQueryHandler>>());
        Result<DayPricesResponse> result = await handler.Handle(
            new GetDayPricesQuery(Guid.NewGuid(), location.Id, DateTime.Parse(date)), CancellationToken.None);
        return result.Value;
    }

    // ---- US1: by day ----

    [Theory]
    [InlineData("2026-10-01")]
    [InlineData("2026-03-29")] // 23 hours
    [InlineData("2026-10-25")] // 25 hours
    public async Task Day_AgreesWithTheDayPrices(string date)
    {
        // Prices for a few hours of the day, with a tie for the cheapest; the other hours have none.
        DateTime start = TimeZoneInfo.ConvertTimeToUtc(
            DateTime.Parse(date), TimeZoneInfo.FindSystemTimeZoneById("Europe/Oslo"));
        start = DateTime.SpecifyKind(start, DateTimeKind.Utc);
        Price(start, 40m);
        Price(start.AddHours(3), 10m);
        Price(start.AddHours(7), 90m);
        Price(start.AddHours(9), 10m);
        Price(start.AddHours(22), 55m); // the 23rd hour exists on every day

        Result<PriceAveragesResponse> result = await Ask(_spot, date, date);
        DayPricesResponse day = await DayPrices(_spot, date);

        PriceAverageItemResponse item = Assert.Single(result.Value.Items);
        var rated = day.Items.Where(i => i.SpotRatePerKwh is not null).ToList();
        Assert.Equal(DateOnly.Parse(date), item.Start);
        Assert.Equal(day.Items.Count, item.Hours);
        Assert.Equal(rated.Count, item.RatedHours);
        Assert.Equal(rated.Average(i => i.SpotRatePerKwh!.Value), item.AverageSpotRatePerKwh);
        HourPriceResponse cheapest = rated.OrderBy(i => i.SpotRatePerKwh).ThenBy(i => i.HourStart).First();
        HourPriceResponse dearest = rated.OrderByDescending(i => i.SpotRatePerKwh).ThenBy(i => i.HourStart).First();
        Assert.Equal(new PriceHourResponse(cheapest.HourStart, cheapest.SpotRatePerKwh!.Value), item.Lowest);
        Assert.Equal(new PriceHourResponse(dearest.HourStart, dearest.SpotRatePerKwh!.Value), item.Highest);
        Assert.Equal(start.AddHours(3), item.Lowest!.HourStart); // the earlier of the tie
    }

    [Fact]
    public async Task Day_NorgesPrisLocation_StillGetsTheSpotTermsRate()
    {
        DateTime hour = Utc(2026, 9, 30, 22); // 2026-10-01 00:00 in Oslo
        Price(hour, 50m);

        Result<PriceAveragesResponse> result = await Ask(_norgesPris, "2026-10-01", "2026-10-01");
        DayPricesResponse day = await DayPrices(_norgesPris, "2026-10-01");

        Assert.Equal(day.Items[0].SpotRatePerKwh, result.Value.Items[0].AverageSpotRatePerKwh);
        Assert.Equal(1, result.Value.Items[0].RatedHours);
    }

    [Fact]
    public async Task Week_GivesOneItemPerDay_InOrder()
    {
        Result<PriceAveragesResponse> result = await Ask(_spot, "2026-11-30", "2026-12-06");

        Assert.True(result.IsSuccess);
        Assert.Equal(7, result.Value.Items.Count);
        Assert.Equal(
            Enumerable.Range(0, 7).Select(i => new DateOnly(2026, 11, 30).AddDays(i)),
            result.Value.Items.Select(i => i.Start));
        Assert.Equal(new DateOnly(2026, 11, 30), result.Value.From);
        Assert.Equal(new DateOnly(2026, 12, 6), result.Value.To);
        Assert.Equal("day", result.Value.Granularity);
    }

    [Fact]
    public async Task FutureRange_GivesEmptySlots_NotAnError()
    {
        Result<PriceAveragesResponse> result = await Ask(_spot, "2027-03-01", "2027-03-03");

        Assert.True(result.IsSuccess);
        Assert.All(result.Value.Items, item =>
        {
            Assert.Equal(0, item.RatedHours);
            Assert.Equal(24, item.Hours);
            Assert.Null(item.AverageSpotRatePerKwh);
            Assert.Null(item.Lowest);
            Assert.Null(item.Highest);
        });
    }

    [Theory]
    [InlineData(false, "Spot")]
    [InlineData(true, "NorgesPris")]
    public async Task ZoneAndPricingModel_AreTheLocations(bool norgesPris, string model)
    {
        Result<PriceAveragesResponse> result = await Ask(norgesPris ? _norgesPris : _spot, "2026-10-01", "2026-10-01");

        Assert.Equal("NO1", result.Value.Zone);
        Assert.Equal(model, result.Value.PricingModel);
    }

    [Fact]
    public async Task InaccessibleLocation_ReturnsNotFound()
    {
        _locations.IsUserAssociatedAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(false);

        Result<PriceAveragesResponse> result = await Ask(_spot, "2026-10-01", "2026-10-01");

        Assert.False(result.IsSuccess);
        Assert.Equal("Location.NotFound", result.Error.Code);
    }

    // ---- US2: by month ----

    [Fact]
    public async Task Year_GivesTwelveMonths_InOrder()
    {
        Result<PriceAveragesResponse> result = await Ask(_spot, "2026-01-01", "2026-12-31", PriceGranularity.Month);

        Assert.Equal(
            Enumerable.Range(1, 12).Select(m => new DateOnly(2026, m, 1)),
            result.Value.Items.Select(i => i.Start));
        Assert.Equal("month", result.Value.Granularity);
        Assert.Equal(743, result.Value.Items[2].Hours);
        Assert.Equal(745, result.Value.Items[9].Hours);
    }

    [Fact]
    public async Task Month_WherePricesStartPartway_IsPartial_AndEarlierMonthsAreEmpty()
    {
        // Prices start on 2026-11-10 00:00 Oslo (UTC+1) and run for 48 hours.
        DateTime first = Utc(2026, 11, 9, 23);
        for (int h = 0; h < 48; h++)
        {
            Price(first.AddHours(h), 20m + h);
        }

        Result<PriceAveragesResponse> result = await Ask(_spot, "2026-10-01", "2026-11-30", PriceGranularity.Month);

        PriceAverageItemResponse october = result.Value.Items[0];
        PriceAverageItemResponse november = result.Value.Items[1];
        Assert.Equal(0, october.RatedHours);
        Assert.Null(october.AverageSpotRatePerKwh);
        Assert.Equal(48, november.RatedHours);
        Assert.Equal(720, november.Hours);
        Assert.Equal(first, november.Lowest!.HourStart);
        Assert.Equal(first.AddHours(47), november.Highest!.HourStart);
    }

    [Fact]
    public async Task Month_FromMidMonth_StillCoversTheWholeMonth()
    {
        Result<PriceAveragesResponse> result = await Ask(_spot, "2026-11-15", "2026-11-20", PriceGranularity.Month);

        PriceAverageItemResponse november = Assert.Single(result.Value.Items);
        Assert.Equal(new DateOnly(2026, 11, 1), november.Start);
        Assert.Equal(720, november.Hours);
        Assert.Equal(new DateOnly(2026, 11, 15), result.Value.From); // the range asked for, echoed
    }

    // ---- US3: the Norgespris average ----

    private void PriceWholeDay(string date, decimal eurPerMwh)
    {
        var start = DateTime.SpecifyKind(
            TimeZoneInfo.ConvertTimeToUtc(DateTime.Parse(date), TimeZoneInfo.FindSystemTimeZoneById("Europe/Oslo")),
            DateTimeKind.Utc);
        for (int h = 0; h < 24; h++)
        {
            Price(start.AddHours(h), eurPerMwh);
        }
    }

    [Fact]
    public async Task NorgesPris_IsTheRateWithinTheCap_FromTheCalculator()
    {
        PriceWholeDay("2026-10-01", 50m);
        CostCalculator calculator = Calculator();
        DateTime hour = Utc(2026, 9, 30, 22);
        await calculator.PreloadAsync(_norgesPris, hour, hour.AddHours(1), CancellationToken.None);
        CostResult expected = await calculator.CalculateAsync(_norgesPris, hour, 1m, 0m, CancellationToken.None);

        Result<PriceAveragesResponse> result = await Ask(_norgesPris, "2026-10-01", "2026-10-01");

        Assert.Equal(PricingModel.NorgesPris, expected.PricingModel);
        Assert.Equal(expected.Actual!.RatePerKwh, result.Value.Items[0].AverageNorgesprisRatePerKwh);
        Assert.Equal(0.40m, result.Value.Items[0].AverageNorgesprisRatePerKwh); // the seeded rate, nothing else
    }

    [Fact]
    public async Task NorgesPris_IsTheDayPricesRate_WhileUnderTheCap()
    {
        PriceWholeDay("2026-10-01", 50m);

        Result<PriceAveragesResponse> result = await Ask(_norgesPris, "2026-10-01", "2026-10-01");
        DayPricesResponse day = await DayPrices(_norgesPris, "2026-10-01");

        Assert.Equal(day.Items.Average(i => i.RatePerKwh!.Value), result.Value.Items[0].AverageNorgesprisRatePerKwh);
    }

    [Fact]
    public async Task NorgesPris_IsTheSameForSpotAndNorgesPrisLocations()
    {
        PriceWholeDay("2026-10-01", 50m);

        Result<PriceAveragesResponse> spot = await Ask(_spot, "2026-10-01", "2026-10-01");
        Result<PriceAveragesResponse> norgesPris = await Ask(_norgesPris, "2026-10-01", "2026-10-01");

        Assert.NotNull(spot.Value.Items[0].AverageNorgesprisRatePerKwh);
        Assert.Equal(
            norgesPris.Value.Items[0].AverageNorgesprisRatePerKwh, spot.Value.Items[0].AverageNorgesprisRatePerKwh);
        Assert.Equal(norgesPris.Value.Items[0].AverageSpotRatePerKwh, spot.Value.Items[0].AverageSpotRatePerKwh);
    }

    [Fact]
    public async Task NorgesPris_FollowsARateChange_SlotBySlot()
    {
        PriceWholeDay("2026-10-01", 50m);
        PriceWholeDay("2026-10-02", 50m);
        INorgesPrisRateRepository rates = NorgesPrisRates.Repository(
            NorgesPrisRates.Rate("2020-01-01", 0.40m), NorgesPrisRates.Rate("2026-10-02", 0.50m));

        Result<PriceAveragesResponse> result = await Ask(_spot, "2026-10-01", "2026-10-02", norgesPrisRates: rates);

        Assert.Equal(0.40m, result.Value.Items[0].AverageNorgesprisRatePerKwh);
        Assert.Equal(0.50m, result.Value.Items[1].AverageNorgesprisRatePerKwh);
    }

    [Fact]
    public async Task NorgesPris_InTheFuture_IsNull_LikeTheSpotAverage()
    {
        Result<PriceAveragesResponse> result = await Ask(_norgesPris, "2027-03-01", "2027-03-01");

        Assert.Null(result.Value.Items[0].AverageNorgesprisRatePerKwh);
    }

    [Fact]
    public async Task OneRangeQuery_ForTheWholeRange()
    {
        await Ask(_spot, "2026-10-01", "2026-10-31");

        await _prices.Received(1).GetByRegionAndHourRangeAsync(
            "NO1", Utc(2026, 9, 30, 22), Utc(2026, 10, 31, 23), Arg.Any<CancellationToken>());
    }
}
