# Etapp 2: Offert – implementationsplan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Offerter i flera versioner per uppdrag, med material- och arbetsrader, beräkning med moms, status och PDF med logga. Inköpspris och påslag syns bara för Admin.

**Architecture:** Två nya tabeller (`offers`, `offer_rows`) i migrering `0003_offers.sql`. Nya endpoints i `src/M29.Api/Offers/`. Beräkningen ligger i `M29.Contracts/OfferMath.cs`, så att API, PDF och klientens liveberäkning räknar likadant. API:t bygger alltid DTO:n via en funktion som tar `showCost`, och PDF:en byggs alltid från kundvyn (`showCost: false`). I klienten nås offerterna från uppdragsformuläret via en ny sida med lista och redigering.

**Tech Stack:** Som etapp 1, plus QuestPDF 2026.9.2 (Community-licens).

**Spec:** `docs/design.md` (avsnitten Offert, Offerter och Etapper punkt 2)

## Global Constraints

- All UI-text och PDF-text är på svenska. Kod, identifierare och API-vägar är på engelska.
- Status lagras som `Draft`, `Sent`, `Approved`, `Rejected` och visas som Utkast, Skickad, Godkänd, Avböjd.
- Radtyper lagras som `Material` och `Labour` och visas som Material och Arbete.
- Materialrad: inköpspris × antal × (1 + påslag %). Arbetsrad: timmar × timpris.
- Moms 25 % på totalen. Alla belopp avrundas till öre med `MidpointRounding.AwayFromZero`.
- Högst en offert per uppdrag kan ha status Godkänd.
- Rollen Employee får aldrig inköpspris eller påslag, varken i JSON-svar, PDF eller UI.
- Samtidiga ändringar av samma offert: den senare nekas med HTTP 409 (heltalskolumn `version`).
- Belopp formateras med decimalkomma och hårt mellanslag som tusentalsavgränsare, t.ex. `1 234,50 kr`. Formatet byggs med en egen `NumberFormatInfo`, inte `CultureInfo("sv-SE")`, eftersom webbklienten kan sakna kulturdata.
- Efter kodändringar: `dotnet format`, sedan `dotnet build -warnaserror` och `dotnet test` (kräver OrbStack/Docker).

## Review Focus

1. **Avrundning på öret.** Moms på 0,10 kr ger 0,03 kr (AwayFromZero), inte 0,02 kr (bankers rounding, standard i `Math.Round`). Testas i Task 1.
2. **Summan på PDF:en går ihop.** Á-pris avrundas först och radbeloppet räknas på det avrundade á-priset, så att antal × á-pris = belopp på varje rad. Testas i Task 1.
3. **Anställd ser inget inköpspris i något svar**, varken i listan, i en enskild offert eller i svaret efter att admin sparat. Svarets råa JSON får inte innehålla inköpspriset. Testas i Task 2.
4. **Ogiltiga rader ger 400, inte 500:** tom eller för lång beskrivning (över 500 tecken), antal 0 eller negativt, negativt pris, fler än två decimaler och belopp som inte ryms i `DECIMAL(12,2)`. Testas i Task 2.
5. **Två godkända offerter samtidigt.** Två parallella godkännanden av olika offerter på samma uppdrag ger en 200 och en 409. Säkras med ett unikt index. Testas i Task 3.

---

## Filstruktur

```
src/M29.Contracts/Offers.cs              records, OfferStatus, OfferRowKind
src/M29.Contracts/OfferMath.cs           beräkning och beloppsformat
src/M29.Api/Db/Migrations/0003_offers.sql
src/M29.Api/Offers/OfferEndpoints.cs     endpoints, validering, DTO-bygge
src/M29.Api/Offers/OfferPdf.cs           QuestPDF-dokument
src/M29.Api/Offers/logo.png              inbäddad resurs
src/M29.Client/ViewModels/OffersViewModel.cs      lista, val, ny version
src/M29.Client/ViewModels/OfferEditViewModel.cs   rader, summor, status, spara, PDF
src/M29.Client/Views/OffersView.axaml(.cs)
tests/M29.Api.Tests/OfferMathTests.cs, OfferTests.cs, OfferPdfTests.cs
tests/M29.Client.Tests/OfferViewModelTests.cs
```

