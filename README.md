# M29 ERP

Internal production and project tool for M29 Kreateam, a small Swedish creative studio offering tailoring, carpentry, graphic design and web development. Customers, numbered jobs on a Kanban board, offers with purchase price and markup, time reporting against quoted hours, files and mail copies, status reports, ÄTA and claims. The UI is in Swedish, the code in English.

## Stack

- **API:** ASP.NET Core on .NET 10, Dapper and MySqlConnector, MariaDB 10.6+, numbered SQL migrations run at startup, QuestPDF for PDFs.
- **Client:** Avalonia 12 (MVVM, compiled bindings) as a desktop app (Windows, macOS) and in the browser (WASM).
- **Files:** Nextcloud over WebDAV, or local disk for development.
- **Deploy:** Docker Compose behind Caddy (HTTPS). MariaDB runs on the VPS host.

## Layout

| Path | Contents |
|---|---|
| `src/M29.Api` | HTTP API, auth, migrations, PDFs |
| `src/M29.Client` | Shared Avalonia views and view models |
| `src/M29.Client.Desktop`, `src/M29.Client.Browser` | Client hosts |
| `src/M29.Contracts` | DTOs shared by API and client |
| `tests/` | API and client tests |
| `tools/M29.DevSeed` | Seeds Swedish test data through the API |
| `tools/M29.Screenshots` | Renders every view headless |
| `deploy/` | Dockerfiles, Compose file, Caddyfile |
| `docs/` | Design, product notes, deployment guide |

## Run locally

Requires the .NET SDK from `global.json` and Docker.

1. Create the env file and fill in `Jwt__Key`, `Admin__Username`, `Admin__Password`, `LOCAL_DB_PASSWORD` and a matching `ConnectionStrings__Default`. Leave the Nextcloud variables empty and set `Files__Root` for local disk storage.

    ```bash
    cp deploy/.env.example deploy/.env
    ```

2. Start the API with a local MariaDB.

    ```bash
    docker compose -f deploy/docker-compose.yml --profile local-db up -d --build
    ```

3. Seed test data, using the admin from `deploy/.env`.

    ```bash
    M29_DEV_USERNAME=<admin> M29_DEV_PASSWORD=<password> dotnet run --project tools/M29.DevSeed
    ```

4. Start the desktop client.

    ```bash
    dotnet run --project src/M29.Client.Desktop
    ```

The seeder targets `http://localhost:5080/` by default. Override it with `M29_API_URL`.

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
