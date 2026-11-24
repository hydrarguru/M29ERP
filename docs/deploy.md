# Drift på VPS:en

API:t och webbklienten körs i Docker. Caddy tar hand om HTTPS och skickar `/api/*` vidare till API:t. MariaDB körs direkt på VPS:en, utanför Docker.

## Krav

- Linux-VPS med Docker och Docker Compose.
- Ett domännamn som pekar på VPS:en. Portarna 80 och 443 ska vara öppna, så att Caddy kan hämta certifikat från Let's Encrypt.
- MariaDB 10.6 eller senare på VPS:en.

## Första installationen

1. Skapa databas och användare i MariaDB:

    ```sql
    CREATE DATABASE m29erp CHARACTER SET utf8mb4 COLLATE utf8mb4_swedish_ci;
    CREATE USER 'm29erp'@'%' IDENTIFIED BY 'ett-starkt-lösenord';
    GRANT ALL PRIVILEGES ON m29erp.* TO 'm29erp'@'%';
    ```

    Användaren behöver kunna ansluta från Docker-nätverket. Se därför till att MariaDB lyssnar på en adress som containrarna når (`bind-address` i MariaDB:s konfiguration). Begränsa sedan åtkomsten med brandväggen, så att port 3306 inte är öppen mot internet.

2. Klona repot på VPS:en och skapa `deploy/.env` från mallen:

    ```bash
    cp deploy/.env.example deploy/.env
    ```

    Fyll i domän, anslutningssträng, en lång slumpad `Jwt__Key` (`openssl rand -base64 48`) och den första adminens e-post och lösenord. Filen checkas aldrig in.

3. Starta:

    ```bash
    docker compose -f deploy/docker-compose.yml up -d --build
    ```

    Vid start kör API:t databasmigreringarna och skapar den första admin om det inte finns några användare. Logga sedan in och byt lösenord för admin under Admin → Användare.

## Uppdatera

```bash
git pull
docker compose -f deploy/docker-compose.yml up -d --build
```

Migreringarna körs automatiskt när API:t startar.

## Backup

Säkerhetskopiera databasen varje natt, till exempel med cron:

```bash
mysqldump --single-transaction m29erp | gzip > /var/backups/m29erp-$(date +%F).sql.gz
```

## Desktop-klienten

Desktop-klienten ansluter till API:t via miljövariabeln `M29_API_URL`, till exempel `https://erp.example.se/`. Utan den används `http://localhost:5080/`, som är till för utveckling.

## Lokal utveckling

- Starta API:t med `dotnet run --project src/M29.Api`. Det lyssnar på `http://localhost:5080` och behöver `ConnectionStrings:Default`, `Jwt:Key` och `Admin:*`, till exempel via `dotnet user-secrets`.
- Webbklienten kräver workloaden `wasm-tools` (`sudo dotnet workload install wasm-tools`).
- Testerna (`dotnet test`) startar en egen MariaDB i Docker.
