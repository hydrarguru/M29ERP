# M29 ERP

Internal production and project tool for M29 Kreateam, a small Swedish creative studio offering tailoring, carpentry, graphic design and web development. Customers, numbered jobs on a Kanban board, offers with purchase price and markup, time reporting against quoted hours, files and mail copies, status reports, ÄTA and claims. The UI is in Swedish, the code in English.

## Stack

- **API:** ASP.NET Core on .NET 10, Dapper and MySqlConnector, MariaDB 10.6+, numbered SQL migrations run at startup, QuestPDF for PDFs.
- **Web client:** Blazor Server (`src/M29.Web`) on the shared view models. This is what users run.
- **Desktop client:** Avalonia 12 (MVVM, compiled bindings), kept for local testing.
- **Files:** Nextcloud over WebDAV, or local disk for development.
- **Deploy:** Docker Compose behind Caddy (HTTPS, WebSockets). MariaDB runs on the VPS host.

## Layout

| Path                                               | Contents                                |
| -------------------------------------------------- | --------------------------------------- |
| `src/M29.Api`                                      | HTTP API, auth, migrations, PDFs        |
| `src/M29.Client`                                   | Shared Avalonia views and view models   |
| `src/M29.Client.Desktop`                           | Desktop host                            |
| `src/M29.Web`                                      | Blazor Server web client                |
| `src/M29.Contracts`                                | DTOs shared by API and client           |
| `tests/`                                           | API and client tests                    |
| `tools/M29.DevSeed`                                | Seeds Swedish test data through the API |
| `tools/M29.Screenshots`                            | Renders every view headless             |
| `deploy/`                                          | Dockerfiles, Compose file, Caddyfile    |
| `docs/`                                            | Design, product notes, deployment guide |

## Run locally

Requires the .NET SDK from `global.json` and Docker. 5 steps.

1. Create the env file.

   ```bash
   cp deploy/.env.example deploy/.env
   ```

2. Edit `deploy/.env`:

   - `DOMAIN=http://localhost`
   - `Jwt__Key`: generate with `openssl rand -base64 48`
   - `Admin__Username` and `Admin__Password` (at least 8 characters, used only while the database is empty)
   - `DB_HOST=db`, and `LOCAL_DB_PASSWORD` plus the same password in `DB_PASSWORD`
   - Leave the `Nextcloud__*` variables empty and set `Files__Root` to a folder for local file storage

3. Start MariaDB, the API and Caddy. The API waits for the database.

   ```bash
   docker compose -f deploy/docker-compose.yml --profile local-db up -d --build
   ```

4. Seed test data into the empty database through the API at `http://localhost/`. Use the admin from `deploy/.env`.

   ```bash
   export M29_DEV_USERNAME=<Admin__Username> M29_DEV_PASSWORD=<Admin__Password> M29_API_URL=http://localhost/
   dotnet run --project tools/M29.DevSeed
   ```

5. Start the desktop client in the same terminal. In Debug it signs in as the admin from step 4.

   ```bash
   dotnet run --project src/M29.Client.Desktop
   ```

Stop with `docker compose -f deploy/docker-compose.yml --profile local-db down`. Add `-v` to wipe the database before seeding again. Without Docker, `dotnet run --project src/M29.Api` listens on `http://localhost:5080`, the default for both the seeder and the client. See [docs/deploy.md](docs/deploy.md) for details.

## Test

```bash
dotnet test M29ERP.slnx
```

## Deploy

See [docs/deploy.md](docs/deploy.md) for the VPS setup, MariaDB grants, firewall, Nextcloud service account, backup and restore.

## Docs

- [docs/design.md](docs/design.md): decisions and domain rules
- [docs/PRODUCT.md](docs/PRODUCT.md): users, purpose, constraints
- [TODO.md](TODO.md): open items

Icons come from Fluent UI System Icons, see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
