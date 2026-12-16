using Application.CQRS;
using Domain.Common;

namespace Features.Locations.Commands;

/// <summary>
/// An owner (or an Admin) gives an existing account read access to the location, found by its e-mail address
/// (spec 025, FR-014). <see cref="ToString"/> leaves the e-mail address out, so it never reaches a log.
/// </summary>
public record AddViewerCommand(Guid LocationId, string Email, Guid ActingUserId, bool IsAdmin)
    : ICommand<Result<LocationMemberResponse>>
{
    public override string ToString() => $"AddViewerCommand(LocationId={LocationId})";
}

/// <summary>An owner (or an Admin) takes a viewer's access away. Owner links are changed by an Admin only.</summary>
public record RemoveViewerCommand(Guid LocationId, Guid UserId, Guid ActingUserId, bool IsAdmin)
    : ICommand<Result<ViewerRemoved>>;

public record ViewerRemoved(Guid LocationId, Guid UserId);

/// <summary>Someone linked to a location. <paramref name="Role"/> is "owner" or "viewer".</summary>
public record LocationMemberResponse(Guid UserId, string FirstName, string LastName, string Email, string Role);
