namespace Domain.Common;

public static class RoleNames
{
    public const string Admin = "Admin";
    public const string User = "User";

    /// <summary>Creates and sets up own locations (spec 025). Held on top of User; Admin may do all it does.</summary>
    public const string PowerUser = "PowerUser";
}