---

### Task 1: Beräkning och kontrakt

**Files:**

- Create: `src/M29.Contracts/Offers.cs`, `src/M29.Contracts/OfferMath.cs`
- Test: `tests/M29.Api.Tests/OfferMathTests.cs` (ren enhetstest)

**Interfaces:**

- Produces: `static class OfferStatus { Draft, Sent, Approved, Rejected; IReadOnlyList<string> All }` och `static class OfferRowKind { Material, Labour }`, i samma stil som `Roles`.
- Produces records:
  - `OfferRowDto(string Kind, string Description, decimal Quantity, decimal? PurchasePrice, decimal? MarkupPercent, decimal UnitPrice, decimal Amount)`. `UnitPrice` är kundens á-pris (material: inköpspris med påslag, arbete: timpris). `PurchasePrice` och `MarkupPercent` är `null` för arbetsrader och för Employee.
  - `OfferDto(int Id, int JobId, int VersionNo, string Status, string? Note, DateTime CreatedAt, DateTime? SentAt, IReadOnlyList<OfferRowDto> Rows, decimal Subtotal, decimal Vat, decimal Total, int Version)`
  - `SaveOfferRowRequest(string Kind, string Description, decimal Quantity, decimal Price, decimal MarkupPercent)`. `Price` är inköpspris eller timpris. `MarkupPercent` ignoreras för arbetsrader.
  - `CreateOfferRequest(int? CopyFromOfferId)`
  - `UpdateOfferRequest(string? Note, IReadOnlyList<SaveOfferRowRequest> Rows, int Version)`
  - `SetOfferStatusRequest(string Status, int Version)`
- Produces: `static class OfferMath`, med:
  - `const decimal VatRate = 0.25m`
  - `static decimal Round(decimal value)`: två decimaler, `AwayFromZero`.
  - `static decimal UnitPrice(string kind, decimal price, decimal markupPercent)`: material `Round(price × (1 + markup/100))`, arbete `price`.
  - `static decimal Amount(decimal quantity, decimal unitPrice)` → `Round(quantity × unitPrice)`.
  - `static (decimal Subtotal, decimal Vat, decimal Total) Totals(IEnumerable<decimal> amounts)`: moms = `Round(subtotal × VatRate)`.
  - `static string Sek(decimal value)` → `"1 234,50 kr"` (hårt mellanslag U+00A0).

- [ ] **Step 1: Failing tests:**
  - `Material_unit_price_includes_markup_rounded_to_ore`: `UnitPrice(Material, 99.99m, 15m) == 114.99m` (114,9885).
  - `Labour_ignores_markup`: `UnitPrice(Labour, 650m, 20m) == 650m`.
  - `Amount_uses_rounded_unit_price`: `Amount(3m, 114.99m) == 344.97m`.
  - `Vat_is_25_percent_rounded_away_from_zero`: `Totals([0.10m]) == (0.10m, 0.03m, 0.13m)`.
  - `Totals_sum_rows_then_add_vat`: `Totals([344.97m, 1950m]) == (2294.97m, 573.74m, 2868.71m)` (573,7425).
  - `Empty_offer_totals_zero`
  - `Sek_formats_swedish`: `Sek(1234.5m) == "1 234,50 kr"` och `Sek(0m) == "0,00 kr"`.
- [ ] **Step 2:** Kör `dotnet test --filter OfferMathTests`. Förväntat: FAIL på assertion (stubbar som returnerar 0 och `""`).
- [ ] **Step 3:** Implementera.
- [ ] **Step 4:** Kör testerna. Förväntat: PASS.
- [ ] **Step 5:** Commit: `feat: add offer contracts and calculation`.

