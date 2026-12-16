using Application.Common.Interfaces.Repositories;
using Application.CQRS;
using Domain.Common;
using Domain.Common.Entities;
using Features.Users.Commands;
using Features.Users.Logging;
using Microsoft.Extensions.Logging;

namespace Features.Users.Handlers;

/// <summary>Adds the PowerUser role on top of User (spec 025, research R1). Idempotent.</summary>
public class GrantPowerUserCommandHandler(
    IUserRepository<User> userRepository,
    IRoleRepository<Role> roleRepository,
    IUserRoleRepository<UserRole> userRoleRepository,
    ILogger<GrantPowerUserCommandHandler> logger)
    : ICommandHandler<GrantPowerUserCommand, Result<AdminRoleChangeResponse>>
{
    public async Task<Result<AdminRoleChangeResponse>> Handle(GrantPowerUserCommand command, CancellationToken ct)
    {
        if (!await userRepository.ExistsAsync(u => u.Id == command.UserId, ct))
        {
            return Result.Failure<AdminRoleChangeResponse>(
                Error.NotFound("User.NotFound", $"User with ID {command.UserId} was not found"));
        }

        Role? powerUserRole =
            (await roleRepository.FindAsync(r => r.Name == RoleNames.PowerUser, ct)).FirstOrDefault();
        if (powerUserRole is null)
        {
            return Result.Failure<AdminRoleChangeResponse>(Error.Problem(
                "Role.PowerUserRoleMissing", "The PowerUser role does not exist; has the database migration been applied?"));
        }

        if (await userRoleRepository.ExistsAsync(
                ur => ur.UserId == command.UserId && ur.RoleId == powerUserRole.Id, ct))
        {
            return Result.Success(new AdminRoleChangeResponse(false));
        }

        userRoleRepository.Insert(new UserRole(command.UserId, powerUserRole.Id, DateTime.UtcNow));
        await userRoleRepository.SaveChangesAsync(ct);

        LogMessages.PowerUserGranted(logger, command.UserId, command.Caller.Id);
        return Result.Success(new AdminRoleChangeResponse(true));
    }
}
