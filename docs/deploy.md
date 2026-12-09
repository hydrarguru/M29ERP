# Drift på VPS:en

API:t, webbklienten och Caddy körs i Docker. Caddy (tjänsten `proxy`) tar hand om HTTPS, skickar `/api/*` vidare till API:t och allt annat till webbklienten. Webbklienten är en Blazor Server-app som håller en WebSocket (SignalR, `/_blazor`) öppen mot varje webbläsare och själv anropar API:t på `http://api:8080/` inne i Compose-nätverket. MariaDB körs direkt på VPS:en, utanför Docker.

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

   Docker Compose-nätverket `m29` har fast adressintervall `172.28.0.0/16` (se `deploy/docker-compose.yml`), så användaren får bara ansluta därifrån. DDL-rättigheterna behövs för migreringarna. Överlappar intervallet ett nät som redan finns på VPS:en misslyckas `docker compose up` med "Pool overlaps". Byt då intervallet i compose-filen och i `CREATE USER`.

   MariaDB måste lyssna på en adress som containrarna når. På Linux pekar `host.docker.internal` (via `host-gateway`) på docker-bryggans adress. Sätt `bind-address = 0.0.0.0` i MariaDB:s konfiguration och stäng port 3306 mot internet med brandväggen, men släpp in nätet från Docker, till exempel `ufw allow from 172.28.0.0/16 to any port 3306 proto tcp`. Utan den regeln blockerar en brandvägg med nekande standard API:ts anslutning. Detta är inte provat på den riktiga VPS:en, så kontrollera det vid första driftsättningen.

   Vilken källadress MariaDB ser beror på Docker-installationen (på OrbStack var den gateway-adressen, inte `172.28.x`). Om API:t inte startar, läs `docker compose -f deploy/docker-compose.yml logs api` efter `Access denied for user 'm29erp'@'<adress>'` och skapa användaren (`CREATE USER` och `GRANT`) för just den adressen. En processlista visar inget när anslutningen nekas.

2. Klona repot på VPS:en och skapa `deploy/.env` från mallen:

   ```bash
   cp deploy/.env.example deploy/.env
   ```

   Fyll i följande. Filen checkas aldrig in, och bara `DOMAIN` når Caddy-containern.

   | Variabel                                                      | Innehåll                                                                                       |
   | ------------------------------------------------------------- | ---------------------------------------------------------------------------------------------- |
   | `DOMAIN`                                                      | Domänen Caddy ger certifikat till                                                              |
   | `DB_HOST`, `DB_PORT`, `DB_NAME`, `DB_USER`, `DB_PASSWORD`     | Anslutning till MariaDB, med lösenordet från steg 1. Compose bygger anslutningssträngen av dem |
   | `Jwt__Key`                                                    | Minst 32 slumpade byte (`openssl rand -base64 48`). API:t startar inte utan den                |
   | `Admin__Username`, `Admin__Password`                          | Första administratören, används bara när användartabellen är tom                               |
   | `Nextcloud__Url`, `Nextcloud__User`, `Nextcloud__AppPassword` | Se avsnittet Nextcloud                                                                         |

3. Starta:

   ```bash
   docker compose -f deploy/docker-compose.yml up -d --build
   ```

   Vid start kör API:t databasmigreringarna och skapar den första admin om det inte finns några användare. Kontrollera att det fungerar med `curl https://<domän>/api/health` (svarar `{"status":"ok"}`). Startfel syns i `docker compose -f deploy/docker-compose.yml logs api`. Logga sedan in och byt lösenord för admin under Admin → Användare.

## Bakom en befintlig nginx

Om VPS:en redan kör nginx på port 80 och 443 kan inte Caddy ta samma portar. Låt nginx ta emot trafiken och köra Caddy på en lokal port:

1. Sätt i `deploy/.env`: `DOMAIN=http://<domän>` (Caddy serverar då ren HTTP och hämtar inget certifikat), `WEB_HTTP_BIND=127.0.0.1:8081` och `WEB_HTTPS_BIND=127.0.0.1:8444`. Välj andra portar om de är upptagna (`ss -ltn`). Lägg också till:

   ```
   PROXY_TRUSTED_FROM=172.28.0.1/32
   ```

   nginx når Caddy via den publicerade porten, och då ser Caddy Compose-nätverkets gateway (`172.28.0.1`) som avsändare, inte `127.0.0.1`. Raden låter Caddy tro på adressen som nginx skickar i `X-Forwarded-For`. Använd den bara när portarna är bundna till `127.0.0.1`, annars kan vem som helst som når porten ange en falsk adress. Byts nätverkets intervall (`x-subnet`) ändras gatewayen också.
