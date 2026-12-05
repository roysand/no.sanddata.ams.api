using Application.Common.Interfaces.Repositories;
using Application.CQRS;
using Application.ElectricityCost;
using Domain.Common;
using Domain.Common.Entities;
using Features.ElectricityCost.Logging;
using Features.ElectricityCost.Mappers;
using Features.ElectricityCost.Queries;
using Features.ElectricityCost.Services;
using Microsoft.Extensions.Logging;

namespace Features.ElectricityCost.Handlers;

/// <summary>
/// Average prices per Oslo day or calendar month (spec 024). Every hour is priced with the same one-kWh calculation the
/// day prices use, so each hour's spot-terms rate is exactly theirs. No consumption is read: with nothing counted
/// toward the month, the Norgespris-terms rate is always the rate within the cap.
/// </summary>
public class GetPriceAveragesQueryHandler(
    ILocationRepository<Location> locationRepository,
    CostCalculator costCalculator,
    ILogger<GetPriceAveragesQueryHandler> logger)
    : IQueryHandler<GetPriceAveragesQuery, Result<PriceAveragesResponse>>
{
    public async Task<Result<PriceAveragesResponse>> Handle(GetPriceAveragesQuery query, CancellationToken ct)
    {
        if (!await locationRepository.IsUserAssociatedAsync(query.UserId, query.LocationId, ct))
        {
            LogMessages.LocationAccessDenied(logger, query.UserId, query.LocationId);
            return Result.Failure<PriceAveragesResponse>(Error.NotFound("Location.NotFound", "Location not found"));
        }

        Location? location = await locationRepository.GetByIdAsync(query.LocationId, ct);
        if (location is null)
        {
            return Result.Failure<PriceAveragesResponse>(Error.NotFound("Location.NotFound", "Location not found"));
        }

        DateTime from = CostTime.LocalDate(query.From);
        DateTime to = CostTime.LocalDate(query.To);
        IReadOnlyList<PriceSlot> slots = query.Granularity == PriceGranularity.Month
            ? PriceAverages.MonthSlots(from, to)
            : PriceAverages.DaySlots(from, to);
        DateTime start = slots[0].StartUtc;
        DateTime end = slots[^1].EndUtc;

        await costCalculator.PreloadAsync(location, start, end, ct);

        var hours = new List<HourRate>();
        for (DateTime hour = start; hour < end; hour = hour.AddHours(1))
        {
            CostResult cost = await costCalculator.CalculateAsync(location, hour, 1m, 0m, ct);
            RateCost? spot = cost.PricingModel == PricingModel.Spot ? cost.Actual : cost.Comparison;
            RateCost? norgesPris = cost.PricingModel == PricingModel.NorgesPris ? cost.Actual : cost.Comparison;
            hours.Add(new HourRate(hour, spot?.RatePerKwh, norgesPris?.RatePerKwh));
        }

        string pricingModel = location.HasNorgesPriceAgreement
            ? nameof(PricingModel.NorgesPris)
            : nameof(PricingModel.Spot);
        IReadOnlyList<PriceSlotAverage> averages = PriceAverages.Aggregate(slots, hours);

        LogMessages.CostQueried(logger, query.UserId, query.LocationId);
        return Result.Success(PriceAveragesMapper.ToResponse(
            query with { From = from, To = to }, location.Zone, pricingModel, averages));
    }
}
