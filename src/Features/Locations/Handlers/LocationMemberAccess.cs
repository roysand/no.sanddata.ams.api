using Application.Common.Interfaces.Repositories;
using Domain.Common;
using Domain.Common.Entities;

namespace Features.Locations.Handlers;

/// <summary>
/// Who may manage a location's viewers (spec 025, research R8): an Admin, or an owner of the location. A viewer gets
/// 403 (they can see the location, so it reveals nothing); anyone else, and a location that doesn't exist, 404.
/// </summary>
internal static class LocationMemberAccess
{
    public static readonly Error LocationNotFound = Error.NotFound("Location.NotFound", "Location not found");

    public static readonly Error Forbidden = Error.Failure(
        "Location.Forbidden", "Only an owner of the location or an Admin may manage who sees it");

    public static readonly Error OwnerLinkAdminOnly = Error.Failure(
        "Location.OwnerLinkAdminOnly", "Owners are added and removed by an Admin");

    public static readonly Error AlreadyLinked = Error.Conflict(
        "Location.AlreadyLinked", "That account already has access to this location");

    public static readonly Error MemberNotFound = Error.NotFound(
        "Location.MemberNotFound", "That account has no access to this location");

    public static readonly Error UserNotFound = Error.NotFound(
        "User.NotFound", "No active account has that e-mail address");

    /// <returns>Null when the caller may manage the location's viewers, otherwise the error to answer with.</returns>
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

        return await locations.IsUserAssociatedAsync(userId, locationId, ct) ? Forbidden : LocationNotFound;
    }

    public static int StatusOf(Error error) => error.Code switch
    {
        "Location.Forbidden" or "Location.OwnerLinkAdminOnly" => 403,
        _ => error.Type switch
        {
            ErrorType.NotFound => 404,
            ErrorType.Conflict => 409,
            _ => 400
        }
    };
}
