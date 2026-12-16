using Application.Common.Interfaces.Repositories;
using Application.CQRS;
using Domain.Common;
using Domain.Common.Entities;
using Features.Locations.Commands;
using Features.Locations.Logging;
using Microsoft.Extensions.Logging;

namespace Features.Locations.Handlers;

/// <summary>
/// Removes a viewer's link (spec 025, FR-014). An owner's link is refused: owners change through an Admin.
/// </summary>
public class RemoveViewerCommandHandler(
    ILocationRepository<Location> locations,
    IUserLocationRepository<UserLocation> links,
    ILogger<RemoveViewerCommandHandler> logger)
    : ICommandHandler<RemoveViewerCommand, Result<ViewerRemoved>>
{
    public async Task<Result<ViewerRemoved>> Handle(RemoveViewerCommand command, CancellationToken ct)
    {
        if (await LocationMemberAccess.CheckAsync(
                command.IsAdmin, command.ActingUserId, command.LocationId, locations, links, ct) is { } denied)
        {
            return Result.Failure<ViewerRemoved>(denied);
        }

        UserLocation? link = (await links.FindAsync(
            ul => ul.UserId == command.UserId && ul.LocationId == command.LocationId, ct)).FirstOrDefault();
        if (link is null)
        {
            return Result.Failure<ViewerRemoved>(LocationMemberAccess.MemberNotFound);
        }

        if (link.Role == LocationRole.Owner)
        {
            return Result.Failure<ViewerRemoved>(LocationMemberAccess.OwnerLinkAdminOnly);
        }

        // GenericEfRepository.Delete saves immediately.
        links.Delete(link);

        LogMessages.ViewerRemoved(logger, command.LocationId, command.UserId, command.ActingUserId);
        return Result.Success(new ViewerRemoved(command.LocationId, command.UserId));
    }
}
