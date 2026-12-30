# Deployment to AWS Lightsail (T-71, D86)

The whole store runs on one Lightsail server with Docker Compose. Product images and the database backups live in
two Lightsail buckets. GitHub builds the images after CI passes and updates the server.

```
visitor ── https ──> Caddy (certificate) ──/api/*──> api (ASP.NET, :8080) ──> sql (SQL Server Express + Full-Text)
                           └────── other ──> web (Angular SSR, :4000) ──/api──> api
backup ── every night 03:00 ──> BACKUP DATABASE ──> backups bucket (30 days)
api ── image uploads ──> images bucket (public)
```

| File | What it is |
|---|---|
| [`backend/Dockerfile`](../../backend/Dockerfile) | The API image; the same image runs `--migrate` before each start |
| [`frontend/Dockerfile`](../../frontend/Dockerfile) | The site image (SSR) |
| [`deploy/mssql/Dockerfile`](../../deploy/mssql/Dockerfile) | SQL Server 2022 Express with Full-Text |
| [`deploy/backup/`](../../deploy/backup) | The nightly backup to the bucket, kept 30 days |
| [`deploy/docker-compose.yml`](../../deploy/docker-compose.yml) | All the services and their settings |
| [`deploy/Caddyfile`](../../deploy/Caddyfile) | HTTPS and routing (`/api/*` to the API, the rest to the site) |
| [`deploy/.env.example`](../../deploy/.env.example) | The settings each server fills in (passwords and keys) |
| [`.github/workflows/deploy.yml`](../../.github/workflows/deploy.yml) | Builds the images and updates the server |

## Cost (Dec 2026 prices, check in the console)

| Item | Monthly |
|---|---:|
| Lightsail Linux server, 4 GB RAM, 2 vCPU, 80 GB disk (SQL Server needs at least 2 GB) | about $24 |
| Two buckets (5 GB plan each) | about $2 |
| Static IP (free while attached) | $0 |
| Staging server, if kept running all the time | about $24 more |

Staging can be stopped (or deleted from a snapshot) when not in use.

## One-time setup (per server: staging first, production later)

**1. AWS account safety.** Turn on MFA for the account, and create a budget alert ("Zero spend" or a monthly limit)
under Billing → Budgets. Both are open items in the pre-launch list.

**2. Server.** Lightsail → Create instance → **Linux operating system** → **Ubuntu 24.04 LTS**, region **Stockholm
(eu-north-1)** (the AWS free plan allows only this region; Frankfurt, eu-central-1, is slightly closer to Israel
and can be used after upgrading), plan 4 GB ("General purpose", "Dual-stack"), name `finish-staging`. Then:
- Networking → **Attach a static IP**.
- Networking → IPv4 firewall: keep **SSH (22)**, add **HTTP (80)**, **HTTPS (443 TCP)** and **Custom UDP 443** (HTTP/3), each with source "Any IPv4 address". Restrict
  SSH to your own IP address if possible.
- Snapshots → turn on **automatic snapshots** (a second safety net next to the database backups).

**3. Docker on the server.** Connect with "Connect using SSH" in the console:

```bash
sudo apt-get update && sudo apt-get install -y docker.io docker-compose-v2
sudo usermod -aG docker ubuntu
mkdir -p ~/furniturestore
```

Close the window and connect again (so the docker group applies).

**4. Buckets.** Lightsail → Storage → Create bucket, in the same region:
- **images** bucket: Permissions → "All objects are public and read-only". Its address
  (`https://<name>.s3.eu-north-1.amazonaws.com`) goes in `IMAGES_PUBLIC_URL`.
- **backups** bucket: keep **private**.
- In each bucket: Permissions → Access keys → **Create access key**. Keep the two key pairs only in the server's
  `.env` (step 6) — each key works only on its own bucket.

**5. A key for GitHub to reach the server.** On the server:

```bash
ssh-keygen -t ed25519 -N "" -f ~/github-deploy -C github-deploy
cat ~/github-deploy.pub >> ~/.ssh/authorized_keys
cat ~/github-deploy        # the private key, for the SSH_PRIVATE_KEY secret below
ssh-keyscan -t ed25519 localhost | sed "s/^localhost/<static-ip>/"   # for SSH_KNOWN_HOSTS
rm ~/github-deploy ~/github-deploy.pub
```

