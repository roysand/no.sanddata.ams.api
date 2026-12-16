using Application.CQRS;
using Domain.Common;
using Features.Locations.Commands;

namespace Features.Locations.Queries;

/// <summary>Everyone linked to the location, owners first, for an owner of it or an Admin (spec 025).</summary>
public record GetLocationMembersQuery(Guid LocationId, Guid ActingUserId, bool IsAdmin)
    : IQuery<Result<IReadOnlyList<LocationMemberResponse>>>;
