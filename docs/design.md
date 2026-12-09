# M29 ERP – design

## Kontext

M29 Kreateam behöver ett internt verktyg för produktions- och projektledning: kunder, numrerade uppdrag på en Kanban-tavla, offerter med inköpspris och påslag, tidrapport mot offererade timmar, filer, mejlkopior, lägesrapporter och avvikelser. Krav: C# och Avalonia, flera användare, Windows, macOS och webb.

## Beslut (tagna med användaren)

- **Server:** ASP.NET Core-API (.NET 10 LTS) på egen Linux-VPS i Docker bakom Caddy (HTTPS). MariaDB finns redan. Klienter når aldrig databasen direkt.
- **Databasåtkomst:** Dapper + MySqlConnector med handskriven SQL. Schemat versioneras som numrerade SQL-skript som API:t kör vid start. EF Core valdes bort eftersom Pomelo (MariaDB-providern) bara finns för EF Core 9.
- **Klient:** delade vymodeller (MVVM) i `M29.Client`. Användarna kör webbklienten, en Blazor Server-app (`M29.Web`) som Caddy skickar vidare till på samma domän och som anropar API:t inne i Compose-nätverket, så ingen CORS behövs. Avalonia-appen för Desktop (Windows, macOS) finns kvar för lokal testning. WASM-klienten (`Avalonia.Browser`) är borttagen.
- **Inloggning:** egna konton med hashade lösenord och JWT. Roller: **Admin** (ser inköpspris och påslag, hanterar användare, kolumner och kategorier) och **Anställd** (ser inte marginaler).
- **Numrering:** kund får löpnummer från 1001. Uppdrag = `kundnr-ÅÅMM-löp`, t.ex. `1042-2611-01`. Löpnumret räknas per kund och månad. ÅÅMM tas från datumet uppdraget skapas.
- **Kanban:** standardkolumnerna Förfrågan, Offert skickad, Godkänd, Produktion, Levererad, Fakturerad. Admin kan byta namn på, sortera, lägga till och ta bort kolumner. Varje kolumn har två flaggor som Admin sätter: _klar_ (kort där är aldrig försenade) och _godkänd_ (högst en kolumn; dit flyttas ett kort när uppdragets offert godkänns, men bara framåt, aldrig bakåt från t.ex. Produktion). Standardkolumnerna Levererad och Fakturerad är klara och Godkänd är godkänd. Utan flaggad kolumn flyttas inget.
- **Offert:** valfritt antal redigerbara rader. Materialrad: inköpspris × antal × (1 + påslag %). Arbetsrad: timmar × timpris. Moms 25 % på totalen. Offerten tas fram som PDF med logga via QuestPDF (Community-licens). Skicka mejl från appen läggs i TODO. Radordningen ändras med upp- och nerknappar i utkastet. Varje offert har giltighetstid och betalningsvillkor i dagar (1–365; standard 30 och 30 enligt inställningarna, kopieras med en ny version och kan ändras i utkastet). Momsen (standard 25 %) sparas på varje offert när den skapas och kopieras med en ny version, så en ändrad momssats i inställningarna påverkar bara nya offerter. PDF:en visar "Giltig t.o.m." (offertdatum plus giltighetstiden), betalningsvillkoret och M29:s namn, adress, organisationsnummer, telefon och e-post från inställningarna (alla valfria). När en offert markeras som skickad sparas PDF:en i uppdragets `Offerter` som `Offert <uppdragsnr> v<n>.pdf` (`(2)` vid krock); misslyckas sparandet loggas det och statusbytet gäller ändå. Appen frågar om osparade rader innan man byter offert, flik eller sida, och webbläsaren varnar vid stängning.
- **Tidrapport:** person, datum, timmar, uppdrag, aktivitet och kommentar. Jämförs mot offertens arbetstimmar plus godkända ÄTA-timmar.
- **Avvikelser:** tre typer. ÄTA/tillägg och Fel/reklamation registreras manuellt. Överskriden tid/budget beräknas automatiskt.
- **Lägesrapport:** en intern logg med daterade poster (författare, text, bilder). En extern PDF görs av utvalda poster.
- **Leverantörsofferter:** en post per uppdrag med leverantör, belopp exkl. moms, giltig t.o.m., valfri fil i mappen Leverantörsofferter och anteckning. Hela resursen är bara för Admin, eftersom beloppet är inköpsdata. Kopplingen ligger på offertraden (`offer_rows.supplier_quote_id`, bara materialrader): en rad pekar på en leverantörsoffert, en leverantörsoffert kan stå bakom flera rader, och kopplingen följer med när en offert kopieras. Radering av leverantörsofferten tar bort kopplingen. Knappen Använd som inköpspris sätter radens inköpspris till beloppet delat på antal.
- **Mejl v1:** manuell import av .eml/.msg som sparas på uppdraget (rubrik, avsändare, datum och originalfil). Automatisk Gmail/M365/IMAP läggs i TODO.
- **Fillagring:** kunden kör Nextcloud hos Inleed. `IFileStore` får två implementationer: lokal disk (utveckling och tester) och Nextcloud via WebDAV (`/remote.php/dav/files/{user}/...`) med ett eget tjänstekonto och app-lösenord. SSH/SFTP används inte för filerna, eftersom filer som skrivs direkt i Nextclouds datamapp inte syns förrän `occ files:scan` körts. Inloggningsuppgifterna ligger som miljövariabler på VPS:en, aldrig i repot.
- **Synliga mappar i Nextcloud:** personalen ska kunna bläddra bland filerna direkt i Nextcloud. Struktur: `M29 ERP/<kundnr> <kundnamn>/<uppdragsnr> <titel>/` med undermapparna `Bilder`, `Mejl`, `Leverantörsofferter`, `Offerter` och `Rapporter`. Nextcloud är källan till sanning för filer: appen listar mappens innehåll live via WebDAV (PROPFIND) i stället för att spara fillistor i databasen. Mappar hittas på kund- och uppdragsnumret i början av namnet, så de fungerar även om någon byter namn på dem i Nextcloud. Mappen skapas när uppdraget skapas. Leverantörsofferter ligger i samma mappträd och är synliga för alla med åtkomst i Nextcloud (accepterat av användaren). Rollen Anställd döljer alltså bara inköpspris och påslag i appens offertvy, inte i filerna.
- **Språk:** UI på svenska, kod på engelska.

