# Data Model: PowerUser Role and Admin Password Reset (spec 025)

One migration, `AddPowerUserRole` (research R11).

## Role (seed data)

| Name | Description | New? |
|---|---|---|
| Admin | Manages users, roles and location links | |
| User | Uses own account and own locations | |
| PowerUser | Creates and sets up own locations | **new**, fixed id, seeded via `HasData` |

`RoleNames.PowerUser = "PowerUser"` in `Domain.Common`.

Roles add up (research R1): every account holds User. PowerUser and Admin are added on top.

## User (changed)

| Field | Type | Rule |
|---|---|---|
| `MustChangePassword` | bool, not null, default false | Set when an Admin creates the account or sets its password. Cleared when the user changes their own password. Existing rows: false. |
| `SessionsRevokedAt` | timestamp (UTC), nullable | Set to now (whole seconds) by an Admin reset. Access tokens issued before it are refused. |

Domain methods (no public setters for the new fields):
- `RequirePasswordChange(DateTime nowUtc)` for an Admin reset: sets both fields and revokes every active refresh token.
- `PasswordChangedByUser()` clears `MustChangePassword`.
- Creation by an Admin sets `MustChangePassword = true`.

## UserLocation (unchanged table, new rules)

- An `Owner` link needs the user to hold PowerUser or Admin (409 otherwise).
- An account that owns a location must keep PowerUser or Admin: removing PowerUser (without Admin) or Admin (without
  PowerUser) → 409.
- A PowerUser owner may add and remove `Viewer` links on their location. `Owner` links stay Admin only.

## Meter (changed behaviour only)

`SetActive(bool)` is new. `IsActive` already exists, and readings for inactive meters are already refused.

## Location (changed behaviour only)

The owner's update may now also change `Zone` and `HasNorgesPriceAgreement`. `SerialNumber` and the sensor key stay
Admin only.

## Data migration (FR-005)

```sql
INSERT INTO "UserRole" ("UserId", "RoleId", "AssignedAt")
SELECT DISTINCT ul."UserId", '<PowerUser role id>', now()
FROM "UserLocation" ul
WHERE ul."Role" = <Owner>
  AND NOT EXISTS (SELECT 1 FROM "UserRole" ur
                  WHERE ur."UserId" = ul."UserId" AND ur."RoleId" = '<PowerUser role id>');
```

The table names, schema and the stored form of `LocationRole` are taken from the model snapshot when the migration is
written.

## State: password change required

```text
created by Admin ─┐
                  ├─► MustChangePassword = true ──(user changes own password)──► false
Admin sets pwd ───┘        │
                           └─ every call except me / refresh / own password → 403 Auth.PasswordChangeRequired
Admin sets pwd ──► SessionsRevokedAt = now; refresh tokens revoked; older access tokens → 401
```
