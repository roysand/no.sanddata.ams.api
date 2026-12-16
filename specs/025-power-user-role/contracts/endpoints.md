# Endpoints: PowerUser Role and Admin Password Reset (spec 025)

All endpoints use JWT. Errors use the API's usual problem body; the `code` values below are stable, and the web app
may match on them. "Owner check" means: Admin → allowed; owner → allowed; viewer → 403; not linked, or no such
location → 404 `Location.NotFound` (research R2).

Roles in the tables: **U** = User, **P** = PowerUser, **A** = Admin.

## 1. Sign-in and own account

### `POST /api/auth/login` (changed)

The response gains `mustChangePassword`:

```json
{
  "accessToken": "…", "refreshToken": "…", "email": "kari@example.no",
  "roles": ["User", "PowerUser"], "mustChangePassword": true,
  "accessTokenExpiry": "…", "refreshTokenExpiry": "…"
}
```

### `GET /api/auth/me` (changed)

`{ "email": "…", "roles": ["User", "PowerUser"], "mustChangePassword": false }`

### `POST /api/auth/refresh` (changed)

- The response gains `mustChangePassword`.
- A refresh token revoked by an Admin reset → 404 `Auth.InvalidRefreshToken`, as for any revoked token.

### While a password change is required (new behaviour, research R5)

Every call except the three below → **403** `Auth.PasswordChangeRequired`. `GET /api/users/{own id}` is refused too;
the web app reads `/api/auth/me` until the password is changed.
- `GET /api/auth/me`;
- `POST /api/auth/refresh`;
- `PUT /api/users/{own id}/password`.

### After an Admin reset (new behaviour, research R4)

An access token issued before the reset → **401** on every call.

### `PUT /api/users/{id}/password` (changed)

The request is unchanged: `{ "currentPassword": "…", "newPassword": "…" }`.

| Caller | Target | Result |
|---|---|---|
| anyone | self | Needs `currentPassword`. Clears `mustChangePassword`. The new password must differ from the current one (400). |
| A | U or P | No `currentPassword` needed. Sets `mustChangePassword`, ends the target's sessions (R4). **200** |
| A | another A | **403** `User.AdminPasswordReset` |
| U, P | someone else | **404** `User.NotFound` (unchanged) |

### `PUT /api/users/{id}` (changed)

The request is unchanged: `{ "firstName", "lastName", "email", "isActive" }`.
- A non-Admin sending an `email` that differs from their stored one → **400** `User.EmailAdminOnly`. Nothing is saved.
- A non-Admin sending their own e-mail unchanged → the name is saved, as today.

## 2. Roles (Admin only)

### `POST /api/users` (changed)

The request gains an optional `role`: `"User"` (default) or `"PowerUser"`. Anything else → 400.
- The new account has `mustChangePassword: true`.
- The response's `roles` lists the account's roles.

### `PUT /api/users/{id}/roles/power-user` (new, A)

Adds PowerUser. **204**, also when the account already had it (as the Admin grant). Unknown user → 404.

### `DELETE /api/users/{id}/roles/power-user` (new, A)

Removes PowerUser. **204**, also when the account didn't have it.
- The account owns a location and isn't an Admin → **409** `User.OwnsLocations`.

### `DELETE /api/users/{id}/roles/admin` (changed)

As today, plus: the account owns a location and has no PowerUser role → **409** `User.OwnsLocations`.

### `PUT /api/users/{id}/locations/{locationId}` (changed)

As today (spec 006), plus: linking as `owner` a user who is neither PowerUser nor Admin → **409** `User.NotPowerUser`.

### `GET /api/users`, `GET /api/users/{id}`

Unchanged shape; `roles` may now contain `"PowerUser"`.

## 3. Locations for PowerUsers

These existing owner endpoints now need **P** or **A**. A User gets **403** from the role check:
- `POST /api/locations`
- `PUT /api/locations/{id}`
- `POST /api/meters`
- `PUT /api/meters/{id}`
- `PUT /api/locations/{locationId}/ev-charger/include`

### `PUT /api/locations/{id}` (changed)

This endpoint keeps its spec 006 answer: a viewer gets **404**, like someone who isn't linked. The owner check's 403
for viewers applies to the new routes only.

The request gains two optional fields. Null keeps the current value:

```json
{ "id": "…", "name": "Hytta", "address": "…", "isActive": true,
  "zone": "NO1", "hasNorgesPriceAgreement": true }
```

`zone` must be a price zone the admin update accepts (400 otherwise).

### `PUT /api/meters/{id}/active` (new, P/A)

`{ "isActive": false }` → **200** with the meter as `GET /api/meters/{id}` gives it. Owner check on the meter's
location.

### Water heater (new routes, P/A, owner check)

Same bodies, answers and errors as the admin routes (spec 011, 015, 022). The admin routes stay.

| New route | Same as |
|---|---|
| `GET /api/locations/{locationId}/water-heater/settings` | `GET /api/admin/locations/{locationId}/water-heater` |
| `PUT /api/locations/{locationId}/water-heater` | `PUT /api/admin/locations/{locationId}/water-heater` |
| `DELETE /api/locations/{locationId}/water-heater` | `DELETE /api/admin/locations/{locationId}/water-heater` |
| `PUT /api/locations/{locationId}/water-heater/key-expiry` | `PUT /api/admin/locations/{locationId}/water-heater/key-expiry` |
| `PUT /api/locations/{locationId}/water-heater/high-demand` | `PUT /api/admin/locations/{locationId}/water-heater/high-demand` |
| `DELETE /api/locations/{locationId}/water-heater/high-demand` | `DELETE /api/admin/locations/{locationId}/water-heater/high-demand` |

`GET /api/locations/{locationId}/water-heater` stays the live state for everyone linked to the location.

### Price setup (new routes, P/A)

| Route | Same as | Check |
|---|---|---|
| `GET /api/locations/{id}/pricing` | one item of `GET /api/admin/location-pricing` | owner check |
| `PUT /api/locations/{id}/pricing` | `PUT /api/admin/location-pricing/{locationId}` (same body) | owner check |
| `GET /api/grid-tariffs` | `GET /api/admin/grid-tariffs` | P or A |

Creating or changing tariffs, rates, capacity steps, price rates and Norgespris rates stays under `/api/admin/...`.

### Viewers (new, P/A, owner check)

#### `GET /api/locations/{id}/members`

```json
[
  { "userId": "…", "firstName": "Roy", "lastName": "Sand", "email": "…", "role": "owner" },
  { "userId": "…", "firstName": "Kari", "lastName": "Nordmann", "email": "…", "role": "viewer" }
]
```

#### `POST /api/locations/{id}/viewers`

Request: `{ "email": "kari@example.no" }`.
- **201** with the member item.
- No active account with that e-mail → **404** `User.NotFound`.
- Already linked → **409** `Location.AlreadyLinked`.

#### `DELETE /api/locations/{id}/viewers/{userId}`

- **204**.
- The user is an owner of the location → **403** `Location.OwnerLinkAdminOnly`.
- Not linked → **404** `Location.MemberNotFound`.
