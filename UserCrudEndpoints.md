# User CRUD Endpoints Documentation

This document provides a comprehensive overview of the User CRUD operations implemented in the system.

## Folder Structure

```
Src/Features/Users/
├── CreateUser.cs          # POST /api/users
├── GetUser.cs             # GET /api/users/{id}
├── GetUsers.cs            # GET /api/users (with pagination)
├── UpdateUser.cs          # PUT /api/users/{id}
├── DeleteUser.cs          # DELETE /api/users/{id}
└── ChangePassword.cs      # PUT /api/users/{id}/password
```

## Endpoints Overview

### 1. Create User
**Endpoint:** `POST /api/users`

**Description:** Register a new user in the system. The `IsActive` flag is automatically set to `true` by the API.

**Request Body:**
```json
{
  "firstName": "John",
  "lastName": "Doe",
  "email": "john.doe@example.com",
  "password": "SecurePass123!",
  "role": "PowerUser"
}
```

`role` is optional: `"User"` (default) or `"PowerUser"` (spec 025); anything else is 400. The new account must change
the password the Admin chose at its first sign-in (`mustChangePassword: true`).

**Response:** `201 Created`
```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "firstName": "John",
  "lastName": "Doe",
  "email": "john.doe@example.com",
  "isActive": true,
  "roles": [],
  "locations": []
}
```

**Validation Rules:**
- First name: Required, max 100 characters
- Last name: Required, max 100 characters
- Email: Required, valid email format, max 255 characters, must be unique
- Password: Required, min 10 characters, must contain uppercase, lowercase, and number

**Error Responses:**
- `409 Conflict` - Email already exists
- `400 Bad Request` - Validation errors

**Authentication:** Admin only

---

### 2. Get User by ID
**Endpoint:** `GET /api/users/{id}`

**Description:** Retrieve a specific user's details by their ID.

**Path Parameters:**
- `id` (Guid) - User ID

**Response:** `200 OK`
```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "firstName": "John",
  "lastName": "Doe",
  "email": "john.doe@example.com",
  "isActive": true,
  "roles": ["Admin", "User"],
  "locations": ["Oslo", "Bergen"]
}
```

**Error Responses:**
- `404 Not Found` - User not found

**Authentication:** TODO - Users can view their own profile, admins can view any

---

### 3. Get All Users (Paginated)
**Endpoint:** `GET /api/users`

**Description:** Retrieve a paginated list of users with optional filtering.

**Query Parameters:**
- `pageNumber` (int, default: 1) - Page number (must be > 0)
- `pageSize` (int, default: 10) - Items per page (1-100)
- `isActive` (bool?, optional) - Filter by active status
- `search` (string?, optional) - Search in firstName, lastName, or email

**Example Request:**
```
GET /api/users?pageNumber=1&pageSize=10&isActive=true&search=john
```

**Response:** `200 OK`
```json
{
  "users": [
    {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "firstName": "John",
      "lastName": "Doe",
      "email": "john.doe@example.com",
      "isActive": true,
      "roles": ["User"],
      "locationAccess": [
        { "locationId": "22222222-2222-2222-2222-222222222222", "name": "Oslo", "role": "Owner" }
      ]
    }
  ],
  "totalCount": 1,
  "pageNumber": 1,
  "pageSize": 10,
  "totalPages": 1
}
```

**Validation Rules:**
- Page number must be greater than 0
- Page size must be between 1 and 100

**Error Responses:**
- `400 Bad Request` - Invalid query parameters

**Authentication:** TODO - Typically admin only

---

### 4. Update User
**Endpoint:** `PUT /api/users/{id}`

**Description:** Update an existing user's information.

**Path Parameters:**
- `id` (Guid) - User ID

**Request Body:**
```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "firstName": "John",
  "lastName": "Smith",
  "email": "john.smith@example.com",
  "isActive": true
}
```

**Response:** `200 OK`
```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "firstName": "John",
  "lastName": "Smith",
  "email": "john.smith@example.com",
  "isActive": true,
  "roles": ["User"],
  "locations": ["Oslo"]
}
```

**Validation Rules:**
- User ID: Required
- First name: Required, max 100 characters
- Last name: Required, max 100 characters
- Email: Required, valid email format, max 255 characters, must be unique (if changed)

**Error Responses:**
- `404 Not Found` - User not found
- `409 Conflict` - Email already exists
- `400 Bad Request` - Validation errors

**Authentication:** Users can change their own name; a changed `email` from a non-Admin is 400
`User.EmailAdminOnly` and nothing is saved (spec 025). Admins can update any account, e-mail included.

---

### 5. Delete User
**Endpoint:** `DELETE /api/users/{id}`

**Description:** Soft delete a user by setting `IsActive` to `false`. The user will no longer be able to log in.

**Path Parameters:**
- `id` (Guid) - User ID

**Response:** `204 No Content`

**Error Responses:**
- `404 Not Found` - User not found

**Authentication:** TODO - Typically admin only

**Note:** This performs a soft delete. For hard delete, uncomment the alternative code in the handler.

---

### 6. Change Password
**Endpoint:** `PUT /api/users/{id}/password`

**Description:** Allow users to change their password by providing current and new password.

**Path Parameters:**
- `id` (Guid) - User ID

**Request Body:**
```json
{
  "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "currentPassword": "OldPassword123!",
  "newPassword": "NewSecurePass456!"
}
```

**Response:** `204 No Content`

