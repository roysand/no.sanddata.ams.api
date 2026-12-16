using Application.Common.Interfaces.External;
using Application.Common.Interfaces.Repositories;
using Application.Common.Interfaces.Security;
using Application.CQRS;
using Application.WaterHeaters;
using Domain.Common;
using Domain.Common.Entities;
using Features.WaterHeaters.Commands;
using Features.WaterHeaters.Logging;
using Features.WaterHeaters.Mappers;
using Features.WaterHeaters.Queries;
using Features.WaterHeaters.Services;
using Microsoft.Extensions.Logging;

namespace Features.WaterHeaters.Handlers;

/// <summary>
/// Checks the key and device id with OSO before anything is saved, then stores the device id and the key encrypted.
/// Connecting again replaces the old values.
/// </summary>
public class ConnectWaterHeaterCommandHandler(
    ILocationRepository<Location> locations,
    IUserLocationRepository<UserLocation> links,
    IWaterHeaterRepository<WaterHeater> heaters,
    IWaterHeaterClient client,
    WaterHeaterStateCache cache,
    ISecretProtector protector,
    TimeProvider clock,
    ILogger<ConnectWaterHeaterCommandHandler> logger)
    : ICommandHandler<ConnectWaterHeaterCommand, Result<WaterHeaterSettingsResponse>>
{
    public async Task<Result<WaterHeaterSettingsResponse>> Handle(ConnectWaterHeaterCommand command, CancellationToken ct)
    {
        Result<WaterHeaterSettingsResponse> result = await ConnectAsync(command, ct);
        if (result.IsFailure)
        {
            LogMessages.WaterHeaterConnectRefused(logger, command.ActingUserId, command.LocationId,
                LogMessages.Reason(result.Error));
        }

        return result;
    }

    private async Task<Result<WaterHeaterSettingsResponse>> ConnectAsync(ConnectWaterHeaterCommand command, CancellationToken ct)
    {
        if (await WaterHeaterAccess.CheckAsync(
                command.IsAdmin, command.ActingUserId, command.LocationId, locations, links, ct) is { } denied)
        {
            return Result.Failure<WaterHeaterSettingsResponse>(denied);
        }

        if (!protector.IsConfigured)
        {
            return Result.Failure<WaterHeaterSettingsResponse>(WaterHeaterErrors.EncryptionNotConfigured);
        }

        // Checked before OSO is called, so a wrong date costs no call (spec 015).
        DateOnly today = WaterHeaterKeyExpiry.Today(clock);
        DateOnly expiresOn = command.SubscriptionKeyExpiresOn ?? WaterHeaterKeyExpiry.Default(today);
        if (!WaterHeaterKeyExpiry.IsInRange(expiresOn, today))
        {
            return Result.Failure<WaterHeaterSettingsResponse>(WaterHeaterErrors.KeyExpiryOutOfRange);
        }

        WaterHeater? sameDevice = await heaters.GetByDeviceIdAsync(command.DeviceId, ct);
        if (sameDevice is not null && sameDevice.LocationId != command.LocationId)
        {
            return Result.Failure<WaterHeaterSettingsResponse>(WaterHeaterErrors.DeviceInUse);
        }

        var credentials = new WaterHeaterCredentials(command.LocationId, command.DeviceId, command.SubscriptionKey);
        Result<WaterHeaterReading> check = await client.GetStateAsync(credentials, ct);
        if (check.IsFailure)
        {
            return Result.Failure<WaterHeaterSettingsResponse>(check.Error);
        }

        string protectedKey = protector.Protect(command.SubscriptionKey, command.LocationId);
        WaterHeater? existing = await heaters.GetByLocationAsync(command.LocationId, ct);
        WaterHeater heater;
        if (existing is null)
        {
            heater = new WaterHeater(Guid.NewGuid(), command.LocationId, command.DeviceId, protectedKey, expiresOn);
            heaters.Insert(heater);
        }
        else
        {
            existing.Replace(command.DeviceId, protectedKey, expiresOn);
            heater = existing;
        }

        await heaters.SaveChangesAsync(ct);
        cache.Forget(command.LocationId);
        LogMessages.WaterHeaterConnected(logger, command.ActingUserId, command.LocationId, existing is not null);

        return Result.Success(WaterHeaterMapper.ToSettings(heater));
    }
}
