using Features.ElectricityCost.Endpoints;
using Features.ElectricityCost.Queries;
using Features.ElectricityCost.Services;

namespace Features.ElectricityCost.Mappers;

/// <summary>Request → query and averaged slots → response for the price averages (spec 024).</summary>
public static class PriceAveragesMapper
{
    /// <summary>The validator has already checked that both dates are there and the granularity is day or month.</summary>
    public static GetPriceAveragesQuery ToQuery(GetPriceAveragesRequest request, Guid userId) => new(
        userId,
        request.LocationId,
        request.From!.Value,
        request.To!.Value,
        string.Equals(request.Granularity, "month", StringComparison.OrdinalIgnoreCase)
            ? PriceGranularity.Month
            : PriceGranularity.Day);

    public static PriceAveragesResponse ToResponse(
        GetPriceAveragesQuery query, string zone, string pricingModel, IReadOnlyList<PriceSlotAverage> slots) => new(
        DateOnly.FromDateTime(query.From),
        DateOnly.FromDateTime(query.To),
        query.Granularity == PriceGranularity.Month ? "month" : "day",
        zone,
        pricingModel,
        slots.Select(ToItem).ToList());

    private static PriceAverageItemResponse ToItem(PriceSlotAverage slot) => new(
        slot.Slot.Start,
        slot.AverageSpotRatePerKwh,
        ToHour(slot.Lowest),
        ToHour(slot.Highest),
        slot.RatedHours,
        slot.Slot.Hours,
        slot.AverageNorgesPrisRatePerKwh);

    private static PriceHourResponse? ToHour(HourRate? hour) =>
        hour?.SpotRatePerKwh is { } rate ? new PriceHourResponse(hour.HourStartUtc, rate) : null;
}
