# Backup and Restore

How the production database is backed up, and how to get it back. Design:
[spec 023](specs/023-database-backups/spec.md).

## 1. Overview

| | |
|---|---|
| What | The whole production database `appdb` (`pg_dump -Fc`), encrypted with `age` on the server |
| When | Every night at 03:15 Oslo time (systemd timer on the Hetzner server) |
| Where | Azure Blob storage, container `ams-db-backups` |
| How long | 7 daily, 4 weekly (Sundays) and 6 monthly (the 1st) copies; Azure deletes the older ones |
| Who is told | Healthchecks.io notifies on a failed run, and when no run has succeeded for about 25 hours |

Blob names and the upload credential: [blob-layout.md](specs/023-database-backups/contracts/blob-layout.md).
The job's files, settings and exit codes: [backup-job.md](specs/023-database-backups/contracts/backup-job.md).

## 2. Keys and secrets

**Public key** (not a secret): `age1pq1n6fpp2sxkcpt93nyz6d22zeynn44cla3ehv54y4t599rvvameachxudt079wsnwx5s3e2ua7d8vzrl0cw3xtjfglu2s337yssyyqwx4g3zma4dhv92cqsdy6xqrrr99gj35ddt2ytdyvcr9s56ekpfxnkuf6kvldk6nrp7a3u7cc0cuhfnv05kw47ymv5q908mpjlf3uhzsmck33sz2hm55harczj755y87fnpq86avs76qhp9qgerku2da7s8cr0nrk99deu8p22w5ns74y0w47gsglcmyzsy2mgafszd73fjhfw4f3cersu5gxm4h4rrxq0pw5gkh9ydg0q6dskxrcpsuavaghnxmhk0zprcjgjam9w6egffyugyz7ug3dkfy8kf6z2tayjjw62f43ms3zls5m5x9fkj2j2zudhg2c6jr035pj2lckr66sh8vlpyn443r06yr24a0zjexy8n6l5ptx2sfz9zzfv3ytn0sqqcauusy7hjasygp5d25n0892t0u26afsyauxruyqkxcgvc3xyh0yy5zk7s5rs02pdx08qta6gpadsm92lskrp65mt6yyen6qzrjzgdt3w6zex8yjxmegjqnahw89ljaq2rq2a9pzea3s0jd239qw3frma6fk73vza8eqgv9c2hzynwk37ay04gmr6qzcw54t5vcldjcjyy6822armeqhzsyeftuwegjulv2cel9j706hthre2xqt5q98x73nqq2t2uhty9zwqpz0w45jctxqsde99vd8ers5z0r949fsw5mtuz6zkajmtftu30x8lx7urs90pturl42r8shkv62jfdh5h4e2pq3qmwm2va0y03n3rpmjaunxkk364zzxe2nhgtdv03xted3nj7d379mp8xm7pru9jp0kkqn5yyff8wxvwnj4yexf0sjrckj5vk6knsmf5ghrw9ajryga273xk56zjghv0khzp8n2avnr97t3dlq8zqetskcejyj4cs3q6fekh2gu9suszs0g029j2ktzmw7zjzjtezme0kjq4xe2ny4k0zsd9kev3y9hkt9dkfstxy6tga37ntnjl3c6ya78y2cmvpm7x4xfq7k97589t6uq55dr2x9vm7kx9u3uraxh0l84grc4r3r5x6ejhxjxh0wrh9gck6r4uw9kw5s23q5uckl5pgfgrgh82e38nepdkd4jkhmxrrl9xt94se9wvdclyjavkg02wjz3dnp75cdjqvfzkajuqf4h02wt3vmeqygda5a4k6g2amzqseuw8gjug69mfdxtesdfzx9skxajkeeq5zcnh9k8v3nzgpxcd5dxxfs9dzje7zpq0tqv3fvn0p8h9x8xxgyl3y54a8d2zfzvh65swz27zjr7vjmfq5p38ygk2mgus8jlvcj78cv548fev2fzzshkc20wfjwc7gu9dfqfwdcg29ra03edykrs4gadalr6zweq26xcywf4mqvek5vvqfatlu9f0n5s8gvz5m9pkq6t62uch29uzmzak3c6skafh2dlw5gxzyx590cj0tlgszc5gj58pwyqclj4cpwz8dwyjn8qe2p6s4qz459rtgusv7rna32lpa7xg5y4znjze5r4y80gw4dr82jnx2w2dprg0wu8xnp5fryezk3hpvs96z5ugtwwz8mk77lglcv4c54yugkgehmatz5e3sm9n4e0cfejjmwcht3u9rc7q88ft927vufs798xxfma2nc32g54ajdy32586863vyc4ghc54tzd6pn6k8yns6nqkgysjhzxppn6hgp58eth6pk2qpaaqa0w4p2txqunpxe5aml450m4r2lepn9qsyn0u7j2mgqjx93tz5m7n86e6zsm050us83m0l9a2pgr79e4lwqjcgxv4q9ahnsyaphv2yh5t07axxjs2l38faypjrazp3c43exep5m3p58y`

