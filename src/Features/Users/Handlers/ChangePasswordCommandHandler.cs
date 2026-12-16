using Application.Common.Interfaces.Repositories;
using Application.CQRS;
using Domain.Common;
using Domain.Common.Entities;
using Features.Users.Commands;
using Features.Users.Logging;
using Infrastructure.Authentication;
using Microsoft.Extensions.Logging;

namespace Features.Users.Handlers;

public class ChangePasswordCommandHandler : ICommandHandler<ChangePasswordCommand, Result<ChangePasswordResponse>>
{
    private readonly IUserRepository<User> _userRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IRoleRepository<Role> _roles;
    private readonly IUserRoleRepository<UserRole> _userRoles;
    private readonly IRefreshTokenRepository _refreshTokens;
    private readonly TimeProvider _time;
    private readonly ILogger<ChangePasswordCommandHandler> _logger;

    public ChangePasswordCommandHandler(
        IUserRepository<User> userRepository,
        IPasswordHasher passwordHasher,
        IRoleRepository<Role> roles,
        IUserRoleRepository<UserRole> userRoles,
        IRefreshTokenRepository refreshTokens,
        TimeProvider time,
        ILogger<ChangePasswordCommandHandler> logger)
    {
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _roles = roles;
        _userRoles = userRoles;
        _refreshTokens = refreshTokens;
        _time = time;
        _logger = logger;
    }

    public async Task<Result<ChangePasswordResponse>> Handle(ChangePasswordCommand command, CancellationToken cancellationToken)
    {
        User? user = (await _userRepository.FindAsync(u => u.Id == command.Id, cancellationToken)).FirstOrDefault();

        // A non-Admin changing another account's password gets the same answer as for a missing account.
        if (user is not null && !command.Caller.IsAdmin && command.Caller.Id != command.Id)
        {
            LogMessages.UserAccessDenied(_logger, command.Id, command.Caller.Id);
            user = null;
        }

        if (user is null)
        {
            return Result.Failure<ChangePasswordResponse>(
                Error.NotFound("User.NotFound", $"User with ID {command.Id} was not found"));
        }

        if (!user.IsActive)
        {
            return Result.Failure<ChangePasswordResponse>(
                Error.Validation("User.Inactive", "User account is inactive"));
        }

        // Changing your own password requires the current one; an Admin resetting another account's does not
        // (they cannot know it).
        if (command.Caller.Id == command.Id)
        {
            if (string.IsNullOrEmpty(command.CurrentPassword))
            {
                return Result.Failure<ChangePasswordResponse>(
                    Error.Validation("User.CurrentPasswordRequired", "Current password is required"));
            }

            if (!_passwordHasher.VerifyPassword(command.CurrentPassword, user.PasswordHash))
            {
                return Result.Failure<ChangePasswordResponse>(
                    Error.Validation("User.InvalidPassword", "Current password is incorrect"));
            }
        }

        bool resetByAdmin = command.Caller.Id != command.Id;

        // Spec 025: an Admin's password is changed only by that Admin.
        if (resetByAdmin && await RoleCheck.HoldsAnyAsync(
                user.Id, _roles, _userRoles, cancellationToken, RoleNames.Admin))
        {
            LogMessages.RoleChangeRefused(_logger, user.Id, command.Caller.Id, "AdminPasswordReset");
            return Result.Failure<ChangePasswordResponse>(Error.Failure(
                "User.AdminPasswordReset", "An Admin's password can only be changed by that Admin"));
        }

        // Hash the new password using BCrypt
        user.PasswordHash = _passwordHasher.HashPassword(command.NewPassword);

        if (resetByAdmin)
        {
            // Spec 025: the user must choose a new password at once, and every session they had ends now.
            user.RequirePasswordChange(_time.GetUtcNow().UtcDateTime);
            await _refreshTokens.RevokeAllUserTokensAsync(user.Id, cancellationToken);
        }
        else
        {
            user.PasswordChangedByUser();
        }

        _userRepository.Update(user);
        await _userRepository.SaveChangesAsync(cancellationToken);

        if (resetByAdmin)
        {
            LogMessages.PasswordResetByAdmin(_logger, user.Id, command.Caller.Id);
        }

        return Result.Success(new ChangePasswordResponse(true));
    }
}
