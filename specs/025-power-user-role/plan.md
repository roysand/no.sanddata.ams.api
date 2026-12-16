# Implementation Plan: PowerUser Role and Admin Password Reset

**Branch**: `feature/025-power-user-role` | **Date**: 2026-12-16 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/025-power-user-role/spec.md`

## Summary

**Roles.** A third role, PowerUser, is added as a role row on top of User, the same way Admin is today (research R1):
- the Admin picks the role when creating an account, and has a grant/revoke pair like the Admin one;
- the migration gives PowerUser to every account that owns a location (Roy's included).

**Owner actions** need PowerUser or Admin on the endpoint, plus the existing owner check in the handler (R2). A User
can only look.

**New routes for PowerUsers** go under `/api/locations/{id}/...`, so they can set up their own locations (R3, R7–R9):
- water heater and High Demand;
- price zone, Norgespris agreement and location pricing, plus reading the grid tariffs;
- adding and removing viewers;
- turning meters off and on.

They use the handlers the admin routes already use, which gain an `IsAdmin` flag and the owner check.

**Admin password reset** uses the existing call (`PUT /api/users/{id}/password`), which now also:
- marks the account "must change password";
- revokes its refresh tokens;
- stamps `SessionsRevokedAt`.

A JWT `OnTokenValidated` hook refuses older access tokens (401) and flags accounts that must change their password.
A middleware then lets only `me`, `refresh` and the own password change through (R4–R6). New accounts start flagged.

**E-mail changes** become Admin only (R10).

## Technical Context

**Language/Version**: C# / .NET 11 (per `CLAUDE.md`; the constitution still says .NET 10).

**Primary Dependencies**:
- ASP.NET Core JWT bearer (`JwtBearerEvents`) and FastEndpoints (`Roles(...)`);
- FluentValidation;
- EF Core;
- BCrypt.Net-Next (unchanged);
- the custom CQRS with `Cqrs.SourceGenerator`.

**Storage**: PostgreSQL through EF Core. One migration (R11):
- the PowerUser role seed;
- two `User` columns;
- a data step that makes location owners PowerUsers.

**Testing**: xUnit + NSubstitute.
- Handler tests for roles, links, viewers, meter active, pricing and water heater owner checks, password reset and
  e-mail.
- Middleware tests for the password gate.
- HTTP pipeline tests with the in-process FastEndpoints host:
  - 403 for a User on owner routes;
  - 401 for a token older than a reset;
  - 403 `Auth.PasswordChangeRequired`.

**Target Platform**: Linux container on the Hetzner VPS.

**Project Type**: web service (REST API). The web UI is a separate repo.

**Performance Goals**: no visible change. The JWT hook adds one primary-key read of two columns per signed-in
request (R4). Sensor ingestion uses API keys and is unaffected.

**Constraints**:
- The frontend's existing admin routes keep working unchanged (R3).
- `roy@sanddata.no` is not asked to change password (FR-022).
- An Admin reset ends sessions at once (FR-021).

**Scale/Scope**: a handful of accounts and locations.

## Constitution Check

_GATE: Must pass before Phase 0 research. Re-check after Phase 1 design._

| Principle | How the plan meets it | Status |
|---|---|---|
| I. Clean layering | Role name and `User` fields/methods in Domain. The JWT hook and the gate middleware in Infrastructure, with no Features types (path allow-list). Handlers and endpoints in Features. | ✅ |
| II. Vertical slices | Viewer handlers are new in `Locations`, not borrowed from `Users` (R8). Water heater and pricing routes reuse their own slice's handlers. | ✅ |
| III. Results over exceptions | Every new refusal is a `Result` error with a stable code (`User.OwnsLocations`, `User.NotPowerUser`, `User.AdminPasswordReset`, `User.EmailAdminOnly`, `Location.AlreadyLinked`, …). The middleware writes the 403 directly, as HTTP wiring. | ✅ |
| IV. Validate at the boundary | New validators: create-user role value, viewer e-mail, meter active body, owner update's zone. Handlers check only business rules (ownership, invariants). | ✅ |
| V. CQRS | New commands (grant/revoke PowerUser, add/remove viewer, set meter active) and queries (members, one location's pricing) are registered by the generator. No query writes. | ✅ |
| VI. Logging | New `LoggerMessage` events in the Users, Auth and Locations ranges (R12). Ids only, never passwords or e-mail addresses. | ✅ |
| VII. Manual mapping | Additions to the existing static mappers (Users, Locations, Meters). | ✅ |
| VIII. Minimal footprint | No new framework, no cache, no settings. Admin routes are reused, not rewritten. Self password change doesn't end other sessions (not asked for). | ✅ |
| Stack: migrations | One migration with the entity changes, in the same commit. | ✅ |
| Workflow | `dotnet build` without new warnings, `dotnet test`, `dotnet format --verify-no-changes`. | ✅ |

**Gate: pass.** **After Phase 1 design:** still a pass.

## Project Structure

### Documentation (this feature)

```text
specs/025-power-user-role/
├── plan.md              # This file
├── research.md          # Phase 0: R1–R12
├── data-model.md        # Phase 1: Role seed, User fields, link rules, migration
├── quickstart.md        # Phase 1: local and production checks
├── contracts/
│   └── endpoints.md     # Changed and new endpoints, error codes
├── checklists/requirements.md
└── tasks.md             # Phase 2 (/speckit-tasks)
```

### Source Code (repository root)

**Domain**
- `src/Domain/Common/RoleNames.cs` (changed): `PowerUser`.
- `src/Domain/Common/Entities/User.cs` (changed): `MustChangePassword`, `SessionsRevokedAt`, reset and change methods.
- `src/Domain/Common/Entities/Meter.cs` (changed): `SetActive`.

**Infrastructure**
- `Authentication/` (new): the session check for `JwtBearerEvents.OnTokenValidated` (R4).
- `Middleware/PasswordChangeGateMiddleware.cs` (new): R5.
- `Middleware/RequestPipelineExtensions.cs` (changed): adds the gate after `UseAuthorization`.
- `AddInfrastructureToDI.cs` (changed): wires `OnTokenValidated`.
- `Database/Configuration/RoleConfiguration.cs` (changed): PowerUser seed.
- `Database/Configuration/UserConfiguration.cs` (changed): the new columns.
- `Database/Migrations/*_AddPowerUserRole.cs` (new): schema and data step.

**Features**
- `Auth/`: login, me and refresh answers gain `mustChangePassword`.
- `Users/`:
  - create with role;
  - grant/revoke PowerUser endpoints and handlers;
  - the 409 rules in RevokeAdmin and the owner link;
  - password reset effects and the Admin-on-Admin refusal;
  - e-mail Admin only.
- `Locations/`:
  - `Roles(PowerUser, Admin)` on create and owner update;
  - zone and Norgespris fields on the owner update;
  - members, add viewer and remove viewer.
- `Meters/`: roles on create and comment; set active (new).
- `WaterHeaters/`: commands gain `IsAdmin`; handlers gain the owner check; new owner routes (settings, connect,
  remove, key expiry, High Demand).
- `Pricing/`: owner routes for one location's pricing (read and set); `GET /api/grid-tariffs`.
- `EvChargers/`: `Roles(PowerUser, Admin)` on the include switch.

**Tests** (`tests/Features.Tests/`)
- `Users/`: roles, reset, e-mail, the 409 rules.
- `Locations/`: viewers, owner update with zone.
- `Meters/`: active, roles.
- `WaterHeaters/`: owner checks on connect, remove, expiry and High Demand.
- `Pricing/`: owner pricing.
- `Authentication/`: session revocation hook.
- `Middleware/`: password gate.
- `Http/`: role 403s, 401 after reset, gate 403.
- `Database/`: migration data step, where existing migration tests do this.

**Structure Decision**: everything goes into existing slices. Only two pieces of plumbing are new: the token hook and
the gate. Both are in Infrastructure, next to the API-key handler and the existing request middleware.

**Docs to update**:
- `CLAUDE.md` (roles line);
- `AuthenticationGuide.md` (roles, reset, password gate);
- `UserCrudEndpoints.md` (new user endpoints);
- spec 011/022 contracts: note the owner routes.

## Complexity Tracking

No constitution violations to justify.
