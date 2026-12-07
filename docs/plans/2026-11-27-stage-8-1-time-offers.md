# Etapp 8.1: Tidrapport, ÄTA på offert och leverantörsofferter

> **För den som genomför:** använd superpowers:executing-plans. Stegen använder checkbox-syntax.

**Mål:** Fasta aktivitetslistor och en veckovy i tidrapporten, godkända ÄTA på offert-PDF:en, och leverantörsofferter med belopp, giltighetstid och koppling till offertrad.

**Arkitektur:** Samma mönster som tidigare etapper: Dapper-endpoints i `src/M29.Api`, DTO:er i `src/M29.Contracts`, MVVM i `src/M29.Client`. Aktiviteter är en ny namnlista (som kategorier). Veckovyn är ett rutnät i klienten ovanpå befintliga tidsendpoints. Leverantörsofferter är en ny tabell per uppdrag; kopplingen till offertrad ligger på offertraden (`offer_rows.supplier_quote_id`).

**Teknik:** .NET 10, Dapper, MariaDB-migrationer, QuestPDF, Avalonia 12, xunit.v3 med Testcontainers.

## Beslut

Ändring efter bygget: veckovyn (Task 2) är borttagen på användarens begäran. Tidrapporten är kvar per dag. Aktivitetslistan finns kvar.

Användarens val:

- Aktiviteter: global lista som admin redigerar, fritext bort.
- Veckovy: rutnät man fyller i, rader = uppdrag + aktivitet, kolumner = måndag–söndag.
- ÄTA på PDF: godkända ÄTA med belopp, räknas in i totalen. Reklamationer visas inte.
- Leverantörsofferter: post per uppdrag med leverantör, belopp, giltig t.o.m., fil och valfri offertrad, med knappen "Använd som inköpspris".

Mina val (redovisas för användaren):

1. Kopplingen ligger på offertraden (en rad pekar på en leverantörsoffert, en leverantörsoffert kan stå bakom flera rader). Skälet: offertrader skrivs om vid varje sparning och saknar stabilt id, så en koppling åt andra hållet skulle kräva en omskrivning av hur rader sparas. Kopplingen följer med när en offert kopieras till ny version. Avviker från hur jag beskrev det i frågan.
2. Leverantörsofferter är hela resursen admin-only (API och UI), eftersom belopp är inköpsdata. Anställd ser inte fliken och får 403.
3. Filen är ett filnamn i mappen `Leverantörsofferter` (valfritt). Servern kontrollerar inte att filen finns. Klienten väljer ur filistan.
4. ÄTA-belopp antas vara exkl. moms, samma som offertrader. På PDF:en blir "Summa exkl. moms" offertrader + godkända ÄTA, och moms räknas på den summan. PDF:en renderas live, så ÄTA som godkänns efter att offerten skickats syns när PDF:en hämtas igen (den sparade filen i Nextcloud ändras inte).
5. Aktiviteter: ny rad måste finnas i listan. Vid ändring av en befintlig tidrad får den gamla texten stå kvar. Migrationen fyller listan med `DISTINCT activity` från befintliga tidrader plus Montering, Planering, Resa och Administration. Aktiviteter som används kan inte raderas (409), som kategorier.
6. Veckan börjar måndag. Framtida dagar är låsta i rutnätet. Cell med flera tidrader för samma uppdrag och aktivitet och dag visas som summa och redigeras inte (cellen är skrivskyddad, raderna ändras i dagvyn).

## Global Constraints

- UI på svenska, kod på engelska. Inga kommentarer som beskriver vad koden gör.
- Fel i klienten via `ErrorMessages.RunAsync(action, describe)`.
- Inköpspris, påslag och leverantörsbelopp får aldrig nå rollen Anställd, varken i API eller UI.
- Migrationer måste fungera på de seedade raderna i den lokala databasen. Nästa migration är `0013_*.sql`.
- Inga AI-omnämnanden i commits. Merga och pusha inte.
- Lint/format: `dotnet format --verify-no-changes` ska vara rent. Alla tester gröna med `dotnet test`.