### Task 2: Schema och offert-API (skapa, läsa, spara, dölja kostnad)

**Files:**

- Create: `src/M29.Api/Db/Migrations/0003_offers.sql`, `src/M29.Api/Offers/OfferEndpoints.cs`
- Modify: `src/M29.Api/Program.cs` (`api.MapOfferEndpoints()`), `tests/M29.Api.Tests/ApiFixture.cs` (`ResetAsync` tömmer `offer_rows` och `offers` före `jobs`)
- Test: `tests/M29.Api.Tests/OfferTests.cs`

**Interfaces:**

- Consumes: Task 1, `AuthSetup.AdminPolicy`, `DuplicateKey.RetryAsync`.
- Produces endpoints:
  - `GET /api/jobs/{jobId}/offers` (inloggad): offerter sorterade på `VersionNo`. 404 om uppdraget saknas.
  - `GET /api/offers/{id}` (inloggad).
  - `POST /api/jobs/{jobId}/offers` (Admin): ny offert i status Draft med `VersionNo = MAX + 1`. Med `CopyFromOfferId` kopieras anteckning och rader från en offert på samma uppdrag (400 annars). 201 med `OfferDto`.
  - `PUT /api/offers/{id}` (Admin): ersätter anteckning och alla rader i en transaktion. 409 vid fel version eller om status inte är Draft.
  - `DELETE /api/offers/{id}` (Admin): bara Draft, annars 409.
- Produces: `static OfferDto ToDto(OfferRecord offer, IEnumerable<OfferRowRecord> rows, bool showCost)` i `OfferEndpoints`, som Task 3 och 4 använder. `showCost` är `user.IsInRole(Roles.Admin)`.

Schema (`utf8mb4_swedish_ci`, som 0001):

- `offers(id, job_id FK, version_no INT, status ENUM('Draft','Sent','Approved','Rejected') DEFAULT 'Draft', note TEXT NULL, created_at DATETIME(6), sent_at DATETIME(6) NULL, version INT DEFAULT 1, approved_job_id INT AS (IF(status = 'Approved', job_id, NULL)) PERSISTENT, UNIQUE(job_id, version_no), UNIQUE(approved_job_id))`
- `offer_rows(id, offer_id FK ON DELETE CASCADE, position INT, kind ENUM('Material','Labour'), description VARCHAR(500), quantity DECIMAL(12,2), price DECIMAL(12,2), markup_percent DECIMAL(7,2) DEFAULT 0)`

Validering (400): okänd `Kind`, tom beskrivning eller längre än 500 tecken, `Quantity <= 0`, `Price < 0`, `MarkupPercent < 0` eller över 1000, fler än två decimaler, `Quantity` eller `Price` över 9 999 999,99, radbelopp över 9 999 999 999,99, fler än 200 rader och `Note` över 10 000 tecken. `Rows` eller `Note` som är `null` behandlas som tom lista och ingen anteckning.

- [ ] **Step 1: Failing tests** (en hjälpare skapar kund, uppdrag och en offert med materialraden 123,45 × 2 med 20 % påslag och arbetsraden 8 h × 650):
  - `First_offer_is_draft_version_1_and_next_is_2`
  - `Copy_creates_next_version_with_same_rows`
  - `Copy_from_other_job_returns_400`
  - `Admin_sees_purchase_price_and_markup`: `PurchasePrice == 123.45m`, `MarkupPercent == 20m`, `UnitPrice == 148.14m`, `Subtotal == 5496.28m`, `Vat == 1374.07m`, `Total == 6870.35m`.
  - `Employee_never_receives_purchase_price_or_markup`: för `GET /api/jobs/{id}/offers` och `GET /api/offers/{id}` är rå JSON utan `"123.45"`, och `purchasePrice` och `markupPercent` är `null` på alla rader. Summorna är samma som för admin.
  - `Employee_cannot_create_update_or_delete_offer`: 403 på alla tre.
  - `Update_replaces_rows_in_order`
  - `Update_with_stale_version_returns_409`
  - `Update_of_sent_offer_returns_409`: status sätts direkt i databasen med `Fixture.ExecuteAsync` tills Task 3 finns.
  - `Invalid_rows_return_400`: `[Theory]` med ett fall per valideringsregel ovan.
  - `Swedish_characters_in_description_round_trip`: "Målning av fönsterbågar, ä/ö".
  - `Delete_draft_removes_it_and_delete_sent_returns_409`
  - `Unknown_job_or_offer_returns_404`
