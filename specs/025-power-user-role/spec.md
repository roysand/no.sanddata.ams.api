# Feature Specification: PowerUser Role and Admin Password Reset

**Feature Branch**: `feature/025-power-user-role`

**Created**: 2026-12-16

**Status**: Draft

**Input**: User description: Roy, 2026-12-16: "I will add a new user role, PowerUser. We now have admin and user. I
think admin create a new user and choose the role, PowerUser or User. PowerUser can add location, which this user own
and can configure. Add/remove/config meter, car etc. In additional admin can change password on a user/poweruser, but
user must change password on 1. login after password reset by admin. All this is web functionality. Power user can
also turn on "high demand" on a heater."

Decided with Roy on 2026-12-16:
- Existing users who own at least one location become PowerUsers, so nobody loses what they can do today.
- Q1 (2026-12-16): a PowerUser sets up prices for the locations they own (price zone, Norgespris agreement, grid
  tariff). The shared price tables stay Admin only.
- Q2 (2026-12-16): a PowerUser can add and remove viewers on the locations they own.
- Roy's own account (`roy@sanddata.no`) stays Admin. An Admin who owns locations also becomes a PowerUser underneath,
  so if Admin is ever removed from the account, it falls back to PowerUser.
- Every user can change their own first and last name. That already works today; only the web app is missing it.
  Changing an e-mail address (the sign-in name) becomes Admin only (Roy, 2026-12-16).
- The car (EV charger) is left out. The Zaptec login is one login for the whole server, so a PowerUser can't connect
  their own charger yet. That comes with `specs/_backlog/device-credentials-and-polling.md`.

## Background: what exists today

- Two roles: Admin and User (spec 003). Admin can do everything a User can.
- Every link between a user and a location is owner or viewer (spec 006). Only an Admin links users to locations.
- **Any** signed-in user can create a location, which they then own (spec 005), and add meters to it. An owner can
  change the location's name, address and active flag, a meter's comment, and whether the charger counts with the
  house (spec 016).
- Connecting, changing and removing the OSO water heater (spec 011) and switching High Demand (spec 022) are Admin
  only.
- All accounts are created by an Admin, who picks the first password. A user can change their own password with
  their current one. An Admin can already set another account's password without knowing it, but nothing makes the
  user change it afterwards, and the user's sessions keep working.
- Every user can change their own first name, last name and e-mail address; an Admin can change anyone's.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Three roles, and the Admin picks one (Priority: P1)

The system gets a third role, PowerUser, between User and Admin. A PowerUser can do everything a User can, and an
Admin everything a PowerUser can. When an Admin creates an account they choose User or PowerUser, and later they can
switch an account between the two. Making someone an Admin, or taking it away, works as today.

When the change goes live, every existing account that owns at least one location becomes a PowerUser, Admins
included (they keep Admin on top). Everyone else keeps their role.

**Why this priority**: every other story depends on the role.

**Independent Test**: as Admin, create one User and one PowerUser, read both back with their roles, switch the User to
PowerUser and back. Check that an account that owned a location before the change is now a PowerUser.

**Acceptance Scenarios**:

1. **Given** an Admin, **When** they create an account and choose PowerUser, **Then** the account is a PowerUser.
2. **Given** an Admin, **When** they create an account without choosing a role, **Then** it is a User, as today.
3. **Given** a User, **When** an Admin makes them a PowerUser, **Then** they can do PowerUser things from their next
   sign-in or token refresh, the same way an Admin grant takes effect today.
4. **Given** existing data, **When** the change is applied, **Then** each account that owns a location becomes a
   PowerUser (an Admin keeps Admin on top), and accounts that own none keep their role.
5. **Given** a User or a PowerUser, **When** they try to create an account or change anyone's role, **Then** it is
   refused (403).
6. **Given** any account, **When** someone reads it (the user list, one user, the caller's own profile), **Then** its
   role shows as User, PowerUser or Admin.

---

### User Story 2 - Only PowerUsers and Admins create and set up locations (Priority: P1)

A PowerUser creates a location and becomes its owner. On a location they own, a PowerUser can do what an owner can do
today, and also:
- add meters, and turn a meter off and on again;
- connect, change and remove the OSO water heater, and set its subscription key's expiry date;
- turn the heater's High Demand on and off;
- change the location's price zone and Norgespris agreement, and choose its grid tariff (from the tariffs an Admin
  has set up);