## Review Focus

1. Anställd anropar `/api/jobs/{id}/supplier-quotes` eller offert-GET: inga belopp läcker, leverantörsoffert-API:t ger 403. Test i Task 5 och 6.
2. Befintlig tidrad med gammal fritext-aktivitet redigeras (timmar ändras): ska sparas utan att aktiviteten finns i listan. Test i Task 1.
3. Offert utan godkända ÄTA ger oförändrad PDF och totaler. Test i Task 3.
4. Radera leverantörsoffert som är kopplad till en offertrad: raden blir okopplad, offerten finns kvar. Test i Task 6.
5. Rutnätscell som sätts till 0 eller töms raderar tidraden, och dagens totalt över 24 h visar serverfelet utan att tappa övriga celler. Test i Task 2.

---

### Task 1: Aktiviteter i API:t

**Files:**

- Create: `src/M29.Api/Db/Migrations/0013_activities.sql`, `src/M29.Api/Activities/ActivityEndpoints.cs`, `tests/M29.Api.Tests/ActivityTests.cs`
- Modify: `src/M29.Contracts/TimeEntries.cs` (lägg `ActivityDto(int Id, string Name)`), `src/M29.Api/TimeEntries/TimeEntryEndpoints.cs`, `src/M29.Api/Program.cs` (eller var `MapCategoryEndpoints` anropas: lägg `MapActivityEndpoints`), `tests/M29.Api.Tests/TimeEntryTests.cs`

**Interfaces:**

- Produces: `GET /api/activities` (alla inloggade) → `ActivityDto[]` sorterad på namn. `POST /api/activities`, `PUT /api/activities/{id}` med `SaveNameRequest`, `DELETE /api/activities/{id}`. Skriv/radera kräver admin. Duplicerat namn → 409, används → 409, längd max 100 (`TimeEntryEndpoints.MaxActivity`). Alla speglar `CategoryEndpoints`.

- [ ] **Steg 1: Skriv fallerande tester** i `ActivityTests.cs`: lista kräver inloggning; admin skapar, byter namn, dubblett ger 409; Anställd får 403 på POST; DELETE av en aktivitet som en tidrad använder ger 409. I `TimeEntryTests.cs`: `Create_rejects_activity_not_in_list` (400), `Create_accepts_activity_in_list`, `Update_keeps_legacy_activity_text` (tidrad skapad via direkt SQL med fritext, PUT med samma aktivitet och nya timmar ger 200), `Update_rejects_changing_to_unknown_activity`. Befintliga tidstester som skickar fritext måste först skapa aktiviteten (hjälpmetod i testfixturen).
- [ ] **Steg 2: Kör** `dotnet test tests/M29.Api.Tests --filter "FullyQualifiedName~ActivityTests|FullyQualifiedName~TimeEntryTests"`. Förväntat: FAIL på assertioner (404 resp. 200 i stället för 400), inte på kompilering. Lägg en tom stub av `MapActivityEndpoints` först så att det kompilerar.
- [ ] **Steg 3: Migration** `0013_activities.sql`: tabell `activities (id, name VARCHAR(100) NOT NULL, UNIQUE KEY uq_activities_name)` med samma charset/collation som övriga; `INSERT IGNORE` av `SELECT DISTINCT activity FROM time_entries` och de fyra standardaktiviteterna.
- [ ] **Steg 4: Implementera** `ActivityEndpoints.MapActivityEndpoints(this IEndpointRouteBuilder api)` genom att kopiera `CategoryEndpoints` (tabell `activities`, "används" kontrolleras mot `time_entries.activity = name`). I `ValidateAsync` lägg `activity` mot listan: `Activity.Trim()` måste finnas i `activities`, eller (vid update) vara lika med radens nuvarande `activity`. `ValidateAsync` får därför den befintliga aktiviteten som parameter.
- [ ] **Steg 5: Kör testerna** (som steg 2) och hela `M29.Api.Tests`. Förväntat: PASS.
- [ ] **Steg 6: Commit** `feat: fixed activity list for time entries`

