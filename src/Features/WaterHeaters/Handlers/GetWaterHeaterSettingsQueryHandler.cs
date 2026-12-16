using Application.Common.Interfaces.Repositories;
using Application.CQRS;
using Application.WaterHeaters;
using Domain.Common;
using Domain.Common.Entities;
using Features.WaterHeaters.Mappers;
using Features.WaterHeaters.Queries;
using Features.WaterHeaters.Services;

namespace Features.WaterHeaters.Handlers;


/// <summary>
/// The connection of a location for an Admin or an owner (spec 025). Does not call OSO and never returns the key.
/// </summary>
public class GetWaterHeaterSettingsQueryHandler(
    ILocationRepository<Location> locations,
    IUserLocationRepository<UserLocation> links,
    IWaterHeaterRepository<WaterHeater> heaters)
    : IQueryHandler<GetWaterHeaterSettingsQuery, Result<WaterHeaterSettingsResponse>>
{
    public async Task<Result<WaterHeaterSettingsResponse>> Handle(GetWaterHeaterSettingsQuery query, CancellationToken ct)
    {
        if (await WaterHeaterAccess.CheckAsync(
                query.IsAdmin, query.ActingUserId, query.LocationId, locations, links, ct) is { } denied)
        {
            return Result.Failure<WaterHeaterSettingsResponse>(denied);
        }

        WaterHeater? heater = await heaters.GetByLocationAsync(query.LocationId, ct);
        return heater is null
            ? Result.Failure<WaterHeaterSettingsResponse>(WaterHeaterErrors.NotConnected)
            : Result.Success(WaterHeaterMapper.ToSettings(heater));
    }
}
