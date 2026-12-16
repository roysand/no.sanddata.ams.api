# Authentication & Authorization Guide

This guide explains how to use the authentication and authorization system in the AMS API project.

## Overview

The API supports two authentication methods:
1. **JWT Bearer Token** - For user authentication with role-based authorization
2. **API Key** - For external system integration

## Authentication Methods

### 1. JWT Bearer Token Authentication

Used for user login and role-based access control.

#### Login Endpoint

**POST** `/api/auth/login`

**Request:**
```json
{
  "email": "user@example.com",
  "password": "password123"
}
```

**Response:**
```json
{
  "token": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
  "email": "user@example.com",
  "roles": ["Admin", "User"]
}
```

**Using the Token:**
```http
GET /api/users/profile
Authorization: Bearer eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...
```

### 2. API Key Authentication

Used for external systems and service-to-service communication.

**Using API Key:**
```http
GET /api/external/data
X-API-Key: your-api-key-here
```

## Securing Endpoints

### Open Endpoint (No Authentication)

```csharp
public class PublicEndpoint : Endpoint<MyRequest, MyResponse>
{
    public override void Configure()
    {
        Get("/api/public/data");
        AllowAnonymous();  // Anyone can access
    }
}
```

### JWT Authentication Required

```csharp
public class SecureEndpoint : Endpoint<MyRequest, MyResponse>
{
    public override void Configure()
    {
        Get("/api/users/profile");
        AuthSchemes(JwtBearerDefaults.AuthenticationScheme);  // Requires valid JWT
    }
}
```

### Role-Based Authorization

```csharp
public class AdminEndpoint : Endpoint<MyRequest, MyResponse>
{
    public override void Configure()
    {
        Delete("/api/users/{id}");
        AuthSchemes(JwtBearerDefaults.AuthenticationScheme);
        Roles("Admin");  // Only users with Admin role can access
    }
}
```

### Multiple Roles (Any of)

```csharp
public class ModeratorEndpoint : Endpoint<MyRequest, MyResponse>
{
    public override void Configure()
    {
        Put("/api/content/{id}");
        AuthSchemes(JwtBearerDefaults.AuthenticationScheme);
        Roles("Admin", "Moderator");  // Admin OR Moderator can access
    }
}
```

### API Key Authentication

```csharp
public class ExternalEndpoint : Endpoint<MyRequest, MyResponse>
{
    public override void Configure()
    {
        Post("/api/external/data");
        AuthSchemes("ApiKey");  // Requires valid API Key in X-API-Key header
    }
}
```

### Multiple Authentication Schemes (JWT OR API Key)

```csharp
public class FlexibleEndpoint : Endpoint<MyRequest, MyResponse>
{
    public override void Configure()
    {
        Get("/api/data");
        AuthSchemes(JwtBearerDefaults.AuthenticationScheme, "ApiKey");  // Either JWT or API Key
    }
}
```

## Accessing User Information in Endpoints

### Get Current User Information

```csharp
public class MyEndpoint : Endpoint<MyRequest, MyResponse>
{
    public override async Task HandleAsync(MyRequest req, CancellationToken ct)
    {
        // Get user ID
        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        
        // Get user email
        var userEmail = User.FindFirst(ClaimTypes.Email)?.Value;
        
        // Get user name
        var userName = User.FindFirst(ClaimTypes.Name)?.Value;
        
        // Get all user roles
        var userRoles = User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();
        
        // Check if user has specific role
        var isAdmin = User.IsInRole("Admin");
        
        // For API Key authentication
        var apiKey = User.FindFirst("ApiKey")?.Value;
        
        // Use the information...
    }
}
```

### Get User Information in Handlers

```csharp
public class MyHandler : IRequestHandler<MyRequest, Result<MyResponse>>
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    
    public MyHandler(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }
    
    public async Task<Result<MyResponse>> Handle(MyRequest request, CancellationToken cancellationToken)
    {
        var user = _httpContextAccessor.HttpContext?.User;
        var userId = user?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        
        // Use the information...
    }
}
```

## Roles and First Admin

The system has three roles, seeded by migrations: **User**, **PowerUser** (spec 025) and **Admin**. Roles add up:
every account holds `User`, and `PowerUser` and `Admin` are extra rows on top. A PowerUser sets up the locations they
own; an Admin can do everything. Admin does not imply PowerUser: an endpoint open to both lists both roles. Role names
are constants in `Domain.Common.RoleNames`.

### Who may do what

