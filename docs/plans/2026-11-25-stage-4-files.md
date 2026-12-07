# Etapp 4: Filer – implementationsplan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Varje uppdrag får en synlig mapp i Nextcloud med bilder, mejl och leverantörsofferter som personalen laddar upp och hämtar i appen, plus en lista med länkar.

**Architecture:** `IFileStore` (`src/M29.Api/Files/`) med två implementationer: `LocalFileStore` (disk, utveckling och tester) och `NextcloudFileStore` (WebDAV via `HttpClient`). `JobFolders` hittar eller skapar mappen `M29 ERP/<kundnr> <kundnamn>/<uppdragsnr> <titel>/<undermapp>` på numret först i namnet, så att mapparna fungerar även om någon byter namn i Nextcloud. Filer listas live från lagret och sparas aldrig i databasen. Bara mejlens metadata (rubrik, avsändare, datum) och länkarna ligger i MariaDB (`job_mails`, `job_links`). Mappen skapas när uppdraget skapas, och skapas igen vid första filåtkomsten om Nextcloud inte svarade då. I klienten får uppdragssidan knappen "Filer och länkar".

**Tech Stack:** Som etapp 1–3. Nya paket i `M29.Api`: MimeKit (läser `.eml`) och MsgReader (läser `.msg`). Verifiera senaste stabila version på nuget.org vid installation (kontrollerat 2026-11-25: MimeKit 4.18.2 och 5.0.0 finns, MsgReader 6.2.1).

**Spec:** `docs/design.md` (avsnitten Fillagring, Synliga mappar i Nextcloud, Leverantörsofferter v1, Mejl v1, Bilder och länkar, Etapper punkt 4 och Öppet)

## Global Constraints

- All UI-text är på svenska. Kod, identifierare och API-vägar är på engelska.
- Mappstruktur: `M29 ERP/<kundnr> <kundnamn>/<uppdragsnr> <titel>/` med undermapparna `Bilder`, `Mejl`, `Leverantörsofferter`, `Offerter` och `Rapporter`. `Offerter` och `Rapporter` skapas men används först i senare etapper.
- Mappar hittas på kund- och uppdragsnumret i början av namnet (följt av mellanslag). Appen rör aldrig mappar utanför `M29 ERP/`.
- Nextcloud är källan till sanning för filer. Inga fillistor i databasen.
- Nextcloud nås bara via WebDAV (`/remote.php/dav/files/{user}/...`) med tjänstekonto och app-lösenord. SSH/SFTP används inte.
- Inloggningsuppgifter ligger som miljövariabler (`Nextcloud__Url`, `Nextcloud__User`, `Nextcloud__AppPassword`) i den gitignorerade `deploy/.env`, aldrig i repot. Adressen och kontot är inte bekräftade än (användaren, 2026-11-25), så allt är konfigurerbart och testas utan riktig Nextcloud.
- Leverantörsofferter är synliga för alla inloggade och alla med åtkomst i Nextcloud (accepterat av användaren).
- Alla inloggade får lista, ladda upp, hämta och ta bort filer och länkar. Nextcloud har papperskorg för borttagna filer.
- Filstorlek: större än 0 byte och högst 25 MB. Bilder: `.png`, `.jpg`, `.jpeg`, `.gif`, `.webp`. Mejl: `.eml`, `.msg`. Leverantörsofferter: valfri filtyp utom `.exe`, `.dll`, `.bat`, `.cmd`, `.com`, `.msi`, `.js`, `.vbs`, `.ps1` och `.sh`.
- Filer levereras alltid som nedladdning (`Content-Disposition: attachment`), aldrig för visning i webbläsaren.
- Efter kodändringar: `dotnet format`, sedan `dotnet build` (som redan har `TreatWarningsAsErrors`; `-warnaserror` faller på etapp 1:s `TextBox.Watermark`) och `dotnet test` (kräver OrbStack/Docker, `~/.orbstack/bin` på PATH).

## Review Focus

1. **Svenska tecken och specialtecken i namn** (`Åkesson & Söner`, `Bygg #5`, `50 % rabatt`, mellanslag) ger rätt mapp och rätt WebDAV-URL, och olagliga tecken (`\ / : * ? " < > |`) byts ut. Testas i Task 1 och 3.
2. **Sökvägsfusk i filnamn** (`../x.png`, `a/b.png`, `..\x.png`, `%2e%2e`) hamnar aldrig utanför uppdragets mapp. Det ger 400 vid hämtning och borttagning, och rensat namn vid uppladdning. Testas i Task 5.
3. **Mapp som bytt namn i Nextcloud** (numret kvar först) hittas och dubbleras inte. Kunden som döps om får inte en ny mapp. Testas i Task 4.
4. **Nextcloud nere eller fel lösenord:** uppdraget skapas ändå (201), och fillistan ger 502 med ett begripligt meddelande, inte 500. Testas i Task 4 och 5.
5. **Samma filnamn två gånger, tom fil, för stor fil och fel filtyp:** den andra filen blir `namn (2).ext` och den första rörs inte. De övriga ger 400 och ingenting sparas. Fel format på `.eml`/`.msg` ger 400. Testas i Task 5 och 6.