**Validation Rules:**
- Current password: Required
- New password: Required, min 10 characters, must contain uppercase, lowercase, and number
- New password must be different from current password

**Error Responses:**
- `404 Not Found` - User not found
- `400 Bad Request` - Invalid password or validation errors

**Authentication:** Users change their own password (current password required; clears `mustChangePassword`). An
Admin sets another account's password without `currentPassword` (spec 025): the account must then change it at the
next sign-in, its refresh tokens are revoked and its access tokens stop working at once. An Admin can't set another
Admin's password: 403 `User.AdminPasswordReset`. A non-Admin targeting another account gets 404.

---

### 7. Grant / Revoke PowerUser
**Endpoints:** `PUT /api/users/{id}/roles/power-user` and `DELETE /api/users/{id}/roles/power-user` (spec 025)

**Description:** Give or take the PowerUser role: a PowerUser creates locations and sets up the ones they own.

**Response:** `204 No Content` (also when nothing changed)

**Error Responses:**
- `404 Not Found` - User not found
- `409 Conflict` - `User.OwnsLocations`: revoking from someone who owns a location and isn't an Admin (move or remove
  the owner links first)

**Authentication:** Admin only

---

## Architecture Pattern

All endpoints follow the same architectural pattern:

1. **Request/Response DTOs** - Strongly typed request and response models
2. **CQRS Handler** - Business logic implementation with Result pattern
3. **FluentValidation Validator** - Input validation rules
4. **FastEndpoints Endpoint** - HTTP endpoint configuration and routing

### Example Structure:
```csharp
public static class CreateUser
{
    public record CreateUserRequest(...) : IRequest<Result<UserResponse>>;
    public record UserResponse(...);
    
    internal sealed class Handler : IRequestHandler<CreateUserRequest, Result<UserResponse>>
    {
        // Business logic
    }
    
    public class CreateUserValidator : Validator<CreateUserRequest>
    {
        // Validation rules
    }
}

public class CreateUserEndpoint : Endpoint<CreateUser.CreateUserRequest, CreateUser.UserResponse>
{
    // Endpoint configuration
}
```

## Result Pattern

All handlers use the Result pattern for error handling:

```csharp
// Success
return Result.Success(response);

// Failure
return Result.Failure<UserResponse>(
    Error.NotFound("User.NotFound", "User not found")
);
```

### Error Types:
- `Error.NotFound` - Resource not found (404)
- `Error.Conflict` - Conflict with existing data (409)
- `Error.Validation` - Validation error (400)

## Security Considerations

All endpoints below require a signed-in user (JWT). Details and the rules for roles are in
[AuthenticationGuide.md](AuthenticationGuide.md#roles-and-first-admin).

| Endpoint | Who may call it |
|---|---|
| `POST /api/users` | Admin (new users get the `User` role) |
| `GET /api/users` | Admin |
| `GET /api/users/{id}` | The user themselves, or an Admin |
| `PUT /api/users/{id}` | The user themselves (cannot change `isActive`), or an Admin |
| `DELETE /api/users/{id}` | Admin (409 `User.LastAdmin` for the last active Admin) |
| `PUT /api/users/{id}/password` | The user themselves (current password required), or an Admin resetting another account |
| `PUT` / `DELETE /api/users/{id}/roles/admin` | Admin: grant / revoke the Admin role (idempotent, 204) |
| `PUT` / `DELETE /api/users/{id}/locations/{locationId}` | Admin: link / unlink a user and a location (idempotent, 204). `PUT` takes an optional body `{ "role": "Owner" \| "Viewer" }`; without it the user becomes an owner |

**Location roles.** A link is either an owner or a viewer link. `PUT` with a role creates the link with that role,
or changes the role of an existing link. A location must keep at least one owner: demoting or unlinking the last
owner returns `409` (`Location.LastOwner`), and making someone else an owner first is always allowed.
`GET /api/users` lists each user's links as `locationAccess` (`locationId`, `name`, `role`).
Owners edit their own location with `PUT /api/locations/{id}` (name, address, active flag) and a meter's comment
with `PUT /api/meters/{id}`; see [AuthenticationGuide.md](AuthenticationGuide.md#roles-and-first-admin) for who may do what.

A signed-in user addressing someone else's account gets **404 `User.NotFound`**, exactly as for a missing account.
Anonymous callers get 401; a signed-in user without the Admin role on an admin-only action gets 403.

### Still open
1. **Email Verification**: consider adding email verification for new users
2. **Rate Limiting**: implement rate limiting for password change and login attempts

## Database Considerations

The User entity is already configured with:
- Entity Framework Core configuration in [`UserConfiguration.cs`](Src/Infrastructure/Database/Configuration/UserConfiguration.cs:1)
- Repository implementation in [`UserEfRepository.cs`](Src/Infrastructure/Database/Repositories/UserEfRepository.cs:1)
- Database context in [`ApplicationDbContext.cs`](Src/Infrastructure/Database/ApplicationDbContext.cs:1)

## Testing Recommendations

1. **Unit Tests**: Test handlers with mocked repositories
2. **Integration Tests**: Test endpoints with test database
3. **Validation Tests**: Verify all validation rules
4. **Security Tests**: Test authorization rules once implemented

## Next Steps

1. Implement BCrypt password hashing
2. Add authorization policies
3. Add unit and integration tests
4. Consider adding email verification
5. Add audit logging for user changes
6. Implement rate limiting for sensitive operations