| Action | Not signed in | User | PowerUser | Admin |
|---|---|---|---|---|
| Sign in / refresh a token | allowed | allowed | allowed | allowed |
| View own account, change own name and password | 401 | allowed | allowed | allowed |
| Change an e-mail address | 401 | 400 `User.EmailAdminOnly` | 400 `User.EmailAdminOnly` | allowed |
| Same actions on **another** account | 401 | **404** (looks like a missing account) | **404** | allowed |
| List users, create user (choosing User or PowerUser), delete user | 401 | 403 | 403 | allowed |
| Grant / revoke Admin or PowerUser (`/api/users/{id}/roles/admin`, `/roles/power-user`) | 401 | 403 | 403 | allowed |
| Link / unlink a user and a location, set the role (`/api/users/{id}/locations/{locationId}`) | 401 | 403 | 403 | allowed |
| Read a location's data, usage, cost or a meter | 401 | only linked locations, as owner **or viewer** (else 404) | same | same, no bypass |
| Create a location (`POST /api/locations`, the caller becomes its owner) | 401 | 403 | allowed | allowed |
| Set up a location: name and address, zone and Norgespris, pricing, meters (add, comment, on/off), water heater, High Demand, EV charger flag, viewers | 401 | 403 | only an **owner** of it (a viewer gets 403, a stranger 404) | any location |

A user-location link has a role, **Owner** or **Viewer**. A link made without a role is an owner link. A location
always keeps at least one owner (409 `Location.LastOwner` when a change would remove the last one); it may have several.
An owner must be a PowerUser or an Admin: linking a plain User as owner gives 409 `User.NotPowerUser`, and taking
PowerUser (or Admin, without PowerUser) from someone who owns a location gives 409 `User.OwnsLocations`. Owners can
never change the serial number or the sensor key, and only an Admin changes owner links; an owner adds and removes
viewers by e-mail (`/api/locations/{id}/members`, `/viewers`).

A user-location link has a role, **Owner** or **Viewer**. A link made without a role is an owner link. A location
always keeps at least one owner (409 `Location.LastOwner` when a change would remove the last one); it may have several.
Owners can never change the serial number, price zone, Norgespris agreement or sensor key: those requests do not exist
for them, and only an Admin can edit them.

Other rules: a non-Admin cannot change their own `isActive`; changing your own password needs the current
password, while an Admin resetting another account does not; the **last active Admin** can never be demoted,
deactivated or deleted (409 `User.LastAdmin`).

### Admin password reset and the password-change gate (spec 025)

An account created by an Admin, and an account whose password an Admin sets (`PUT /api/users/{id}/password` without
`currentPassword`), has `MustChangePassword`. An Admin can't set another Admin's password (403
`User.AdminPasswordReset`). An Admin reset also ends the user's sessions at once: their refresh tokens are revoked,
and `SessionsRevokedAt` is set to the reset time.

- **Session check.** `SessionValidator` runs on every valid access token (`JwtBearerEvents.OnTokenValidated`). It
  reads the user's `MustChangePassword` and `SessionsRevokedAt` by primary key. A token whose `iat` is before
  `SessionsRevokedAt` gets 401 (log 1105 `SessionRevoked`). When a change is required it adds the claim
  `pwd_change_required`.
- **Gate.** `PasswordChangeGateMiddleware` (after `UseAuthorization`) lets a caller with that claim make only
  `GET /api/auth/me`, `POST /api/auth/refresh` and `PUT /api/users/{own id}/password`. Everything else gets 403
  `Auth.PasswordChangeRequired` (log 1104 with the route template, never the path).
- **Client.** Login, refresh and `/api/auth/me` answer `mustChangePassword`. Once the user changes their own password
  the flag is cleared and the same token works again; no new sign-in is needed.

### How roles reach the token

`FindAsync(predicate)` loads a user's `Roles` and `Locations` (EF `AutoInclude` in `UserConfiguration`) and the
token carries one `role` claim per role. `GetByIdAsync` uses `DbContext.Find`, which **ignores AutoInclude**, so
use `FindAsync(u => u.Id == id)` whenever roles are needed. Roles are read at login and at refresh: a role change
or deletion takes effect at the user's next sign-in or token refresh (tokens last up to 6 hours).

### Protecting an endpoint

```csharp
AuthSchemes(JwtBearerDefaults.AuthenticationScheme);
Roles(RoleNames.Admin);                       // admin-only: 401 without a token, 403 without the role
Roles(RoleNames.PowerUser, RoleNames.Admin);  // setting up a location: then the handler checks the caller owns it
// own-account endpoints: JWT only, then pass Caller.From(User) to the command/query and decide in the handler
```

### First Admin

