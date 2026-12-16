using Application.Common.Interfaces.Repositories;
using Domain.Common.Entities;

namespace Features.Users.Handlers;

/// <summary>
/// Reads a user's roles from the role tables, not from the token, so a change made a moment ago counts (spec 025:
/// an owner must be a PowerUser or an Admin).
/// </summary>
internal static class RoleCheck
{
    public static async Task<bool> HoldsAnyAsync(
        Guid userId,
        IRoleRepository<Role> roles,
        IUserRoleRepository<UserRole> userRoles,
        CancellationToken ct,
        params string[] roleNames)
    {
        var roleIds = (await roles.FindAsync(r => roleNames.Contains(r.Name), ct))
            .Where(r => r is not null)
            .Select(r => r!.Id)
            .ToList();
        return roleIds.Count > 0
               && await userRoles.ExistsAsync(ur => ur.UserId == userId && roleIds.Contains(ur.RoleId), ct);
    }
}
