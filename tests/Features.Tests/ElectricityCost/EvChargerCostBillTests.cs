using System.Globalization;
using Application.Common.Interfaces.Repositories;
using Application.ElectricityCost;
using Application.EvChargers;
using Domain.Common;
using Domain.Common.Entities;
using Features.ElectricityCost.Handlers;
using Features.ElectricityCost.Queries;
using Features.ElectricityCost.Services;
using Features.Tests.NorgesPris;
using Features.Tests.Pricing;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Features.Tests.ElectricityCost;

/// <summary>
/// The car's own cost on the bill (spec 019). A holiday home with a 1 000 kWh Norgespris limit, markup 0.02, grid
/// 0.30 by day and 0.20 by night, 2026 taxes (0.0813) and VAT 25 percent; spot 1.00 and Norgespris 0.40 per kWh.
/// By hand, a weekday day hour costs (0.40 + 0.02 + 0.30 + 0.0813) × 1.25 = 1.001625 per kWh on Norgespris terms and
/// (1.00 + 0.02 + 0.30 + 0.0813) × 1.25 = 1.751625 on spot terms. A car on its own agreement pays the Norgespris rate
/// and the grid owner's per-kWh charges but not the markup (spec 027).
/// </summary>
public class EvChargerCostBillTests
{
    private const string Now = "2026-12-10T12:30:00Z";
    private const decimal NorgesPrisHour = 1.001625m;
    private const decimal SpotHour = 1.751625m;

    // The car on its own agreement (spec 027): (0.40 + 0.30 + 0.0813) × 1.25 by day, (0.40 + 0.20 + 0.0813) × 1.25 by
    // night. No markup, no capacity charge, no monthly fees.
    private const decimal CarDayKwh = 0.976625m;
    private const decimal CarNightKwh = 0.851625m;
    private static readonly Guid Tariff = Guid.NewGuid();
    private static readonly DateTime CarHour = Utc("2026-12-02T20:00:00Z"); // Wednesday 21:00 Oslo, a day hour

    private readonly ILocationRepository<Location> _locations = Substitute.For<ILocationRepository<Location>>();
    private readonly IConsumptionRepository _consumption = Substitute.For<IConsumptionRepository>();
    private readonly IChargingSessionRepository _charging = Substitute.For<IChargingSessionRepository>();
    private readonly IElectricityPriceRepository<ElectricityPrice> _prices =
        Substitute.For<IElectricityPriceRepository<ElectricityPrice>>();
    private readonly IExchangeRateRepository<ExchangeRate> _fx = Substitute.For<IExchangeRateRepository<ExchangeRate>>();
    private readonly IPriceRateRepository _rates;
    private readonly List<HourConsumption> _readings = [];
    private readonly List<EvChargerHourEnergy> _car = [];
    private Func<DateTime, decimal?> _spot = _ => 100m;
    private INorgesPrisRateRepository _norgesPris = NorgesPrisRates.Seeded();
    private Location _location;