- [ ] **Step 2:** Kör `dotnet test --filter OfferTests`. Förväntat: FAIL (404 på de nya vägarna).
- [ ] **Step 3:** Implementera migreringen och endpoints. Läs rader med `ORDER BY position`. Versionsnumret sätts med `INSERT ... SELECT COALESCE(MAX(version_no), 0) + 1` inuti `DuplicateKey.RetryAsync`.
- [ ] **Step 4:** Kör hela `dotnet test`. Förväntat: PASS, inklusive etapp 1-testerna (`ResetAsync` tömmer de nya tabellerna).
- [ ] **Step 5:** Commit: `feat: add offers api with hidden cost for employees`.

### Task 3: Status och godkännande

**Files:**

- Modify: `src/M29.Api/Offers/OfferEndpoints.cs`
- Test: `tests/M29.Api.Tests/OfferTests.cs`

**Interfaces:**

- Produces: `POST /api/offers/{id}/status` (Admin) med `SetOfferStatusRequest`. Svar 200 med `OfferDto`. Okänd status ger 400. Fel version ger 409. En andra godkänd offert på samma uppdrag ger 409 (MySQL-fel 1062 från `approved_job_id`, via `DuplicateKey.IsDuplicateKey`). `sent_at` sätts första gången status blir Sent och ändras inte sedan.

Alla övergångar är tillåtna, också tillbaka till Draft, så att admin kan rätta en felklickning.

- [ ] **Step 1: Failing tests:**
  - `Sending_sets_sent_at_once`: Sent → Draft → Sent behåller första `SentAt` (fixturens `Time` flyttas fram mellan anropen).
  - `Second_approved_offer_on_same_job_returns_409`
  - `Approved_offers_on_different_jobs_are_allowed`
  - `Concurrent_approvals_allow_only_one`: två parallella godkännanden av olika offerter på samma uppdrag ger statuskoderna {200, 409}.
  - `Rejecting_approved_offer_frees_approval`: v1 Approved → Rejected, sedan kan v2 godkännas.
  - `Status_with_stale_version_returns_409`
  - `Unknown_status_returns_400`
  - `Employee_cannot_change_status`: 403.
  - Byt ut databas-genvägen i `Update_of_sent_offer_returns_409` mot det nya anropet.
- [ ] **Step 2:** Kör testerna. Förväntat: FAIL.
- [ ] **Step 3:** Implementera.
- [ ] **Step 4:** Kör testerna. Förväntat: PASS.
- [ ] **Step 5:** Commit: `feat: add offer status with single approval per job`.

### Task 4: PDF

**Files:**

- Create: `src/M29.Api/Offers/OfferPdf.cs`, `src/M29.Api/Offers/logo.png`
- Modify: `src/M29.Api/M29.Api.csproj` (`QuestPDF` 2026.9.2, `<EmbeddedResource Include="Offers\logo.png" />`), `src/M29.Api/Program.cs` (`QuestPDF.Settings.License = LicenseType.Community;`), `src/M29.Api/Offers/OfferEndpoints.cs`
- Test: `tests/M29.Api.Tests/OfferPdfTests.cs`, `tests/M29.Api.Tests/OfferTests.cs`

