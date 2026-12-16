using System.Diagnostics.CodeAnalysis;
using Domain.Common.ValueObjects;

namespace Domain.Common.Entities;

public class User : Entity
{
    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    public required string PasswordHash { get; set; }
    public required EmailAddress Email { get; set; }
    public bool IsActive { get; set; }

    /// <summary>
    /// The password came from an Admin (a new account or a reset), so the user must choose their own before anything
    /// else (spec 025).
    /// </summary>
    public bool MustChangePassword { get; private set; }

    /// <summary>Access tokens issued before this moment (whole seconds, UTC) are refused: set by an Admin reset.</summary>
    public DateTime? SessionsRevokedAt { get; private set; }
    private readonly List<Role> _roles = new();
    public IReadOnlyCollection<Role> Roles => _roles.AsReadOnly();
    private readonly List<Location> _locations = new();
    public IReadOnlyCollection<Location> Locations => _locations.AsReadOnly();
    private readonly List<RefreshToken> _refreshTokens = new();
    public IReadOnlyCollection<RefreshToken> RefreshTokens => _refreshTokens.AsReadOnly();

    // Parameterless constructor for EF Core
    public User() { }

    /// <summary>The first password was chosen by the Admin who created the account.</summary>
    public void MarkCreatedByAdmin() => MustChangePassword = true;

    /// <summary>
    /// An Admin set the password: the user must change it, and every session they had ends. The refresh tokens are
    /// revoked by the caller, since they are not loaded with the user.
    /// </summary>
    public void RequirePasswordChange(DateTime nowUtc)
    {
        MustChangePassword = true;
        SessionsRevokedAt = new DateTime(nowUtc.Ticks - nowUtc.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
    }

    public void PasswordChangedByUser() => MustChangePassword = false;

    [SetsRequiredMembers]
    public User(Guid id, string firstName, string lastName, string passwordHash, EmailAddress email, bool isActive)
        : base(id)
    {
        FirstName = firstName;
        LastName = lastName;
        PasswordHash = passwordHash;
        Email = email;
        IsActive = isActive;
    }
}