On every start, `AdminBootstrapService` checks whether any user holds `Admin`. If none does, the account named by
`Bootstrap:OwnerEmail` (default `roy@sanddata.no`, in `appsettings.json`) is granted `Admin` (and `User`). Once any
Admin exists the setting does nothing, so it cannot be used to take over a running system.

If that account doesn't exist yet and `Bootstrap:OwnerPassword` is configured (a secret - `local.settings.json` or
the server's `.env`, never committed), the service creates it first, hashed the same way `POST /api/users` hashes a
password (BCrypt via `IPasswordHasher`), then grants it `Admin` and `User`. If `OwnerPassword` isn't set, the service
logs a warning (`AdminBootstrapOwnerMissing`) and does nothing, same as before this existed.

Log in, check `GET /api/auth/me` shows both roles, then create everyone else with `POST /api/users` and link them to
locations with `PUT /api/users/{id}/locations/{locationId}`.

### Creating the first owner account by hand (fallback)

Only needed if you'd rather not put `Bootstrap:OwnerPassword` in config for a given environment. Creating users
through the API requires an Admin, so the very first account is inserted once by hand instead. The migration must
already have run so the `Role` rows exist.

1. Generate the password hash with the same library and cost the API uses (BCrypt, work factor 12). Save as `hash.cs`
   and run it (needs the .NET 11 SDK; no project required):

   ```csharp
   #:package BCrypt.Net-Next@4.0.3

   Console.WriteLine(BCrypt.Net.BCrypt.HashPassword(args[0], 12));
   ```

   ```bash
   dotnet run hash.cs -- "your-chosen-password"
   # prints something like: $2a$12$56x0zWi2yW.2V5Fqygosde5s1Tkj4D9qiix3qCW4duLwWzaceh.qK
   ```

2. Insert the user (PostgreSQL), pasting the hash and using the same email as `Bootstrap:OwnerEmail`:

   ```sql
   INSERT INTO "User" ("Id", "FirstName", "LastName", "PasswordHash", "Email", "IsActive", "CreatedAt", "UpdatedAt")
   VALUES (gen_random_uuid(), 'Roy', 'Sand', '<hash from step 1>', 'roy@sanddata.no', true, now(), now());
   ```

   For the dev container: `docker exec -i <db-container> psql -U <user> -d <database>` and paste the statement.

3. Start (or restart) the API. It grants the owner `Admin` and `User` and logs it. Log in, check `GET /api/auth/me`
   shows both roles, then create everyone else with `POST /api/users` and link them to locations with
   `PUT /api/users/{id}/locations/{locationId}`.

## Configuration

### appsettings.json

```json
{
  "JwtSettings": {
    "SecretKey": "your-secret-key-must-be-at-least-32-characters-long",
    "Issuer": "AmsApi",
    "Audience": "AmsApiClients"
  }
}
```

### local.settings.json (Not in source control)

```json
{
  "JwtSettings": {
    "SecretKey": "your-production-secret-key-here"
  }
}
```

**IMPORTANT:** 
- The `SecretKey` must be at least 32 characters long
- Use different keys for development and production
- Never commit production secrets to source control
- Store production secrets in environment variables or Azure Key Vault

## Testing Authentication

### 1. Test Login Endpoint

```http
POST http://localhost:5231/api/auth/login
Content-Type: application/json

{
  "email": "admin@example.com",
  "password": "Admin123!"
}
```

### 2. Use Returned Token

```http
GET http://localhost:5231/api/users/profile
Authorization: Bearer eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...
```

### 3. Test API Key

```http
GET http://localhost:5231/api/external/data
X-API-Key: your-api-key-from-database
```

## Common Scenarios

### Scenario 1: Public API with Some Protected Endpoints

```csharp
// Public endpoint
public class GetProductsEndpoint : Endpoint<EmptyRequest, ProductsResponse>
{
    public override void Configure()
    {
        Get("/api/products");
        AllowAnonymous();
    }
}

// Protected endpoint
public class CreateProductEndpoint : Endpoint<CreateProductRequest, ProductResponse>
{
    public override void Configure()
    {
        Post("/api/products");
        AuthSchemes(JwtBearerDefaults.AuthenticationScheme);
        Roles("Admin", "ProductManager");
    }
}
```

### Scenario 2: External API Integration

```csharp
public class WebhookEndpoint : Endpoint<WebhookRequest, WebhookResponse>
{
    public override void Configure()
    {
        Post("/api/webhooks/external");
        AuthSchemes("ApiKey");  // External systems use API Key
    }
}
```

### Scenario 3: Flexible Authentication