**Interfaces:**

- Consumes: `OfferDto` byggd med `showCost: false`, `JobDto` och `CustomerDto`.
- Produces: `static byte[] OfferPdf.Render(OfferDto offer, JobDto job, CustomerDto customer, DateOnly date)`. Typen tar bara emot kundvyn, så inköpspris kan inte hamna i PDF:en.
- Produces: `GET /api/offers/{id}/pdf` (inloggad) → `application/pdf` med filnamnet `Offert {jobbnr} v{VersionNo}.pdf`. Datumet är `SentAt` eller dagens datum, i tidszonen `Europe/Stockholm` (samma omräkning som `JobNumber.YearMonth`).

PDF-innehåll (A4):

- Sidhuvud: logga till vänster. Till höger "Offert", uppdragsnummer med version (t.ex. `1042-2611-01 v2`) och datum.
- Kundblock: namn, kontaktperson, adress och orgnr. Tomma fält utelämnas.
- Uppdragets titel och offertens anteckning.
- Tabell: Beskrivning, Antal, Enhet (`st` för material, `tim` för arbete), Á-pris och Belopp. Belopp formateras med `OfferMath.Sek`.
- Summering: "Summa exkl. moms", "Moms 25 %" och "Att betala".
- Sidfot: "M29 Kreateam" och sidnummer.

- [ ] **Step 1: Failing tests:**
  - `OfferPdfTests.Render_returns_pdf_bytes`: resultatet börjar med `%PDF`, för en offert med tre rader, å/ä/ö och utan kundadress.
  - `OfferPdfTests.Long_offer_spans_pages`: 120 rader ger en giltig PDF utan undantag.
  - `OfferTests.Employee_can_download_pdf`: 200, `application/pdf`, filnamnet innehåller uppdragsnumret.
  - `OfferTests.Pdf_of_unknown_offer_returns_404`
- [ ] **Step 2:** Kör testerna. Förväntat: FAIL.
- [ ] **Step 3:** Implementera. `logo.png` är M29:s logga (se öppna frågor). Den läses som inbäddad resurs.
- [ ] **Step 4:** Kör testerna. Förväntat: PASS.
- [ ] **Step 5: Visuell kontroll:** skriv en offert med alla radtyper till scratch-mappen och öppna PDF:en. Kontrollera logga, å/ä/ö, tusentalsavgränsare, att kolumnerna är högerställda och att summorna stämmer med Task 1.
- [ ] **Step 6: Kontroll i Docker:** `docker compose -f deploy/docker-compose.yml build api`, starta mot en MariaDB-container och hämta `/api/offers/{id}/pdf`. Förväntat: PDF:en visar text och svenska tecken. Om texten saknas i containern (inga typsnitt i `aspnet:10.0`) läggs ett typsnitt med OFL-licens in som inbäddad resurs och registreras med `FontManager.RegisterFont`, i stället för att installera paket i imagen.
- [ ] **Step 7:** Commit: `feat: render offer pdf with logo`.

### Task 5: API-klient

**Files:**

- Modify: `src/M29.Client/Api/IApiClient.cs`, `src/M29.Client/Api/HttpApiClient.cs`, `src/M29.Client/Api/ClientJson.cs`, `tests/M29.Client.Tests/FakeApiClient.cs`

**Interfaces:**

- Consumes: endpoints från Task 2–4.
- Produces in `IApiClient`:
  - `Task<IReadOnlyList<OfferDto>> GetOffersAsync(int jobId)`
  - `Task<OfferDto> CreateOfferAsync(int jobId, CreateOfferRequest request)`
  - `Task<OfferDto> UpdateOfferAsync(int id, UpdateOfferRequest request)`
  - `Task<OfferDto> SetOfferStatusAsync(int id, SetOfferStatusRequest request)`
  - `Task DeleteOfferAsync(int id)`
  - `Task<byte[]> GetOfferPdfAsync(int id)`
