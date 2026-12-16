using Application.Common.Interfaces.Repositories;
using Application.CQRS;
using Application.WaterHeaters;
using Domain.Common;
using Domain.Common.Entities;
using Features.WaterHeaters.Commands;
using Features.WaterHeaters.Logging;
using Features.WaterHeaters.Services;
using Microsoft.Extensions.Logging;

namespace Features.WaterHeaters.Handlers;

/// <summary>Deletes the connection (and with it the key and device id). Stored power samples are kept.</summary>
public class RemoveWaterHeaterCommandHandler(
    ILocationRepository<Location> locations,
    IUserLocationRepository<UserLocation> links,
    IWaterHeaterRepository<WaterHeater> heaters,
    WaterHeaterStateCache cache,
    ILogger<RemoveWaterHeaterCommandHandler> logger)
    : ICommandHandler<RemoveWaterHeaterCommand, Result<WaterHeaterRemoved>>
{
    public async Task<Result<WaterHeaterRemoved>> Handle(RemoveWaterHeaterCommand command, CancellationToken ct)
    {
        if (await WaterHeaterAccess.CheckAsync(
                command.IsAdmin, command.ActingUserId, command.LocationId, locations, links, ct) is { } denied)
        {
            return Result.Failure<WaterHeaterRemoved>(denied);
        }

        WaterHeater? heater = await heaters.GetByLocationAsync(command.LocationId, ct);
        if (heater is null)
        {
            return Result.Failure<WaterHeaterRemoved>(WaterHeaterErrors.NotConnected);
        }

        // GenericEfRepository.Delete saves immediately.
        heaters.Delete(heater);
        cache.Forget(command.LocationId);
        LogMessages.WaterHeaterRemoved(logger, command.ActingUserId, command.LocationId);

        return Result.Success(new WaterHeaterRemoved(command.LocationId));
    }
}