In GitHub: Settings → Environments → **New environment** `staging` (later `production`, with "Required reviewers" =
the owner). In both, under "Deployment branches and tags", allow **main** only. In each environment:

| Kind | Name | Value |
|---|---|---|
| Secret | `SSH_HOST` | the static IP (the `known_hosts` line above is for the IP) |
| Secret | `SSH_USER` | `ubuntu` |
| Secret | `SSH_PRIVATE_KEY` | the private key from above |
| Secret | `SSH_KNOWN_HOSTS` | the `ssh-keyscan` line from above |
| Variable | `SITE_URL` | `https://<domain>` (the health check after each update) |

**6. Settings.** On the server, create `~/furniturestore/.env` from [`deploy/.env.example`](../../deploy/.env.example)
(`nano ~/furniturestore/.env`, then `chmod 600 ~/furniturestore/.env`). Rules for the values: no `$`, `;` or quotes in
`MSSQL_SA_PASSWORD` (it goes inside the connection string). Leave `IMAGE_TAG` and `SERVICES_TAG` empty — the
workflow writes them. `STORE_ADMIN_EMAIL` must be right before the first start: the first admin is created with it
once, and later admins are added in the admin screen "משתמשי ניהול". Before a domain exists: `SITE_ADDRESS=:80`,
`SITE_HOST=<static-ip>` and `SITE_URL=http://<static-ip>` — the pages open, but sign-in (secure cookies) and
Nedarim Plus need https, so a domain is needed before real testing.

**7. First deployment.** GitHub → Actions → **Deploy** → Run workflow → `staging`. The workflow copies
`docker-compose.yml` and `Caddyfile` to the server, pulls the images and starts everything. The first start creates
the database, the roles and the admin user. The admin sets her password with "forgot password" on the sign-in page,
so **email sending (SMTP, for example Amazon SES out of its sandbox) and https must work first**; without them the
link stays in the outbox table and nobody can sign in.

**8. Domain (when bought).** Point an `A` record to the static IP (for example `staging.<domain>` and `<domain>`),
set `SITE_ADDRESS`, `SITE_HOST` and `SITE_URL` in `.env`, and run `docker compose up -d` in `~/furniturestore`.
Do not add an `AAAA` (IPv6) record: the server is reached over IPv4. Caddy gets the
certificate by itself within a minute.

## Everyday

| Task | How |
|---|---|
| Update staging | Automatic after every green CI on `main` |
| Update production | Actions → Deploy → Run workflow → `production`, with the commit SHA that already runs on staging in "tag" (and the owner's approval). The same images are used, nothing is rebuilt |
| Go back to an earlier version | Actions → Deploy → Run workflow, with the earlier commit SHA (40 characters) in "tag" |
| See what runs | `cd ~/furniturestore && docker compose ps` |
| Logs (no personal data, R11) | `docker compose logs --tail 200 api` (or `web`, `sql`, `backup`, `caddy`) |
| Backup now (before something risky) | `docker compose exec backup backup.sh --now` |

## Restoring a backup (also the yearly restore test)

```bash
cd ~/furniturestore
set -a; . ./.env; set +a
# 1. Pick a file and bring it into the shared backups folder.
docker compose exec backup aws s3 ls s3://$BACKUP_BUCKET/backups/
docker compose exec backup sh -c 'aws s3 cp s3://$BACKUP_BUCKET/backups/<file>.bak.gz /backup/ && gunzip -f /backup/<file>.bak.gz'
# 2. Stop the site and the API, and restore over the database.
docker compose stop api web
docker compose exec sql /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -C -Q \
  "RESTORE DATABASE [FurnitureStore] FROM DISK = N'/var/opt/mssql/backup/<file>.bak' WITH REPLACE"
docker compose up -d
```

For a restore test without touching the real database, restore into another name instead
(`RESTORE DATABASE [FurnitureStore_RestoreTest] ... WITH MOVE` to new file names), check a few orders, then drop it.

## Monitoring

- Lightsail → the instance → Metrics → **alarms** on CPU and on "status check failed", sent by email.
- `GET /api/health` answers 200 when the API is up (it does not query the database). The deploy workflow checks it
  and the home page, which reads categories and banners from the database, after every update.
- Central logs (CloudWatch) and error alerts are still open items for T-71.