- Produces: `FakeApiClient.Offers` (`List<OfferDto>`). Fakens anrop registreras i `Calls` som i etapp 1 och följer `NextError`.

Den här tasken har inga egna tester. Den testas genom Task 6 och genom att bygget lyckas.

- [ ] **Step 1:** Lägg till metoderna och `[JsonSerializable]` för `IReadOnlyList<OfferDto>`, `OfferDto`, `CreateOfferRequest`, `UpdateOfferRequest` och `SetOfferStatusRequest`.
- [ ] **Step 2:** Kör `dotnet build -warnaserror` för Desktop och Browser. Förväntat: lyckas utan trimvarningar.
- [ ] **Step 3:** Commit tillsammans med Task 6.

### Task 6: Offertsida i klienten

**Files:**

- Create: `src/M29.Client/ViewModels/OffersViewModel.cs`, `src/M29.Client/ViewModels/OfferEditViewModel.cs`, `src/M29.Client/Views/OffersView.axaml(.cs)`
- Modify: `src/M29.Client/ViewModels/JobEditViewModel.cs` (ny valfri parameter `Action<JobDto>? openOffers = null`, kommando `OpenOffersCommand`, bara aktivt för befintligt uppdrag), `src/M29.Client/Views/JobEditView.axaml` (knappen "Offerter"), `src/M29.Client/ViewModels/MainViewModel.cs` (båda ställena som skapar `JobEditViewModel` skickar med `openOffers`), `src/M29.Client/ViewLocator.cs`, `src/M29.Client/Views/DisplayText.cs` (`OfferStatus` och `RowKind` till svenska)
- Test: `tests/M29.Client.Tests/OfferViewModelTests.cs`, `tests/M29.Client.Tests/DisplayTextTests.cs`

**Interfaces:**

- Consumes: Task 5 och `OfferMath`.
- Produces: `OffersViewModel(IApiClient api, JobDto job, bool isAdmin, Action back)`, med:
  - `ObservableCollection<OfferDto> Offers`, `OfferDto? SelectedOffer`, `OfferEditViewModel? Editor`
  - `Task LoadAsync()`, som väljer den senaste versionen.
  - `NewOfferCommand` och `NewVersionCommand` (kopierar vald offert). Båda finns bara för admin.
  - `BackCommand`
- Produces: `OfferEditViewModel(IApiClient api, OfferDto offer, bool isAdmin, Action<OfferDto> changed)`, med:
  - `ObservableCollection<OfferRowViewModel> Rows`, där varje rad har `Kind`, `Description`, `Quantity`, `Price`, `MarkupPercent`, `UnitPrice` och `Amount` (live via `OfferMath`).
  - `decimal Subtotal`, `Vat` och `Total` (live för redigerbar offert, annars serverns värden).
  - `bool ShowCost` (= admin), `bool IsEditable` (= admin och Draft).
  - `AddMaterialRowCommand`, `AddLabourRowCommand`, `RemoveRowCommand`, `SaveCommand`, `DeleteCommand`
  - `SetStatusCommand(string status)`
  - `Task<(string FileName, byte[] Content)?> DownloadPdfAsync()`, som returnerar `null` och sätter `Error` vid fel.
  - `string? Error`
- `OffersView.axaml.cs` sparar PDF:en med `TopLevel.StorageProvider.SaveFilePickerAsync`. Det är den enda vylogiken som inte täcks av tester.

Svensk text:

