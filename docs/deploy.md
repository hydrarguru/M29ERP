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
    CREATE USER 'm29erp'@'172.28.%' IDENTIFIED BY 'ett-starkt-lösenord';
    GRANT SELECT, INSERT, UPDATE, DELETE, CREATE, ALTER, INDEX, REFERENCES ON m29erp.* TO 'm29erp'@'172.28.%';
    ```

    Docker Compose-nätverket `m29` har fast adressintervall `172.28.0.0/16` (se `deploy/docker-compose.yml`), så användaren får bara ansluta därifrån. DDL-rättigheterna behövs för migreringarna. Se till att MariaDB lyssnar på en adress som containrarna når (`bind-address` i MariaDB:s konfiguration). Begränsa sedan åtkomsten med brandväggen, så att port 3306 inte är öppen mot internet.

    Vilken källadress MariaDB ser beror på Docker-installationen. Kontrollera efter första starten med `SELECT host FROM information_schema.processlist WHERE user = 'm29erp';`. Om adressen inte börjar på `172.28.` (till exempel gateway-adressen), skapa användaren för den adressen i stället.

2. Klona repot på VPS:en och skapa `deploy/.env` från mallen:

    ```bash
    cp deploy/.env.example deploy/.env
    ```

    Fyll i följande. Filen checkas aldrig in, och bara `DOMAIN` når webbcontainern.

    | Variabel | Innehåll |
    |---|---|
    | `DOMAIN` | Domänen Caddy ger certifikat till |
    | `ConnectionStrings__Default` | Anslutning till MariaDB, med lösenordet från steg 1 |
    | `Jwt__Key` | Minst 32 slumpade byte (`openssl rand -base64 48`). API:t startar inte utan den |
    | `Admin__Email`, `Admin__Password` | Första administratören, används bara när användartabellen är tom |
    | `Nextcloud__Url`, `Nextcloud__User`, `Nextcloud__AppPassword` | Se avsnittet Nextcloud |

3. Starta:

    ```bash
    docker compose -f deploy/docker-compose.yml up -d --build
    ```

    Vid start kör API:t databasmigreringarna och skapar den första admin om det inte finns några användare. Kontrollera att det fungerar med `curl https://<domän>/api/health` (svarar `{"status":"ok"}`). Startfel syns i `docker compose -f deploy/docker-compose.yml logs api`. Logga sedan in och byt lösenord för admin under Admin → Användare.

## Nextcloud

Filer (bilder, mejl, leverantörsofferter samt lägesrapporternas bilder och PDF:er i `Rapporter`) ligger i kundens Nextcloud hos Inleed, under mappen `M29 ERP`. API:t når den via WebDAV med ett eget tjänstekonto.

1. Skapa ett tjänstekonto i Nextcloud och ett app-lösenord för det (Inställningar → Säkerhet → Skapa ny app-lösenord).
2. Lägg adressen, kontonamnet och app-lösenordet i `deploy/.env` på VPS:en: `Nextcloud__Url` (till exempel `https://moln.example.se`, utan sökväg), `Nextcloud__User` och `Nextcloud__AppPassword`. Lösenordet skrivs aldrig i chatt eller i repot.
3. Starta om: `docker compose -f deploy/docker-compose.yml up -d --build`.

API:t skapar mappen `M29 ERP/<kundnr> <kundnamn>/<uppdragsnr> <titel>/` när ett uppdrag skapas och rör aldrig andra mappar. Mappar hittas på numret först i namnet, så de kan döpas om i Nextcloud. Om Nextcloud inte svarar när ett uppdrag skapas skapas uppdraget ändå, och mappen skapas vid första filåtkomsten.

API:t vägrar starta utan antingen `Nextcloud__Url` (med `Nextcloud__User` och `Nextcloud__AppPassword`) eller `Files__Root`. `Files__Root` lagrar filerna på disk och är bara till utveckling: i Docker försvinner de när containern byggs om.

## Uppdatera

```bash
git pull
docker compose -f deploy/docker-compose.yml up -d --build
```

Migreringarna körs automatiskt när API:t startar och kan inte backas. Ta därför en backup (se nedan) före varje uppdatering. Vid fel: återställ backupen och starta den tidigare versionen (`git checkout <tidigare version>`).

## Backup

Säkerhetskopiera databasen varje natt, till exempel med cron:

```bash
mysqldump --single-transaction m29erp | gzip > /var/backups/m29erp-$(date +%F).sql.gz
```

Filerna ligger i Nextcloud och ingår inte i databasbackupen. Säkerhetskopieringen av dem hör till Nextcloud-driften hos Inleed.

Återställ till en tom databas med:

```bash
gunzip < /var/backups/m29erp-ÅÅÅÅ-MM-DD.sql.gz | mysql m29erp
```

Testa återställningen en gång mot en tillfällig databas innan du litar på backupen.

## Desktop-klienten

Desktop-klienten ansluter till API:t via miljövariabeln `M29_API_URL`, till exempel `https://erp.example.se/`. Utan den används `http://localhost:5080/`, som är till för utveckling.

## Lokal utveckling

- Starta API:t med `dotnet run --project src/M29.Api`. Det lyssnar på `http://localhost:5080` och behöver `ConnectionStrings:Default`, `Jwt:Key` och `Admin:*`, till exempel via `dotnet user-secrets`.
- Webbklienten kräver workloaden `wasm-tools` (`sudo dotnet workload install wasm-tools`).
- Testerna (`dotnet test`) startar en egen MariaDB i Docker.
