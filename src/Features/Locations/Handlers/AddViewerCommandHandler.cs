using Application.Common.Interfaces.Repositories;
using Application.CQRS;
using Domain.Common;
using Domain.Common.Entities;
using Features.Locations.Commands;
using Features.Locations.Logging;
using Features.Locations.Mappers;
using Microsoft.Extensions.Logging;

namespace Features.Locations.Handlers;

/// <summary>
/// Adds an existing, active account as viewer (spec 025, FR-014). An e-mail address without an active account gives
/// 404; an account already linked, as owner or viewer, gives 409. The e-mail address is never logged.
/// </summary>
public class AddViewerCommandHandler(
    ILocationRepository<Location> locations,
    IUserLocationRepository<UserLocation> links,
    IUserRepository<User> users,
    ILogger<AddViewerCommandHandler> logger)
    : ICommandHandler<AddViewerCommand, Result<LocationMemberResponse>>
{
    public async Task<Result<LocationMemberResponse>> Handle(AddViewerCommand command, CancellationToken ct)
    {
        if (await LocationMemberAccess.CheckAsync(
                command.IsAdmin, command.ActingUserId, command.LocationId, locations, links, ct) is { } denied)
        {
            return Result.Failure<LocationMemberResponse>(denied);
        }

        // Stored e-mail addresses are trimmed and lower case (EmailAddress).
        string email = command.Email.Trim().ToLowerInvariant();
        User? user = (await users.FindAsync(u => u.Email.Value == email && u.IsActive, ct)).FirstOrDefault();
        if (user is null)
        {
            return Result.Failure<LocationMemberResponse>(LocationMemberAccess.UserNotFound);
        }

        if (await links.ExistsAsync(ul => ul.UserId == user.Id && ul.LocationId == command.LocationId, ct))
        {
            return Result.Failure<LocationMemberResponse>(LocationMemberAccess.AlreadyLinked);
        }

        links.Insert(new UserLocation(user.Id, command.LocationId, LocationRole.Viewer));
        await links.SaveChangesAsync(ct);

        LogMessages.ViewerAdded(logger, command.LocationId, user.Id, command.ActingUserId);
        return Result.Success(LocationMapper.ToMember(user, LocationRole.Viewer));
    }
}
