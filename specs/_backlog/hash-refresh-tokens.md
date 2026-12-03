# Backlog: Store refresh tokens hashed

Status: idea, not specified yet. Found on 2026-12-03 while writing spec 023 (database backups); Roy decided to do it
as its own change (option C of the spec's encryption question, together with encrypting the copies). Discuss before
running `speckit-specify`.

## Why

The `RefreshToken` table stores each refresh token in plain text (`Token`, and the next one in `ReplacedByToken`).
`RefreshTokenCommandHandler` looks a token up by its value (`rt.Token == command.RefreshToken`). A refresh token is
valid for `RefreshTokenExpirationDays` (14) and gets a new access token, so anyone who can read the table can sign in
as any user with an active token, without a password:

- a leaked database backup (spec 023 encrypts the copies, which covers this case, but only for the copies);
- someone with database access (the SSH tunnel, `docker exec` on the server, a scratch restore on a laptop);
- a SQL injection or a bug that exposes rows.

API keys are already stored as a hash (`ApiKeyCrypto`, `ApiKey.KeyHash`), so the pattern exists in the project.

## What a first version could be

1. Store a hash of the token instead of the token: SHA-256 of the random token is enough (tokens are long random
   values, not passwords, so no BCrypt and no salt are needed). Look tokens up by the hash; the unique index moves to
   the hash column.
2. `ReplacedByToken`: store the hash too, or drop the column if nothing reads it (check reuse detection first).
3. Existing tokens: easiest is to revoke them all in the migration, so every user signs in once more. Or hash the
   existing values in the migration so nobody is signed out. Decide in the spec.
4. Tests for login, refresh, rotation, revoke and an expired token.

## Open questions for Roy

- Sign everyone out once (revoke all), or hash the existing tokens in the migration?
- Do it before spec 023 is deployed, or after? (Spec 023 encrypts the copies anyway, so the order doesn't matter for
  backups.)