## Mina val (kan rättas)

- **Kategorier:** en lista som admin redigerar, en kategori per uppdrag.
- **Kund:** namn, orgnr, kontaktperson, e-post, telefon och adress.
- **Offerter:** flera per uppdrag (versioner) med status Utkast, Skickad, Godkänd eller Avböjd. Bara en godkänd offert räknas mot tidrapporten, och databasen tillåter högst en godkänd offert per uppdrag. Bara Admin skapar och redigerar offerter, eftersom en materialrad inte går att räkna utan inköpspriset. Anställda läser offerten och laddar ner PDF:en. Bara utkast kan redigeras. En ändring efter att offerten skickats görs som en ny version, som kopierar raderna. Á-priset avrundas till öre innan radbeloppet räknas, så att antal × á-pris = belopp på PDF:en.
- **ÄTA:** beskrivning, timmar, belopp och status (Föreslagen, Godkänd, Avböjd). Godkända ÄTA står i en egen sektion på offert-PDF:en, bara på den godkända offerten (utkast, skickade och avböjda versioner visar dem inte, så arbetet inte räknas dubbelt), och räknas in i summan före moms (beloppen antas vara exkl. moms). PDF:en renderas vid varje hämtning, så en ÄTA som godkänns efter att offerten godkänts syns när PDF:en hämtas igen. Reklamationer visas inte på PDF:en.
- **Reklamation:** beskrivning, orsak, åtgärd och kostnad.
- **Budgetvarning:** gul vid 80 % och röd vid 100 % av offererade timmar (båda gränserna inklusive). Budgeten är arbetstimmarna i den godkända offerten plus godkända ÄTA-timmar. Utan godkänd offert visas ingen varning. Varningen syns på uppdraget och på tavlans kort.
- **Tidrapport:** en anställd rapporterar, ändrar och tar bort sin egen tid. Admin gör det för alla aktiva användare. Alla inloggade kan läsa all tid. Timmar per rad är större än 0 och högst 24 med två decimaler, högst 24 timmar per person och dag, och inget datum framåt i tiden. Aktiviteten väljs ur en fast lista som Admin redigerar (fliken Aktiviteter). Fritext finns inte längre, men en äldre rad behåller sin text när den ändras. En aktivitet som används av en tidrad kan inte tas bort.
- **Kanban-uppdatering:** tavlan laddas om manuellt eller när fönstret får fokus. En versionskolumn (heltal som räknas upp vid varje ändring) gör att den senare av två samtidiga ändringar nekas i stället för att skriva över den första. Från etapp 8 pushar API:t "tavlan har ändrats" över SignalR (`/api/hubs/board`, WebSocket, JWT i frågesträngen eftersom webbläsaren inte kan sätta en header på en WebSocket) efter varje lyckad ändring, och klienterna laddar om tavlan med 300 ms dämpning. Fokus- och manuell omladdning finns kvar som reserv.
- **Bilder och länkar:** uppladdade bilder plus en lista med URL:er och beskrivning per uppdrag. Länkarna ligger i tabellen `job_links` (bara `http` och `https`).
- **Filer (etapp 4):** filer är större än 0 byte och högst 25 MB. Bilder: png, jpg, jpeg, gif, webp. Mejl: eml och msg. Leverantörsofferter: valfri typ utom körbara och skript. Alla inloggade får lista, ladda upp, hämta och ta bort filer och länkar. Filer levereras alltid som nedladdning. Mejlens rubrik, avsändare och datum läses ur filen (MimeKit för eml, MsgReader för msg) och sparas i `job_mails`, kopplade på filnamnet. Filer som släpps direkt i Nextcloud listas utan metadata. Mappen skapas även vid första filåtkomst om Nextcloud inte svarade när uppdraget skapades. Kundmappen skapas först med kundens första uppdrag, så ett återanvänt kundnummer kan inte möta en gammal mapp.
- **Uppföljning (etapp 5):** alla inloggade får registrera och ändra ÄTA (bara när den är Föreslagen) och registrera, ändra och ta bort reklamationer. Bara Admin godkänner eller avböjer ÄTA, ändrar beslutade ÄTA och tar bort ÄTA, eftersom ett godkännande ändrar budgeten. Budgetens extratimmar är summan av godkända ÄTA-timmar, och räknas bara när uppdraget har en godkänd offert. Lägesrapportens poster skapas av alla inloggade och ändras eller tas bort av författaren eller Admin. Datum får inte ligga framåt i tiden (svensk tid). Högst 10 bilder per post (samma regler som etapp 4). Bilderna ligger i `Rapporter/Bilder/<postnr>-<namn>` och kopplas till posten i `job_status_images`. Den externa PDF:en görs av markerade poster, äldst först, sparas i `Rapporter` som `Lägesrapport <uppdragsnr> <ÅÅÅÅ-MM-DD>.pdf` (`(2)` vid krock) och returneras som nedladdning. Överskriden tid visas på sidan Uppföljning tillsammans med ÄTA och reklamationer. Överskriden kostnad beräknas inte, eftersom appen inte känner timkostnaden.