2. Lägg en egen nginx-fil för domänen, och ta ut certifikatet på samma sätt som för övriga sajter:

   ```nginx
   server {
       listen 443 ssl;
       server_name <domän>;

       location / {
           proxy_pass http://127.0.0.1:8081;
           proxy_set_header Host $host;
           proxy_set_header X-Forwarded-For $remote_addr;
           proxy_set_header X-Forwarded-Proto $scheme;
           proxy_http_version 1.1;
           proxy_set_header Upgrade $http_upgrade;
           proxy_set_header Connection $http_connection;
       }
   }
   ```

   `X-Forwarded-For` skrivs över med `$remote_addr` i stället för att läggas till, så att en klient inte kan skicka med en egen adress. `Upgrade` och `Connection` behövs för webbklientens anslutning (`/_blazor`) och liveuppdateringen (`/api/hubs/board`).

3. Kontrollera med `sudo nginx -t` och ladda om med `sudo systemctl reload nginx`.

Inloggningsspärren räknar då per webbläsare: Caddy tar den högra adressen i `X-Forwarded-For` som inte är betrodd (`trusted_proxies_strict`) och skickar den vidare till `web` och `api`. Saknas `PROXY_TRUSTED_FROM` delar alla användare nginx-adressens gräns på 10 försök per minut, men ingen kan ange en falsk adress. Kontrollera efter installationen: 11 felaktiga inloggningar från en dator ger "För många inloggningsförsök", medan en annan dator fortfarande kan logga in.

## Nextcloud

Filer (bilder, mejl, leverantörsofferter samt lägesrapporternas bilder och PDF:er i `Rapporter`) ligger i kundens Nextcloud hos Inleed, under mappen `M29 ERP`. API:t når den via WebDAV med ett eget tjänstekonto.

1. Skapa ett tjänstekonto i Nextcloud och ett app-lösenord för det (Inställningar → Säkerhet → Skapa ny app-lösenord).
2. Lägg adressen, kontonamnet och app-lösenordet i `deploy/.env` på VPS:en: `Nextcloud__Url` (till exempel `https://moln.example.se`, utan sökväg), `Nextcloud__User` och `Nextcloud__AppPassword`. Lösenordet skrivs aldrig i chatt eller i repot.
3. Starta om: `docker compose -f deploy/docker-compose.yml up -d --build`.

API:t skapar mappen `M29 ERP/<kundnr> <kundnamn>/<uppdragsnr> <titel>/` när ett uppdrag skapas och rör aldrig andra mappar. Mappar hittas på numret först i namnet, så de kan döpas om i Nextcloud. Om Nextcloud inte svarar när ett uppdrag skapas skapas uppdraget ändå, och mappen skapas vid första filåtkomsten.

API:t vägrar starta utan antingen `Nextcloud__Url` (med `Nextcloud__User` och `Nextcloud__AppPassword`) eller `Files__Root`. `Files__Root` lagrar filerna på disk och är bara till utveckling: i Docker försvinner de när containern byggs om.

## Uppdatera

GitHub Actions (`.github/workflows/publish.yml`) bygger och publicerar imagerna till GHCR vid varje push till `main`, taggade med `latest` och commitens SHA. När båda imagerna är publicerade ansluter jobbet `deploy` till VPS:en med SSH och driftsätter exakt den commiten. VPS:en bygger inget och hämtar inget på egen hand.

På VPS:en tar `deploy/ssh-deploy.sh` emot SHA:n. Skriptet godtar bara en fullständig SHA (40 tecken, `0-9a-f`) som efter `git fetch` finns på `main`, och vägrar om någon har ändrat spårade filer i `/opt/m29erp`. Sedan checkar det ut commiten och startar `deploy/auto-deploy.sh` med `M29_TAG=<sha>`, så compose-filen, Caddyfile och imagerna alltid hör till samma commit.

`auto-deploy.sh` hämtar `api`, `web` och `proxy`. Om någon image, den upplösta compose-konfigurationen (inklusive `deploy/.env`) eller Caddyfile har ändrats sedan förra deployen tar det först en databasbackup i `/var/backups/m29erp` och kör sedan `up -d --force-recreate`. Annars görs ingenting. Misslyckas backupen avbryts deployen och inget startas om. Backuper äldre än 14 dagar rensas. Ett lås (`/tmp/m29erp-deploy.lock`) hindrar två deployer från att köra samtidigt; den andra avbryts med ett fel.