- add other accounts as viewers of the location, and remove them.

A User can only look at the locations they are linked to. They can no longer create locations or meters, or change
anything on a location. Only a PowerUser or an Admin can own a location.

**Why this priority**: this is what the role is for.

**Independent Test**: as a PowerUser, create a location, add a meter, connect a water heater and switch High Demand on
and off. As a User, try the same and confirm each is refused.

**Acceptance Scenarios**:

1. **Given** a PowerUser, **When** they create a location, **Then** it is created as today (with its sensor key, shown
   once) and they own it.
2. **Given** a User, **When** they try to create a location or a meter, **Then** it is refused (403).
3. **Given** a PowerUser who owns a location, **When** they add a meter, or turn one off or on, **Then** it is done.
4. **Given** a PowerUser who owns a location, **When** they connect, change or remove its water heater, **Then** it
   works as it does for an Admin today, including the checks against OSO and the key's expiry reminder.
5. **Given** a PowerUser who owns a location with a heater, **When** they switch High Demand on or off, **Then** it
   works as it does for an Admin today.
6. **Given** a PowerUser who is only a viewer of a location, or isn't linked to it, **When** they try any of the
   above on it, **Then** a viewer gets 403 and someone not linked gets 404, as the charger's "count with the house"
   switch does today (spec 016). The owner's location update (name, address, active, and now zone and Norgespris)
   keeps its spec 006 answer: 404 for a viewer and for someone not linked.
7. **Given** an Admin, **When** they link a User to a location as owner, **Then** it is refused (409) with a message
   that the account must first be made a PowerUser. Linking a User as viewer works as today.
8. **Given** a PowerUser who owns one or more locations, **When** an Admin tries to make them a User, **Then** it is
   refused (409) with a message saying the account owns locations. The Admin first moves ownership or makes the links
   viewer links.
9. **Given** a PowerUser who owns a location, **When** they change its price zone, Norgespris agreement or grid
   tariff, **Then** it is saved, with the same checks as when an Admin does it today. **When** they try to change the
   shared price tables (grid tariffs, their rates and capacity steps, price rates, Norgespris rates), **Then** it is
   refused (403).
10. **Given** a PowerUser who owns a location, **When** they add an account as viewer by its e-mail address, **Then**
    that account can see the location. **When** they remove a viewer, **Then** the viewer no longer sees it.
11. **Given** a PowerUser who owns a location, **When** they try to add an owner, make a viewer an owner, or remove
    or change an owner's link (their own included), **Then** it is refused (403). Owner changes stay Admin only.
12. **Given** an Admin, **When** they do any of the above on any location, **Then** it works as today.

---

### User Story 3 - An Admin sets a new password, and the user picks their own (Priority: P1)

An Admin can set a new password for a User or a PowerUser, for example when someone has forgotten theirs. The user
then signs in with it, but must choose a new password before they can do anything else. The same applies to a new
account: the first password comes from the Admin, so the user changes it at first sign-in.

Setting a new password signs the user out everywhere: sessions that were open can no longer be used or renewed.

**Why this priority**: today a forgotten password can only be fixed in the database.

**Independent Test**: as Admin, set a new password for a User. Sign in as that user: the sign-in says a change is
needed, and every other call is refused. Change the password, and everything works again. The user's earlier
session no longer works.

**Acceptance Scenarios**:

1. **Given** an Admin, **When** they set a new password for a User or a PowerUser, **Then** it is saved, and the
   user must change it at their next sign-in.
2. **Given** an Admin, **When** they create an account, **Then** the user must change the password at their first
   sign-in.
3. **Given** a user who must change their password, **When** they sign in with the right password, **Then** the
   sign-in succeeds and clearly says a change is needed.