```csharp
public class DataEndpoint : Endpoint<DataRequest, DataResponse>
{
    public override void Configure()
    {
        Get("/api/data");
        // Accept either JWT (for users) or API Key (for external systems)
        AuthSchemes(JwtBearerDefaults.AuthenticationScheme, "ApiKey");
    }
}
```

## Security Best Practices

### 1. Password Hashing

**TODO:** Implement password hashing in the Login handler:

```csharp
// Install: dotnet add package BCrypt.Net-Next

// When creating user
var passwordHash = BCrypt.Net.BCrypt.HashPassword(plainTextPassword);

// When verifying login
if (!BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
{
    return Result.Failure<LoginResponse>(
        Error.NotFound("Auth.InvalidCredentials", "Invalid email or password"));
}
```

### 2. Token Expiration

Tokens expire after 8 hours by default. Configure in [`JwtTokenService.cs`](Src/Infrastructure/Authentication/JwtTokenService.cs:1):

```csharp
expires: DateTime.UtcNow.AddHours(8)  // Adjust as needed
```

### 3. API Key Management

- Store API keys securely in the database
- Set expiration dates for API keys
- Implement API key rotation
- Monitor API key usage
- Revoke compromised keys immediately

### 4. HTTPS Only

Always use HTTPS in production:

```csharp
// In Program.cs
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}
app.UseHttpsRedirection();
```

## Troubleshooting

### 401 Unauthorized

**Causes:**
- Missing or invalid token
- Expired token
- Invalid API key
- Token signature validation failed

**Solutions:**
- Check if token is included in Authorization header
- Verify token hasn't expired
- Ensure SecretKey matches between token generation and validation
- For API Key: verify key exists in database and is active

### 403 Forbidden

**Causes:**
- User doesn't have required role
- User account is inactive

**Solutions:**
- Check user roles in database
- Verify role name matches exactly (case-sensitive)
- Ensure user.IsActive is true

### Token Validation Errors

**Common Issues:**
- SecretKey too short (must be ≥32 characters)
- Issuer/Audience mismatch
- Clock skew issues

**Solutions:**
- Use a strong, long secret key
- Ensure Issuer and Audience match in configuration and validation
- Set ClockSkew to TimeSpan.Zero for strict validation

## Example: Complete Feature with Authentication

```csharp
namespace Features.Users;

public static class GetUserProfile
{
    public record Request : IRequest<Result<Response>>;
    
    public record Response(string Email, string Name, string[] Roles);

    internal sealed class Handler : IRequestHandler<Request, Result<Response>>
    {
        private readonly IUserEfRepository<User> _userRepository;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public Handler(
            IUserEfRepository<User> userRepository,
            IHttpContextAccessor httpContextAccessor)
        {
            _userRepository = userRepository;
            _httpContextAccessor = httpContextAccessor;
        }

        public async Task<Result<Response>> Handle(Request request, CancellationToken cancellationToken)
        {
            var userId = _httpContextAccessor.HttpContext?.User
                .FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (string.IsNullOrEmpty(userId) || !Guid.TryParse(userId, out var userGuid))
            {
                return Result.Failure<Response>(
                    Error.NotFound("User.NotFound", "User not found"));
            }

            var user = await _userRepository.GetAsync(userGuid, cancellationToken);
            if (user == null)
            {
                return Result.Failure<Response>(
                    Error.NotFound("User.NotFound", "User not found"));
            }

            var roles = user.Roles.Select(r => r.Name).ToArray();
            return Result.Success(new Response(
                user.Email.Value,
                $"{user.FirstName} {user.LastName}",
                roles));
        }
    }
}

public class GetUserProfileEndpoint : Endpoint<GetUserProfile.Request, GetUserProfile.Response>
{
    private readonly ISender _sender;

    public GetUserProfileEndpoint(ISender sender) => _sender = sender;

    public override void Configure()
    {
        Get("/api/users/profile");
        AuthSchemes(JwtBearerDefaults.AuthenticationScheme);  // Requires JWT
        Summary(s =>
        {
            s.Summary = "Get current user profile";
            s.Description = "Returns the profile of the authenticated user";
        });
    }

    public override async Task<GetUserProfile.Response> HandleAsync(
        GetUserProfile.Request req,
        CancellationToken ct)
    {
        var result = await _sender.Send(req, ct);

        if (!result.IsSuccess)
        {
            AddError(result.Error.Code, result.Error.Description);
            ThrowIfAnyErrors();
        }

        return result.Value;
    }
}
```

## API Testing with Authentication

### Using curl

```bash
# Login
curl -X POST http://localhost:5231/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"user@example.com","password":"password123"}'

# Use token
TOKEN="eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9..."
curl -X GET http://localhost:5231/api/users/profile \
  -H "Authorization: Bearer $TOKEN"

# Use API Key
curl -X GET http://localhost:5231/api/external/data \
  -H "X-API-Key: your-api-key"
```