Kundnummer som återanvänds (etapp 1, uppskjuten) påverkar inte mappletningen: kundmappen skapas först när kundens första uppdrag skapas, och en kund med uppdrag kan inte tas bort. Ett återanvänt nummer kan alltså aldrig möta en gammal mapp.

---

## Filstruktur

```
src/M29.Contracts/Files.cs                    FileFolder, FileDto, JobLinkDto, SaveJobLinkRequest
src/M29.Api/Files/FolderNames.cs              namn på kund-, uppdrags- och undermappar, rensning av tecken
src/M29.Api/Files/FileRules.cs                tillåtna filtyper, storlek, unikt filnamn
src/M29.Api/Files/IFileStore.cs               gränssnitt, StoredItem, FileStoreException
src/M29.Api/Files/LocalFileStore.cs
src/M29.Api/Files/NextcloudFileStore.cs
src/M29.Api/Files/FileStoreSetup.cs           registrering från konfiguration
src/M29.Api/Files/JobFolders.cs               hitta eller skapa uppdragets mappar
src/M29.Api/Files/FileEndpoints.cs            lista, ladda upp, hämta, ta bort
src/M29.Api/Files/MailMetadata.cs             läser .eml och .msg
src/M29.Api/Files/LinkEndpoints.cs
src/M29.Api/Db/Migrations/0005_job_mails.sql, 0006_job_links.sql
src/M29.Client/ViewModels/FilesViewModel.cs
src/M29.Client/Views/FilesView.axaml(.cs)
tests/M29.Api.Tests/FolderNamesTests.cs, FileRulesTests.cs, FileStoreContract.cs, LocalFileStoreTests.cs,
                    NextcloudFileStoreTests.cs, JobFoldersTests.cs, FileTests.cs, MailImportTests.cs, LinkTests.cs
tests/M29.Client.Tests/FilesViewModelTests.cs
```

---

### Task 1: Kontrakt, mappnamn och filregler

**Files:**

- Create: `src/M29.Contracts/Files.cs`, `src/M29.Api/Files/FolderNames.cs`, `src/M29.Api/Files/FileRules.cs`
- Test: `tests/M29.Api.Tests/FolderNamesTests.cs`, `tests/M29.Api.Tests/FileRulesTests.cs` (rena enhetstester)

**Interfaces:**

- Produces in `M29.Contracts`:
  - `static class FileFolder` med strängkonstanterna `Images = "images"`, `Mail = "mail"`, `SupplierOffers = "supplier-offers"`, `Offers = "offers"`, `Reports = "reports"`, och `static IReadOnlyList<string> All`. De är nycklar i API-vägen.
  - `FileDto(string Name, long Size, DateTime ModifiedUtc, string? Subject, string? Sender, DateTime? SentAt)` (de tre sista är bara satta för mejl).
  - `JobLinkDto(int Id, int JobId, string Url, string? Description, DateTime CreatedAt)` och `SaveJobLinkRequest(string Url, string? Description)`.
- Produces `static class FolderNames` (`M29.Api.Files`):
  - `const string Root = "M29 ERP"`
  - `static string Customer(int number, string name)` → `"1042 Åkesson & Söner"`
  - `static string Job(string number, string title)` → `"1042-2611-01 Bygg #5"`
  - `static string Sub(string folderKey)` → `images → "Bilder"`, `mail → "Mejl"`, `supplier-offers → "Leverantörsofferter"`, `offers → "Offerter"`, `reports → "Rapporter"`. Okänd nyckel kastar `ArgumentException`.
  - `static string Prefix(string numberPart)` → `numberPart + " "`
  - `static string Clean(string name, int maxLength)`: byter `\ / : * ? " < > |` och styrtecken mot `-`, slår ihop mellanslag, trimmar mellanslag och punkter i början och slutet, kapar till `maxLength`. Tomt resultat blir `"-"`.
