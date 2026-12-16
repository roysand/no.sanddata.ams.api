using Application.Common.Interfaces.Repositories;
using Application.CQRS;
using Domain.Common;
using Domain.Common.Entities;
using Features.Meters.Commands;
using Features.Meters.Logging;
using Features.Meters.Mappers;
using Microsoft.Extensions.Logging;

namespace Features.Meters.Handlers;

/// <summary>
/// Turns a meter off or on (spec 025). An owner of the meter's location or an Admin may; a viewer of the location gets
/// 403 (Meter.Forbidden); a stranger and a missing meter get the same 404.
/// </summary>
public class SetMeterActiveCommandHandler(
    IMeterRepository<Meter> meterRepository,
    ILocationRepository<Location> locationRepository,
    IUserLocationRepository<UserLocation> userLocationRepository,
    ILogger<SetMeterActiveCommandHandler> logger)
    : ICommandHandler<SetMeterActiveCommand, Result<MeterResponse>>
{
    public static readonly Error NotFound = Error.NotFound("Meter.NotFound", "Meter not found");

    public static readonly Error Forbidden = Error.Failure(
        "Meter.Forbidden", "Only an owner of the location or an Admin may turn its meters off or on");

    public async Task<Result<MeterResponse>> Handle(SetMeterActiveCommand command, CancellationToken ct)
    {
        Meter? meter = await meterRepository.GetByIdAsync(command.MeterId, ct);
        if (meter is null)
        {
            return Result.Failure<MeterResponse>(NotFound);
        }

        if (!command.IsAdmin && !await userLocationRepository.IsOwnerAsync(command.UserId, meter.LocationId, ct))
        {
            return Result.Failure<MeterResponse>(
                await locationRepository.IsUserAssociatedAsync(command.UserId, meter.LocationId, ct)
                    ? Forbidden
                    : NotFound);
        }

        meter.SetActive(command.IsActive);
        await meterRepository.SaveChangesAsync(ct);

        LogMessages.ReaderActiveChanged(logger, meter.Id, meter.LocationId, command.IsActive, command.UserId);
        return Result.Success(MeterMapper.ToResponse(meter));
    }
}