4. **Given** a user who must change their password, **When** they call anything except changing their own password,
   reading who they are signed in as (the sign-in's own info: e-mail, roles, the change flag) or renewing their
   session, **Then** it is refused (403) with a stable error
   code the web app can recognise.
5. **Given** a user who must change their password, **When** they change it (giving the password from the Admin as
   the current one), **Then** the requirement is cleared and everything they are allowed to do works again.
6. **Given** a user who must change their password, **When** they try to keep the same password, **Then** it is
   refused (400).
7. **Given** a user who was signed in before the Admin set a new password, **When** they make a call or renew their
   session with what they had, **Then** it is refused (401).
8. **Given** a User or a PowerUser, **When** they try to set someone else's password, **Then** it is refused (403).
9. **Given** an Admin, **When** they try to set another Admin's password this way, **Then** it is refused (403). Each
   Admin changes their own.
10. **Given** an account that existed before this change, **When** its user signs in, **Then** no change is required.

---

### User Story 4 - Users change their own name, only an Admin changes an e-mail address (Priority: P3)

Every user (User, PowerUser and Admin) can change their own first and last name, as today. Changing an e-mail
address, which is the sign-in name and how a PowerUser finds someone to add as viewer, becomes Admin only.

**Why this priority**: the name part already works; the e-mail rule is a small tightening.

**Independent Test**: as a User, change your own first and last name and read them back; then try to change your own
e-mail address and confirm it is refused. As Admin, change a user's e-mail address.

**Acceptance Scenarios**:

1. **Given** any signed-in user, **When** they change their own first and last name, **Then** the new name is saved.
2. **Given** a User or a PowerUser, **When** they send their own e-mail address unchanged with the new name, **Then**
   the name is saved.
3. **Given** a User or a PowerUser, **When** they try to change their own e-mail address, **Then** it is refused (400)
   with a clear message that only an Admin can change it.
4. **Given** an Admin, **When** they change anyone's e-mail address, their own included, **Then** it is saved, with
   the same check against duplicates as today.
5. **Given** a non-Admin, **When** they try to change someone else's name, **Then** they get 404, as today.

---

### Edge Cases

- A User who already owns a location when the change goes live becomes a PowerUser, so no location is left without
  someone who can set it up.
- An Admin who is also an owner keeps every right; making an Admin a "User" or "PowerUser" is not how Admin is
  removed. Revoking Admin works as today, and the account then keeps (or falls back to) the User/PowerUser role it
  had.
- Removing Admin from someone who owns locations and would end up as a User: the same 409 as in User Story 2,
  scenario 8.
- A PowerUser who turns a meter off: readings for that meter stop being accepted, as when an Admin does it. History is
  kept. Deleting meters (or locations) stays out of scope.
- A user who must change their password and whose role changes meanwhile: the role change takes effect at their
  next token refresh or sign-in, as any role change does. Changing the password itself needs no new sign-in.
- The sensor key (rotate, switch off) stays Admin only, as today.
- The Admin's new password follows the same password rules as any other password.
- A PowerUser adding a viewer by e-mail learns whether an account with that address exists. That is accepted: only
  PowerUsers can ask, and all accounts are created by an Admin.
- Revoking Admin from `roy@sanddata.no` (or any Admin who owns locations) leaves a PowerUser, because of FR-005.

## Requirements *(mandatory)*

### Functional Requirements

**Roles**

- **FR-001**: The system MUST have three roles: User, PowerUser and Admin. PowerUser MUST include everything User may
  do; Admin MUST include everything PowerUser may do.
- **FR-002**: An Admin MUST be able to choose User or PowerUser when creating an account. Without a choice the account
  MUST be a User.
- **FR-003**: An Admin MUST be able to switch an account between User and PowerUser. Only Admins may change roles.
- **FR-004**: The role MUST be shown wherever an account is read (user list, one user, the caller's own profile) and
  MUST be carried in the sign-in, so the web app can show or hide PowerUser actions.
- **FR-005**: When the change is applied, every existing account that owns at least one location MUST become a
  PowerUser. An Admin among them keeps Admin. No other account changes role.

**Who may create and set up locations**

- **FR-006**: Creating a location and creating a meter MUST be allowed only for PowerUsers and Admins.
- **FR-007**: Only a PowerUser or an Admin may own a location. Linking a User as owner MUST be refused (409), and so
  MUST making an account that owns locations a User (409).
- **FR-008**: Every action an owner may do today (spec 006, spec 016) MUST from now on need the PowerUser role as well
  as the owner link. Because of FR-005 and FR-007, every owner is a PowerUser or an Admin.
- **FR-009**: A PowerUser who owns a location MUST be able to turn its meters off and on.
- **FR-010**: A PowerUser who owns a location MUST be able to connect, change and remove its OSO water heater, and set
  the key's expiry date, with the same checks and results as an Admin has today (spec 011, spec 015).
- **FR-011**: A PowerUser who owns a location MUST be able to switch the heater's High Demand on and off, with the
  same checks and results as an Admin has today (spec 022).
- **FR-012**: For the owner actions in FR-009 to FR-011, FR-013's pricing and FR-014, a viewer MUST get 403 and
  someone not linked to the location MUST get 404. The same 404 applies to a location that doesn't exist. The owner's
  location update keeps today's answer (spec 006): 404 for a viewer as well.
- **FR-013**: A PowerUser who owns a location MUST be able to change its price zone and Norgespris agreement and
  choose its grid tariff, with the same checks as an Admin has today. To choose, they MUST be able to read the list of
  grid tariffs. Changing the shared price tables (grid tariffs, rates, capacity steps, price rates, Norgespris rates)
  MUST stay Admin only.
- **FR-014**: A PowerUser who owns a location MUST be able to add an existing account as viewer, by e-mail address,
  and remove viewers. Adding or removing owners and changing a link's role MUST stay Admin only. An e-mail address
  with no account, or an account already linked to the location, MUST be refused with a clear message (404 and 409).
- **FR-015**: Everything a User could see before MUST still be visible to them. Only the ability to change things
  moves to PowerUser.

**Own name and e-mail**

- **FR-024**: Every signed-in user MUST be able to change their own first and last name (unchanged from today).
- **FR-025**: Only an Admin MUST be able to change an account's e-mail address. A non-Admin request that changes it
  MUST be refused (400) without saving anything.

**Password reset by an Admin**

- **FR-016**: An Admin MUST be able to set a new password for a User or a PowerUser. It MUST NOT be possible this way
  for an Admin account.
- **FR-017**: After an Admin sets a password, and for every account an Admin creates, the user MUST be required to
  change the password before doing anything else.
- **FR-018**: Sign-in MUST succeed with the right password and MUST say when a password change is required.
- **FR-019**: While a change is required, every call MUST be refused (403, one stable error code) except changing the
  user's own password, reading who they are signed in as (e-mail, roles and the change flag) and renewing their
  session. There is no sign-out call; the web app signs out by dropping its tokens. Reading the full account (name,
  locations) waits until the password is changed.
- **FR-020**: Changing the password MUST clear the requirement. The new password MUST differ from the current one.
- **FR-021**: When an Admin sets a password, every session the user had MUST stop working at once: calls with it
  are refused (401), and it can't be renewed.
- **FR-022**: Accounts that exist before this change MUST NOT be required to change their password.
- **FR-023**: Each password set by an Admin, each role change, and each refused call because a change is required
  MUST be logged with who did it and for which account, never the password itself.

### Key Entities

- **Role**: User, PowerUser or Admin. One account holds User or PowerUser, and may also hold Admin.
- **Account (user)**: gains a "must change password" mark, set when an Admin creates the account or sets its
  password, and cleared when the user changes it.
- **Location link** (spec 006): unchanged, owner or viewer. New rules: an owner must be a PowerUser or an Admin, and
  an owner who is a PowerUser may add and remove viewers.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: An Admin can create a PowerUser account in one step, and that person can create a location, add a meter
  and connect the water heater without any Admin help.
- **SC-002**: A User can't change anything on any location: every change attempt is refused, and everything they
  could see before is still visible.
- **SC-003**: After the change goes live, every account that owned a location before can still do everything it could
  do before.
- **SC-004**: A user who has forgotten their password is back in, with a password only they know, after one Admin
  action and one password change.
- **SC-005**: After an Admin sets a new password, sessions that were open no longer work at once.
- **SC-006**: A user who must change their password can do nothing else until they have changed it.

## Assumptions

- Accounts are still created only by an Admin. There is no self sign-up and no "forgot password" email.
- The Admin tells the user the password they set, outside the system.
- A role change takes effect at the user's next sign-in or session renewal, as Admin grants do today (spec 003). The
  one exception is the password reset, which takes effect at once (FR-021).
- "Remove a meter" means turning it off. Deleting meters, like deleting locations, stays out of scope
  (`specs/_backlog/delete-location.md`).
- The EV charger (connect, remove) stays Admin only until per-location charger logins exist
  (`specs/_backlog/device-credentials-and-polling.md`). The "count the charger with the house" checkbox stays an
  owner action (now a PowerUser who owns the location).
- The sensor key stays Admin only, as today.
- The web app is built separately (frontend project). A backlog note there describes what it needs: the role picker,
  the PowerUser actions, the Admin's "set password" and the "change your password" screen after sign-in.