### Using Postman

1. **Login:**
   - Method: POST
   - URL: `http://localhost:5231/api/auth/login`
   - Body (JSON):
     ```json
     {
       "email": "user@example.com",
       "password": "password123"
     }
     ```

2. **Use Token:**
   - Copy the `token` from login response
   - In subsequent requests:
     - Go to Authorization tab
     - Type: Bearer Token
     - Token: paste the token

3. **Use API Key:**
   - Go to Headers tab
   - Add header: `X-API-Key` with your API key value

### Using api.http (VS Code REST Client)

```http
### Login
POST http://localhost:5231/api/auth/login
Content-Type: application/json

{
  "email": "user@example.com",
  "password": "password123"
}

### Save token from response, then use it
@token = eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...

### Get Profile (JWT)
GET http://localhost:5231/api/users/profile
Authorization: Bearer {{token}}

### External API (API Key)
GET http://localhost:5231/api/external/data
X-API-Key: your-api-key-here
```

## Claims Available in JWT Token

When a user logs in, the following claims are included in the JWT:

| Claim Type | Description | Example |
|------------|-------------|---------|
| `ClaimTypes.NameIdentifier` | User ID (Guid) | `"123e4567-e89b-12d3-a456-426614174000"` |
| `ClaimTypes.Email` | User email | `"user@example.com"` |
| `ClaimTypes.Name` | Full name | `"John Doe"` |
| `FirstName` | First name | `"John"` |
| `LastName` | Last name | `"Doe"` |
| `ClaimTypes.Role` | User roles (multiple) | `"Admin"`, `"User"` |

## Managing API Keys

### Creating API Keys

API keys should be created through an admin endpoint or database seeding:

```csharp
var apiKey = new ApiKey(
    id: Guid.NewGuid(),
    key: GenerateSecureApiKey(),  // Use cryptographically secure random generator
    description: "External System Integration",
    isActive: true,
    expiresAt: DateTime.UtcNow.AddYears(1)
);

await _apiKeyRepository.Insert(apiKey);
await _apiKeyRepository.SaveChangesAsync(cancellationToken);
```

### Generating Secure API Keys

```csharp
public static string GenerateSecureApiKey()
{
    var bytes = new byte[32];
    using var rng = RandomNumberGenerator.Create();
    rng.GetBytes(bytes);
    return Convert.ToBase64String(bytes);
}
```

## Role Management

### Assigning Roles to Users

```csharp
var userRole = new UserRole(
    userId: user.Id,
    roleId: role.Id,
    assignedAt: DateTime.UtcNow
);

await _userRoleRepository.Insert(userRole);
await _userRoleRepository.SaveChangesAsync(cancellationToken);
```

### The roles in use

- **User** - every account; sees the locations it is linked to.
- **PowerUser** - also creates locations and sets up the ones it owns (spec 025).
- **Admin** - full access.

See [Roles and First Admin](#roles-and-first-admin).

## Security Checklist

- [ ] Implement password hashing (BCrypt recommended)
- [ ] Use HTTPS in production
- [ ] Store JWT SecretKey in secure configuration (Azure Key Vault, environment variables)
- [ ] Implement password complexity requirements
- [ ] Add rate limiting to login endpoint
- [ ] Implement account lockout after failed login attempts
- [ ] Log authentication failures for security monitoring
- [ ] Implement refresh tokens for long-lived sessions
- [ ] Add CORS configuration for web clients
- [ ] Implement API key rotation policy
- [ ] Add audit logging for sensitive operations
- [ ] Implement two-factor authentication (2FA) for admin accounts

## Next Steps

1. **Implement Password Hashing:**
   ```bash
   dotnet add package BCrypt.Net-Next --project Src/Infrastructure/Infrastructure.csproj
   ```

2. **Add HttpContextAccessor** (if needed in handlers):
   ```csharp
   // In AddInfrastructureToDI.cs
   services.AddHttpContextAccessor();
   ```

3. **Create User Registration Endpoint:**
   - Similar to Login endpoint
   - Hash password before storing
   - Assign default role

4. **Create Admin Endpoints:**
   - Manage users
   - Manage roles
   - Manage API keys

5. **Add Refresh Token Support:**
   - Extend token lifetime without re-login
   - Store refresh tokens securely

## References

- [FastEndpoints Security Documentation](https://fast-endpoints.com/docs/security)
- [ASP.NET Core Authentication](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/)
- [JWT Best Practices](https://tools.ietf.org/html/rfc8725)
