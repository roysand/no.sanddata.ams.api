using Application.Common.Interfaces.Repositories;
using Application.CQRS;
using Domain.Common;
using Domain.Common.Entities;
using Features.Pricing.Commands;
using Features.Pricing.Logging;
using Features.Pricing.Mappers;
using Features.Pricing.Queries;
using Microsoft.Extensions.Logging;

namespace Features.Pricing.Handlers;

/// <summary>
/// Who may see and change one location's pricing (spec 025, research R7): an Admin, or an owner of the location. A
/// viewer gets 403; anyone else, and a location that doesn't exist, the same 404.
/// </summary>
internal static class LocationPricingAccess
{
    public static readonly Error LocationNotFound = Error.NotFound("Pricing.LocationNotFound", "Location not found");

    public static readonly Error Forbidden = Error.Failure(
        "Pricing.Forbidden", "Only an owner of the location or an Admin may change its pricing");

    public static async Task<Result<Location>> CheckAsync(
        bool isAdmin,
        Guid userId,
        Guid locationId,
        ILocationRepository<Location> locations,
        IUserLocationRepository<UserLocation> links,
        CancellationToken ct)
    {
        if (!isAdmin && !await links.IsOwnerAsync(userId, locationId, ct))
        {
            return Result.Failure<Location>(
                await locations.IsUserAssociatedAsync(userId, locationId, ct) ? Forbidden : LocationNotFound);
        }

        Location? location = await locations.GetByIdAsync(locationId, ct);
        return location is null ? Result.Failure<Location>(LocationNotFound) : Result.Success(location);
    }
}

public class SetLocationPricingCommandHandler(
    ILocationRepository<Location> locationRepository,
    IUserLocationRepository<UserLocation> links,
    IPriceRateRepository rates,
    ILogger<SetLocationPricingCommandHandler> logger)
    : ICommandHandler<SetLocationPricingCommand, Result<LocationPricingResponse>>
{
    public async Task<Result<LocationPricingResponse>> Handle(SetLocationPricingCommand command, CancellationToken ct)
    {
        Result<Location> allowed = await LocationPricingAccess.CheckAsync(
            command.IsAdmin, command.ActingUserId, command.LocationId, locationRepository, links, ct);
        if (allowed.IsFailure)
        {
            LogMessages.Refused(logger, allowed.Error == LocationPricingAccess.Forbidden ? "Forbidden" : "LocationNotFound",
                command.ActingUserId);
            return Result.Failure<LocationPricingResponse>(allowed.Error);
        }

        Location location = allowed.Value;

        GridTariff? tariff = null;
        if (command.GridTariffId is { } tariffId)
        {
            tariff = await rates.GetGridTariffByIdAsync(tariffId, ct);
            if (tariff is null)
            {
                LogMessages.Refused(logger, "TariffNotFound", command.ActingUserId);
                return Result.Failure<LocationPricingResponse>(
                    Error.NotFound("Pricing.TariffNotFound", "Grid tariff not found"));
            }
        }

        // Changing these recalculates every past hour of the location, as the Norgespris agreement flag does.
        // An omitted flag keeps its value, so a call that only sets the tariff and markup changes nothing else.
        location.SetPricing(
            command.GridTariffId,
            command.SupplierMarkupPerKwh,
            command.ElectricityTaxExempt ?? location.ElectricityTaxExempt,
            command.VatExempt ?? location.VatExempt,
            command.IsHolidayHome ?? location.IsHolidayHome);
        location.SetSupplierMonthlyFee(command.SupplierMonthlyFee ?? location.SupplierMonthlyFee);
        await locationRepository.SaveChangesAsync(ct);

        LogMessages.LocationPricingChanged(
            logger,
            location.Id,
            location.GridTariffId,
            location.SupplierMarkupPerKwh,
            location.SupplierMonthlyFee,
            command.ActingUserId);
        LogMessages.LocationPricingFlagsChanged(
            logger, location.Id, location.ElectricityTaxExempt, location.VatExempt, location.IsHolidayHome,
            command.ActingUserId);

        return Result.Success(PricingMapper.ToLocationPricingResponse(location, tariff?.Name));
    }
}

public class ListLocationPricingQueryHandler(
    ILocationRepository<Location> locationRepository,
    IPriceRateRepository rates,
    ILogger<ListLocationPricingQueryHandler> logger)
    : IQueryHandler<ListLocationPricingQuery, Result<IReadOnlyList<LocationPricingResponse>>>
{
    public async Task<Result<IReadOnlyList<LocationPricingResponse>>> Handle(
        ListLocationPricingQuery query, CancellationToken ct)
    {
        IReadOnlyList<Location> locations = await locationRepository.GetAllWithKeyAsync(ct);
        IReadOnlyList<GridTariff> tariffs = await rates.GetGridTariffsAsync(ct);
        var names = tariffs.ToDictionary(t => t.Id, t => t.Name);

        var responses = locations
            .OrderBy(l => l.Name)
            .Select(l => PricingMapper.ToLocationPricingResponse(
                l, l.GridTariffId is { } id ? names.GetValueOrDefault(id) : null))
            .ToList();
        LogMessages.Listed(logger, "location pricing", query.ActingUserId, responses.Count);

        return Result.Success<IReadOnlyList<LocationPricingResponse>>(responses);
    }
}

public class GetLocationPricingQueryHandler(
    ILocationRepository<Location> locationRepository,
    IUserLocationRepository<UserLocation> links,
    IPriceRateRepository rates)
    : IQueryHandler<GetLocationPricingQuery, Result<LocationPricingResponse>>
{
    public async Task<Result<LocationPricingResponse>> Handle(GetLocationPricingQuery query, CancellationToken ct)
    {
        Result<Location> allowed = await LocationPricingAccess.CheckAsync(
            query.IsAdmin, query.ActingUserId, query.LocationId, locationRepository, links, ct);
        if (allowed.IsFailure)
        {
            return Result.Failure<LocationPricingResponse>(allowed.Error);
        }

        Location location = allowed.Value;
        GridTariff? tariff = location.GridTariffId is { } id ? await rates.GetGridTariffByIdAsync(id, ct) : null;
        return Result.Success(PricingMapper.ToLocationPricingResponse(location, tariff?.Name));
    }
}
