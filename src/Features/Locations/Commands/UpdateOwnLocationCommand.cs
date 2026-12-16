using Application.CQRS;
using Domain.Common;
using Features.Locations.Queries;

namespace Features.Locations.Commands;

/// <summary>
/// An owner editing their own location. Deliberately has no serial number or key member: those stay
/// administrator-only, and they cannot be sent through this command at all. Zone and the Norgespris agreement are
/// the owner's since spec 025; null keeps them.
/// </summary>
public record UpdateOwnLocationCommand(
    Guid ActingUserId,
    Guid LocationId,
    string Name,
    string Address,
    bool IsActive,
    string? Zone = null,
    bool? HasNorgesPriceAgreement = null) : ICommand<Result<LocationSummaryResponse>>;
