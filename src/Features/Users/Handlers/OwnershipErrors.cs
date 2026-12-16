using Domain.Common;

namespace Features.Users.Handlers;

/// <summary>Spec 025, FR-007: only a PowerUser or an Admin may own a location.</summary>
internal static class OwnershipErrors
{
    public static readonly Error OwnsLocations = Error.Conflict(
        "User.OwnsLocations",
        "The account owns one or more locations. Make another user owner, or change the links to viewer, first.");

    public static readonly Error NotPowerUser = Error.Conflict(
        "User.NotPowerUser", "Only a PowerUser or an Admin can own a location. Make the account a PowerUser first.");
}
