using Application.ElectricityCost;
using Application.EvChargers;
using Domain.Common.Entities;

namespace Features.ElectricityCost.Services;

/// <summary>What the car's kWh so far cost (spec 019), and the rule that priced them.</summary>
/// <param name="Cost">NOK including VAT, not rounded; null when any of the car's hours can't be priced.</param>
/// <param name="PricedAt"><see cref="EvChargerCost.HousePrice"/> or <see cref="EvChargerCost.NorgesPrisWithGrid"/>.</param>
public sealed record EvChargerCostResult(decimal? Cost, string PricedAt);

/// <summary>
/// Prices the car charger's kWh (spec 019). The cost is the car's own figure: no bill line, part or total reads it. Which
/// rule applies follows the location's "count the car with the house" setting. One price per hour (spec 028) serves the
/// bill and the hourly, daily and current-hour figures.
/// </summary>
public static class EvChargerCost
{
    /// <summary>Counted with the house: the house's price per kWh in each hour (research R3).</summary>
    public const string HousePrice = "HousePrice";

    /// <summary>
    /// On its own agreement (spec 027): the Norgespris rate plus the grid energy charge, the electricity tax and the
    /// Enova fee, with VAT. Not the capacity charge, the monthly fees or the markup. It replaced "NorgesPrisPrice"
    /// (spec 019: energy only), which is no longer sent.
    /// </summary>
    public const string NorgesPrisWithGrid = "NorgesPrisWithGrid";

    /// <summary>
    /// What one hour of the car's kWh costs (spec 028): the one place with the price, for the bill, the hourly, the daily
    /// and the current-hour figures. Own agreement: the Norgespris rate plus the grid owner's per-kWh charges, with VAT
    /// (spec 027); the running kWh do not matter. Counted with the house: priced as house kWh used after the house's kWh
    /// of the hour, so kWh past the Norgespris limit are on spot terms (spec 018, R9). Null when any part of the price is
    /// missing.
    /// </summary>
    /// <param name="monthKwhBeforeCar">
    /// The month's house and car kWh before the hour, plus the house's kWh of the hour itself. Only used when the car is
    /// counted with the house.
    /// </param>
    public static async Task<decimal?> PriceHourAsync(
        Location location,
        DateTime hourStartUtc,
        decimal carKwh,
        decimal monthKwhBeforeCar,
        CostCalculator calculator,
        CancellationToken ct)
    {
        if (location.IncludeEvChargerInTotals)
        {
            CostResult cost = await calculator.CalculateAsync(location, hourStartUtc, carKwh, monthKwhBeforeCar, ct);
            return cost.Actual?.Cost;
        }

        return await calculator.NorgesPrisPriceWithGridAsync(location, hourStartUtc, ct) is { } price
            ? carKwh * price
            : null;
    }

    /// <summary>
    /// The cost of each of the car's charging hours from <paramref name="fromUtc"/> (spec 028). The hours are walked in
    /// time order with the month's running kWh of house and car (restarting in each Oslo month), so a car counted with
    /// the house is priced where it falls against the Norgespris limit, also in an hour with no house reading, which
    /// <paramref name="houseKwhByHour"/> has no entry for. Car hours before <paramref name="fromUtc"/> are counted, not
    /// priced. With the car on its own agreement the count does not matter, so only the range's hours are needed.
    /// </summary>
    public static async Task<IReadOnlyDictionary<DateTime, decimal?>> PriceHoursAsync(
        Location location,
        IReadOnlyDictionary<DateTime, decimal> houseKwhByHour,
        IReadOnlyList<EvChargerHourEnergy> carHours,
        DateTime fromUtc,
        CostCalculator calculator,
        CancellationToken ct)
    {
        var car = carHours.ToDictionary(h => h.HourStartUtc, h => h.Kwh);
        var costs = new Dictionary<DateTime, decimal?>();
        decimal running = 0m;
        DateTime currentMonth = default;
        foreach (DateTime hour in houseKwhByHour.Keys.Union(car.Keys).Order())
        {
            DateTime month = CostTime.LocalMonthStartUtc(hour);
            if (month != currentMonth)
            {
                currentMonth = month;
                running = 0m;
            }

            decimal house = houseKwhByHour.GetValueOrDefault(hour);
            if (car.TryGetValue(hour, out decimal kwh))
            {
                if (hour >= fromUtc)
                {
                    costs[hour] = await PriceHourAsync(location, hour, kwh, running + house, calculator, ct);
                }

                running += kwh;
            }

            running += house;
        }

        return costs;
    }

    /// <summary>
    /// The bill's car cost (spec 019): the sum of the car hours' costs, which are priced by <see cref="PriceHourAsync"/>
    /// for the figures too (spec 028), so the bill and the days cannot disagree. The rule that priced them follows the
    /// location's "count the car with the house" setting.
    /// </summary>
    public static EvChargerCostResult ResultFor(Location location, EvChargerTotal car) =>
        new(car.Cost, location.IncludeEvChargerInTotals ? HousePrice : NorgesPrisWithGrid);
}