- Rubrik: "Offerter för {jobbnr} {titel}". Listrad: "v{n} · {Utkast|Skickad|Godkänd|Avböjd} · {Total}".
- Knappar: "Ny offert", "Ny version", "Lägg till material", "Lägg till arbete", "Ta bort rad", "Spara", "Ta bort offert", "Markera som skickad", "Godkänd", "Avböjd", "Tillbaka till utkast", "Ladda ner PDF", "Tillbaka".
- Kolumner: Beskrivning, Antal/Timmar, Inköpspris/Timpris (bara admin), Påslag % (bara admin), Á-pris och Belopp.
- 409: "Offerten har ändrats av någon annan. Den har laddats om."
- Godkänn när en annan är godkänd: "En annan offert är redan godkänd. Avböj den först." Kontrolleras i klienten innan anropet. Serverns 409 visar konfliktmeddelandet.
- 400 vid spara: "Kontrollera raderna: beskrivning, antal och pris måste vara ifyllda."

- [ ] **Step 1: Failing tests:**
  - `Load_selects_latest_version`
  - `Employee_sees_no_cost_and_cannot_edit`: `ShowCost == false`, `IsEditable == false` och `NewOfferCommand.CanExecute == false`.
  - `Sent_offer_is_read_only_for_admin`
  - `Totals_update_live_when_row_changes`: materialraden 99,99 × 3 med 15 % påslag ger `Subtotal == 344.97m`, `Vat == 86.24m` och `Total == 431.21m`.
  - `Save_sends_rows_in_order_with_version`
  - `Conflict_reloads_and_shows_message`
  - `Approve_blocked_when_another_offer_is_approved`: inget API-anrop, och meddelandet visas.
  - `New_version_copies_selected_offer`: `CreateOfferRequest(CopyFromOfferId: valt id)`.
  - `Download_pdf_returns_file_name_with_job_number`
  - `Open_offers_only_for_existing_job` (i `JobEditViewModelTests`).
  - `DisplayTextTests`: `OfferStatus` och `RowKind` till svenska.
- [ ] **Step 2:** Kör `dotnet test tests/M29.Client.Tests`. Förväntat: FAIL.
- [ ] **Step 3:** Implementera VM:er och vy. Belopp i vyn visas med `OfferMath.Sek`. Sifferfält använder `NumericUpDown` med samma `NumberFormatInfo` som `Sek`, så att decimalkomma fungerar även i webbläsaren.
- [ ] **Step 4:** Kör hela `dotnet test`. Förväntat: PASS.
- [ ] **Step 5:** Commit: `feat: add offer pages to the client`.

### Task 7: Slutkontroll

- [ ] **Step 1:** `dotnet format --verify-no-changes`, `dotnet build -warnaserror` och `dotnet test`. Förväntat: inga ändringar, inga varningar och alla tester gröna.
- [ ] **Step 2:** Kör lokalt (`docker compose up` i `deploy/` mot en MariaDB-container). Som admin i Desktop-klienten: skapa en offert med material- och arbetsrader, spara, skapa en ny version, markera som skickad och ladda ner PDF. Logga in som anställd i webbläsaren: öppna samma offert och kontrollera att inköpspris och påslag saknas i vyn och i svaret (nätverksfliken). Ladda ner PDF:en från webbläsaren.
- [ ] **Step 3:** Om PDF-nedladdningen inte fungerar i en webbläsare som saknar `showSaveFilePicker` (Firefox, Safari): lägg till ett JS-anrop i `M29.Client.Browser` som laddar ner filen via en blob-länk. Det är ett okontrollerat antagande om Avalonias reservlösning.
- [ ] **Step 4:** Uppdatera `docs/design.md` om något beslut i planen har ändrat specen, och `TODO.md` med det som skjutits upp (se nedan).
- [ ] **Step 5:** Commit: `docs: update design and todo after stage 2`.

## Medvetet utelämnat

- Ändra radordning med dra-och-släpp eller upp/ned-knappar. Radordningen är den ordning raderna lagts till i.
- Giltighetstid, betalningsvillkor och M29:s adress på PDF:en. Läggs till senare om det behövs.
- Att godkänd offert automatiskt flyttar uppdraget på tavlan.
- Anställda kan inte redigera offerter, eftersom en materialrad inte går att räkna utan inköpspriset.
