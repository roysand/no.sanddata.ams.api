using Application.CQRS;
using Domain.Common;

namespace Features.Meters.Commands;

/// <summary>
/// Turns a meter off or on (spec 025, FR-009), for an owner of its location or an Admin. An inactive meter's readings
/// are refused; its history is kept.
/// </summary>
public record SetMeterActiveCommand(Guid MeterId, Guid UserId, bool IsAdmin, bool IsActive)
    : ICommand<Result<MeterResponse>>;