### Task 2: Aktiviteter och veckovy i klienten

**Files:**

- Modify: `src/M29.Client/Api/IApiClient.cs`, `HttpApiClient.cs`, `ClientJson.cs`, `tests/M29.Client.Tests/FakeApiClient.cs` (GetActivities/SaveActivity/DeleteActivity), `src/M29.Client/ViewModels/AdminViewModels.cs` (flik "Aktiviteter", spegla `CategoryAdminViewModel`), `src/M29.Client/Views/AdminView.axaml`, `TimeReportViewModel.cs`, `TimeReportView.axaml`
- Create: `src/M29.Client/ViewModels/WeekGridViewModel.cs`, `src/M29.Client/Views/WeekGridView.axaml` (+ `.axaml.cs`), `tests/M29.Client.Tests/WeekGridViewModelTests.cs`
- Modify: `tests/M29.Client.Tests/AdminViewModelTests.cs`, `TimeReportViewModelTests.cs`

**Interfaces:**

- Produces: `IApiClient.GetActivitiesAsync() : Task<IReadOnlyList<ActivityDto>>`, `SaveActivityAsync(int? id, SaveNameRequest)`, `DeleteActivityAsync(int id)`.
- `WeekGridViewModel(IApiClient api, UserDto person, TimeProvider time, IReadOnlyList<JobDto> jobs, IReadOnlyList<ActivityDto> activities)` med: `DateOnly WeekStart` (måndag), `ObservableCollection<WeekRowViewModel> Rows`, `decimal[] DayTotals` (7), `PreviousWeekCommand`, `NextWeekCommand` (inte framåt förbi veckan som innehåller idag), `AddRowCommand` (väljer uppdrag + aktivitet), `SaveAsync()`, `Task LoadAsync()`, `string? Error`. `WeekRowViewModel` har `JobDto Job`, `ActivityDto Activity`, och sju `WeekCellViewModel` (`DateOnly Date`, `decimal? Hours`, `bool IsReadOnly`, privata `Id`/`Version` för befintlig rad).

- [ ] **Steg 1: Skriv fallerande tester** i `WeekGridViewModelTests.cs` med `FakeApiClient`: (a) `Load_groups_entries_by_job_and_activity_per_day`; (b) `Save_creates_entry_for_new_cell`; (c) `Save_updates_existing_cell_with_its_version`; (d) `Save_deletes_entry_when_cell_cleared_or_zero`; (e) `Cell_with_several_entries_is_read_only_and_shows_sum`; (f) `Future_days_are_read_only`; (g) `Save_reports_server_error_and_keeps_other_cells` (fake kastar `ApiException` 400 för en cell). I `AdminViewModelTests`: aktiviteter listas och läggs till. I `TimeReportViewModelTests`: aktivitetsfältet är ett val ur listan (`ActivityOptions`, `SelectedActivity`), `Save` skickar `SelectedActivity.Name`, redigering av gammal rad med okänd text lägger texten som extra alternativ.
- [ ] **Steg 2: Kör** `dotnet test tests/M29.Client.Tests`. Förväntat: FAIL på assertioner (stubba klasserna först så det kompilerar).
- [ ] **Steg 3: Implementera** API-klientmetoderna (följ `GetCategoriesAsync`-mönstret, registrera `ActivityDto` i `ClientJson`), admin-fliken (kopiera kategorifliken i VM och axaml), `TimeReportViewModel`: byt `Activity` (sträng) mot `SelectedActivity` och ladda `ActivityOptions`; i `TimeReportView.axaml` byt aktivitetsrutan mot en `ComboBox`. Lägg en flikväxel Dag/Vecka överst i tidrapporten; Vecka visar `WeekGridView` (en `ItemsControl` med sju kolumner av `TextBox`-celler, summarad längst ned, kolumnrubrik "mån 24" osv., sparaknapp "Spara vecka"). `WeekGridViewModel.SaveAsync` går igenom ändrade celler och anropar befintliga create/update/delete, via `ErrorMessages.RunAsync`; efter lyckad sparning laddas veckan om. Admin väljer person i det befintliga personvalet, veckovyn följer `SelectedPerson`.
- [ ] **Steg 4: Kör** `dotnet test tests/M29.Client.Tests`. Förväntat: PASS.
- [ ] **Steg 5: Commit** `feat: activity list and week grid in the time report`