## Lösningsstruktur

```
M29ERP.sln
src/M29.Contracts        DTO:er delade av API och klient
src/M29.Api              ASP.NET Core, Dapper, SQL-migreringar, QuestPDF, IFileStore
src/M29.Client           Avalonia-vyer och ViewModels (CommunityToolkit.Mvvm), API-klient
src/M29.Client.Desktop   Desktop-värd
src/M29.Web              Blazor Server-webbklient
tests/M29.Api.Tests      xUnit, enhetstester + integrationstester (WebApplicationFactory + Testcontainers MariaDB)
tests/M29.Client.Tests   ViewModel-tester mot fejkad API-klient
deploy/                  docker-compose.yml, Caddyfile
docs/                    design, drift (docs/deploy.md)
TODO.md                  framtida funktioner
```

## Etapper (en git-gren och PR per etapp)

1. **Kärna:** solution, inloggning och användare (Admin/Anställd), kunder, kategorier, uppdrag med numrering, start, leverans och ansvarig, Kanban med redigerbara kolumner och dra-och-släpp, Docker- och Caddy-drift.
2. **Offert:** offertrader, beräkning, versioner och status, PDF med logga. Inköpspris och påslag döljs för Anställd både i API och UI.
3. **Tidrapport:** inmatning per dag och jämförelse mot offert med budgetvarning.
4. **Filer:** `IFileStore`, bilder, länkar, mejlimport (.eml/.msg) och leverantörsofferter som filer (belopp och koppling till offertrad kom i etapp 8.1). I webbläsaren används filväljare.
5. **Uppföljning:** lägesrapport (intern logg och extern PDF) samt ÄTA och reklamation.
6. **Hårdning:** inga nya funktioner. Fält över kolumnlängd och saknade fält ger 400 i stället för 500, filändelsen behålls vid långa namn, `DELETE` på en undermapp nekas, ett oläsbart WebDAV-svar ger 502, deadlocks vid flytt och godkännande körs om, och bildgränsen per statuspost är atomär. Webbcontainern får bara `DOMAIN`, `.dockerignore` finns, databasanvändaren får bara ansluta från Compose-nätverket `m29` (`172.28.0.0/16`) och driftdokumentationen täcker migrering, backup och återställning. Handtestet står i `docs/stage-6-hand-test.md`.
7. **Design:** ett eget tema i ljust och mörkt, responsiv layout ner till 360 px och tillgänglighet enligt WCAG 2.2 AA. Se avsnittet Etapp 7: utseende.
8. **TODO-punkter och liveuppdatering:** kolumnflaggor, godkänd offert flyttar kortet, offertvillkor och M29:s uppgifter på PDF:en, radordning, fråga om osparade rader, PDF i `Offerter`, lås per kund mot dubbla Nextcloud-mappar vid samtidiga första anrop (en lås per kundnummer täcker både kund- och uppdragsmappen), SignalR-liveuppdatering, en statusruta som visar om Nextcloud svarar (`GET /api/status/storage`, cachat 10 s, klienten frågar var 30:e sekund) inställningar i adminvyn (fliken Företag och offert, tabellen `settings`: moms, giltighetstid, betalningsvillkor och M29:s uppgifter, i stället för miljövariabler) och ett val av ljust eller mörkt tema (sparas lokalt: fil på desktop, `localStorage` i webben).
   8.2. **Arkivera och radera uppdrag:** `jobs.archived_at`. Anställd och Admin arkiverar och återställer. Arkiverade uppdrag syns inte på tavlan, i tidrapporten eller i kundens lista, men i vyn Arkiv (sök, öppna, återställ). Bara Admin raderar, och bara uppdrag utan tidrader och godkänd offert. Radering tar med offerter, länkar, mejl, ÄTA, reklamationer, lägesposter och leverantörsofferter, och numret återanvänds aldrig (`deleted_job_numbers`). Nextcloud-mappen lämnas alltid kvar. Se `docs/plans/2026-11-27-stage-8-2-archive-jobs.md`.