Migreringarna körs automatiskt när API:t startar och kan inte backas, därav backupen före varje omstart.

### Installation på VPS:en (en gång)

Kör som en användare med sudo. Repot ligger i `/opt/m29erp`.

1. Stäng av den gamla timern om den finns:

   ```bash
   sudo systemctl disable --now m29erp-deploy.timer
   ```

   ```bash
   sudo rm -f /etc/systemd/system/m29erp-deploy.timer /etc/systemd/system/m29erp-deploy.service && sudo systemctl daemon-reload
   ```

2. Skapa användaren `m29deploy` utan lösenord, ge den Docker och gör den till ägare av repot och backupmappen:

   ```bash
   sudo adduser --disabled-password --gecos "" m29deploy
   sudo usermod -aG docker m29deploy
   sudo chown -R m29deploy: /opt/m29erp
   sudo chmod 600 /opt/m29erp/deploy/.env
   sudo install -d -o m29deploy -g m29deploy -m 700 /var/backups/m29erp
   ```

   Användaren behöver skriva i repot (utcheckningen), läsa `deploy/.env` och skriva i backupmappen. Kör från och med nu `git` och skripten i `/opt/m29erp` som `m29deploy` (`sudo -u m29deploy -H ...`), annars vägrar git med "dubious ownership" och filerna får fel ägare.

   **Docker-gruppen motsvarar root.** Den som kan köra `docker` kan montera hela värdens filsystem i en container. Den verkliga gränsen är därför att nyckeln bara kan köra `ssh-deploy.sh` (se steg 5), och att den privata nyckeln bara finns i GitHub-miljön `production`. En sudo-regel i stället för Docker-gruppen ger inget skydd här, eftersom `m29deploy` själv äger och checkar ut skriptet som regeln skulle peka på.

3. Ge `m29deploy` läsrätt till repot på GitHub med en egen deploy-nyckel:

   ```bash
   sudo -u m29deploy -H ssh-keygen -t ed25519 -N "" -C m29deploy-github -f /home/m29deploy/.ssh/id_ed25519
   sudo -u m29deploy -H git -C /opt/m29erp remote set-url origin git@github.com:hydrarguru/M29ERP.git
   ```

   Lägg in innehållet i `/home/m29deploy/.ssh/id_ed25519.pub` under repots Settings → Deploy keys, utan skrivrätt. Kontrollera med `sudo -u m29deploy -H git -C /opt/m29erp fetch origin main` och svara `yes` på frågan om GitHubs värdnyckel efter att ha jämfört fingeravtrycket med [GitHubs publicerade nycklar](https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/githubs-ssh-key-fingerprints).

4. Logga in mot GHCR som `m29deploy`, med en personlig åtkomsttoken som bara har `read:packages` (repot är privat, så imagerna också):

   ```bash
   sudo -u m29deploy -H docker login ghcr.io -u <github-användare>
   ```

5. Skapa nyckeln som GitHub Actions loggar in med. Gör det på din egen dator, inte på VPS:en:

   ```bash
   ssh-keygen -t ed25519 -N "" -C github-actions-deploy -f m29deploy-actions
   ```

   Lägg den publika nyckeln som enda rad i `/home/m29deploy/.ssh/authorized_keys` (ägd av `m29deploy`, läge `600`), med tvingat kommando:

   ```
   restrict,command="/opt/m29erp/deploy/ssh-deploy.sh" ssh-ed25519 AAAA... github-actions-deploy
   ```

   `restrict` stänger av terminal, portvidarebefordran och agent. `command=` gör att nyckeln bara kan köra skriptet, oavsett vad klienten skickar; det klienten skickar hamnar i `SSH_ORIGINAL_COMMAND`, och skriptet godtar bara en SHA där. Den privata nyckeln (`m29deploy-actions`) läggs i GitHub (nedan) och raderas sedan från datorn.

6. Checka ut `main` en gång, så att `ssh-deploy.sh` finns på plats:

   ```bash
   sudo -u m29deploy -H git -C /opt/m29erp checkout --detach origin/main
   ```

   Har någon ändrat spårade filer på VPS:en (`git status`) vägrar deployen tills ändringarna är incheckade eller borttagna.

