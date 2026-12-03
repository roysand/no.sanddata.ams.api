# Backlog: Back up the production database

Status: idea, not specified yet. Found on 2026-12-03 while reviewing what the API needs before more home devices
(such as the Toshiba heat pump) are connected. Roy asked for this note. Discuss the open questions below before
running `speckit-specify`. Mostly server and deployment work, with little or no API code.

## Why

Production has one Postgres (TimescaleDB) container on one Docker volume (`postgres_data`) on one Hetzner VPS, and
nothing backs it up. The only mention of backups is a best-practice line in `DatabaseMigrations.md`.

- **Some data can't be fetched again.** OSO keeps no history, so the water heater samples
  (`WaterHeaterPowerSample`, spec 011/020) are the only record. The meter readings (`Measurement`) are only
  in this database. Spot prices, exchange rates and Zaptec sessions can mostly be read again.
- **Every merge to `main` changes the live database.** `docker-publish.yml` deploys and the API applies migrations at
  startup (`RunMigrationsAtStartup: true`). A bad migration has nothing to roll back to.
- **Some settings exist only here.** Users, locations, API keys, encrypted OSO keys, grid tariffs, capacity steps
  and location pricing were entered by hand.

## What a first version could be

1. **A nightly `pg_dump`** of `appdb` (custom format, `-Fc`). Run it as a cron job on the server or as a small
   container in `compose.prod.yaml`. TimescaleDB needs care: it should be restored with
   `timescaledb_pre_restore()` / `timescaledb_post_restore()`, and the dump and restore must use the same Timescale
   version.
2. **Keep it off the server.** Use a Hetzner Storage Box, or an S3-compatible bucket such as Hetzner Object Storage,
   so a lost VPS doesn't take the backups with it. Encrypt the copy, because it holds password hashes and the
   encrypted OSO keys.
3. **Keep old copies.** For example: 7 daily, 4 weekly and 6 monthly.
4. **A restore that has actually been tested.** Write down the restore steps, for example in
   `DockerDeployment.md`, and do one real restore into a scratch database. A backup that has never been restored
   proves nothing.
5. **Maybe: a backup just before each deploy** that has a new migration, run by the deploy job before `docker
   compose up`.

## Also back up outside the database

- **`WATER_HEATER_KEY_ENCRYPTION_KEY`** from the server's `.env`. Without it the OSO keys in the backup can't be
  decrypted, and every heater has to be connected again (see `compose.prod.yaml`). Keep it apart from the database
  backup, for example in a password manager.
- The rest of `.env`, the `Caddyfile` and `compose.prod.yaml` on the server. The pipeline doesn't copy them (see
  `DockerDeployment.md`).

## Open questions for Roy

- Where should backups go: a Storage Box, Object Storage or somewhere else? How much a month is acceptable?
- How long should copies be kept?
- How would Roy like to hear about a failed backup? (This ties into the device health / alerting idea, which
  doesn't have a note yet.)
- Is an hour of lost data acceptable (nightly dump), or is point-in-time recovery (WAL archiving, for example with
  pgBackRest) worth the extra setup?