Varje etapp byggs med TDD. Följande ska ha tester: numreringen (inklusive två uppdrag som skapas samtidigt, så att samma nummer inte delas ut två gånger, säkrat med ett unikt index och nytt försök), offertberäkningen (avrundning till öre, moms), att Anställd inte kan se inköpspris i API-svaret, Kanban-flytt med concurrency-konflikt och budgetvarningens gränser.

Framtida funktioner finns i `TODO.md` i projektroten.

## Etapp 7: utseende

Riktningen valdes av användaren bland flera skisser: layouten från A (mörk sidomeny, randig kant på kort över 80 % av budgeten, röd kant över 100 %, budgetstapel), färgerna från D (vit "whiteboard"-botten med skiffergrå meny och primärfärg), kolumnrubrikerna från E (fyllda rubrikblock som korten hänger under, i en skifferskala som mörknar åt höger) och en cirkel med den ansvariges initialer på varje kort.

### Tokens

Källan är [`Theme/Tokens.axaml`](../src/M29.Client/Theme/Tokens.axaml), med en ljus och en mörk uppsättning med samma nycklar. Fluents egna resursnycklar pekar om till dem, så standardkontroller följer temat. Urval:

| Token                             | Ljust                 | Mörkt                 | Används till                   |
| --------------------------------- | --------------------- | --------------------- | ------------------------------ |
| `M29.Ground`                      | `#FBFCFD`             | `#151B22`             | sidans botten                  |
| `M29.Card`                        | `#FFFFFF`             | `#1F2832`             | kort, fält, knappar            |
| `M29.Rail`                        | `#2E3A46`             | `#10151B`             | sidomeny, toppfält, nedre meny |
| `M29.Text` / `M29.TextMuted`      | `#18212B` / `#5B6B7A` | `#E3E9EF` / `#8C9BAA` | text                           |
| `M29.Primary`                     | `#2E3A46`             | `#C9D4DF`             | huvudknapp                     |
| `M29.Warning` / `M29.WarningText` | `#B98200` / `#7A4A00` | `#F2C46B`             | 80 % av budgeten               |
| `M29.Danger` / `M29.DangerText`   | `#C0392B` / `#9B1C12` | `#FF6B5E` / `#FF8F85` | över budget, försenad, ta bort |
| `M29.Focus`                       | `#2F6FB5`             | `#8FB8E8`             | fokusram, länk vid hovring     |
| `M29.Header0`–`4`                 | `#E4E9EE` → `#2E3A46` | `#2C3844` → `#A9BCCF` | kolumnrubriker efter position  |