    public EvChargerCostBillTests()
    {
        _rates = PriceRateStubs.Repository(
            PriceRateStubs.National2026().Append(
                PriceRateStubs.Rate(PriceRateKind.NorgesPrisCapHolidayHome, "2025-10-01", 1000m)),
            [PriceRateStubs.Grid(Tariff, "2026-01-01", 0.30m, 0.20m)]);
        _rates.GetCapacityStepsAsync(Tariff, Arg.Any<CancellationToken>())
            .Returns([new GridCapacityStep(Guid.NewGuid(), Tariff, new DateOnly(2026, 1, 1), 0m, null, 100m, Guid.Empty)]);
        _prices.GetByRegionAndHourAsync("NO1", Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(call => _spot(call.ArgAt<DateTime>(1)) is { } eur
                ? new ElectricityPrice(Guid.NewGuid(), "NO1", call.ArgAt<DateTime>(1), eur)
                : null);
        _fx.GetByDateAsync("EURNOK", Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(call => new ExchangeRate(Guid.NewGuid(), "EURNOK", call.ArgAt<DateOnly>(1), 10m));
        _prices.ServeRangesFromSingleHours();
        _fx.ServeRangesFromSingleDates();

        _consumption.GetHourlyAsync(
                Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<HourConsumption>>(InRange(call.ArgAt<DateTime>(2),
                call.ArgAt<DateTime>(3)).ToList()));
        _consumption.GetConsumptionKwhAsync(
                Arg.Any<Guid>(), Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(call => InRange(call.ArgAt<DateTime>(1), call.ArgAt<DateTime>(2)).Sum(h => h.ConsumptionKwh));
        _charging.GetHourlyEnergyAsync(Arg.Any<Guid>(), Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<EvChargerHourEnergy>>(_car
                .Where(h => h.HourStartUtc >= call.ArgAt<DateTime>(1) && h.HourStartUtc < call.ArgAt<DateTime>(2))
                .ToList()));

        _location = Use(norgesPris: true);
    }

    private static DateTime Utc(string iso) =>
        DateTime.Parse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);

    private IEnumerable<HourConsumption> InRange(DateTime from, DateTime to) =>
        _readings.Where(r => r.BucketStart >= from && r.BucketStart < to);

    private Location Use(bool norgesPris, bool vatExempt = false, bool included = false)
    {
        var location = new Location(Guid.NewGuid(), "Hjemme", "Addr", "SN1", "NO1", true, norgesPris);
        location.SetPricing(Tariff, 0.02m, false, vatExempt, true);
        location.SetSupplierMonthlyFee(27.20m);
        location.SetIncludeEvCharger(included);
        _locations.IsUserAssociatedAsync(Arg.Any<Guid>(), location.Id, Arg.Any<CancellationToken>()).Returns(true);
        _locations.GetByIdAsync(location.Id, Arg.Any<CancellationToken>()).Returns(location);
        _location = location;
        return location;
    }

    private void Reading(DateTime hour, decimal kwh) => _readings.Add(new HourConsumption
    {
        LocationId = _location.Id, MeterId = Guid.Empty, BucketStart = hour, AvgPowerWatts = (double)(kwh * 1000m)
    });

    private void Car(DateTime hour, decimal kwh) => _car.Add(new EvChargerHourEnergy(hour, kwh, false));

    private CostCalculator Calculator() => new(_prices, _fx, _norgesPris, _rates);

    private async Task<Result<MonthlyBillResponse>> BillResult(Guid? locationId = null)
    {
        CostCalculator calculator = Calculator();
        return await new GetMonthlyBillQueryHandler(
                _locations, _consumption, _rates,
                new HourlyCostProvider(_consumption, calculator,
                    Substitute.For<IWaterHeaterPowerSampleRepository<WaterHeaterPowerSample>>(),
                    new FixedTimeProvider(Now), _charging),
                calculator, new FixedTimeProvider(Now), Substitute.For<ILogger<GetMonthlyBillQueryHandler>>())
            .Handle(new GetMonthlyBillQuery(Guid.NewGuid(), locationId ?? _location.Id, null), default);
    }

    private async Task<EvChargerBillResponse> CarPart() => (await BillResult()).Value.EvCharger!;

    // ---- US1: not counted with the house -------------------------------------------------------------------------

    [Fact]
    public async Task NotIncluded_IsTheKwhAtTheNorgesPrisPriceWithGridAndTaxes()
    {
        Car(CarHour, 4.4m);
        Car(CarHour.AddHours(-1), 4.4m); // 20:00 Oslo, still a day hour

        EvChargerBillResponse car = await CarPart();

        Assert.Equal(8.8m * CarDayKwh, car.Cost);
        Assert.Equal("NorgesPrisWithGrid", car.PricedAt);
    }

    [Fact]
    public async Task NotIncluded_UsesTheNightRateOfTheGridInTheNight()
    {
        Car(CarHour, 4m);
        Car(Utc("2026-12-03T02:00:00Z"), 3m); // 03:00 Oslo, a night hour

        Assert.Equal(4m * CarDayKwh + 3m * CarNightKwh, (await CarPart()).Cost);
    }

    [Fact]
    public async Task NotIncluded_HasNoVatForAnExemptLocation_ButStillTheGridAndTaxes()
    {
        Use(norgesPris: true, vatExempt: true);
        Car(CarHour, 10m);

        Assert.Equal(10m * (0.40m + 0.30m + 0.0813m), (await CarPart()).Cost);
    }

    [Fact]
    public async Task NotIncluded_IsMoreThanTheEnergyOnlyPriceByTheGridAndTaxPart()
    {
        Car(CarHour, 4m);

        decimal energyOnly = 4m * 0.40m * 1.25m;
        decimal gridAndTaxes = 4m * (0.30m + 0.0813m) * 1.25m;

        Assert.Equal(energyOnly + gridAndTaxes, (await CarPart()).Cost);
    }

    [Fact]
    public async Task NotIncluded_PricesEachHourAtTheRateInEffectThen()
    {
        _norgesPris = NorgesPrisRates.Repository(
            NorgesPrisRates.Rate("2020-01-01", 0.40m), NorgesPrisRates.Rate("2026-12-05", 0.48m));
        Car(CarHour, 4m); // 2 December
        Car(Utc("2026-12-07T10:00:00Z"), 4m); // a Monday day hour; the weekend has the night rate

        Assert.Equal(4m * CarDayKwh + 4m * (0.48m + 0.30m + 0.0813m) * 1.25m, (await CarPart()).Cost);
    }

    [Fact]
    public async Task NotIncluded_WithoutARateInEffect_HasNoCost_ButTheRestOfThePart()
    {
        _norgesPris = NorgesPrisRates.Repository(NorgesPrisRates.Rate("2026-12-05", 0.48m));
        Car(CarHour, 4m);

        EvChargerBillResponse car = await CarPart();

        Assert.Null(car.Cost);
        Assert.Equal("NorgesPrisWithGrid", car.PricedAt);
        Assert.Equal(4m, car.Kwh);
    }

    [Fact]
    public async Task NotIncluded_WithoutAGridTariff_HasNoCost_NotAFigureWithoutTheGridPart()
    {
        _location.SetPricing(null, 0.02m, false, false, true);
        Car(CarHour, 4m);

        EvChargerBillResponse car = await CarPart();

        Assert.Null(car.Cost);
        Assert.Equal("NorgesPrisWithGrid", car.PricedAt);
        Assert.Equal(4m, car.Kwh);
    }

    [Fact]
    public async Task NotIncluded_TheHousesModelAndLimitDoNotMatter()
    {
        Car(CarHour, 4m);
        Reading(Utc("2026-12-01T05:00:00Z"), 2000m); // the Norgespris house is far over its limit
        decimal? overLimit = (await CarPart()).Cost;

        Use(norgesPris: false);
        decimal? spotHouse = (await CarPart()).Cost;

        Assert.Equal(4m * CarDayKwh, overLimit);
        Assert.Equal(overLimit, spotHouse);
    }

    // ---- US2: counted with the house ------------------------------------------------------------------------------

    [Fact]
    public async Task Included_WithinTheLimit_IsTheKwhAtThePricesEndpointsRate()
    {
        Use(norgesPris: true, included: true);
        for (DateTime hour = Utc("2026-11-30T23:00:00Z"); hour < Utc("2026-12-10T12:00:00Z"); hour = hour.AddHours(1))
        {
            Reading(hour, 1m);
        }

        Car(CarHour, 4.4m);
        Car(Utc("2026-12-03T02:00:00Z"), 3m); // 03:00 Oslo, a night hour

        decimal? cost = (await CarPart()).Cost;

        var prices = new GetDayPricesQueryHandler(
            _locations, _consumption, Calculator(), Substitute.For<ILogger<GetDayPricesQueryHandler>>(), _charging);
        decimal expected = 0m;
        foreach (EvChargerHourEnergy hour in _car)
        {
            DayPricesResponse day = (await prices.Handle(new GetDayPricesQuery(Guid.NewGuid(), _location.Id,
                TimeZoneInfo.ConvertTimeFromUtc(hour.HourStartUtc, TimeZoneInfo.FindSystemTimeZoneById("Europe/Oslo"))
                    .Date), default)).Value;
            expected += hour.Kwh * day.Items.Single(i => i.HourStart == hour.HourStartUtc).RatePerKwh!.Value;
        }

        Assert.Equal(expected, cost);
        Assert.Equal(4.4m * NorgesPrisHour + 3m * (0.40m + 0.02m + 0.20m + 0.0813m) * 1.25m, cost);
    }

    [Fact]
    public async Task Included_TheCarPastTheLimit_IsPricedOnSpotTerms_SplitInTheHour()
    {
        Use(norgesPris: true, included: true);
        Reading(Utc("2026-12-01T05:00:00Z"), 990m);
        Car(CarHour, 20m); // no house reading in this hour

        EvChargerBillResponse car = await CarPart();

        Assert.Equal(10m * NorgesPrisHour + 10m * SpotHour, car.Cost);
        Assert.Equal("HousePrice", car.PricedAt);
        Assert.Equal(1, car.HoursWithoutMeterReading);
    }

    [Fact]
    public async Task Included_TheCarOfAnHourComesAfterTheHouseOfThatHour()
    {
        Use(norgesPris: true, included: true);
        Reading(Utc("2026-12-01T05:00:00Z"), 990m);
        Reading(CarHour, 5m);
        Car(CarHour, 20m);

        Assert.Equal(5m * NorgesPrisHour + 15m * SpotHour, (await CarPart()).Cost);
    }

    [Fact]
    public async Task Included_EarlierCarHoursCountTowardTheLimit()
    {
        Use(norgesPris: true, included: true);
        Reading(Utc("2026-12-01T05:00:00Z"), 990m);
        Car(Utc("2026-12-01T20:00:00Z"), 10m); // reaches the limit
        Car(CarHour, 4m);

        Assert.Equal(10m * NorgesPrisHour + 4m * SpotHour, (await CarPart()).Cost);
    }

    [Fact]
    public async Task Included_WithoutASpotPrice_HasNoCost_ButSaysTheRule()
    {
        Use(norgesPris: false, included: true);
        _spot = hour => hour == CarHour ? null : 100m;
        Car(CarHour, 4m);

        EvChargerBillResponse car = await CarPart();

        Assert.Null(car.Cost);
        Assert.Equal("HousePrice", car.PricedAt);
    }

    // ---- Spec 028: the price of one car hour, and of the month's car hours ------------------------------------------

    private static readonly DateTime NightCarHour = Utc("2026-12-03T02:00:00Z"); // 03:00 Oslo

    [Fact]
    public async Task PriceHour_NotIncluded_IsTheKwhAtTheGridPrice_ByDayAndByNight_WhateverTheRunningKwh()
    {
        Assert.Equal(4m * CarDayKwh, await EvChargerCost.PriceHourAsync(_location, CarHour, 4m, 0m, Calculator(), default));
        Assert.Equal(
            4m * CarNightKwh,
            await EvChargerCost.PriceHourAsync(_location, NightCarHour, 4m, 5000m, Calculator(), default));
    }

    [Fact]
    public async Task PriceHour_Included_SplitsAtTheLimitAsTheCostCalculationDoes()
    {
        Use(norgesPris: true, included: true);

        decimal? cost = await EvChargerCost.PriceHourAsync(_location, CarHour, 20m, 990m, Calculator(), default);

        Assert.Equal(10m * NorgesPrisHour + 10m * SpotHour, cost);
    }

    [Fact]
    public async Task PriceHour_Included_WithTheLimitPassed_IsPricedOnSpotTerms()
    {
        Use(norgesPris: true, included: true);

        Assert.Equal(4m * SpotHour, await EvChargerCost.PriceHourAsync(_location, CarHour, 4m, 1000m, Calculator(), default));
    }

    [Fact]
    public async Task PriceHour_HasNoCost_WhenAPartOfThePriceIsMissing()
    {
        _location.SetPricing(null, 0.02m, false, false, true); // no grid tariff
        Assert.Null(await EvChargerCost.PriceHourAsync(_location, CarHour, 4m, 0m, Calculator(), default));

        _norgesPris = NorgesPrisRates.Repository(NorgesPrisRates.Rate("2026-12-05", 0.48m)); // no rate in effect
        Use(norgesPris: true);
        Assert.Null(await EvChargerCost.PriceHourAsync(_location, CarHour, 4m, 0m, Calculator(), default));

        _norgesPris = NorgesPrisRates.Seeded();
        Use(norgesPris: false, included: true);
        _spot = _ => null; // counted with the house: no spot price
        Assert.Null(await EvChargerCost.PriceHourAsync(_location, CarHour, 4m, 0m, Calculator(), default));
    }

    private static IReadOnlyDictionary<DateTime, decimal> House(params (DateTime Hour, decimal Kwh)[] hours) =>
        hours.ToDictionary(h => h.Hour, h => h.Kwh);

    private static EvChargerHourEnergy Charge(DateTime hour, decimal kwh) => new(hour, kwh, false);

    [Fact]
    public async Task PriceHours_PricesEachCarHourFromTheStartOfTheRange_AndCountsTheEarlierOnesTowardTheLimit()
    {
        Use(norgesPris: true, included: true);
        DateTime earlier = Utc("2026-12-01T20:00:00Z");

        IReadOnlyDictionary<DateTime, decimal?> costs = await EvChargerCost.PriceHoursAsync(
            _location, House((Utc("2026-12-01T05:00:00Z"), 990m)), [Charge(earlier, 10m), Charge(CarHour, 4m)],
            Utc("2026-12-02T00:00:00Z"), Calculator(), default);

        Assert.Equal([CarHour], costs.Keys);
        Assert.Equal(4m * SpotHour, costs[CarHour]); // the earlier 10 kWh reached the limit
    }

    [Fact]
    public async Task PriceHours_PricesAChargingHourWithoutAHouseReadingInItsPlace()
    {
        Use(norgesPris: true, included: true);

        IReadOnlyDictionary<DateTime, decimal?> costs = await EvChargerCost.PriceHoursAsync(
            _location, House((Utc("2026-12-01T05:00:00Z"), 990m)), [Charge(CarHour, 20m)],
            Utc("2026-12-01T00:00:00Z"), Calculator(), default);

        Assert.Equal(10m * NorgesPrisHour + 10m * SpotHour, costs[CarHour]);
    }

    [Fact]
    public async Task PriceHours_RestartsTheRunningKwhInANewMonth()
    {
        Use(norgesPris: true, included: true);
        DateTime november = Utc("2026-11-30T20:00:00Z"); // 21:00 Oslo on 30 November

        IReadOnlyDictionary<DateTime, decimal?> costs = await EvChargerCost.PriceHoursAsync(
            _location, House((Utc("2026-11-30T05:00:00Z"), 2000m)), [Charge(november, 10m), Charge(CarHour, 4m)],
            Utc("2026-11-01T00:00:00Z"), Calculator(), default);

        Assert.Equal(10m * SpotHour, costs[november]); // November's house is far over the limit
        Assert.Equal(4m * NorgesPrisHour, costs[CarHour]); // December starts again from nothing
    }

    [Fact]
    public async Task PriceHours_GivesAnHourTheSameCostWhateverRangeItIsAskedFor()
    {
        Use(norgesPris: true, included: true);
        IReadOnlyDictionary<DateTime, decimal> house = House((Utc("2026-12-01T05:00:00Z"), 990m));
        EvChargerHourEnergy[] car = [Charge(Utc("2026-12-01T20:00:00Z"), 10m), Charge(CarHour, 4m)];

        IReadOnlyDictionary<DateTime, decimal?> wide = await EvChargerCost.PriceHoursAsync(
            _location, house, car, Utc("2026-12-01T00:00:00Z"), Calculator(), default);
        IReadOnlyDictionary<DateTime, decimal?> narrow = await EvChargerCost.PriceHoursAsync(
            _location, house, car, Utc("2026-12-02T00:00:00Z"), Calculator(), default);

        Assert.Equal(wide[CarHour], narrow[CarHour]);
    }

    [Fact]
    public async Task PriceHours_NotIncluded_PricesEveryCarHourAtTheGridPrice()
    {
        IReadOnlyDictionary<DateTime, decimal?> costs = await EvChargerCost.PriceHoursAsync(
            _location, House((CarHour, 5000m)), [Charge(CarHour, 4m), Charge(NightCarHour, 3m)],
            Utc("2026-12-01T00:00:00Z"), Calculator(), default);

        Assert.Equal(4m * CarDayKwh, costs[CarHour]);
        Assert.Equal(3m * CarNightKwh, costs[NightCarHour]);
    }

    // ---- Spec 028: the car's cost in the hourly, daily and current-hour figures --------------------------------------

    private HourlyCostProvider FigureProvider() => new(_consumption, Calculator(),
        Substitute.For<IWaterHeaterPowerSampleRepository<WaterHeaterPowerSample>>(), new FixedTimeProvider(Now), _charging);

    private async Task<IReadOnlyList<HourlyCostItemResponse>> Hourly(DateTime from, DateTime to) =>
        (await new GetHourlyCostQueryHandler(_locations, FigureProvider(), Substitute.For<ILogger<GetHourlyCostQueryHandler>>())
            .Handle(new GetHourlyCostQuery(Guid.NewGuid(), _location.Id, from, to, 1, 500), default)).Value.Items;

    private async Task<IReadOnlyList<DailyCostItemResponse>> Daily(string from = "2026-12-01T00:00:00Z", string to = "2026-12-10T00:00:00Z") =>
        (await new GetDailyCostQueryHandler(_locations, FigureProvider(), Substitute.For<ILogger<GetDailyCostQueryHandler>>())
            .Handle(new GetDailyCostQuery(Guid.NewGuid(), _location.Id, Utc(from), Utc(to)), default)).Value.Items;

    private HourlyCostItemResponse Only(IReadOnlyList<HourlyCostItemResponse> items) => Assert.Single(items);

    [Fact]
    public async Task Hourly_NotIncluded_TheCarPartHasTheGridPrice_ByDayAndByNight()
    {
        Reading(CarHour, 1m);
        Reading(NightCarHour, 1m);
        Car(CarHour, 4m);
        Car(NightCarHour, 3m);

        Assert.Equal(4m * CarDayKwh, Only(await Hourly(CarHour, CarHour.AddHours(1))).EvCharger!.Cost);
        Assert.Equal(3m * CarNightKwh, Only(await Hourly(NightCarHour, NightCarHour.AddHours(1))).EvCharger!.Cost);
    }

    [Fact]
    public async Task Hourly_Included_TheCarPartIsPricedAfterTheHousesKwhOfTheHour()
    {
        Use(norgesPris: true, included: true);
        Reading(Utc("2026-12-01T05:00:00Z"), 990m);
        Reading(CarHour, 5m);
        Car(CarHour, 20m);

        HourlyCostItemResponse item = Only(await Hourly(CarHour, CarHour.AddHours(1)));

        Assert.Equal(5m * NorgesPrisHour + 15m * SpotHour, item.EvCharger!.Cost);
    }

    [Fact]
    public async Task Hourly_AnHourThatCannotBePriced_HasNoCost_ButTheRestOfThePart()
    {
        _location.SetPricing(null, 0.02m, false, false, true); // no grid tariff
        Reading(CarHour, 1m);
        Car(CarHour, 4m);

        HourlyCostItemResponse item = Only(await Hourly(CarHour, CarHour.AddHours(1)));

        Assert.Null(item.EvCharger!.Cost);
        Assert.Equal(4m, item.EvCharger.Kwh);
        Assert.False(item.EvCharger.Included);
    }

    [Fact]
    public async Task Hourly_TheCost_ChangesNothingElseInTheHour()
    {
        Reading(CarHour, 1m);
        HourlyCostItemResponse without = Only(await Hourly(CarHour, CarHour.AddHours(1)));
        Car(CarHour, 4m);

        HourlyCostItemResponse with = Only(await Hourly(CarHour, CarHour.AddHours(1)));

        Assert.Null(without.EvCharger);
        Assert.Equal(without, with with { EvCharger = null });
    }

    [Fact]
    public async Task CurrentHour_TheCarPartHasTheCostOfTheHourSoFar()
    {
        DateTime now = DateTime.UtcNow;
        var hour = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0, DateTimeKind.Utc);
        Car(hour, 1.25m);
        var handler = new GetCurrentHourCostQueryHandler(_locations, _consumption, Calculator(),
            Substitute.For<ILogger<GetCurrentHourCostQueryHandler>>(), _charging);

        Result<CurrentHourCostResponse> result = await handler.Handle(new GetCurrentHourCostQuery(Guid.NewGuid(), _location.Id), default);

        // A day rate or a night rate, whichever the hour is: the price of a kWh is one of the two.
        Assert.Contains(result.Value.EvCharger!.Cost, new decimal?[] { 1.25m * CarDayKwh, 1.25m * CarNightKwh });
    }

    [Fact]
    public async Task Daily_TheCostIsTheSumOfTheHours_IncludingAChargingHourWithoutAHouseReading()
    {
        Reading(CarHour, 1m);
        Car(CarHour, 4m);
        Car(Utc("2026-12-02T10:00:00Z"), 2m); // 11:00 Oslo, no house reading

        DailyCostItemResponse day = Assert.Single(await Daily("2026-12-02T00:00:00Z", "2026-12-02T00:00:00Z"));

        Assert.Equal(1, day.EvCharger!.HoursWithoutMeterReading);
        Assert.Equal(6m * CarDayKwh, day.EvCharger.Cost);
    }

    [Fact]
    public async Task Daily_OneHourThatCannotBePriced_MakesTheDaysCostNull()
    {
        Use(norgesPris: false, included: true);
        _spot = hour => hour == CarHour ? null : 100m;
        Reading(CarHour, 1m);
        Reading(CarHour.AddHours(-1), 1m);
        Car(CarHour, 4m);
        Car(CarHour.AddHours(-1), 4m);

        DailyCostItemResponse day = Assert.Single(await Daily("2026-12-02T00:00:00Z", "2026-12-02T00:00:00Z"));

        Assert.Null(day.EvCharger!.Cost);
        Assert.Equal(8m, day.EvCharger.Kwh);
    }

    [Fact]
    public async Task Daily_ADayWithoutCharging_HasNoCarPart()
    {
        Reading(CarHour, 1m);

        Assert.Null(Assert.Single(await Daily("2026-12-02T00:00:00Z", "2026-12-02T00:00:00Z")).EvCharger);
    }

    // ---- Spec 028: the figures agree with the bill ----------------------------------------------------------------------

    /// <summary>The month's daily car costs added up, or null when any day's is null.</summary>
    private async Task<decimal?> DailySum()
    {
        var costs = (await Daily()).Select(d => d.EvCharger).OfType<EvChargerDayResponse>().Select(p => p.Cost).ToList();
        return costs.Any(c => c is null) ? null : costs.Sum(c => c);
    }

    private void HouseEveryHour(decimal kwh)
    {
        for (DateTime hour = Utc("2026-11-30T23:00:00Z"); hour < Utc("2026-12-10T12:00:00Z"); hour = hour.AddHours(1))
        {
            Reading(hour, kwh);
        }
    }

    private void CarAcrossTheMonth()
    {
        Car(Utc("2026-12-01T20:00:00Z"), 10m);
        Car(CarHour, 4m);
        Car(NightCarHour, 3m);
        Car(Utc("2026-12-07T10:00:00Z"), 6m);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(true, 40)] // the house is over the Norgespris limit part of the month
    public async Task TheBillsCarCost_IsTheSumOfTheDailyCosts(bool included, int houseKwh)
    {
        Use(norgesPris: true, included: included);
        HouseEveryHour(houseKwh);
        CarAcrossTheMonth();

        decimal? bill = (await BillResult()).Value.EvCharger!.Cost;

        Assert.NotNull(bill);
        Assert.Equal(bill, await DailySum());
    }

    [Fact]
    public async Task TheBillsCarCost_IsTheSumOfTheDailyCosts_AcrossTheLimit_AndWithAnHourWithoutAHouseReading()
    {
        Use(norgesPris: true, included: true);
        Reading(Utc("2026-12-01T05:00:00Z"), 990m);
        // A day with no house reading at all has no daily item (spec 016), so these days have one at midnight, without kWh.
        Reading(Utc("2026-12-01T23:00:00Z"), 0m);
        Reading(Utc("2026-12-06T23:00:00Z"), 0m);
        Car(CarHour, 20m); // no house reading in this hour
        Car(Utc("2026-12-07T10:00:00Z"), 5m); // a Monday day hour; the weekend has the night rate

        decimal? bill = (await BillResult()).Value.EvCharger!.Cost;

        Assert.Equal(10m * NorgesPrisHour + 10m * SpotHour + 5m * SpotHour, bill);
        Assert.Equal(bill, await DailySum());
    }

    [Fact]
    public async Task TheBillAndTheDays_AreBothNullWhenAnHourCannotBePriced()
    {
        Use(norgesPris: false, included: true);
        _spot = hour => hour == CarHour ? null : 100m;
        HouseEveryHour(1m);
        CarAcrossTheMonth();

        Assert.Null((await BillResult()).Value.EvCharger!.Cost);
        Assert.Null(await DailySum());
    }

    // ---- US4 and the unchanged bill -------------------------------------------------------------------------------

    [Fact]
    public async Task AnyoneWhoMayReadTheBill_GetsTheCost_AndNoAccessIsStillNotFound()
    {
        Car(CarHour, 4m);
        var other = Guid.NewGuid();
        _locations.IsUserAssociatedAsync(Arg.Any<Guid>(), other, Arg.Any<CancellationToken>()).Returns(false);

        Assert.NotNull((await CarPart()).Cost);
        Result<MonthlyBillResponse> denied = await BillResult(other);
        Assert.False(denied.IsSuccess);
        Assert.Equal(ErrorType.NotFound, denied.Error.Type);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheCost_IsAddedToNoSum(bool included)
    {
        Use(norgesPris: true, included: included);
        for (DateTime hour = Utc("2026-11-30T23:00:00Z"); hour < Utc("2026-12-10T12:00:00Z"); hour = hour.AddHours(1))
        {
            Reading(hour, 2m);
        }

        Car(CarHour, 40m);

        MonthlyBillResponse bill = (await BillResult()).Value;

        Assert.NotNull(bill.EvCharger!.Cost);
        Assert.Equal(bill.Strom.Amount + bill.Nettleie.Amount, bill.Total.Amount);
        Assert.Equal(bill.Strom.Lines.Sum(l => l.Amount ?? 0m), bill.Strom.Amount);
        Assert.Equal(bill.Nettleie.Lines.Sum(l => l.Amount ?? 0m), bill.Nettleie.Amount);
    }
}
