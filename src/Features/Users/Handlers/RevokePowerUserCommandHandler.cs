using Application.Common.Interfaces.Repositories;
using Application.CQRS;
using Domain.Common;
using Domain.Common.Entities;
using Features.Users.Commands;
using Features.Users.Logging;
using Microsoft.Extensions.Logging;

namespace Features.Users.Handlers;

/// <summary>
/// Removes the PowerUser role (spec 025). Idempotent. Refused while the account owns a location and isn't an Admin:
/// only a PowerUser or an Admin may own one (FR-007).
/// </summary>
public class RevokePowerUserCommandHandler(
    IUserRepository<User> userRepository,
    IRoleRepository<Role> roleRepository,
    IUserRoleRepository<UserRole> userRoleRepository,
    IUserLocationRepository<UserLocation> userLocationRepository,
    ILogger<RevokePowerUserCommandHandler> logger)
    : ICommandHandler<RevokePowerUserCommand, Result<AdminRoleChangeResponse>>
{
    public async Task<Result<AdminRoleChangeResponse>> Handle(RevokePowerUserCommand command, CancellationToken ct)
    {
        if (!await userRepository.ExistsAsync(u => u.Id == command.UserId, ct))
        {
            return Result.Failure<AdminRoleChangeResponse>(
                Error.NotFound("User.NotFound", $"User with ID {command.UserId} was not found"));
        }

        Role? powerUserRole =
            (await roleRepository.FindAsync(r => r.Name == RoleNames.PowerUser, ct)).FirstOrDefault();
        UserRole? held = powerUserRole is null
            ? null
            : (await userRoleRepository.FindAsync(
                ur => ur.UserId == command.UserId && ur.RoleId == powerUserRole.Id, ct)).FirstOrDefault();
        if (held is null)
        {
            return Result.Success(new AdminRoleChangeResponse(false));
        }

        if (await userLocationRepository.OwnsAnyLocationAsync(command.UserId, ct)
            && !await RoleCheck.HoldsAnyAsync(command.UserId, roleRepository, userRoleRepository, ct, RoleNames.Admin))
        {
            LogMessages.RoleChangeRefused(logger, command.UserId, command.Caller.Id, "OwnsLocations");
            return Result.Failure<AdminRoleChangeResponse>(OwnershipErrors.OwnsLocations);
        }

        userRoleRepository.Delete(held);
        await userRoleRepository.SaveChangesAsync(ct);

        LogMessages.PowerUserRevoked(logger, command.UserId, command.Caller.Id);
        return Result.Success(new AdminRoleChangeResponse(true));
    }
}