Kolumnrubrikens steg räknas som `round(index × 4 / (antal − 1))`, så första kolumnen är ljusast och sista mörkast oavsett hur många kolumner det finns.

### Typografi och mått

- Systemets standardtypsnitt, med siffror i fast bredd (`+tnum`) i tal, datum och belopp.
- Storlekar 12, 14, 16, 20 och 24 px (bildtext, brödtext, avsnitt, sidrubrik, ordmärke).
- Kontroller är minst 32 px höga, flikar 40 px. Hörnradie 6 px. Sidmarginal 24 × 20 px.
- Ikoner från Fluent UI System Icons (MIT), se `THIRD-PARTY-NOTICES.md`. Ordmärket "M29" är neutralt tills M29 levererar en egen logga.

### Brytpunkt

Under 720 px bredd (mätt på innehållsytan med container queries, inte fönstret):

- Sidomenyn byts mot ett toppfält med sidans namn och ett nedre menyfält.
- Tavlan visar en kolumn i taget, vald i en lista med kolumnens rubrikfärg.
- Listor och sidopaneler (offerter, kunder, användare) läggs ovanför eller under innehållet.
- Offertrader blir kort. Offertredigeraren byter redan under 860 px, eftersom radrutnätet behöver den bredden.

Uppdragssidan visar formuläret och tidkortet bredvid varandra från 1024 px innehållsbredd.

### Tillgänglighet

WCAG 2.2 AA: textkontrast minst 4,5:1 och grafik minst 3:1 i båda teman, vilket `ThemeContrastTests` kontrollerar mot `Tokens.axaml`. Fokus syns alltid. Status visas aldrig bara med färg: budgetnivå har ikon och text, offert- och ÄTA-status står i textchips. Ikonknappar har namn för skärmläsare.

### Regler

- Vyer innehåller inga hexfärger. Allt går via `DynamicResource` till en token eller via en stilklass i `Theme/Controls.axaml` (`primary`, `danger`, `ghost`, `icon`, `link`, `card`, `chip`, `h1`, `h2`, `label`, `muted`, `num` med flera).
- Färger som beror på data väljs med stilklasser, inte med konverterare som läser resurser, eftersom en konverterare inte följer med när temat byts.
- Fasta bredder används bara där de får plats på 360 px eller döljs under brytpunkten.

## Verifiering

- `dotnet test` (kräver Docker lokalt för Testcontainers med MariaDB).
- `dotnet format --verify-no-changes`.
- `docker compose up` i `deploy/`, logga in från Desktop-klienten och från webbläsaren. Skapa kund och uppdrag, kontrollera numret, flytta ett kort mellan kolumner och kontrollera att ändringen syns efter omladdning i den andra klienten.
- Etapp 2 och framåt: generera en PDF och granska den visuellt.

## Öppet

- Nextcloud-adress och tjänstekonto är inte bekräftade. De fylls i som miljövariabler i `deploy/.env` före driftsättning (se `docs/deploy.md`).
- Idag används bara Nextcloud för fillagring, inget projektverktyg. Beslut: appen skapar en ny `M29 ERP`-mapp bredvid de befintliga mapparna och rör aldrig de gamla.