### Task 3: Godkända ÄTA på offert-PDF:en

**Files:**

- Modify: `src/M29.Api/Offers/OfferPdf.cs`, `src/M29.Api/Offers/OfferEndpoints.cs` (RenderPdfAsync hämtar ÄTA), `tests/M29.Api.Tests/OfferPdfTests.cs`, `OfferTests.cs`

**Interfaces:**

- Consumes: `ExtraWorkStatus` (godkänd-konstanten, se `src/M29.Contracts/FollowUp.cs`), `ExtraWorkDto`.
- Produces: `OfferPdf.Render(OfferDto offer, JobDto job, CustomerDto customer, DateOnly date, CompanyInfo? company = null, IReadOnlyList<ExtraWorkDto>? extraWorks = null)` och `public static IReadOnlyList<ExtraWorkDto> Approved(IEnumerable<ExtraWorkDto>)`.

- [ ] **Steg 1: Skriv fallerande tester**: `Pdf_text_contains_approved_extra_work_and_not_proposed` (extrahera text ur PDF:en på samma sätt som befintliga `OfferPdfTests`; godkänd ÄTA beskrivning finns, föreslagen/avvisad saknas, reklamationstext saknas); `Pdf_totals_include_approved_extra_work` (Att betala = (offertsumma + ÄTA) × (1 + moms)); `Pdf_without_extra_work_is_unchanged` (samma text som tidigare); endpointtest via `GET /api/offers/{id}/pdf` efter att en ÄTA godkänts.
- [ ] **Steg 2: Kör** `dotnet test tests/M29.Api.Tests --filter FullyQualifiedName~OfferPdfTests`. Förväntat: FAIL på assertioner.
- [ ] **Steg 3: Implementera**: under rubriken "Tilläggsarbeten (ÄTA)" en tabell (Beskrivning, Timmar, Belopp) efter offertradstabellen, bara om det finns godkända ÄTA. `OfferMath.Totals` anropas på offertradernas belopp + ÄTA-beloppen; visa raderna "Summa offert", "Summa ÄTA" (bara vid ÄTA), "Summa exkl. moms", moms, "Att betala". `RenderPdfAsync` läser `job_extra_works` för uppdraget med status godkänd (återanvänd `ExtraWorkEndpoints`-frågan, gör den `internal` om det behövs).
- [ ] **Steg 4: Kör** testerna. Förväntat: PASS.
- [ ] **Steg 5: Commit** `feat: approved extra work on the offer pdf`

### Task 4: Leverantörsofferter i API:t

**Files:**

- Create: `src/M29.Api/Db/Migrations/0014_supplier_quotes.sql`, `src/M29.Api/SupplierQuotes/SupplierQuoteEndpoints.cs`, `src/M29.Contracts/SupplierQuotes.cs`, `tests/M29.Api.Tests/SupplierQuoteTests.cs`
- Modify: endpoint-registreringen (där `MapOfferEndpoints` anropas)

**Interfaces:**