Make the key pair once, on the Mac:

```bash
brew install age
age-keygen -o ams-backup-key.txt
```

**Windows (PowerShell):** `winget install FiloSottile.age`, then the same `age-keygen` command. Delete the file with
`Remove-Item ams-backup-key.txt`.

> The key may be a post-quantum one (`age1pq1…`). Such a key needs `age` **1.3.0 or newer**, on the server and
> on the machine that restores. Check with `age --version` on both. Older versions refuse the key, and the
> backup would then fail at the encryption step. Ubuntu 24.04's `apt` package is 1.1.1, so on the server install
> the release binary (section 5) instead of using `apt`.

1. **First**, create a password manager item named **AMS production secrets** and save the whole content of
   `ams-backup-key.txt` in it. Without the private key no copy can ever be read.
2. Check that the item is saved, then delete the file: `rm -P ams-backup-key.txt`.
3. Write the public key (`age1…`) above.

The item holds everything a rebuild needs that is not in the copies:

- the backup private key (`AGE-SECRET-KEY-1…`);
- `WATER_HEATER_KEY_ENCRYPTION_KEY` (without it, the OSO keys in a copy can't be decrypted);
- the full content of `/opt/ams-api/.env`, `/opt/ams-api/backup.env` and `/opt/ams-api/Caddyfile`;
- the Storage Account's name and the SAS expiry date.

## 3. Azure setup

Once, from a machine with the Azure CLI, in the repository root. The account name must be globally unique, 3–24
lower-case letters and digits.

```bash
az login
RG=<resource-group>
ACCOUNT=<storage-account>

az group create --name "$RG" --location norwayeast
az storage account create --name "$ACCOUNT" --resource-group "$RG" --location norwayeast \
  --kind StorageV2 --sku Standard_LRS --access-tier Hot \
  --allow-blob-public-access false --min-tls-version TLS1_2 --https-only true

# Your own sign-in needs a data role to list and download copies. It can take a few minutes to apply.
az role assignment create --role "Storage Blob Data Contributor" \
  --assignee "$(az ad signed-in-user show --query id -o tsv)" \
  --scope "$(az storage account show --name "$ACCOUNT" --resource-group "$RG" --query id -o tsv)"

az storage container create --account-name "$ACCOUNT" --name ams-db-backups --auth-mode login

# Retention: Azure deletes old copies by itself.
az storage account management-policy create --account-name "$ACCOUNT" --resource-group "$RG" \
  --policy @specs/023-database-backups/contracts/lifecycle-policy.json
az storage account management-policy show --account-name "$ACCOUNT" --resource-group "$RG"

# The upload credential: create-only, valid for one year, revocable by deleting the policy.
EXPIRY=<today + 1 year, e.g. 2027-12-03T00:00Z>
az storage container policy create --account-name "$ACCOUNT" --container-name ams-db-backups \
  --name backup-writer --permissions c --expiry "$EXPIRY" --auth-mode key
az storage container generate-sas --account-name "$ACCOUNT" --name ams-db-backups \
  --policy-name backup-writer --https-only --auth-mode key -o tsv
```

**Windows (PowerShell):** the same steps, from the repository root. The last command copies the finished URL to the
clipboard instead of printing it.

```powershell
az login --tenant <tenant-id>     # if a plain "az login" skips your subscription
az account set --subscription "<subscription name or id>"
$RG      = "<resource-group>"
$ACCOUNT = "<storage-account>"    # 3-24 lower-case letters and digits

az group create --name $RG --location norwayeast
az storage account create --name $ACCOUNT --resource-group $RG --location norwayeast `
  --kind StorageV2 --sku Standard_LRS --access-tier Hot `
  --allow-blob-public-access false --min-tls-version TLS1_2 --https-only true

# Optional: keep deleted copies for 7 days (soft delete), so a copy deleted by mistake can be recovered.
az storage account blob-service-properties update --account-name $ACCOUNT --resource-group $RG `
  --enable-delete-retention true --delete-retention-days 7

# Your own sign-in needs a data role to list and download copies. It can take a few minutes to apply.
$me    = az ad signed-in-user show --query id -o tsv
$scope = az storage account show --name $ACCOUNT --resource-group $RG --query id -o tsv
az role assignment create --role "Storage Blob Data Contributor" `
  --assignee-object-id $me --assignee-principal-type User --scope $scope

# Fails until the role has applied: wait a few minutes and run it again.
az storage container create --account-name $ACCOUNT --name ams-db-backups --auth-mode login

# Retention. The path is quoted, because PowerShell reads a bare @ as splatting.
az storage account management-policy create --account-name $ACCOUNT --resource-group $RG `
  --policy '@specs/023-database-backups/contracts/lifecycle-policy.json'
az storage account management-policy show --account-name $ACCOUNT --resource-group $RG

$EXPIRY = (Get-Date).ToUniversalTime().AddYears(1).ToString("yyyy-MM-dd'T'00:00'Z'")
$EXPIRY                           # write this date down
az storage container policy create --account-name $ACCOUNT --container-name ams-db-backups `
  --name backup-writer --permissions c --expiry $EXPIRY --auth-mode key

$sas = az storage container generate-sas --account-name $ACCOUNT --name ams-db-backups `
  --policy-name backup-writer --https-only --auth-mode key -o tsv
Set-Clipboard -Value "https://$ACCOUNT.blob.core.windows.net/ams-db-backups?$sas"
Remove-Variable sas
```

Paste the clipboard into the password manager and then into `backup.env`, then copy something else to clear it.

With soft delete on, a copy that Azure deletes by age stays recoverable for 7 more days, so the real lifetime is
7 days longer than the retention rules say. The extra cost is negligible.

The last bash command prints the SAS. `BACKUP_BLOB_CONTAINER_URL` is the container's URL, a `?`, and that SAS:

```text
https://<storage-account>.blob.core.windows.net/ams-db-backups?<SAS>
```

It is a secret: put it only in `backup.env` on the server and in the password manager item.

## 4. Healthchecks setup

On [healthchecks.io](https://healthchecks.io):

1. Add a check named **AMS database backup**.
2. Schedule: **Simple**, period **1 day**, grace time **1 hour**. Time zone **Europe/Oslo**.
3. Under Integrations, turn on **email**, and the app or push notification you want. Send a test notification.
4. Copy the ping URL (`https://hc-ping.com/<uuid>`). Put it only in `backup.env` and the password manager item.

## 5. Server setup

Needs sections 2–4. From the repository root on the Mac (on Windows the same `scp` works in PowerShell, with a backtick
instead of `\` at the end of the line):

```bash
scp scripts/backup/ams-db-backup.sh scripts/backup/ams-db-backup.service \
    scripts/backup/ams-db-backup.timer scripts/backup/backup.env.example <user>@<host>:/tmp/
```

On the server, in `/tmp`.

**Install `age` from the release, not `apt`** (Ubuntu 24.04's package is 1.1.1, too old for the post-quantum key; the
snap updates itself and its `/snap/bin` may not be on a systemd service's PATH). `uname -m` says which file:
`x86_64` is `amd64`, `aarch64` is `arm64`. The checksum is on the release page,
[github.com/FiloSottile/age/releases](https://github.com/FiloSottile/age/releases), next to each file. The values below
are for v1.4.0:

| File | sha256 |
|---|---|
| `age-v1.4.0-linux-amd64.tar.gz` | `63d2f666efd5456eff86c956449ecb322f2b6eb6c5a5af4714ebb318650867cd` |
| `age-v1.4.0-linux-arm64.tar.gz` | `2d6f8a8c3eb30f365103993601a71fce71e57eeccf6a4c43c42192f899eab436` |

```bash
V=v1.4.0; A=amd64                                   # or A=arm64
curl -fsSLO "https://github.com/FiloSottile/age/releases/download/$V/age-$V-linux-$A.tar.gz"
sha256sum "age-$V-linux-$A.tar.gz"                  # must match the table (or the release page, for a newer version)
tar xzf "age-$V-linux-$A.tar.gz"
sudo install -o root -g root -m 755 age/age age/age-keygen /usr/local/bin/
rm -rf age "age-$V-linux-$A.tar.gz"
age --version                                       # must be 1.3.0 or newer; if it isn't, an older age is earlier on the PATH
```

To update `age` later, repeat this with the new version. Then the backup job:

```bash
sudo mkdir -p /opt/ams-api/backup
sudo install -o root -g root -m 700 ams-db-backup.sh /opt/ams-api/backup/
sudo install -o root -g root -m 644 ams-db-backup.service ams-db-backup.timer /etc/systemd/system/
# Only the first time: this overwrites the settings.
sudo install -o root -g root -m 600 backup.env.example /opt/ams-api/backup.env
rm ams-db-backup.sh ams-db-backup.service ams-db-backup.timer backup.env.example

sudo nano /opt/ams-api/backup.env      # fill in the three values, keeping the single quotes
sudo systemctl daemon-reload
sudo systemctl enable --now ams-db-backup.timer
```

Run it once by hand, and read what it did:

```bash
sudo systemctl start ams-db-backup.service
journalctl -u ams-db-backup -n 30
systemctl list-timers ams-db-backup.timer
```

## 6. Checking it works

**Last success, size and run time:** the check's page on Healthchecks (each success ping holds the copy's name, size
in bytes and seconds taken), or `journalctl -u ams-db-backup` on the server.

**The copies**, from the Mac or Windows:

```bash
az storage blob list --account-name <storage-account> --container-name ams-db-backups --auth-mode login \
  --query "[].{name:name, bytes:properties.contentLength}" -o table
```

**Windows (PowerShell):** the same command, with a backtick at the end of the first line instead of `\`.

### Force a failure

`sudo nano /opt/ams-api/backup.env`, change one character of `sig=` in the URL, then
`sudo systemctl start ams-db-backup.service`. Expect exit code 3 in `journalctl -u ams-db-backup` and a
notification within 15 minutes. **Put the character back** and run it once more, so the check is "up" again.

### The credential can only add

On the server. Set `BLOB` to a copy that exists (from the journal). The SAS is read from `backup.env` and is
never typed or shown. Only the status codes are printed; they are safe to paste.

```bash
sudo BLOB=daily/<name> bash -c '
  . /opt/ams-api/backup.env
  base=${BACKUP_BLOB_CONTAINER_URL%%\?*}
  sas=${BACKUP_BLOB_CONTAINER_URL#*\?}
  try() {
    label=$1 url=$2
    shift 2
    code=$(printf "url = \"%s\"\n" "$url" | curl --config - -s -o /dev/null -w "%{http_code}" "$@")
    echo "$label: $code"
  }
  try list      "$base?restype=container&comp=list&$sas"
  try read      "$base/$BLOB?$sas"
  try overwrite "$base/$BLOB?$sas" -X PUT -H "x-ms-blob-type: BlockBlob" -H "x-ms-version: 2023-11-03" --data-binary x
  try delete    "$base/$BLOB?$sas" -X DELETE
'
```

Expect `403` for list, read and delete, and `403` or `409` for overwrite. If any of them succeeds, the stored
access policy is wrong: fix it (section 3) and try again.

## 7. Restore

On the Mac (Windows: see the PowerShell version below), with Docker, `az` and `age`, in an empty folder. A copy must be restored with the TimescaleDB version
in its name. The local development database (`compose.db.yaml`, PostgreSQL 16) is not used.

1. **Find the newest copy** (the last name listed):

   ```bash
   az storage blob list --account-name <storage-account> --container-name ams-db-backups --auth-mode login \
     --prefix daily/ --query "[].name" -o tsv
   ```

2. **Download it:**

   ```bash
   az storage blob download --account-name <storage-account> --container-name ams-db-backups --auth-mode login \
     --name daily/<name> --file copy.dump.age
   ```

3. **It can't be read without the key.** This must fail:

   ```bash
   docker run --rm -v "$PWD:/restore" timescale/timescaledb:<ts>-pg17 pg_restore -l /restore/copy.dump.age
   ```

4. **Decrypt it.** Save the private key from the password manager as `key.txt`, then delete it at once:

   ```bash
   age -d -i key.txt -o appdb.dump copy.dump.age
   rm -P key.txt
   ```

5. **Start a scratch database** with the version from the copy's name:

   ```bash
   docker run -d --name ams-restore -p 127.0.0.1:55432:5432 \
     -e POSTGRES_USER=appuser -e POSTGRES_PASSWORD=restore -e POSTGRES_DB=postgres \
     -v "$PWD:/restore" timescale/timescaledb:<ts>-pg17
   until docker exec ams-restore pg_isready -h 127.0.0.1 -U appuser; do sleep 2; done
   ```

6. **Create the database** with the same extension version:

   ```bash
   docker exec ams-restore createdb -U appuser appdb
   docker exec ams-restore psql -U appuser -d appdb -c "CREATE EXTENSION IF NOT EXISTS timescaledb VERSION '<ts>'"
   ```

7. **Restore** between TimescaleDB's two calls:

   ```bash
   docker exec ams-restore psql -U appuser -d appdb -c "SELECT timescaledb_pre_restore()"
   docker exec ams-restore pg_restore -U appuser -d appdb -Fc --no-owner /restore/appdb.dump
   docker exec ams-restore psql -U appuser -d appdb -c "SELECT timescaledb_post_restore()"
   ```

   Warnings about circular foreign keys in Timescale's catalog are expected. Read any error `pg_restore` prints,
   and run `timescaledb_post_restore()` even if it reports some.

8. **Check it.** Do the counts before starting the API, which writes to the database.

   - **Row counts.** The cutoff is the time in the copy's name, so `2026-12-04T0215Z` is `2026-12-04T02:15Z`.
     From the repository root, with `<folder>` as the restore folder:

     ```bash
     CUTOFF=<yyyy-MM-ddTHH:mmZ>
     ssh <user>@<host> "docker exec -i postgres psql -U appuser -d appdb -v cutoff=$CUTOFF" \
       < scripts/backup/restore-row-counts.sql > <folder>/production-counts.txt
     docker exec -i ams-restore psql -U appuser -d appdb -v cutoff=$CUTOFF \
       < scripts/backup/restore-row-counts.sql > <folder>/restored-counts.txt
     diff <folder>/production-counts.txt <folder>/restored-counts.txt && echo identical
     ```

     Rows that production has deleted since the copy show up as a difference.

   - **Aggregates.** Run on both (production as above, through `ssh`) for a whole day before the copy:

     ```sql
     SELECT * FROM measurement_hour
     WHERE "BucketStart" >= '<day> 00:00Z' AND "BucketStart" < '<next day> 00:00Z'
     ORDER BY "LocationId", "MeterId", "BucketStart";
     ```

   - **The API.** In `src/api/local.settings.json`, set `RunMigrationsAtStartup` to `false` and the connection
     string to `Host=localhost;Port=55432;Database=appdb;Username=appuser;Password=restore`. Keep a copy of the file
     to put back. **Leave the Zaptec login and the production water heater key out**: the API's background services
     would act on the real charger and water heater. Run `dotnet run --project src/api/api.csproj`, sign in, and
     compare the latest reading and one day's consumption for Hjemme with production.

9. **Clean up.** The dump is unencrypted production data:

   ```bash
   docker rm -f -v ams-restore
   rm -P appdb.dump copy.dump.age
   ```

   Put `local.settings.json` back.

### Restore on Windows (PowerShell 7)

The same steps, in an empty folder, with `az`, Docker and `age` (`winget install FiloSottile.age`) installed. The SQL
checks and the API check in step 8 are the same. Replace `<account>`, `<name>` and `<ts>` as above.

```powershell
$ACCOUNT = "<storage-account>"
# 1-2. Find and download the newest copy.
az storage blob list --account-name $ACCOUNT --container-name ams-db-backups --auth-mode login `
  --prefix daily/ --query "[].name" -o tsv
az storage blob download --account-name $ACCOUNT --container-name ams-db-backups --auth-mode login `
  --name "daily/<name>" --file copy.dump.age

# 3. It can't be read without the key. This must fail:
docker run --rm -v "${PWD}:/restore" timescale/timescaledb:<ts>-pg17 pg_restore -l /restore/copy.dump.age

# 4. Decrypt. Save the private key from the password manager as key.txt, then delete it at once.
age -d -i key.txt -o appdb.dump copy.dump.age
Remove-Item key.txt

# 5. Scratch database.
docker run -d --name ams-restore -p 127.0.0.1:55432:5432 `
  -e POSTGRES_USER=appuser -e POSTGRES_PASSWORD=restore -e POSTGRES_DB=postgres `
  -v "${PWD}:/restore" timescale/timescaledb:<ts>-pg17
do { Start-Sleep 2; docker exec ams-restore pg_isready -h 127.0.0.1 -U appuser *> $null } until ($LASTEXITCODE -eq 0)

# 6-7. Create the database and restore.
docker exec ams-restore createdb -U appuser appdb
docker exec ams-restore psql -U appuser -d appdb -c "CREATE EXTENSION IF NOT EXISTS timescaledb VERSION '<ts>'"
docker exec ams-restore psql -U appuser -d appdb -c "SELECT timescaledb_pre_restore()"
docker exec ams-restore pg_restore -U appuser -d appdb -Fc --no-owner /restore/appdb.dump
docker exec ams-restore psql -U appuser -d appdb -c "SELECT timescaledb_post_restore()"

# 8. Row counts, from the repository root. "<" doesn't work in PowerShell: pipe the file in instead.
$CUTOFF = "<yyyy-MM-ddTHH:mm>Z"
$sql = Get-Content scripts/backup/restore-row-counts.sql -Raw
$sql | ssh <user>@<host> "docker exec -i postgres psql -U appuser -d appdb -v cutoff=$CUTOFF" | Set-Content production-counts.txt
$sql | docker exec -i ams-restore psql -U appuser -d appdb -v cutoff=$CUTOFF | Set-Content restored-counts.txt
if (Compare-Object (Get-Content production-counts.txt) (Get-Content restored-counts.txt)) { "DIFFERENT" } else { "identical" }

# 9. Clean up.
docker rm -f -v ams-restore
Remove-Item appdb.dump, copy.dump.age
```

**Restoring to a new server** uses the `postgres` container from `compose.prod.yaml`, with the image tag set to the
copy's version, before the API is started. Its `appdb` already exists and is empty, so skip `createdb` in step 6, then
do the rest of steps 6 and 7 against `postgres`.

## 8. Renewing the upload credential

**Expires:** *(date, from section 3)*. Set a calendar reminder a month before it.

```bash
az storage container policy update --account-name <storage-account> --container-name ams-db-backups \
  --name backup-writer --expiry <new date> --auth-mode key
```

The SAS points at the policy, so a later expiry applies to the SAS you already have, provided it was generated
without an expiry of its own (as in section 3). Then run the backup once by hand, and update the date here and in the
password manager item.

**If the credential leaks**, delete the policy, which revokes the SAS:

```bash
az storage container policy delete --account-name <storage-account> --container-name ams-db-backups \
  --name backup-writer --auth-mode key
```

Then create a policy with a **new name** (for example `backup-writer-2`; reusing the old name would make the leaked
SAS valid again), generate a new SAS (section 3), and update `backup.env` and the password manager item.

## 9. When something changes

- **`.env`, `backup.env` or the `Caddyfile` changes on the server** → update the password manager item.
- **A file under `scripts/backup/` changes** → copy it to the server yourself (section 5). The deploy pipeline does
  not copy these files.
- **The backup key is replaced** → keep the old private key in the password manager for 6 months, until the last
  monthly copy made with it is gone.
- **The TimescaleDB version in `compose.prod.yaml` changes** → the next copy's name shows the new version. Older
  copies still need the old image.
- **A new server** → set up the server as in [DockerDeployment.md](DockerDeployment.md), with `.env` and the
  `Caddyfile` from the password manager; restore the newest copy (section 7) before starting the API; then install
  the backup (section 5) with `backup.env` from the password manager.

## 10. Restore drills

| Date | Copy | Time taken | Row counts | Warnings or problems |
|---|---|---|---|---|
| *(none yet)* | | | | |
