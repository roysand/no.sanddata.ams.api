using Application.CQRS;
using Domain.Common;

namespace Features.Users.Commands;

/// <summary>Spec 025: an Admin makes an account a PowerUser. Answered like the Admin grant.</summary>
public record GrantPowerUserCommand(Guid UserId, Caller Caller) : ICommand<Result<AdminRoleChangeResponse>>;

/// <summary>Spec 025: an Admin makes a PowerUser a plain User again, unless they own a location.</summary>
public record RevokePowerUserCommand(Guid UserId, Caller Caller) : ICommand<Result<AdminRoleChangeResponse>>;