- Produces: `SupplierQuoteDto(int Id, int JobId, string Supplier, decimal Amount, DateOnly? ValidUntil, string? FileName, string? Note, int Version)` och `SaveSupplierQuoteRequest(string Supplier, decimal Amount, DateOnly? ValidUntil, string? FileName, string? Note)`, `UpdateSupplierQuoteRequest(SaveSupplierQuoteRequest Quote, int Version)`. Endpoints, alla admin-only: `GET /api/jobs/{jobId}/supplier-quotes`, `POST /api/jobs/{jobId}/supplier-quotes`, `PUT /api/supplier-quotes/{id}`, `DELETE /api/supplier-quotes/{id}?version=`. Versionskonflikt → 409, saknad → 404.
- Tabell `supplier_quotes (id, job_id FK, supplier VARCHAR(200), amount DECIMAL(12,2), valid_until DATE NULL, file_name VARCHAR(255) NULL, note VARCHAR(500) NULL, created_by, created_at, version)`.
- Validering: leverantör krävs (max 200), belopp > 0 och högst 9 999 999,99 med två decimaler (`FollowUpRules.IsValidDecimal` eller `OfferMath.Round`), anteckning max 500, filnamn max 255 och utan sökvägstecken (`/`, `\`).

- [ ] **Steg 1: Skriv fallerande tester**: skapa/lista/ändra/radera som admin; Anställd får 403 på alla fyra; ogiltigt belopp, saknad leverantör och filnamn med `/` ger 400; fel version ger 409; okänt uppdrag 404; migrationen fungerar på befintlig databas (`MigrationTests` kör redan alla migrationer).
- [ ] **Steg 2: Kör** `dotnet test tests/M29.Api.Tests --filter FullyQualifiedName~SupplierQuoteTests` (med tom stub). Förväntat: FAIL på assertioner.
- [ ] **Steg 3: Implementera** migration och endpoints enligt mönstret i `ExtraWorkEndpoints` (grupp med `.RequireAuthorization(AuthSetup.AdminPolicy)`).
- [ ] **Steg 4: Kör** testerna. Förväntat: PASS.
- [ ] **Steg 5: Commit** `feat: supplier quotes per job`

### Task 5: Koppling mellan offertrad och leverantörsoffert

**Files:**

- Modify: `0014_supplier_quotes.sql` (lägg `ALTER TABLE offer_rows ADD COLUMN supplier_quote_id INT NULL`, FK `ON DELETE SET NULL`; om 0014 redan committats skapa `0015_offer_row_supplier_quote.sql`), `src/M29.Contracts/Offers.cs`, `src/M29.Api/Offers/OfferEndpoints.cs`, `tests/M29.Api.Tests/OfferTests.cs`, `SupplierQuoteTests.cs`

**Interfaces:**

- Produces: `OfferRowDto` får sist `int? SupplierQuoteId = null`; `SaveOfferRowRequest` får sist `int? SupplierQuoteId = null`. DTO:n sätter `SupplierQuoteId` bara när `showCost` (annars null).

- [ ] **Steg 1: Skriv fallerande tester**: PUT med `SupplierQuoteId` sparas och kommer tillbaka i GET som admin; Anställd ser `null`; en leverantörsoffert från ett annat uppdrag ger 400; kopiera offert (`CopyFromOfferId`) behåller kopplingen; DELETE av leverantörsoffert sätter raden till null och offerten finns kvar; Labour-rad med koppling ger 400 (bara materialrader kopplas).
- [ ] **Steg 2: Kör** `dotnet test tests/M29.Api.Tests --filter "FullyQualifiedName~OfferTests|FullyQualifiedName~SupplierQuoteTests"`. Förväntat: FAIL på assertioner.
- [ ] **Steg 3: Implementera**: spara kolumnen i PUT:ens insert, validera i `Validate`/PUT att id:t hör till offertens uppdrag (kontrollfråga mot `supplier_quotes`), ta med kolumnen i `SelectRows`, `OfferRowRecord`, `ToDto` och i kopian (`INSERT ... SELECT`).
- [ ] **Steg 4: Kör** hela `M29.Api.Tests`. Förväntat: PASS.
- [ ] **Steg 5: Commit** `feat: link offer rows to supplier quotes`

### Task 6: Leverantörsofferter i klienten

**Files:**

- Modify: `IApiClient.cs`, `HttpApiClient.cs`, `ClientJson.cs`, `FakeApiClient.cs`, `JobTab.cs` (ny flik `SupplierQuotes`, visas bara för admin), `MainViewModel.cs`/`JobEditViewModel.cs` där flikar byggs, `OfferEditViewModel.cs` (`OfferRowViewModel.SupplierQuoteId`, `SupplierQuoteOptions`, kommando `UseSupplierQuotePriceCommand`), `OffersView.axaml` (val av leverantörsoffert per materialrad och knappen "Använd som inköpspris")
- Create: `src/M29.Client/ViewModels/SupplierQuotesViewModel.cs`, `src/M29.Client/Views/SupplierQuotesView.axaml` (+ `.axaml.cs`), `tests/M29.Client.Tests/SupplierQuotesViewModelTests.cs`
- Modify: `tests/M29.Client.Tests/OfferViewModelTests.cs`

**Interfaces:**

- Produces: `IApiClient.GetSupplierQuotesAsync(int jobId)`, `CreateSupplierQuoteAsync(int jobId, SaveSupplierQuoteRequest)`, `UpdateSupplierQuoteAsync(int id, UpdateSupplierQuoteRequest)`, `DeleteSupplierQuoteAsync(int id, int version)`. `SupplierQuotesViewModel(IApiClient api, JobDto job, Action back)` med lista, formulär (leverantör, belopp, giltig t.o.m., fil vald ur `GetFilesAsync(job.Id, FileFolder.SupplierOffers)`, anteckning), spara/radera, och markering "Utgången" när `ValidUntil` är passerad (enligt `TimeProvider`).

- [ ] **Steg 1: Skriv fallerande tester**: spara, ändra och radera leverantörsoffert; filval ur filistan; utgången offert markeras; i `OfferViewModelTests`: `UseSupplierQuotePrice_sets_row_price_from_quote_amount`, vald koppling skickas i `UpdateOfferAsync`, Anställd får varken fliken eller kopplingsvalet (`isAdmin: false`).
- [ ] **Steg 2: Kör** `dotnet test tests/M29.Client.Tests`. Förväntat: FAIL på assertioner.
- [ ] **Steg 3: Implementera** enligt `FollowUpViewModel`/`FollowUpView`-mönstret (flik, formulär, felhantering via `ErrorMessages.RunAsync`). "Använd som inköpspris" sätter radens `Price` till leverantörsofferten och markerar offerten ändrad (`IsDirty`). Uppdatera `tools/M29.Screenshots` så att de nya vyerna renderas, och `tools/M29.DevSeed` med några aktiviteter och en leverantörsoffert om det behövs för att vyerna ska visa data.
- [ ] **Steg 4: Kör** `dotnet test tests/M29.Client.Tests`. Förväntat: PASS.
- [ ] **Steg 5: Commit** `feat: supplier quotes tab and row link in the offer editor`

### Task 7: Verifiering, TODO och docs

**Files:**

- Modify: `TODO.md` (ta bort raderna "Veckovy och fasta aktivitetslistor i tidrapporten", "Leverantörsofferter med belopp, giltighetstid och koppling till offertrad", "ÄTA och reklamationer på offert-PDF:en eller som egen PDF"), `docs/design.md` (kort avsnitt om aktiviteter, veckovy, ÄTA på PDF och leverantörsofferter)

- [ ] **Steg 1:** Uppdatera `TODO.md` och `docs/design.md`.
- [ ] **Steg 2:** `dotnet format --verify-no-changes` ger inga ändringar, `dotnet test` är grönt.
- [ ] **Steg 3:** Starta stacken (`docker compose -f deploy/docker-compose.yml --profile local-db up -d --build`), kontrollera att migrationerna går igenom på seedade rader, och verifiera i klienten: aktivitetslista i Admin, veckovy, leverantörsoffert med koppling, och hämta offert-PDF:en med en godkänd ÄTA. Granska PDF:en visuellt. Rör inte Nextcloud/VPS; använd `Files__Root`.
- [ ] **Steg 4:** Kör `tools/M29.Screenshots` och titta på de nya vyerna.
- [ ] **Steg 5: Commit** `docs: stage 8.1 design notes and cleared TODO items`
