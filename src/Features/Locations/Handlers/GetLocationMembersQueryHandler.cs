using Application.Common.Interfaces.Repositories;
using Application.CQRS;
using Domain.Common;
using Domain.Common.Entities;
using Features.Locations.Commands;
using Features.Locations.Mappers;
using Features.Locations.Queries;

namespace Features.Locations.Handlers;

public class GetLocationMembersQueryHandler(
    ILocationRepository<Location> locations,
    IUserLocationRepository<UserLocation> links)
    : IQueryHandler<GetLocationMembersQuery, Result<IReadOnlyList<LocationMemberResponse>>>
{
    public async Task<Result<IReadOnlyList<LocationMemberResponse>>> Handle(
        GetLocationMembersQuery query, CancellationToken ct)
    {
        if (await LocationMemberAccess.CheckAsync(
                query.IsAdmin, query.ActingUserId, query.LocationId, locations, links, ct) is { } denied)
        {
            return Result.Failure<IReadOnlyList<LocationMemberResponse>>(denied);
        }

        IReadOnlyList<LocationUserInfo> members = await links.GetForLocationsAsync([query.LocationId], ct);
        return Result.Success<IReadOnlyList<LocationMemberResponse>>(members
            .OrderBy(m => m.Role)
            .ThenBy(m => m.FirstName)
            .ThenBy(m => m.LastName)
            .Select(LocationMapper.ToMember)
            .ToList());
    }
}
