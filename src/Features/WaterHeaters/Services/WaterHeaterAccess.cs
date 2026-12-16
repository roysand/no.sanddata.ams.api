using Application.Common.Interfaces.Repositories;
using Application.WaterHeaters;
using Domain.Common;
using Domain.Common.Entities;

namespace Features.WaterHeaters.Services;

/// <summary>
/// Who may set up a location's water heater (spec 025, research R2): an Admin, or an owner of the location. The
/// endpoint has already checked the PowerUser or Admin role. A viewer gets <see cref="WaterHeaterErrors.Forbidden"/>
/// (they can see the location, so it reveals nothing); anyone else, and a location that doesn't exist, get the same
/// "not found".
/// </summary>
public static class WaterHeaterAccess
{
    public static readonly Error LocationNotFound = Error.NotFound("Location.NotFound", "Location not found");

    /// <returns>Null when the caller may change the location's heater, otherwise the error to answer with.</returns>
    public static async Task<Error?> CheckAsync(
        bool isAdmin,
        Guid userId,
        Guid locationId,
        ILocationRepository<Location> locations,
        IUserLocationRepository<UserLocation> links,
        CancellationToken ct)
    {
        if (isAdmin)
        {
            return await locations.GetByIdAsync(locationId, ct) is null ? LocationNotFound : null;
        }

        if (await links.IsOwnerAsync(userId, locationId, ct))
        {
            return null;
        }

        return await locations.IsUserAssociatedAsync(userId, locationId, ct)
            ? WaterHeaterErrors.Forbidden
            : LocationNotFound;
    }
}
