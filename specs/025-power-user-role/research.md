# Research: PowerUser Role and Admin Password Reset

Decisions taken while planning spec 025, from reading the code on 2026-12-16.

## R1. Roles add up: PowerUser is a row on top of User

**Decision**: PowerUser is a third row in `Role`. An account always keeps its `User` role. A PowerUser holds User +
PowerUser, an Admin holds User + Admin, and an Admin who owns locations holds all three. "Making someone a User" means
removing the PowerUser row.

**Rationale**: that is how Admin already works (`CreateUserCommandHandler` gives User, `GrantAdmin` adds Admin,
`RevokeAdmin` removes it). No endpoint requires the `User` role, so nothing breaks. The frontend reads `roles` as a
list (`roles.includes('Admin')`, a badge per role), so a third name appears without changes. Revoking Admin
naturally leaves a PowerUser if the row is there (spec: Roy's account).

**Alternatives**: exactly one role per account (User *or* PowerUser *or* Admin). Rejected: it changes how Admin works
today, and revoking Admin would have to guess what to fall back to.

## R2. Who may do an owner action

**Decision**: the endpoints for owner actions declare `Roles(RoleNames.PowerUser, RoleNames.Admin)` (FastEndpoints
lets any listed role in). The handler then checks the link, as it does today: Admin → allowed; owner → allowed;
viewer → 403; not linked or no location → 404.

The rule that only a PowerUser or an Admin can own a location (FR-007) keeps the two checks consistent:
- linking a User as owner → 409 `User.NotPowerUser`;
- removing PowerUser from someone who owns locations → 409 `User.OwnsLocations`;
- revoking Admin from someone who owns locations and has no PowerUser row → 409 `User.OwnsLocations`.

**Rationale**: the role check happens before the handler, with the existing claims, so a plain User gets 403 without
a database query. The link check stays where it is.

**Alternatives**: checking the role inside each handler. More code in more places, for the same result.

## R3. New routes for the PowerUser, admin routes stay

**Decision**: each Admin-only location action a PowerUser now needs gets a route under `/api/locations/{id}/...`
(contracts/endpoints.md). The new route and the existing `/api/admin/...` route send the same command to the same
handler. The command gains `IsAdmin`, and the handler gains the owner check from R2. The admin endpoints pass
`IsAdmin: true`.

**Rationale**: the frontend's admin pages keep working unchanged. One handler per action, so the OSO checks, the cache
clearing (spec 022 / PR #100) and the logging stay in one place.

**Alternatives**: opening the `/api/admin/...` routes to PowerUsers. Rejected: "admin" in the path would no longer
mean Admin only, which is the convention since spec 003.

## R4. Ending sessions at once after an Admin reset

**Decision**: `User.SessionsRevokedAt` (UTC, nullable). An Admin reset sets it to now, rounded down to the second,
and revokes all of the user's refresh tokens (`ReasonRevoked = "Password reset by admin"`). A
`JwtBearerEvents.OnTokenValidated` handler in Infrastructure reads two columns of the user by primary key:
- `SessionsRevokedAt`: a token whose `iat` is before it fails (401);
- `MustChangePassword`: when true, the handler adds the claim `pwd_change_required` to the identity for R5.

**Rationale**: an access token lives 6 hours, so revoking only the refresh tokens would leave sessions open for hours
(FR-021 says at once). One query by primary key per signed-in request is nothing at this scale: a few users, and the
sensors sign in with API keys, not JWT. Reading `MustChangePassword` from the database, not from the token, means the
same token works again as soon as the password is changed (no new sign-in needed). An access token issued in the same
second as the reset is accepted; that window is one second and needs the new password anyway.

**Alternatives**:
- a security-stamp claim compared per request: the same query, plus a claim and a value to rotate;
- shorter access tokens: still not "at once", and more refreshes;
- an in-memory deny list: lost on restart, and Roy redeploys often.

A user changing their own password doesn't end their other sessions. That's how it works today, and the spec doesn't
ask for it.

## R5. The "change your password first" gate

**Decision**: `PasswordChangeGateMiddleware` in `Infrastructure/Middleware/`, added to `UseRequestPipeline` after
`UseAuthorization`, so it runs before FastEndpoints. When the caller has `pwd_change_required`, only these get through:

| Method | Path |
|---|---|
| GET | `/api/auth/me` |
| POST | `/api/auth/refresh` |
| PUT | `/api/users/{caller's own id}/password` |

`GET /api/users/{own id}` is not on the list. The web app reads only `/api/auth/me` when it signs in
(`features/auth/api.ts` in the frontend), and the full account can wait until the password is changed.

Everything else gets 403 with a problem body like the API's other errors, code `Auth.PasswordChangeRequired`. Sign-in
is anonymous, so it is never stopped. There is no sign-out endpoint: the web app drops its tokens.

**Rationale**: one place, not a check in each of the ~60 endpoints. The allow-list is three routes, so matching on
method and path is clear, and it needs no Features types. It sits with the other request middleware
(`RequestPipelineExtensions`), and the exception handler wraps it.

**Alternatives**: a FastEndpoints global pre-processor (the same, but harder to read in tests); a policy on every
endpoint (easy to forget on a new one).

## R6. Who has to change their password

**Decision**: `User.MustChangePassword` (bool, default false). It is set to true when an Admin creates an account,
and when an Admin sets another account's password. It is cleared when the user changes their own password. Existing
rows get false (FR-022). Sign-in, `/api/auth/me` and the token refresh answer include `mustChangePassword`.

An Admin setting another **Admin's** password is refused with 403 `User.AdminPasswordReset` (FR-016). Today it is
allowed. An Admin's own password goes through the normal self-change with the current password.

The new password must differ from the current one; the validator already checks this when the current password is
given, and a user who must change gives the Admin's password as the current one (spec US3 scenario 5–6).

## R7. Price setup for a PowerUser

**Decision**:
- **Price zone and Norgespris agreement**: `PUT /api/locations/{id}` (the owner's update, spec 006) gets two optional
  fields, `zone` and `hasNorgesPriceAgreement`. Null keeps the value. The zone uses the admin update's validator rule.
- **Grid tariff and the other location price settings**: `GET`/`PUT /api/locations/{id}/pricing` send
  `SetLocationPricingCommand` and a new single-location read to the Pricing handlers, with the owner check (R2).
- **Choosing a grid tariff**: `GET /api/grid-tariffs` for PowerUser and Admin sends the existing
  `ListGridTariffsQuery`. Creating and changing tariffs, rates, capacity steps, price rates and Norgespris rates
  stays under `/api/admin/...`.

**Rationale**: the owner's update already exists and is the natural place for two location fields. The pricing
command is per location already.

## R8. Viewers managed by the owner

**Decision**: in the Locations feature:
- `GET /api/locations/{id}/members` lists owners and viewers;
- `POST /api/locations/{id}/viewers` adds a viewer by e-mail;
- `DELETE /api/locations/{id}/viewers/{userId}` removes a viewer.

The handlers are new and small, and they don't share code with the Users feature's Admin link handlers (vertical
slices, constitution II).

- Unknown or inactive e-mail → 404 `User.NotFound`.
- Already linked, as owner or viewer → 409 `Location.AlreadyLinked`.
- `DELETE` on an owner's link → 403 `Location.OwnerLinkAdminOnly`.
- `DELETE` on a user who isn't linked → 404.

**Rationale**: the frontend needs the list to show who sees the location. Adding by e-mail is how the owner knows
people; the Admin's link call uses user ids from the user list, which a PowerUser can't read.

## R9. Turning a meter off and on

**Decision**: `PUT /api/meters/{id}/active` with `{ "isActive": bool }`, for an owner of the meter's location or an
Admin. `Meter` gets `SetActive(bool)`. Readings for an inactive meter are already refused: `MeterEfRepository` only
finds active meters.

## R10. E-mail address only by an Admin

**Decision**: in `UpdateUserCommandHandler`, a non-Admin whose request carries an e-mail that differs from the stored
one gets 400 `User.EmailAdminOnly`, before anything is saved. The comparison is the same as the duplicate check uses
today. The request shape stays the same, so the web app sends the current e-mail with the new name.

## R11. Migration

One migration, `AddPowerUserRole`:
1. Seed the PowerUser role through `RoleConfiguration.HasData`, with a fixed id, like Admin and User.
2. Add `User.MustChangePassword` (not null, default false) and `User.SessionsRevokedAt` (nullable).
3. In the same migration, SQL that gives PowerUser to every user with at least one owner link (FR-005), Admins
   included, with `AssignedAt = now()`. It is written so that running it twice adds nothing.

Rolling back removes the columns and the role rows (the `UserRole` rows go with the role's foreign key).

## R12. Logging

New `LoggerMessage` entries, inside the existing ranges:

| Event | Range | Fields |
|---|---|---|
| `PowerUserGranted`, `PowerUserRevoked`, `RoleChangeRefused` | Users 1021–1023 | UserId, ActingUserId, Reason |
| `PasswordResetByAdmin` | Users 1024 | UserId, ActingUserId |
| `PasswordChangeRequiredRefused` | Auth 1104 | UserId, Method, Route template (never the path) |
| `SessionRevoked` | Auth 1105 | UserId |
| `ViewerAdded`, `ViewerRemoved` | Locations 1409–1410 | LocationId, UserId, ActingUserId |
| `ReaderActiveChanged` | Locations 1411 (meters use this range) | MeterId, LocationId, IsActive, ActingUserId |

No passwords, no e-mail addresses (the viewer is logged by id). The OSO heater and pricing handlers already log their
changes with the acting user's id.
