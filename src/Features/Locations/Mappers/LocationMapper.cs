using Application.Common.Interfaces.Repositories;
using Domain.Common;
using Domain.Common.Entities;
using Features.Locations.Commands;
using Features.Locations.Endpoints;
using Features.Locations.Queries;
using Features.Meters.Mappers;

namespace Features.Locations.Mappers;

public static class LocationMapper
{
    /// <summary>A location's member as the members list shows it (spec 025): role in lower case.</summary>
    public static LocationMemberResponse ToMember(LocationUserInfo member) =>
        new(member.UserId, member.FirstName, member.LastName, member.Email, RoleText(member.Role));

    public static LocationMemberResponse ToMember(User user, LocationRole role) =>
        new(user.Id, user.FirstName, user.LastName, user.Email.Value, RoleText(role));

    private static string RoleText(LocationRole role) => role == LocationRole.Owner ? "owner" : "viewer";

    public const string StatusActive = "Active";
    public const string StatusExpired = "Expired";
    public const string StatusDeactivated = "Deactivated";

    public static LocationSummaryResponse ToResponse(
        Location location, LocationRole role, bool hasWaterHeater, bool hasEvCharger) =>
        new(location.Id, location.Name, location.Address, location.Zone, location.SerialNumber,
            location.HasNorgesPriceAgreement, location.IsActive, role.ToString(),
            location.Meters.Select(MeterMapper.ToResponse).ToList(), hasWaterHeater, hasEvCharger,
            location.IncludeEvChargerInTotals);

    public static UpdateLocationCommand ToCommand(Guid actingUserId, UpdateLocationRequest request) =>
        new(actingUserId, request.Id, request.Name.Trim(), request.Address.Trim(), request.SerialNumber.Trim(), request.Zone,
            request.HasNorgesPriceAgreement, request.IsActive);

    /// <summary>An owner's edit: name, address and the active flag only. The validator has already required the flag.</summary>
    public static UpdateOwnLocationCommand ToCommand(Guid actingUserId, UpdateOwnLocationRequest request) =>
        new(actingUserId, request.Id, request.Name.Trim(), request.Address.Trim(), request.IsActive!.Value,
            request.Zone, request.HasNorgesPriceAgreement);

    public static CreateLocationCommand ToCommand(Guid actingUserId, CreateLocationRequest request) =>
        new(actingUserId, request.Name.Trim(), request.Address.Trim(), request.SerialNumber.Trim(), request.Zone,
            request.HasNorgesPriceAgreement, request.IsActive);

    /// <summary>A user creating their own location: the same command, plus the link to the caller.</summary>
    public static CreateLocationCommand ToOwnCommand(Guid userId, CreateLocationRequest request) =>
        ToCommand(userId, request) with { LinkToUserId = userId };

    public static AdminLocationResponse ToAdminResponse(
        Location location, DateTime now, IEnumerable<LocationUserInfo>? users = null) =>
        new(location.Id, location.Name, location.Address, location.SerialNumber, location.Zone, location.IsActive,
            location.HasNorgesPriceAgreement, ToKeyInfo(location.ApiKey, now),
            location.Meters.Select(MeterMapper.ToResponse).ToList(),
            (users ?? []).Select(ToUserResponse).ToList());

    public static LocationUserResponse ToUserResponse(LocationUserInfo user) =>
        new(user.UserId, user.Email, user.FirstName, user.LastName, user.Role.ToString());

    public static ApiKeyInfoResponse ToKeyInfo(ApiKey apiKey, DateTime now) =>
        new(apiKey.Description, apiKey.KeyHint, apiKey.IsActive, apiKey.ExpiresAt, KeyStatus(apiKey, now));

    /// <summary>Deactivated wins over Expired: an admin switched it off on purpose.</summary>
    public static string KeyStatus(ApiKey apiKey, DateTime now) =>
        !apiKey.IsActive ? StatusDeactivated : apiKey.ExpiresAt <= now ? StatusExpired : StatusActive;
}