**Brandvägg.** GitHubs egna runners kör från många IP-intervall som byts ut (de listas under `actions` i [GitHubs meta-API](https://api.github.com/meta)), så SSH-porten måste vara nåbar från internet för att jobbet ska komma fram. Tillåt bara nyckelinloggning (`PasswordAuthentication no` i `sshd_config`) och gärna fail2ban. Alternativ om porten inte får vara öppen: en self-hosted runner på VPS:en (ingen inkommande SSH, men runnern kör då på produktionsservern), ett VPN-steg i jobbet (till exempel Tailscale), eller GitHubs större runners med fasta IP-adresser, som kräver Team- eller Enterprise-plan.

### GitHub-miljön (en gång)

1. Repots Settings → Environments → New environment, namn `production`.
2. Under Deployment branches and tags: välj Selected branches and tags och lägg till `main`.
3. Lägg till följande som Environment secrets:

   | Secret               | Innehåll                                                                                          |
   | -------------------- | ------------------------------------------------------------------------------------------------- |
   | `DEPLOY_SSH_KEY`     | Hela innehållet i den privata nyckeln `m29deploy-actions`                                         |
   | `DEPLOY_HOST`        | VPS:ens värdnamn eller IP-adress                                                                  |
   | `DEPLOY_PORT`        | SSH-porten, oftast `22`                                                                           |
   | `DEPLOY_USER`        | `m29deploy`                                                                                       |
   | `DEPLOY_KNOWN_HOSTS` | VPS:ens värdnyckel i known_hosts-format, med exakt samma värd som `DEPLOY_HOST` (se nedan)        |

   Ta värdnyckeln från VPS:en själv, inte via nätet, så att den inte kan förfalskas på vägen:

   ```bash
   awk '{print "<värd>", $1, $2}' /etc/ssh/ssh_host_ed25519_key.pub
   ```

   Med en annan port än 22 skrivs värden `[<värd>]:<port>`. Jobbet ansluter med `StrictHostKeyChecking=yes` och avbryts om nyckeln inte stämmer.

Är miljön inte klar när den här ändringen slås ihop misslyckas första `deploy`-jobbet. Gör installationen ovan och kör om jobbet (Re-run jobs i körningen).

### Deploya för hand

Kör om jobbet `deploy` i en körning av Publish images under fliken Actions, eller kör skriptet direkt på VPS:en med en SHA från `main`:

```bash
sudo -u m29deploy -H env SSH_ORIGINAL_COMMAND=<commit-sha> /opt/m29erp/deploy/ssh-deploy.sh
```

Efter en ändring i `deploy/.env` kör du skriptet med den SHA som redan körs (`git -C /opt/m29erp rev-parse HEAD`). Det ser att konfigurationen har ändrats, tar backup och startar om.

Första deployen efter bytet startar om containrarna även om inget har ändrats, eftersom det inte finns någon sparad konfiguration (`deploy/.deployed`) än.

### Gå tillbaka till en tidigare version

Kör skriptet ovan med en tidigare SHA från `main`. Varje commit på `main` har egna imagar i GHCR, taggade med sin SHA. Har en nyare version kört migreringar som den gamla inte klarar: stoppa API:t (`docker compose -f deploy/docker-compose.yml stop api`), återställ backupen som togs före den deployen (se Backup) och kör sedan skriptet med den gamla SHA:n. Nästa push till `main` driftsätter den nya versionen igen.

### Loggar

- Deployens utdata, inklusive fel från VPS:en, syns i jobbet `deploy` i körningen av Publish images. Jobbet blir rött om skriptet misslyckas.
- Vilken commit som körs: `git -C /opt/m29erp log -1 --oneline` (som `m29deploy`).
- SSH-inloggningarna: `journalctl -u ssh` (eller `sshd`, beroende på distribution).
- Containrarna: `docker compose -f /opt/m29erp/deploy/docker-compose.yml logs api web proxy`.
- Backuperna: `/var/backups/m29erp`.

## Webbklienten och sessioner

Inloggningen sparas krypterad i webbläsarens `localStorage`. Nyckelringen som krypterar den ligger i volymen `web_keys` (monterad på `/keys`, satt med `DataProtection__KeysPath`). Volymen överlever omstarter och nya imagar, så användarna förblir inloggade. Tas volymen bort (`down -v`) måste alla logga in igen.

Varje öppen flik har en anslutning (en krets) till webbcontainern. En deploy eller omstart av `web` stänger alla kretsar: användarna ser rutan för återanslutning och sidan laddas om. Osparade ändringar i ett formulär går då förlorade, så deploya helst när ingen arbetar.

Inloggningsspärren (10 försök per minut) räknas per webbläsarens IP-adress. Caddy skickar adressen vidare i `X-Forwarded-For` (bakom nginx, se ovan), och webbklienten lägger den på sina anrop till API:t. Både `api` och `web` litar bara på den rubriken från nätet i `TrustedProxyNetwork`, som compose-filen sätter till Compose-nätverket (`x-subnet`). Byts intervallet ändras det på ett ställe. Utan inställningen litar de bara på `localhost`, och då delar alla användare en gräns.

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
- Starta webbklienten med `dotnet run --project src/M29.Web`. Den anropar API:t på `ApiUrl` (standard `http://localhost:5080/`).
- Testerna (`dotnet test`) startar en egen MariaDB i Docker.

### Lokal stack med databas

Profilen `local-db` lägger till en MariaDB-container (`db`) i Docker Compose, så att hela appen startar med ett kommando. Utan profilen startar bara `api`, `web` och `proxy`, som i drift, där databasen är den på VPS:en.

1. Sätt följande i `deploy/.env`, utöver `DOMAIN=http://localhost`, `Jwt__Key`, `Admin__*` och `Files__Root`:

   ```
   DB_HOST=db
   DB_PASSWORD=<lösenord>
   LOCAL_DB_PASSWORD=<samma lösenord>
   ```

2. Starta. API:t väntar tills databasen svarar:

   ```bash
   docker compose -f deploy/docker-compose.yml --profile local-db up -d --build
   ```

3. Stoppa med `docker compose -f deploy/docker-compose.yml --profile local-db down`. Datan ligger kvar i volymen `db_data`. Lägg till `-v` för att tömma databasen, till exempel innan testdatan körs om.

Adminlösenordet i `Admin__Password` (minst 8 tecken, annars startar inte API:t) används bara när databasen är tom. Byter du det i filen efteråt gäller fortfarande det gamla, tills databasen töms.

Användare loggar in med användarnamn. Migrationen `0010_username.sql` ger befintliga användare delen före @ i deras e-postadress som användarnamn och tar bort e-posten. Migrationen stoppas och API:t startar inte om två adresser har samma del före @ (oavsett skiftläge) eller om delen före @ är längre än 50 tecken. Ändra då kolumnen `username` på den raden för hand och starta om API:t. Migrationen fortsätter där den stannade och behåller det ändrade värdet.

### Testdata

`tools/M29.DevSeed` fyller en tom lokal databas med svenska testdata via API:t, så att uppdragsnummer, lösenord och kontroller går genom den riktiga koden. Det lägger in:

- tre anställda
- fem kunder med kategorier
- uppdrag i alla kolumner, några försenade
- offerter i alla statusar
- tidrapporter, där ett uppdrag ligger över 80 % av budgeten och ett över 100 %
- ÄTA, reklamationer, lägesrapporter och länkar

Filer och bilder ingår inte.

Verktyget vägrar köra mot något annat än `localhost` och mot en databas som redan har kunder. Det loggar in som admin med samma miljövariabler som snabbinloggningen i desktop-klienten. De anställda (`erik`, `sara` och `jonas`) får samma lösenord som admin.

1. Starta en tom databas och API:t, till exempel med profilen `local-db` ovan.
2. Sätt variablerna till admin i `deploy/.env` (`Admin__Username` och `Admin__Password`) och kör verktyget. `M29_API_URL` är `http://localhost/` via Caddy eller `http://localhost:5080/` med `dotnet run`, som också är standardvärdet:

   ```bash
   export M29_DEV_USERNAME=<Admin__Username> M29_DEV_PASSWORD=<Admin__Password> M29_API_URL=http://localhost/
   dotnet run --project tools/M29.DevSeed
   ```

3. Starta desktop-klienten i Debug i samma terminal, så loggar snabbinloggningen in som admin: `dotnet run --project src/M29.Client.Desktop`.

För att granska utseendet utan att klicka runt finns `tools/M29.Screenshots`. Det loggar in med samma variabler som snabbinloggningen, går igenom alla vyer via vymodellerna och sparar en PNG per vy, bredd (360, 420, 1024 och 1440 px) och tema (ljust, och mörkt vid 420 och 1440). Kräver den seedade stacken. Mappen `screenshots/` ignoreras av git.

```bash
dotnet run --project tools/M29.Screenshots -- screenshots/efter
```

Datumen räknas från dagens datum. Kör om mot en tom databas för att få nya. Avbryts körningen halvvägs vägrar nästa körning, eftersom kunderna redan finns. Töm då databasen först.
