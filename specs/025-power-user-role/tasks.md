# Tasks: PowerUser Role and Admin Password Reset

**Input**: Design documents from `specs/025-power-user-role/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md),
[contracts/endpoints.md](contracts/endpoints.md), [quickstart.md](quickstart.md)

**Tests**: the repo writes them first. Each test task comes before the code it covers and should fail until that code
exists. HTTP tests use `tests/Features.Tests/Http/EndpointHost.cs`. Its fake auth handler knows only `Admin`, `User`
and `Anonymous` callers, so T006 adds `PowerUser`.

**Format**: `[ID] [P?] [Story] Description`. [P] means it can run in parallel (different files, no unfinished
dependency).

---

## Phase 1: Setup

- [X] T001 On `feature/025-power-user-role`, check that the baseline is green from the repo root, and note the test
  count:
  - `dotnet build`;
  - `dotnet test`;
  - `dotnet format --verify-no-changes`.

---

## Phase 2: Foundational (blocks all stories)

**Purpose**: the role name, the new `User` fields, and the migration. Every story depends on them.

- [X] T002 Add `public const string PowerUser = "PowerUser";` to `src/Domain/Common/RoleNames.cs`.
- [X] T003 Extend `src/Domain/Common/Entities/User.cs` (data-model.md):
  - `MustChangePassword` (bool) and `SessionsRevokedAt` (DateTime?), both with private setters;
  - `RequirePasswordChange(DateTime nowUtc)`:
    - sets `MustChangePassword = true`;
    - sets `SessionsRevokedAt` to `nowUtc` truncated to whole seconds;
    - sets `RevokedAt = nowUtc` and `ReasonRevoked = "Password reset by admin"` on every active token in
      `RefreshTokens`;
  - `PasswordChangedByUser()`, which clears `MustChangePassword`;
  - `MarkCreatedByAdmin()`, which sets `MustChangePassword = true`.
- [X] T004 [P] Add `SetActive(bool isActive)` to `src/Domain/Common/Entities/Meter.cs`.
- [X] T005 Database model:
  - In `src/Infrastructure/Database/Configuration/UserConfiguration.cs`, map `MustChangePassword` (required, default
    false) and `SessionsRevokedAt` (nullable).
  - In `src/Infrastructure/Database/Configuration/RoleConfiguration.cs`, add a fixed `PowerUserRoleId` and a
    `HasData` row: `Name = RoleNames.PowerUser`, `Description = "Creates and sets up own locations"`,
    `IsActive = true`, and the same `SeededAt`.
- [X] T006 [P] In `tests/Features.Tests/Http/EndpointHost.cs`, add `HostCaller.PowerUser`. Its claims are the roles
  `User` and `PowerUser`, and a fixed user id, like `User`.
- [X] T007 Add the migration:

  ```bash
  dotnet ef migrations add AddPowerUserRole \
    --project src/Infrastructure/Infrastructure.csproj \
    --startup-project src/api/api.csproj \
    --output-dir Database/Migrations
  ```

  - Append the data step from data-model.md to `Up` with `migrationBuilder.Sql(...)`: give PowerUser to every user
    with an owner link, unless they already have it. Use the table, schema and column names and the stored form of
    `LocationRole.Owner` from `ApplicationDbContextModelSnapshot.cs`.
  - `Down` deletes those `UserRole` rows before the role row is removed.
  - Run `dotnet ef database update` against the local database, and check that `roy@sanddata.no` has the roles User,
    PowerUser and Admin, and still signs in with `mustChangePassword: false`.
  - Run this check, which must return **0 rows**: owners left without PowerUser (adjust names to the snapshot):

    ```sql
    SELECT DISTINCT ul."UserId"
    FROM "UserLocation" ul
    WHERE ul."Role" = <Owner>
      AND NOT EXISTS (SELECT 1 FROM "UserRole" ur
                      JOIN "Role" r ON r."Id" = ur."RoleId"
                      WHERE ur."UserId" = ul."UserId" AND r."Name" = 'PowerUser');
    ```

  - Run the migration a second time on a database restored to before it (`database update` to the previous migration,
    then forward again) and check that the role rows aren't duplicated.
  - Add the same 0-row query to quickstart.md §1 and §8, so it is run in production after deploy.

**Checkpoint**: build is green, and the migration has been applied locally.

---

## Phase 3: User Story 1 - Three roles, and the Admin picks one (Priority: P1) 🎯 MVP

**Goal**: an Admin creates a User or a PowerUser, and switches accounts between the two. Owners are protected by the
409 rules (research R1, R2).

**Independent Test**: quickstart.md §1–2.

### Tests

- [X] T008 [P] [US1] In `tests/Features.Tests/Users/CreateUserCommandHandlerTests.cs`:
  - `Role = PowerUser` gives the account the roles User and PowerUser;
  - no role gives only User;
  - every new account has `MustChangePassword = true`.
- [X] T009 [P] [US1] In `tests/Features.Tests/Users/CreateUserValidatorTests.cs` (new if missing): `role` may be
  null, `"User"` or `"PowerUser"`; anything else, `"Admin"` included, is a 400.
- [X] T010 [P] [US1] Create `tests/Features.Tests/Users/PowerUserRoleHandlerTests.cs`, modelled on
  `AdminRoleHandlerTests.cs`. Grant:
  - adds the row;
  - a second grant gives `Changed = false`;
  - an unknown user → 404.

  Revoke:
  - removes the row;
  - when the user owns a location and isn't an Admin → 409 `User.OwnsLocations`;
  - an Admin who owns locations may lose PowerUser.
- [X] T011 [P] [US1] In `tests/Features.Tests/Users/AdminRoleHandlerTests.cs`: revoking Admin from a user who owns a
  location and has no PowerUser row → 409 `User.OwnsLocations`. With PowerUser it works.
- [X] T012 [P] [US1] In `tests/Features.Tests/Users/UserLocationHandlerTests.cs`:
  - linking a plain User as owner → 409 `User.NotPowerUser`;
  - as viewer it works;
  - a PowerUser or an Admin can be linked as owner.
- [X] T013 [P] [US1] Create `tests/Features.Tests/Http/PowerUserRoleHttpTests.cs`:
  - `PUT` and `DELETE /api/users/{id}/roles/power-user` as Admin → 200;
  - as `User` or `PowerUser` → 403;
  - anonymous → 401.

### Implementation

- [X] T014 [US1] Create user:
  - `src/Features/Users/Endpoints/CreateUserEndpoint.cs`: add `string? Role` to `CreateUserRequest`.
  - `src/Features/Users/Commands/CreateUserCommand.cs`: add the role to the command.
  - `src/Features/Users/Validators/CreateUserValidator.cs`: the role rule from T009.
  - `src/Features/Users/Handlers/CreateUserCommandHandler.cs`:
    - always add the User role;
    - add the PowerUser role when asked (missing seed → `Role.PowerUserRoleMissing` problem, like the User one);
    - call `user.MarkCreatedByAdmin()`;
    - return both roles in the response.
- [X] T015 [US1] Create `src/Features/Users/Commands/PowerUserRoleCommands.cs` with:
  - `GrantPowerUserCommand(Guid UserId, Caller Caller)`;
  - `RevokePowerUserCommand(Guid UserId, Caller Caller)`;
  - both answer with `AdminRoleChangeResponse`.
- [X] T016 [US1] Create `src/Features/Users/Handlers/GrantPowerUserCommandHandler.cs` and
  `src/Features/Users/Handlers/RevokePowerUserCommandHandler.cs`, modelled on the Admin ones.
  - Revoke refuses with 409 `User.OwnsLocations` when `IUserLocationRepository` shows an owner link and the user has
    no Admin row.
  - Log `PowerUserGranted` (1021), `PowerUserRevoked` (1022) and `RoleChangeRefused` (1023) in
    `src/Features/Users/Logging/LogMessages.cs`.
- [X] T017 [US1] Create `src/Features/Users/Endpoints/GrantPowerUserEndpoint.cs` (`PUT`) and
  `src/Features/Users/Endpoints/RevokePowerUserEndpoint.cs` (`DELETE`), on `/api/users/{id}/roles/power-user`.
  - Use `Roles(RoleNames.Admin)`, JWT only.
  - Map 404/409 like `GrantAdminEndpoint.cs` and `RevokeAdminEndpoint.cs`.
- [X] T018 [US1] In `src/Features/Users/Handlers/RevokeAdminCommandHandler.cs`, add the 409 `User.OwnsLocations` rule
  (owner link and no PowerUser row). Check that `RevokeAdminEndpoint.cs` maps 409.
- [X] T019 [US1] In `src/Features/Users/Handlers/LinkUserLocationCommandHandler.cs`, add the rule: when
  `Role == Owner` and the target has neither PowerUser nor Admin → 409 `User.NotPowerUser`, with the message "Make
  the account a PowerUser first". Check that `LinkUserLocationEndpoint.cs` maps 409.

**Checkpoint**: T008–T013 pass; quickstart §1–2 works locally.

---

## Phase 4: User Story 2 - Only PowerUsers and Admins create and set up locations (Priority: P1)

**Goal**: owner actions need PowerUser or Admin. PowerUser owners get the water heater, High Demand, price setup,
viewers and turning meters off and on (research R2, R3, R7–R9; contracts §3).

**Independent Test**: quickstart.md §5.

### Tests

- [X] T020 [P] [US2] Create `tests/Features.Tests/Http/PowerUserRoutesHttpTests.cs`. As `HostCaller.User`, each of
  these → 403, without the dispatcher being called:
  - `POST /api/locations`;
  - `PUT /api/locations/{id}`;
  - `POST /api/meters`;
  - `PUT /api/meters/{id}`;
  - `PUT /api/meters/{id}/active`;
  - `PUT /api/locations/{id}/ev-charger/include`;
  - every new `/api/locations/{id}/water-heater...`, `/pricing`, `/members` and `/viewers` route;
  - `GET /api/grid-tariffs`.

  As `HostCaller.PowerUser`, the same routes reach the dispatcher.
- [X] T021 [P] [US2] In `tests/Features.Tests/WaterHeaters/WaterHeaterAdminHandlerTests.cs` and
  `tests/Features.Tests/WaterHeaters/SetWaterHeaterHighDemandHandlerTests.cs`, for connect, remove, key expiry,
  settings and High Demand with `IsAdmin = false`:
  - owner → same result as Admin;
  - viewer → 403 `WaterHeater.Forbidden`;
  - not linked → 404 `Location.NotFound`.
- [X] T022 [P] [US2] In `tests/Features.Tests/Pricing/LocationPricingHandlerTests.cs`:
  - set and get one location's pricing with `IsAdmin = false`: owner OK, viewer 403, stranger 404;
  - Admin works as before.
- [X] T023 [P] [US2] In `tests/Features.Tests/Locations/UpdateOwnLocationCommandHandlerTests.cs`:
  - `Zone` and `HasNorgesPriceAgreement` are saved when given, and kept when null.

  In `tests/Features.Tests/Locations/UpdateOwnLocationValidatorTests.cs`:
  - an unknown zone → 400.
- [X] T024 [P] [US2] Create `tests/Features.Tests/Locations/LocationViewerHandlerTests.cs`:
  - members: lists owners and viewers; viewer → 403; stranger → 404;
  - add by e-mail: → member;
  - add an unknown or inactive e-mail → 404 `User.NotFound`;
  - add someone already linked → 409 `Location.AlreadyLinked`;
  - remove a viewer → removed;
  - remove an owner → 403 `Location.OwnerLinkAdminOnly`;
  - remove someone not linked → 404 `Location.MemberNotFound`;
  - Admin may do all of the above on any location.
- [X] T025 [P] [US2] Create `tests/Features.Tests/Meters/SetMeterActiveCommandHandlerTests.cs`:
  - owner turns off and on;
  - viewer → 403;
  - stranger and missing meter → 404;
  - Admin works anywhere.

### Implementation: role checks on existing owner endpoints

- [X] T026 [US2] Add `Roles(RoleNames.PowerUser, RoleNames.Admin)` to:
  - `src/Features/Locations/Endpoints/CreateOwnLocationEndpoint.cs`;
  - `src/Features/Locations/Endpoints/UpdateOwnLocationEndpoint.cs`;
  - `src/Features/Meters/Endpoints/CreateMeterEndpoint.cs`;
  - `src/Features/Meters/Endpoints/UpdateMeterCommentEndpoint.cs`;
  - the include endpoint in `src/Features/EvChargers/Endpoints/EvChargerEndpoints.cs`.

  Add `s.Response(403, ...)` to each summary.

### Implementation: owner update gets zone and Norgespris

- [X] T027 [US2] Add `string? Zone` and `bool? HasNorgesPriceAgreement` to the owner update:
  - `UpdateOwnLocationRequest` in `src/Features/Locations/Endpoints/UpdateOwnLocationEndpoint.cs`;
  - `src/Features/Locations/Commands/UpdateOwnLocationCommand.cs`;
  - the mapping in `src/Features/Locations/Mappers/LocationMapper.cs`;
  - `src/Features/Locations/Validators/UpdateOwnLocationValidator.cs`: the zone rule from `UpdateLocationValidators.cs`,
    applied only when the zone is given;
  - `src/Features/Locations/Handlers/UpdateOwnLocationCommandHandler.cs`: apply both fields when not null, using
    the `Location` methods the admin update uses.

### Implementation: water heater owner routes

- [X] T028 [US2] Add `bool IsAdmin` to the commands and the settings query:
  - in `src/Features/WaterHeaters/Commands/WaterHeaterCommands.cs`: `ConnectWaterHeaterCommand`,
    `SetWaterHeaterKeyExpiryCommand`, `RemoveWaterHeaterCommand` and `SetWaterHeaterHighDemandCommand`;
  - the settings query in `src/Features/WaterHeaters/Queries/WaterHeaterQueries.cs`.

  The admin endpoints in `WaterHeaterAdminEndpoints.cs` and `WaterHeaterHighDemandEndpoints.cs` pass `true`.
- [X] T029 [US2] Add the owner check (research R2) at the start of each of these handlers in
  `src/Features/WaterHeaters/Handlers/`:
  - `ConnectWaterHeaterCommandHandler.cs`;
  - `RemoveWaterHeaterCommandHandler.cs`;
  - `SetWaterHeaterKeyExpiryCommandHandler.cs`;
  - `SetWaterHeaterHighDemandCommandHandler.cs`;
  - `GetWaterHeaterSettingsQueryHandler.cs`.

  Use `IUserLocationRepository.IsOwnerAsync` and `ILocationRepository.IsUserAssociatedAsync`, as
  `SetIncludeEvChargerCommandHandler.cs` does. Add `WaterHeaterErrors.Forbidden` ("Only an owner of the location or
  an Admin may change this") next to `WaterHeaterErrors` in Application.
- [X] T030 [US2] Create `src/Features/WaterHeaters/Endpoints/WaterHeaterOwnerEndpoints.cs` with the six routes from
  contracts §3 "Water heater":
  - `Roles(RoleNames.PowerUser, RoleNames.Admin)`;
  - `IsAdmin = User.IsInRole(RoleNames.Admin)`;
  - reuse the request records and the validators of the admin endpoints;
  - the same status mapping as the admin endpoints, plus 403 for `WaterHeater.Forbidden`.

### Implementation: price setup owner routes

- [X] T031 [US2] Pricing command and query:
  - In `src/Features/Pricing/Commands/PricingCommands.cs`, add `bool IsAdmin` to `SetLocationPricingCommand`.
  - In `src/Features/Pricing/Queries/PricingQueries.cs`, add
    `GetLocationPricingQuery(Guid LocationId, Guid ActingUserId, bool IsAdmin)` returning `LocationPricingResponse`.
  - In `src/Features/Pricing/Handlers/LocationPricingHandlers.cs`, add the owner check to the set handler, and a
    handler for the new query. Viewer → 403 `Pricing.Forbidden`, stranger → 404.
- [X] T032 [US2] In `src/Features/Pricing/Endpoints/LocationPricingEndpoints.cs`:
  - add `GET` and `PUT /api/locations/{id}/pricing` with `Roles(PowerUser, Admin)`;
  - the existing admin `PUT` passes `IsAdmin: true`.

  In `src/Features/Pricing/Endpoints/GridTariffEndpoints.cs`:
  - add `GET /api/grid-tariffs` with `Roles(PowerUser, Admin)`, sending `ListGridTariffsQuery`.

### Implementation: viewers and meters

- [X] T033 [US2] Create `src/Features/Locations/Commands/LocationViewerCommands.cs` and
  `src/Features/Locations/Queries/GetLocationMembersQuery.cs` (contracts §3 "Viewers"):
  - `AddViewerCommand(Guid LocationId, string Email, Guid ActingUserId, bool IsAdmin)`;
  - `RemoveViewerCommand(Guid LocationId, Guid UserId, Guid ActingUserId, bool IsAdmin)`;
  - `GetLocationMembersQuery(Guid LocationId, Guid ActingUserId, bool IsAdmin)`;
  - the response `LocationMemberResponse(Guid UserId, string FirstName, string LastName, string Email, string Role)`.

  If a repository method is needed (members with user names, or the link for a user), add it to
  `IUserLocationRepository` (Application) and `UserLocationEfRepository.cs` (Infrastructure).
- [X] T034 [US2] Create the handlers in `src/Features/Locations/Handlers/`:
  - `AddViewerCommandHandler.cs`, `RemoveViewerCommandHandler.cs` and `GetLocationMembersQueryHandler.cs`, with the
    rules from research R8;
  - log `ViewerAdded` (1409) and `ViewerRemoved` (1410) in `src/Features/Locations/Logging/LogMessages.cs`, with ids
    only.

  Add the mapping to `LocationMapper.cs`.
- [X] T035 [US2] Create `src/Features/Locations/Endpoints/LocationViewerEndpoints.cs`:
  - `GET /api/locations/{id}/members`;
  - `POST /api/locations/{id}/viewers` (201);
  - `DELETE /api/locations/{id}/viewers/{userId}` (204);
  - `Roles(PowerUser, Admin)`;
  - a validator for the e-mail (required, valid, at most 255 characters);
  - map 403, 404 and 409.
- [X] T036 [US2] Meter on and off:
  - Create `src/Features/Meters/Commands/SetMeterActiveCommand.cs`.
  - Create `src/Features/Meters/Handlers/SetMeterActiveCommandHandler.cs`:
    - owner check on the meter's location, as in `UpdateMeterCommentCommandHandler.cs`, but a viewer gets 403
      `Meter.Forbidden`;
    - call `meter.SetActive`;
    - log `ReaderActiveChanged` (1411) in `src/Features/Meters/Logging/LogMessages.cs`.
  - Create `src/Features/Meters/Validators/SetMeterActiveValidator.cs`: `isActive` is required.
  - Create `src/Features/Meters/Endpoints/SetMeterActiveEndpoint.cs`:
    - `PUT /api/meters/{id}/active` with `Roles(PowerUser, Admin)`;
    - answers with the meter's `MeterResponse`.

**Checkpoint**: T020–T025 pass; quickstart §5 works locally (the water heater only with a real key).

---

## Phase 5: User Story 3 - An Admin sets a new password, and the user picks their own (Priority: P1)

**Goal**: the password a user gets from an Admin must be changed before anything else. An Admin reset ends sessions at
once (research R4–R6; contracts §1).

**Independent Test**: quickstart.md §3–4.

### Tests

- [X] T037 [P] [US3] In `tests/Features.Tests/Users/ChangePasswordCommandHandlerTests.cs`:
  - Admin sets a User's or PowerUser's password → `MustChangePassword = true`, `SessionsRevokedAt` set, active
    refresh tokens revoked;
  - Admin on another Admin → 403 `User.AdminPasswordReset`, nothing saved;
  - a self change clears `MustChangePassword` and doesn't touch `SessionsRevokedAt`.
- [X] T038 [P] [US3] Create `tests/Features.Tests/Authentication/SessionValidatorTests.cs` for the
  `OnTokenValidated` logic (T042):
  - token `iat` before `SessionsRevokedAt` → fail;
  - `iat` equal or after → pass;
  - `SessionsRevokedAt` null → pass;
  - `MustChangePassword` true → the identity gains `pwd_change_required`;
  - unknown user → fail.
- [X] T039 [P] [US3] Create `tests/Features.Tests/Middleware/PasswordChangeGateMiddlewareTests.cs`:
  - with `pwd_change_required`:
    - `GET /api/auth/me`, `POST /api/auth/refresh` and `PUT /api/users/{own id}/password` pass;
    - `PUT /api/users/{other id}/password` → 403;
    - `GET /api/locations` → 403 with the problem body and code `Auth.PasswordChangeRequired`;
  - without the claim: everything passes;
  - anonymous: passes.
- [X] T040 [P] [US3] In `tests/Features.Tests/Users/JwtTokenServiceTests.cs`, or in new login/refresh handler tests:
  - login, refresh and me answer `mustChangePassword` from the user;
  - the access token carries `iat`.

### Implementation

- [X] T041 [US3] In `src/Features/Users/Handlers/ChangePasswordCommandHandler.cs`:
  - when the caller is an Admin and the target isn't the caller:
    - refuse an Admin target (403 `User.AdminPasswordReset`; map it in `ChangePasswordEndpoint.cs`);
    - otherwise call `user.RequirePasswordChange(now)` with `TimeProvider`, and log `PasswordResetByAdmin` (1024);
  - on a self change, call `user.PasswordChangedByUser()`;
  - make sure the user is loaded with `RefreshTokens`, or revoke them through `IRefreshTokenRepository`.
- [X] T042 [US3] Create `src/Infrastructure/Authentication/SessionValidator.cs`, called from
  `JwtBearerEvents.OnTokenValidated`:
  - read the user's id and `iat` from the principal;
  - load `MustChangePassword` and `SessionsRevokedAt` by primary key (no tracking, two columns);
  - `context.Fail("SessionRevoked")` when the token is older (log `SessionRevoked`, 1105);
  - add the claim `pwd_change_required` when needed.

  Wire it in `src/Infrastructure/AddInfrastructureToDI.cs` (`options.Events`). Check that `JwtTokenService` emits
  `iat` (`JwtRegisteredClaimNames.Iat`), and add it if not.
- [X] T043 [US3] Create `src/Infrastructure/Middleware/PasswordChangeGateMiddleware.cs` (research R5):
  - the allow-list by method and path, with the own id compared to `ClaimTypes.NameIdentifier`;
  - 403 with the same problem body shape as the exception handler, code `Auth.PasswordChangeRequired`;
  - log `PasswordChangeRequiredRefused` (1104) with user id, method and the route template (for example
    `/api/locations/{id}`), not the actual path, so no ids or query strings end up in the field and the entries
    group per endpoint. Fall back to `"unknown"` when no endpoint matched.

  In `src/Infrastructure/Middleware/RequestPipelineExtensions.cs`, add `app.UseMiddleware<...>()` after
  `UseAuthorization()`.
- [X] T044 [US3] Add `bool MustChangePassword` to:
  - `LoginResponse` (`src/Features/Auth/Commands/LoginCommand.cs`);
  - `RefreshTokenResponse` (`src/Features/Auth/Commands/RefreshTokenCommand.cs`);
  - `MeResponse` (`src/Features/Auth/Endpoints/MeEndpoint.cs`): read the claim, or load the user.

  Fill them in `LoginCommandHandler.cs` and `RefreshTokenCommandHandler.cs`.

**Checkpoint**: T037–T040 pass; quickstart §3–4 works locally with real tokens.

---

## Phase 6: User Story 4 - Users change their own name, only an Admin changes an e-mail address (Priority: P3)

**Goal**: FR-024/FR-025 (research R10).

**Independent Test**: quickstart.md §6.

- [X] T045 [P] [US4] In `tests/Features.Tests/Users/UpdateUserCommandHandlerTests.cs`:
  - a non-Admin with a changed e-mail → 400 `User.EmailAdminOnly`, and the name isn't saved;
  - with the same e-mail, the name is saved;
  - an Admin may change any e-mail.
- [X] T046 [US4] In `src/Features/Users/Handlers/UpdateUserCommandHandler.cs`, add the rule before any change, next to
  the `User.IsActiveAdminOnly` check. Note it in the endpoint summary in `UpdateUserEndpoint.cs`.

**Checkpoint**: T045 passes.

---

## Phase 7: Polish & Cross-Cutting Concerns

- [X] T047 [P] Update `CLAUDE.md`:
  - Authentication section: three roles; `Roles(RoleNames.PowerUser, RoleNames.Admin)` for owner actions; the
    password gate.
  - Logging table: check that no new range is claimed (R12 stays within Users, Auth and Locations).
- [X] T048 [P] Update `AuthenticationGuide.md`: roles and how they add up, the Admin reset, `mustChangePassword`, the
  gate's allow-list, and session revocation.
- [X] T049 [P] Update `UserCrudEndpoints.md` with the role on create, the power-user grant and revoke, the reset
  effects and the e-mail rule.
- [X] T050 [P] Add a short note to `specs/011-oso-water-heater/contracts/endpoints.md` and
  `specs/022-oso-high-demand/contracts/endpoints.md` that owner routes exist since spec 025.
- [X] T051 Write the frontend backlog note: what the web app needs, from contracts/endpoints.md:
  - the role picker on create, and the PowerUser switch;
  - the "set password" dialog;
  - the "change your password" screen when `mustChangePassword` is true or a call answers
    `Auth.PasswordChangeRequired`;
  - the PowerUser's setup pages (water heater, High Demand, prices, viewers, meters on and off);
  - profile editing (name only for non-Admins).

  Written to `specs/_backlog/power-user-role.md` in the frontend repo (Roy, 2026-12-16).
- [X] T052 Run `dotnet build` (no new warnings), `dotnet test` and `dotnet format --verify-no-changes`. Compare the
  test count with T001.
- [X] T053 Go through quickstart.md §1–6 locally with the API running. *(2026-12-16, temporary test accounts,
  removed afterwards; §5.6 water heater skipped: needs a real OSO key and would switch the heater.)*
- [ ] T054 After deploy, run quickstart.md §8 in production (Roy).

---

## Dependencies & Execution Order

- **Phase 1 → Phase 2**: T002–T007 block everything. T004 and T006 can run alongside T003.
- **US1 (Phase 3)** needs Phase 2. It is the MVP: roles exist and can be assigned.
- **US2 (Phase 4)** needs Phase 2. The 409 rules in US1 (T018–T019) protect the owner rule, so do US1 first.
  Inside US2, the role checks (T026), owner update (T027), water heater (T028–T030), pricing (T031–T032), viewers
  (T033–T035) and meters (T036) are independent groups.
- **US3 (Phase 5)** needs Phase 2 (T003). It doesn't depend on US1 or US2, and can go in parallel with them.
- **US4 (Phase 6)** needs nothing but the baseline.
- **Polish** comes last. T051 needs the contract to be final.

### Parallel opportunities

- All test tasks marked [P] within a story can be written together. They touch different files.
- After Phase 2:
  - US3 (T037–T044) and US4 (T045–T046) can run alongside US1/US2;
  - inside US2, the groups T027, T028–T030, T031–T032, T033–T035 and T036 touch different slices.
- Polish docs T047–T050 can be written together.

## Implementation Strategy

1. **MVP**: Phase 1–3. Roles exist, the Admin picks one, and owners became PowerUsers. Nothing is restricted yet, so
   this can be deployed on its own without breaking anyone.
2. **Restrict and extend**: Phase 4. Plain Users lose change rights; PowerUsers get the new routes. The frontend must
   handle 403 on the owner actions for plain Users.
3. **Password reset**: Phase 5. Deploy together with the frontend's "change your password" screen. Without it, a
   user who gets a new password from an Admin is stuck on 403s.
4. **E-mail rule**: Phase 6, any time.
5. One PR for the whole spec is fine at this size. If it gets long, split it as above: 1, then 2+4, then 3.