- Produces `static class FileRules`:
  - `const long MaxBytes = 25 * 1024 * 1024`
  - `static string? Validate(string folderKey, string fileName, long length)` → felmeddelande eller `null`. Kontrollerar upload-tillåten mapp (`images`, `mail`, `supplier-offers`), storlek (1..MaxBytes) och filändelse enligt Global Constraints (skiftlägesokänsligt).
  - `static string SafeName(string fileName)`: tar bort sökvägsdelar (allt före sista `/` eller `\`), därefter `FolderNames.Clean(..., 150)`.
  - `static string Unique(string name, IEnumerable<string> existing)`: `bild.png` → `bild (2).png` → `bild (3).png`. Jämförelsen är skiftlägesokänslig. Filer utan ändelse får `(2)` sist.

- [ ] **Step 1: Failing tests:**
  - `FolderNamesTests`: `Customer(1042, "Åkesson & Söner") == "1042 Åkesson & Söner"`; `Clean("a/b\\c:d*e?f\"g<h>i|j", 100) == "a-b-c-d-e-f-g-h-i-j"`; `Clean("  ..Bygg   #5.. ", 100) == "Bygg #5"`; `Clean("", 100) == "-"`; `Clean(new string('x', 300), 100).Length == 100`; `Job("1042-2611-01", "Bygg #5") == "1042-2611-01 Bygg #5"` och att en titel på 300 tecken ger högst 120 tecken totalt; `Sub("images") == "Bilder"` och `Sub("mail") == "Mejl"`; `Sub("x")` kastar.
  - `FileRulesTests`: `[Theory] Validate` med fallen `("images","a.png",10) → null`, `("images","a.PNG",10) → null`, `("images","a.svg",10) → fel`, `("images","a.png",0) → fel`, `("images","a.png",MaxBytes+1) → fel`, `("mail","a.eml",1) → null`, `("mail","a.txt",1) → fel`, `("supplier-offers","offert.pdf",1) → null`, `("supplier-offers","x.exe",1) → fel`, `("supplier-offers","noext",1) → null`, `("offers","a.pdf",1) → fel` (inte uppladdningsbar).
  - `SafeName("../x.png") == "x.png"`, `SafeName("a\\..\\b.png") == "b.png"`, `SafeName("..") == "-"`.
  - `Unique("bild.png", ["bild.png"]) == "bild (2).png"`, `Unique("bild.png", ["Bild.PNG", "bild (2).png"]) == "bild (3).png"`, `Unique("bild.png", []) == "bild.png"`, `Unique("noext", ["noext"]) == "noext (2)"`.
- [ ] **Step 2:** Skapa stubbar som returnerar `""`/`null` och kör `dotnet test tests/M29.Api.Tests --filter "FolderNamesTests|FileRulesTests"`. Förväntat: FAIL på assertions.
- [ ] **Step 3:** Implementera. `Clean` med en `Regex` (generated) för förbjudna tecken och blanktecken.
- [ ] **Step 4:** Kör testerna. Förväntat: PASS.
- [ ] **Step 5:** Commit: `feat: add file contracts, folder names and file rules`.

### Task 2: `IFileStore` och lokal disk

**Files:**

- Create: `src/M29.Api/Files/IFileStore.cs`, `src/M29.Api/Files/LocalFileStore.cs`
- Test: `tests/M29.Api.Tests/FileStoreContract.cs` (abstrakt, delas av Task 3), `tests/M29.Api.Tests/LocalFileStoreTests.cs`

**Interfaces:**

- Produces:
  - `record StoredItem(string Name, bool IsFolder, long Size, DateTime ModifiedUtc)`
  - `class FileStoreException(string message, Exception? inner = null) : Exception` (lagret nåddes inte eller nekade)
  - `interface IFileStore` med relativa sökvägar med `/` som avgränsare och ocodade segment:
    - `Task<IReadOnlyList<StoredItem>> ListAsync(string folder)`: saknad mapp ger tom lista. Sorterad på namn (ordinalIgnoreCase).
    - `Task EnsureFolderAsync(string folder)`: skapar alla led, idempotent.
    - `Task WriteAsync(string path, Stream content)`: skriver över, föräldramappen finns redan.
    - `Task<Stream?> OpenReadAsync(string path)`: `null` om filen saknas.
    - `Task<bool> DeleteAsync(string path)`: `false` om den saknas.
  - `LocalFileStore(string root) : IFileStore`. Varje sökväg löses mot `root` och kastar `ArgumentException` om resultatet hamnar utanför `root` (sökvägsfusk).

- [ ] **Step 1: Failing tests.** `abstract class FileStoreContract` med `protected abstract IFileStore Create()` och testerna: `Missing_folder_lists_empty`; `Ensure_creates_nested_folders_and_is_idempotent` (lista visar undermappen med `IsFolder`); `Write_then_list_and_read` (innehåll, `Size`, `ModifiedUtc` inom en minut av nu, UTC); `Write_overwrites`; `Read_missing_returns_null`; `Delete_removes_and_reports_missing` (`true` sedan `false`); `Swedish_and_special_names_round_trip` (mappen `M29 ERP/1042 Åkesson & Söner/Bygg #5 50 %` och filen `Ö 100% & co.png`). `LocalFileStoreTests : FileStoreContract` använder en tempkatalog per test. Eget test `Path_outside_root_throws` (`"../x"` och `"a/../../x"`).
- [ ] **Step 2:** Stubbar som kastar `NotImplementedException`. Kör `--filter LocalFileStoreTests`. Förväntat: FAIL.
- [ ] **Step 3:** Implementera. Lägg i samma uppgift `FileStoreSetup.AddM29Files(this IServiceCollection, IConfiguration)`: om `Nextcloud:Url` är satt registreras `NextcloudFileStore` (Task 3, lägg till i Task 3), annars om `Files:Root` är satt `LocalFileStore(root)`, annars kastas `InvalidOperationException("Set Nextcloud:Url or Files:Root.")` vid start, som `Jwt:Key`. `Program.cs` anropar den. `tests/M29.Api.Tests/ApiFixture.cs` sätter `Files:Root` till en tempkatalog som tas bort i `DisposeAsync`, och `ResetAsync` tömmer den.
- [ ] **Step 4:** Kör hela `dotnet test`. Förväntat: PASS.
- [ ] **Step 5:** Commit: `feat: add file store interface and local disk store`.

### Task 3: Nextcloud via WebDAV

**Files:**

- Create: `src/M29.Api/Files/NextcloudFileStore.cs`
- Modify: `src/M29.Api/Files/FileStoreSetup.cs` (registrera, `AddHttpClient`)
- Test: `tests/M29.Api.Tests/NextcloudFileStoreTests.cs`

**Interfaces:**

- Consumes: Task 2.
- Produces: `NextcloudFileStore(HttpClient http, string baseUrl, string user, string appPassword) : IFileStore`. Alla anrop går till `{baseUrl}/remote.php/dav/files/{user}/{path}` med Basic-autentisering. Varje segment kodas med `Uri.EscapeDataString`. Konfiguration: `Nextcloud:Url`, `Nextcloud:User`, `Nextcloud:AppPassword` (alla tre krävs när `Url` är satt, annars start-fel).
  - `ListAsync`: `PROPFIND` med `Depth: 1`, tolkar `multistatus` (`d:href`, `d:getcontentlength`, `d:getlastmodified`, `d:resourcetype/d:collection`) med `System.Xml.Linq`, hoppar över mappen själv, avkodar `href` med `Uri.UnescapeDataString`. 404 → tom lista.
  - `EnsureFolderAsync`: `MKCOL` per led. 201 och 405 (finns redan) räknas som lyckat.
  - `WriteAsync`: `PUT`. `OpenReadAsync`: `GET` med `ResponseHeadersRead`, 404 → `null`. `DeleteAsync`: `DELETE`, 404 → `false`.
  - Varje annat felsvar (401, 403, 5xx) och `HttpRequestException` blir `FileStoreException` (utan lösenordet i meddelandet).

- [ ] **Step 1: Failing tests** mot en `HttpMessageHandler`-stub som spelar in begäranden och svarar med inspelade Nextcloud-svar:
  - `Writes_with_basic_auth_and_escaped_url`: `PUT https://cloud.test/remote.php/dav/files/svc/M29%20ERP/1042%20%C3%85kesson%20%26%20S%C3%B6ner/Bygg%20%235/a%20%25.png` med rätt `Authorization`-huvud.
  - `Lists_parse_multistatus`: ett inspelat svar med en mapp (skippas), en fil med mellanslag och å/ä/ö i `href` och en undermapp. Förväntade `StoredItem`: namn avkodade, `Size`, `ModifiedUtc` från `getlastmodified` (RFC 1123), `IsFolder`.
  - `Missing_folder_lists_empty` (404), `Read_missing_returns_null`, `Delete_missing_returns_false`.
  - `Ensure_treats_405_as_existing_and_creates_each_level`: tre `MKCOL` i ordning.
  - `Errors_become_FileStoreException`: 401, 503 och en kastad `HttpRequestException`. `Message` innehåller inte lösenordet.
  - `Setup_requires_all_three_settings`: bara `Nextcloud:Url` satt ger start-fel.
- [ ] **Step 2:** Kör `--filter NextcloudFileStoreTests`. Förväntat: FAIL.
- [ ] **Step 3:** Implementera. Samma `FileStoreContract` körs inte mot Nextcloud här (kräver server); den körs manuellt i Task 10.
- [ ] **Step 4:** Kör hela `dotnet test`. Förväntat: PASS.
- [ ] **Step 5:** Commit: `feat: add nextcloud webdav file store`.

### Task 4: Uppdragets mappar

**Files:**

- Create: `src/M29.Api/Files/JobFolders.cs`
- Modify: `src/M29.Api/Jobs/JobEndpoints.cs` (skapa mapparna efter att uppdraget skapats), `src/M29.Api/Program.cs` (`AddSingleton<JobFolders>`)
- Test: `tests/M29.Api.Tests/JobFoldersTests.cs` (mot `LocalFileStore`), tillägg i `tests/M29.Api.Tests/JobTests.cs`

**Interfaces:**

- Consumes: Task 1 och 2.
- Produces `JobFolders(IFileStore store)`:
  - `Task<string> EnsureAsync(int customerNumber, string customerName, string jobNumber, string jobTitle, string folderKey)` → sökvägen `M29 ERP/<kundmapp>/<uppdragsmapp>/<undermapp>`. Hittar befintlig mapp på prefixet `"{customerNumber} "` respektive `"{jobNumber} "` (första träffen i namnordning), annars skapas den med `FolderNames`. Skapar alltid alla fem undermappar när uppdragsmappen skapas, och den begärda undermappen om den saknas.
  - `Task EnsureJobAsync(...)` → samma utan `folderKey`, för skapandet.
- `POST /api/jobs` anropar `EnsureJobAsync` efter att raden sparats. `FileStoreException` fångas och loggas (`ILogger`), uppdraget returneras ändå med 201.

- [ ] **Step 1: Failing tests:**
  - `Creates_customer_job_and_five_subfolders`: efter `EnsureJobAsync(1042, "Åkesson & Söner", "1042-2611-01", "Bygg #5")` finns `M29 ERP/1042 Åkesson & Söner/1042-2611-01 Bygg #5/` med `Bilder`, `Mejl`, `Leverantörsofferter`, `Offerter`, `Rapporter`.
  - `Second_job_for_same_customer_reuses_customer_folder`.
  - `Renamed_folders_are_found_by_number`: kundmappen döpts om till `1042 Nytt namn` och uppdragsmappen till `1042-2611-01 Annat` i lagret, och `EnsureAsync(..., "images")` ger sökvägen under de nya namnen utan att skapa några nya mappar.
  - `Customer_number_prefix_does_not_match_longer_numbers`: mappen `10420 Annan kund` hittas inte för kund 1042.
  - `Missing_subfolder_is_recreated`: en borttagen `Bilder` skapas igen.
  - `JobTests.Create_job_creates_folder`: `POST /api/jobs` skapar mappen i fixturens `IFileStore` (hämtas ur `Fixture.Services`; lägg till en `Services`-egenskap i `ApiFixture`).
  - `JobTests.Create_job_succeeds_when_store_fails`: en `IFileStore` som kastar `FileStoreException` (ersätt i testtjänsterna) ger ändå 201.
- [ ] **Step 2:** Kör `--filter "JobFoldersTests|JobTests"`. Förväntat: FAIL.
- [ ] **Step 3:** Implementera. `shortcut:` två samtidiga anrop kan skapa två mappar med samma nummer, då väljs den första i namnordning. Uppgradera med en lås per uppdrag om det händer.
- [ ] **Step 4:** Kör hela `dotnet test`. Förväntat: PASS, inklusive etapp 1–3.
- [ ] **Step 5:** Commit: `feat: create nextcloud folders when a job is created`.

### Task 5: Fil-API

**Files:**

- Create: `src/M29.Api/Files/FileEndpoints.cs`
- Modify: `src/M29.Api/Program.cs` (`api.MapFileEndpoints()`)
- Test: `tests/M29.Api.Tests/FileTests.cs`

**Interfaces:**

- Consumes: Task 1, 2 och 4, `JobEndpoints.FindAsync`, `CustomerEndpoints.FindAsync`.
- Produces endpoints (alla kräver inloggning), `{folder}` är en `FileFolder`-nyckel:
  - `GET /api/jobs/{jobId}/files/{folder}` → `IReadOnlyList<FileDto>` (bara filer, sorterade på namn). 404 för okänt uppdrag eller okänd mapp.
  - `POST /api/jobs/{jobId}/files/{folder}` (multipart, fältet `file`) → 201 med `FileDto`. Validering med `FileRules.Validate`, namnet via `SafeName` och `Unique` mot mappens innehåll. 400 med meddelandet från `Validate`. Endpointen anropar `.DisableAntiforgery()` (JWT i huvud, inga cookies).
  - `GET /api/jobs/{jobId}/files/{folder}/{name}` → filen med `Content-Disposition: attachment` och `application/octet-stream`. 404 om den saknas, 400 om `name` innehåller `/`, `\` eller är `.`/`..`.
  - `DELETE /api/jobs/{jobId}/files/{folder}/{name}` → 204, 404 om den saknas, samma namnkontroll.
  - `FileStoreException` ger 502 (`Results.Problem("The file server is not available.", statusCode: 502)`) på alla fyra.

- [ ] **Step 1: Failing tests** (hjälpare skapar kund och uppdrag; `LocalFileStore` i fixturen):
  - `Employee_uploads_lists_downloads_and_deletes`: bild upp → 201, listan har den, hämtningen ger samma bytes med `attachment`, borttagning ger 204 och tom lista.
  - `Same_name_twice_gets_suffix`: `bild.png` två gånger ger `bild.png` och `bild (2).png`, och första filens innehåll är orört.
  - `Upload_rules_return_400`: `[Theory]` med tom fil, fil över 25 MB, `a.svg` i `images`, `a.exe` i `supplier-offers`, och uppladdning till `offers`.
  - `Path_tricks_are_contained`: filnamnet `../x.png` vid uppladdning sparas som `x.png` i rätt mapp. `GET`/`DELETE` med `name` = `..%2Fsecret.png` och `a%5Cb.png` ger 400. Inget skrivs utanför uppdragets mapp (kontrollera lagret).
  - `Files_end_up_in_the_job_folder_in_the_store`: filen finns under `M29 ERP/<kund>/<uppdrag>/Bilder/`.
  - `Folder_is_created_on_demand_when_missing`: efter att mappen tagits bort ur lagret fungerar uppladdningen.
  - `Unknown_job_or_folder_returns_404`, `Download_missing_returns_404`, `Requires_login` (401).
  - `Store_failure_returns_502`.
  - `Other_jobs_files_are_not_listed`: två uppdrag, var sin fil.
- [ ] **Step 2:** Kör `--filter FileTests`. Förväntat: FAIL (404 på vägarna).
- [ ] **Step 3:** Implementera. Läs upp filen ur `IFormFile.OpenReadStream()` direkt till `WriteAsync`. Kontrollera `Length` mot `MaxBytes` före skrivning (kroppsgränsen i Kestrel är 30 MB som standard och lämnas orörd). Välj `JobFolders.EnsureAsync` för sökvägen.
- [ ] **Step 4:** Kör hela `dotnet test`. Förväntat: PASS.
- [ ] **Step 5:** Commit: `feat: add job file endpoints`.

### Task 6: Mejlimport (.eml och .msg)

**Files:**

- Create: `src/M29.Api/Db/Migrations/0005_job_mails.sql`, `src/M29.Api/Files/MailMetadata.cs`
- Modify: `src/M29.Api/M29.Api.csproj` (MimeKit, MsgReader), `src/M29.Api/Files/FileEndpoints.cs` (mejlgrenen), `tests/M29.Api.Tests/ApiFixture.cs` (`ResetAsync` tömmer `job_mails` före `jobs`)
- Test: `tests/M29.Api.Tests/MailImportTests.cs`, testfiler `tests/M29.Api.Tests/Samples/sample.eml` och `sample.msg`

**Interfaces:**

- Consumes: Task 5.
- Produces: `record MailInfo(string Subject, string Sender, DateTime? SentAtUtc)` och `static class MailMetadata { static MailInfo Read(string fileName, Stream content) }` som läser `.eml` med MimeKit (`MimeMessage.Load`, rubrik, `From` som `Namn <adress>`, `Date` som UTC) och `.msg` med MsgReader. Okänd eller trasig fil kastar `InvalidDataException`. Saknad rubrik blir `"(ingen rubrik)"`.
- Schema: `job_mails(id, job_id INT FK jobs, file_name VARCHAR(255), subject VARCHAR(500), sender VARCHAR(500), sent_at DATETIME(6) NULL, UNIQUE KEY (job_id, file_name))`. `utf8mb4_swedish_ci`.
- Beteende: uppladdning till `mail` läser metadata ur filen före skrivning (400 vid `InvalidDataException`, inget sparas), sparar filen i `Mejl` och en rad i `job_mails` under det unika filnamnet. Listan över `mail` slår ihop mappens filer med `job_mails` på filnamnet (filer utan rad, till exempel släppta direkt i Nextcloud, visas utan rubrik). Borttagning tar bort raden också. Rubrik och avsändare kortas till 500 tecken.

- [ ] **Step 1: Failing tests:**
  - `Eml_upload_stores_file_and_metadata`: `sample.eml` (rubrik `Offert på fönster`, från `Pelle Leverantör <pelle@lev.test>`, daterad `Tue, 10 Nov 2026 09:30:00 +0100`) ger `FileDto` med `Subject`, `Sender` och `SentAt == 2026-11-10 08:30 UTC`. Listan visar samma värden.
  - `Msg_upload_stores_file_and_metadata` med `sample.msg` (skapas en gång i Outlook eller med ett litet skript och checkas in som testdata, utan riktiga personuppgifter).
  - `Eml_with_encoded_subject_is_decoded`: rubriken `=?UTF-8?B?...?=` med å/ä/ö.
  - `Garbage_file_named_eml_returns_400_and_stores_nothing`, `Empty_subject_gets_placeholder`.
  - `File_dropped_in_store_lists_without_metadata`.
  - `Delete_removes_metadata_row`, `Duplicate_name_gets_suffix_and_own_row`.
- [ ] **Step 2:** Kör `--filter MailImportTests`. Förväntat: FAIL.
- [ ] **Step 3:** Lägg till paketen, skriv migreringen (`Migrator` läser inbäddade skript) och implementera.
- [ ] **Step 4:** Kör hela `dotnet test`. Förväntat: PASS. Kör också `dotnet build src/M29.Client.Browser`: MimeKit och MsgReader refereras bara från API:t, så klienten påverkas inte.
- [ ] **Step 5:** Commit: `feat: import eml and msg mail to a job`.

### Task 7: Länkar

**Files:**

- Create: `src/M29.Api/Db/Migrations/0006_job_links.sql`, `src/M29.Api/Files/LinkEndpoints.cs`
- Modify: `src/M29.Api/Program.cs` (`api.MapLinkEndpoints()`), `tests/M29.Api.Tests/ApiFixture.cs` (`ResetAsync` tömmer `job_links` före `jobs`)
- Test: `tests/M29.Api.Tests/LinkTests.cs`

**Interfaces:**

- Consumes: `JobLinkDto`, `SaveJobLinkRequest` (Task 1).
- Schema: `job_links(id, job_id INT FK jobs, url VARCHAR(2000), description VARCHAR(200) NULL, created_at DATETIME(6), KEY (job_id))`.
- Produces (inloggad):
  - `GET /api/jobs/{jobId}/links` → `IReadOnlyList<JobLinkDto>` i skapandeordning. 404 för okänt uppdrag.
  - `POST /api/jobs/{jobId}/links` → 201.
  - `DELETE /api/links/{id}` → 204 eller 404.
  - Validering (400): `Url` måste vara en absolut `http`- eller `https`-adress, högst 2 000 tecken (`javascript:`, `file:` och relativa adresser nekas). Beskrivningen trimmas, tom blir `null`, högst 200 tecken.

- [ ] **Step 1: Failing tests:** `Adds_lists_and_deletes_link`; `Invalid_links_return_400` (`[Theory]`: `javascript:alert(1)`, `file:///etc/passwd`, `/relativ`, `ftp://x.se`, tom, 2 001 tecken, beskrivning på 201 tecken); `Description_is_trimmed_and_blank_becomes_null`; `Unknown_job_returns_404`; `Delete_unknown_returns_404`; `Links_are_per_job`.
- [ ] **Step 2:** Kör `--filter LinkTests`. Förväntat: FAIL.
- [ ] **Step 3:** Implementera.
- [ ] **Step 4:** Kör hela `dotnet test`. Förväntat: PASS.
- [ ] **Step 5:** Commit: `feat: add job links`.

### Task 8: API-klient och FilesViewModel

**Files:**

- Modify: `src/M29.Client/Api/IApiClient.cs`, `src/M29.Client/Api/HttpApiClient.cs`, `src/M29.Client/Api/ClientJson.cs` (`[JsonSerializable]` för `FileDto`, `IReadOnlyList<FileDto>`, `JobLinkDto`, `IReadOnlyList<JobLinkDto>`, `SaveJobLinkRequest`), `src/M29.Client/ViewModels/ErrorMessages.cs` (502 och 413), `tests/M29.Client.Tests/FakeApiClient.cs`
- Create: `src/M29.Client/ViewModels/FilesViewModel.cs`
- Test: `tests/M29.Client.Tests/FilesViewModelTests.cs`

**Interfaces:**

- Consumes: endpoints från Task 5–7.
- Produces in `IApiClient`:
  - `Task<IReadOnlyList<FileDto>> GetFilesAsync(int jobId, string folder)`
  - `Task<FileDto> UploadFileAsync(int jobId, string folder, string fileName, byte[] content)`
  - `Task<byte[]> DownloadFileAsync(int jobId, string folder, string name)`
  - `Task DeleteFileAsync(int jobId, string folder, string name)`
  - `Task<IReadOnlyList<JobLinkDto>> GetLinksAsync(int jobId)`, `Task<JobLinkDto> AddLinkAsync(int jobId, SaveJobLinkRequest request)`, `Task DeleteLinkAsync(int id)`
  - Filnamnet i URL:en kodas med `Uri.EscapeDataString`.
- Produces: `FakeApiClient.Files` (`Dictionary<string, List<FileDto>>` på mappnyckel), `FakeApiClient.Links`. Anropen registreras i `Calls` och följer `NextError`.
- Produces: `FilesViewModel(IApiClient api, JobDto job, Action close)`, med:
  - `ObservableCollection<FileDto> Images, Mail, SupplierOffers`, `ObservableCollection<JobLinkDto> Links`, `string? Error`, `string? Status`.
  - `Task LoadAsync()` (laddar de tre mapparna och länkarna, ett fel i en mapp stoppar inte de andra).
  - `Task UploadAsync(string folder, string fileName, byte[] content)`: stoppar klientsidigt över 25 MB med `Error = FilesViewModel.TooLargeMessage` utan anrop.
  - `Task<byte[]?> DownloadAsync(string folder, FileDto file)`, `Task DeleteAsync(string folder, FileDto file)`.
  - `string NewLinkUrl`, `string? NewLinkDescription`, `AddLinkCommand` (inaktiv utan adress), `DeleteLinkCommand(JobLinkDto)`, `CloseCommand`.
  - Texter: rubrik "Filer och länkar", flikar "Bilder", "Mejl", "Leverantörsofferter", "Länkar". `TooLargeMessage` = "Filen är större än 25 MB." 400 vid uppladdning: "Filen kunde inte laddas upp. Kontrollera filtyp och storlek (högst 25 MB)." 502: "Filservern (Nextcloud) svarar inte. Försök igen om en stund."

- [ ] **Step 1: Failing tests:**
  - `Load_fills_all_lists`; `Folder_error_does_not_block_other_lists` (502 på bilder, mejl laddas ändå, `Error` satt).
  - `Upload_calls_api_and_reloads_folder`; `Upload_over_25_MB_is_rejected_without_call`; `Upload_bad_request_shows_message`.
  - `Delete_calls_api_and_reloads`; `Download_returns_bytes`.
  - `Add_link_posts_and_clears_form`; `Add_link_disabled_without_url`; `Delete_link_removes_it`.
  - `Bad_gateway_shows_nextcloud_message`.
- [ ] **Step 2:** Kör `dotnet test tests/M29.Client.Tests --filter FilesViewModelTests`. Förväntat: FAIL.
- [ ] **Step 3:** Implementera. Uppladdning i `HttpApiClient` med `MultipartFormDataContent` och fältet `file`.
- [ ] **Step 4:** Kör hela `dotnet test`. Förväntat: PASS.
- [ ] **Step 5:** Commit: `feat: add files view model and api client`.

### Task 9: Vy och koppling

**Files:**

- Create: `src/M29.Client/Views/FilesView.axaml`, `src/M29.Client/Views/FilesView.axaml.cs`
- Modify: `src/M29.Client/ViewLocator.cs` (`FilesViewModel => new FilesView()`), `src/M29.Client/ViewModels/JobEditViewModel.cs` (parametern `Action<JobDto>? openFiles = null` och `OpenFilesCommand`), `src/M29.Client/Views/JobEditView.axaml` (knappen "Filer och länkar" bredvid offertknappen, bara för befintligt uppdrag), `src/M29.Client/ViewModels/MainViewModel.cs` (`OpenFiles` som `OpenOffers`)
- Test: `tests/M29.Client.Tests/JobEditViewModelTests.cs`, `tests/M29.Client.Tests/MainViewModelTests.cs`

**Interfaces:**

- Consumes: Task 8, samma mönster som `OffersView.axaml.cs` (`OnDownloadPdfClick`, `SaveFilePickerAsync`).
- Produces: `FilesView` med `TabControl` (Bilder, Mejl, Leverantörsofferter, Länkar). Varje filflik har listan (namn, storlek i KB/MB med decimalkomma, datum, och för mejl rubrik, avsändare och datum), knapparna "Ladda upp" (`StorageProvider.OpenFilePickerAsync`, läser filen till `byte[]`, filtypsfilter per flik), "Ladda ner" (`SaveFilePickerAsync` med filens namn) och "Ta bort" (med bekräftelse "Ta bort {namn}?"). Bildfliken visar förhandsvisning av vald bild (`Bitmap` av nedladdade bytes, i code-behind). Länkfliken har adressfält, beskrivning, "Lägg till" och en klickbar lista (`TopLevel.Launcher.LaunchUriAsync`) med "Ta bort".
- Produces: `JobEditViewModel.OpenFilesCommand` och `MainViewModel` som öppnar `FilesViewModel` med tillbaka till uppdraget.

- [ ] **Step 1: Failing tests:** `JobEditViewModelTests.Open_files_calls_callback_for_existing_job`, `New_job_cannot_open_files`, `MainViewModelTests.Open_files_from_job_shows_files_page_and_back_returns`.
- [ ] **Step 2:** Kör `dotnet test tests/M29.Client.Tests`. Förväntat: FAIL.
- [ ] **Step 3:** Implementera vy och koppling. Läs `OffersView.axaml.cs` först och följ samma felhantering för filväljare som saknas.
- [ ] **Step 4:** Kör hela `dotnet test`, samt `dotnet build src/M29.Client.Desktop` och `dotnet build src/M29.Client.Browser`. Förväntat: PASS, inga varningar.
- [ ] **Step 5:** Commit: `feat: add files and links page to the client`.

### Task 10: Drift och slutkontroll

**Files:**

- Modify: `deploy/.env.example` (`Nextcloud__Url=`, `Nextcloud__User=`, `Nextcloud__AppPassword=` tomma, med kommentar), `docs/deploy.md` (avsnittet Nextcloud), `docs/design.md`, `TODO.md`

- [ ] **Step 1:** `docs/deploy.md`: nytt avsnitt "Nextcloud" med att skapa ett tjänstekonto, skapa ett app-lösenord under Inställningar → Säkerhet i Nextcloud, lägga de tre variablerna i `deploy/.env` på VPS:en (aldrig i chatt eller repo), och att API:t vägrar starta utan `Nextcloud__Url` eller `Files__Root`. Notera att utan Nextcloud-variablerna används `Files__Root`, som i Docker bara är tillfällig lagring.
- [ ] **Step 2:** `dotnet format --verify-no-changes`, `dotnet build` och `dotnet test`. Förväntat: inga ändringar, inga varningar, alla tester gröna.
- [ ] **Step 3:** Kör `FileStoreContract` mot en riktig Nextcloud: starta en tillfällig container (`docker run --rm -d -p 8089:80 -e SQLITE_DATABASE=nc -e NEXTCLOUD_ADMIN_USER=svc -e NEXTCLOUD_ADMIN_PASSWORD=<slumpat engångsvärde> nextcloud:apache`), vänta tills `/status.php` visar `installed: true`, och kör kontraktstesterna mot den via en tillfällig `NextcloudFileStoreLiveTests` som läser adress och lösenord ur miljövariabler (hoppas över när de saknas, checkas inte in med värden). Ta bort containern efteråt. Rapportera avvikelser mot de inspelade svaren och rätta Task 3-testerna.
- [ ] **Step 4:** Kör hela flödet lokalt (`Files__Root` satt, tillfällig MariaDB-container och separat compose-projekt med scratchfil för miljövariabler, tas bort efteråt): logga in som admin i Desktop-klienten (dev quick-login), skapa kund och uppdrag, kontrollera mappträdet på disk, ladda upp en bild, en `.eml` och en PDF, hämta tillbaka dem, lägg till och öppna en länk. Logga in som anställd i webbläsaren (nycklar, inte `type`-åtgärden) och ladda upp och ladda ner en bild.
- [ ] **Step 5:** Uppdatera `docs/design.md` om beslut ändrats (mejlmetadata i `job_mails`, mappar skapas även vid första åtkomst, filtyper och 25 MB) och stryk "Nextcloud-adress och tjänstekonto bekräftas" under Öppet till "Adress och konto fylls i `deploy/.env` före driftsättning". `TODO.md`: lägg till det som skjutits upp (se nedan). Commit: `docs: update design and todo after stage 4`.

## Medvetet utelämnat

- Spara offert-PDF:er och lägesrapporter i `Offerter` och `Rapporter` (mapparna skapas, men fylls först i etapp 5 eller senare).
- Beloppsfält och koppling till offertrad för leverantörsofferter (redan i `TODO.md`).
- Automatisk mejlhämtning (redan i `TODO.md`) och sökning i mejlinnehåll.
- Import av befintliga Nextcloud-mappar (redan i `TODO.md`).
- Virusskanning, behörighet per mapp i appen och versionshantering av filer (Nextcloud sköter papperskorg och versioner).
- Strömmande uppladdning över 25 MB och miniatyrer i bildlistan.
- Lås per uppdrag mot dubbla mappar vid två samtidiga första anrop.
