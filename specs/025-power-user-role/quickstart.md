# Quickstart: PowerUser Role and Admin Password Reset (spec 025)

How to check the feature end to end, locally first, then in production. Endpoints and error codes:
[contracts/endpoints.md](contracts/endpoints.md).

## Prerequisites

- A local database with the migration applied:

  ```bash
  dotnet ef database update --project src/Infrastructure/Infrastructure.csproj --startup-project src/api/api.csproj
  ```

- The API running: `dotnet run --project src/api/api.csproj`.
- An Admin token (`$ADMIN`) from `POST /api/auth/login`.

## 1. Migration (FR-005)

Before migrating, note which accounts own a location. After migrating:
- `GET /api/users` shows `PowerUser` in `roles` for each of them, Admins included;
- every other account's roles are unchanged;
- `roy@sanddata.no` shows `User`, `PowerUser` and `Admin`;
- the "owners without PowerUser" query in tasks.md T007 returns 0 rows.

## 2. Roles (US1)

1. `POST /api/users` with `"role": "PowerUser"` → the account has `PowerUser`. Without `role` → only `User`.
2. `PUT` then `DELETE /api/users/{id}/roles/power-user` → 204 both times; `GET /api/users/{id}` shows the role added, then gone.
3. As a User or PowerUser, the same calls → 403.

## 3. Sign-in with a password from the Admin (US3)

1. Sign in as the new account → 200 with `mustChangePassword: true`.
2. `GET /api/locations` with that token → 403 `Auth.PasswordChangeRequired`. `GET /api/auth/me` → 200.
3. `PUT /api/users/{own id}/password` with the Admin's password as `currentPassword` and the same value as
   `newPassword` → 400. With a new password → 204.
4. `GET /api/locations` with the **same** token → 200.

## 4. Admin reset ends sessions (US3, FR-021)

1. Sign in as a PowerUser and keep both tokens.
2. As Admin, `PUT /api/users/{id}/password` with a new password.
3. The old access token on `GET /api/auth/me` → 401. The old refresh token on `POST /api/auth/refresh` → 400
   ("Invalid or expired refresh token", as for any revoked token).
4. As Admin, `PUT /api/users/{another admin}/password` → 403 `User.AdminPasswordReset`.

## 5. PowerUser sets up a location (US2)

As a PowerUser, with the password changed:
1. `POST /api/locations` → 201 with the sensor key.
2. `POST /api/meters`, then `PUT /api/meters/{id}/active` with `isActive: false` → the meter is inactive, and a
   reading for it is refused.
3. `PUT /api/locations/{id}` with `zone` and `hasNorgesPriceAgreement` → saved.
4. `GET /api/grid-tariffs`, then `PUT /api/locations/{id}/pricing` with a tariff → saved.
5. `POST /api/locations/{id}/viewers` with a User's e-mail → 201. `GET /api/locations/{id}/members` lists them.
   Sign in as that User: the location shows in `GET /api/locations`. `DELETE /api/locations/{id}/viewers/{userId}`
   → 204.
6. Water heater: only with a real OSO key. Connect it, then do High Demand on and off through the
   `/api/locations/{id}/water-heater...` routes. Skip this locally if no key is at hand. The handlers are the admin
   ones (spec 011/022), which tests cover.

As a User:
- 1, 2, 4 and 5 → 403.

As Admin:
- linking a User as owner → 409 `User.NotPowerUser`;
- removing PowerUser from the PowerUser above (who owns a location) → 409 `User.OwnsLocations`.

## 6. Own name and e-mail (US4)

1. As a User, `PUT /api/users/{own id}` with a new first and last name and the current e-mail → 200.
2. The same with a different e-mail → 400 `User.EmailAdminOnly`, and the name isn't saved either.
3. As Admin, change that user's e-mail → 200.

## 7. Automated tests

```bash
dotnet test
dotnet format --verify-no-changes
```

## 8. Production

After deploy:
- the "owners without PowerUser" query in tasks.md T007 returns 0 rows on the production database;
- `roy@sanddata.no` still signs in without a password change (FR-022), and still sees and sets up both locations.

Then repeat §3 and §5 with a test account, and delete it afterwards.
