# Etapp 5: Uppföljning – implementationsplan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Varje uppdrag får en lägesrapport (intern logg med bilder och en extern PDF), ÄTA och reklamationer, och godkända ÄTA-timmar räknas in i tidbudgeten.

**Architecture:** Fyra nya tabeller (`job_status_entries`, `job_status_images`, `job_extra_works`, `job_claims`) och tre endpoint-filer under `src/M29.Api/FollowUp/`. Bilder till lägesrapporten och de genererade PDF:erna ligger i Nextcloud-mappen `Rapporter` via `IFileStore` och `JobFolders` (etapp 4), aldrig i databasen. PDF:en byggs med QuestPDF på samma sätt som `OfferPdf`. `JobHoursEndpoints` ersätter konstanten `ExtraHours = 0` med summan av godkända ÄTA-timmar. Överskriden tid finns redan från etapp 3 (`JobHoursDto.Level`) och visas bredvid ÄTA och reklamationer på en ny sida "Uppföljning" i klienten.

**Tech Stack:** Som etapp 1–4. Inga nya paket.

**Spec:** `docs/design.md` (Beslut: Avvikelser, Lägesrapport, Tidrapport; Mina val: ÄTA, Reklamation, Budgetvarning; Fillagring; Etapper punkt 5)

## Global Constraints

- All UI-text är på svenska. Kod, identifierare och API-vägar är på engelska.
- ÄTA: beskrivning, timmar, belopp och status `Proposed` (Föreslagen), `Approved` (Godkänd), `Declined` (Avböjd). Nya ÄTA börjar som `Proposed`.
- Reklamation: beskrivning, orsak, åtgärd och kostnad.
- Budget = arbetstimmarna i den godkända offerten plus godkända ÄTA-timmar. Utan godkänd offert ingen budget och ingen varning (gul vid 80 %, röd vid 100 %, båda inklusive), även om det finns godkända ÄTA.
- Lägesrapport: daterade poster med författare, text och bilder. Den externa PDF:en görs av utvalda poster.
- Bilder och PDF:er ligger i `Rapporter` under uppdragets mapp, via `IFileStore`. Inga fillistor i databasen utom kopplingen bild → post.
- Bildregler som etapp 4: `.png`, `.jpg`, `.jpeg`, `.gif`, `.webp`, större än 0 och högst 25 MB (`FileRules.Validate(FileFolder.Images, ...)`).
- Belopp, timmar och kostnad har högst två decimaler, är minst 0 och högst 9 999 999,99. Alla ändringar och borttag använder `version` (heltal) och ger 409 vid konflikt, som övriga etapper.
- Efter kodändringar: `dotnet format`, sedan `dotnet build` (`TreatWarningsAsErrors`; `-warnaserror` faller på etapp 1:s `TextBox.Watermark`) och `dotnet test` (kräver OrbStack/Docker, `~/.orbstack/bin` på PATH).

## Mina val (kan rättas)

- Alla inloggade får registrera och ändra ÄTA (bara när de är `Proposed`) och registrera, ändra och ta bort reklamationer. **Bara Admin** godkänner eller avböjer ÄTA, ändrar beslutade ÄTA och tar bort ÄTA, eftersom ett godkännande ändrar budgeten.
- Lägesrapportens poster: alla inloggade skapar. Författaren eller Admin ändrar och tar bort. Datum får inte ligga framåt i tiden (svensk tid).
- Högst 10 bilder per post.
- "Överskriden budget" gäller tid. Kostnad mot budget kan inte beräknas, eftersom appen inte vet vad en timme kostar M29, och läggs i `TODO.md`.
- En genererad PDF sparas alltid i `Rapporter` som `Lägesrapport <uppdragsnr> <ÅÅÅÅ-MM-DD>.pdf` (`FileRules.Unique` vid krock) och returneras som nedladdning.

## Review Focus

1. **ÄTA som godkänns, avböjs eller ändras efter godkännande** flyttar budgeten och varningsnivån direkt, och en avböjd ÄTA räknas aldrig. Utan godkänd offert förblir nivån `None`. Testas i Task 2.
2. **Samtidig ändring** av samma ÄTA, reklamation eller post ger 409 på den senare, och en Anställd kan inte godkänna eller ändra någon annans post. Testas i Task 1, 3 och 4.
3. **Fil- och bildtrassel:** fel filtyp, tom eller för stor bild ger 400 och inget sparas, fler än 10 bilder ger 400, bildnamn med `../` hamnar aldrig utanför `Rapporter`, och borttag av en post tar bort dess bilder. Testas i Task 5.
4. **Nextcloud nere** vid bild, PDF eller borttag ger 502 med begripligt meddelande, aldrig 500 eller en halvt borttagen post. Testas i Task 5 och 6.
5. **PDF:en:** tom eller okänd postlista ger 400, poster från ett annat uppdrag ignoreras inte tyst (400), långa texter, svenska tecken och en bild som inte går att avkoda kraschar inte PDF:en. Testas i Task 6.

---

## Filstruktur

```
src/M29.Contracts/FollowUp.cs                  ExtraWorkStatus, ExtraWorkDto, ClaimDto, StatusEntryDto, requests
src/M29.Api/Db/Migrations/0007_follow_up.sql
src/M29.Api/FollowUp/ExtraWorkEndpoints.cs
src/M29.Api/FollowUp/ClaimEndpoints.cs
src/M29.Api/FollowUp/StatusEntryEndpoints.cs   poster och bilder
src/M29.Api/FollowUp/StatusReportPdf.cs        + endpointen för PDF:en
src/M29.Api/TimeEntries/JobHoursEndpoints.cs   (ändras)
src/M29.Client/ViewModels/FollowUpViewModel.cs (+ underlistor för ÄTA, reklamation, lägesrapport)
src/M29.Client/Views/FollowUpView.axaml(.cs)
tests/M29.Api.Tests/ExtraWorkTests.cs, ClaimTests.cs, StatusEntryTests.cs, StatusImageTests.cs, StatusReportPdfTests.cs
tests/M29.Client.Tests/FollowUpViewModelTests.cs
```

---

### Task 1: Migrering, kontrakt och ÄTA

**Files:**

- Create: `src/M29.Api/Db/Migrations/0007_follow_up.sql`, `src/M29.Contracts/FollowUp.cs`, `src/M29.Api/FollowUp/ExtraWorkEndpoints.cs`
- Modify: `src/M29.Api/Program.cs` (`api.MapExtraWorkEndpoints()`), `tests/M29.Api.Tests/ApiFixture.cs` (`ResetAsync` tömmer de fyra nya tabellerna före `jobs`)
- Test: `tests/M29.Api.Tests/ExtraWorkTests.cs`, `tests/M29.Api.Tests/MigrationTests.cs`

**Interfaces:**

- Produces migrering: `job_extra_works(id, job_id FK, description VARCHAR(500), hours DECIMAL(6,2), amount DECIMAL(12,2), status VARCHAR(20) DEFAULT 'Proposed', created_by FK users, created_at DATETIME(6), version INT DEFAULT 1)`; `job_claims(id, job_id FK, description VARCHAR(500), cause VARCHAR(500), action VARCHAR(500) NULL, cost DECIMAL(12,2), created_by FK users, created_at DATETIME(6), version INT DEFAULT 1)`; `job_status_entries(id, job_id FK, entry_date DATE, text TEXT, created_by FK users, created_at DATETIME(6), version INT DEFAULT 1)`; `job_status_images(id, entry_id FK, file_name VARCHAR(255), UNIQUE (entry_id, file_name))`. Index på `job_id`, charset som tidigare migreringar (`utf8mb4_swedish_ci`).
- Produces i `M29.Contracts`:
  - `static class ExtraWorkStatus { Proposed, Approved, Declined; IReadOnlyList<string> All }`
  - `ExtraWorkDto(int Id, int JobId, string Description, decimal Hours, decimal Amount, string Status, int CreatedBy, string CreatedByName, DateTime CreatedAt, int Version)`
  - `SaveExtraWorkRequest(string Description, decimal Hours, decimal Amount)`, `UpdateExtraWorkRequest(SaveExtraWorkRequest Extra, int Version)`, `SetExtraWorkStatusRequest(string Status, int Version)`
- Produces endpoints: `GET /api/jobs/{jobId}/extra-works`, `POST /api/jobs/{jobId}/extra-works` (201), `PUT /api/extra-works/{id}` (bara `Proposed`), `POST /api/extra-works/{id}/status` (Admin), `DELETE /api/extra-works/{id}?version=` (Admin).

- [ ] **Step 1: Failing tests** (`ExtraWorkTests`, mönster som `OfferTests`): `Create_returns_proposed_with_author`; `Unknown_job_is_404`; `Invalid_values_are_400` (tom eller över 500 tecken beskrivning, negativa timmar eller belopp, tre decimaler, över 9 999 999,99); `Employee_can_update_proposed_but_not_decided` (409 efter godkännande, Admin kan fortfarande ändra); `Only_admin_sets_status_and_deletes` (Anställd får 403); `Status_change_with_stale_version_is_409`; `Unknown_status_is_400`; `Delete_removes`; `Concurrent_update_second_is_409`. I `MigrationTests`: de fyra tabellerna finns.
- [ ] **Step 2:** Skapa stubbar och kör `dotnet test tests/M29.Api.Tests --filter "ExtraWorkTests|MigrationTests"`. Förväntat: FAIL på assertions (inte kompileringsfel).
- [ ] **Step 3:** Implementera migrering, kontrakt och `MapExtraWorkEndpoints(this IEndpointRouteBuilder api)`. Följ `OfferEndpoints` för version, 409 och Admin-policyn (`AuthSetup.AdminPolicy`); författaren läses ur inloggningen som i `TimeEntryEndpoints`. Datum i DTO:n är UTC (`DateTime.SpecifyKind`).
- [ ] **Step 4:** Kör testerna. Förväntat: PASS.
- [ ] **Step 5:** Commit: `feat: add extra work (ÄTA) endpoints`.

### Task 2: Godkända ÄTA-timmar i tidbudgeten

**Files:**

- Modify: `src/M29.Api/TimeEntries/JobHoursEndpoints.cs` (ta bort konstanten och kommentaren), `tests/M29.Api.Tests/JobHoursTests.cs`

**Interfaces:**

- Consumes: Task 1 (`job_extra_works`).
- Produces: `JobHoursDto.ExtraHours` = summan av `hours` för `Approved` ÄTA på uppdraget (0 om inga); `BudgetHours = TimeBudget.Budget(OfferedHours, ExtraHours)` är oförändrad.

- [ ] **Step 1: Failing tests** (i `JobHoursTests`, med godkänd offert på 40 h och 31 h rapporterat): `Approved_extra_hours_raise_budget_and_extra_hours` (ÄTA 10 h godkänd ⇒ `ExtraHours 10`, `BudgetHours 50`, nivå `Ok`); `Level_drops_when_extra_work_is_approved` (36 h rapporterat: `Warning` före, `Ok` efter godkännande av 10 h); `Proposed_and_declined_extra_hours_do_not_count`; `Extra_hours_without_approved_offer_give_no_budget` (`ExtraHours 10`, `BudgetHours null`, nivå `None`); `Several_approved_extra_works_sum`; `Deleting_approved_extra_work_lowers_budget`; `Hours_list_has_no_duplicate_rows_with_many_extra_works` (en rad per uppdrag).
- [ ] **Step 2:** Kör `--filter JobHoursTests`. Förväntat: FAIL.
- [ ] **Step 3:** Lägg en tredje `LEFT JOIN (SELECT job_id, SUM(hours) AS hours FROM job_extra_works WHERE status = 'Approved' GROUP BY job_id) e` i SQL:en och läs `COALESCE(e.hours, 0)` i tupeln.
- [ ] **Step 4:** Kör hela `dotnet test`. Förväntat: PASS (befintliga tester med `ExtraHours 0` ändras inte).
- [ ] **Step 5:** Commit: `feat: add approved extra work hours to the time budget`.

### Task 3: Reklamationer

**Files:**

- Create: `src/M29.Api/FollowUp/ClaimEndpoints.cs`
- Modify: `src/M29.Contracts/FollowUp.cs`, `src/M29.Api/Program.cs`
- Test: `tests/M29.Api.Tests/ClaimTests.cs`

**Interfaces:**

- Produces: `ClaimDto(int Id, int JobId, string Description, string Cause, string? Action, decimal Cost, int CreatedBy, string CreatedByName, DateTime CreatedAt, int Version)`, `SaveClaimRequest(string Description, string Cause, string? Action, decimal Cost)`, `UpdateClaimRequest(SaveClaimRequest Claim, int Version)`.
- Produces endpoints: `GET/POST /api/jobs/{jobId}/claims`, `PUT /api/claims/{id}`, `DELETE /api/claims/{id}?version=` (alla inloggade).

- [ ] **Step 1: Failing tests:** `Create_and_list`; `Action_is_optional_and_blank_becomes_null`; `Invalid_values_are_400` (tom beskrivning eller orsak, över 500 tecken, negativ kostnad, tre decimaler); `Unknown_job_is_404`; `Update_with_stale_version_is_409`; `Employee_can_update_and_delete`; `Delete_requires_current_version`.
- [ ] **Step 2:** Kör `--filter ClaimTests`. Förväntat: FAIL.
- [ ] **Step 3:** Implementera `MapClaimEndpoints` med samma form som ÄTA (gemensam validering för belopp/decimaler får delas via en liten intern hjälpare i `FollowUp/`, inte kopieras).
- [ ] **Step 4:** Kör testerna. Förväntat: PASS.
- [ ] **Step 5:** Commit: `feat: add claim endpoints`.

### Task 4: Lägesrapportens poster

**Files:**

- Create: `src/M29.Api/FollowUp/StatusEntryEndpoints.cs`
- Modify: `src/M29.Contracts/FollowUp.cs`, `src/M29.Api/Program.cs`
- Test: `tests/M29.Api.Tests/StatusEntryTests.cs`

**Interfaces:**

- Produces: `StatusEntryDto(int Id, int JobId, DateOnly Date, string Text, int AuthorId, string AuthorName, IReadOnlyList<string> Images, DateTime CreatedAt, int Version)`, `SaveStatusEntryRequest(DateOnly Date, string Text)`, `UpdateStatusEntryRequest(SaveStatusEntryRequest Entry, int Version)`.
- Produces endpoints: `GET /api/jobs/{jobId}/status-entries` (nyast datum först, sedan id), `POST` (201), `PUT /api/status-entries/{id}`, `DELETE /api/status-entries/{id}?version=`. `Images` är filnamnen i ordning (tom lista tills Task 5). Klockan hämtas från `TimeProvider`.

- [ ] **Step 1: Failing tests:** `Create_sets_author_and_lists_newest_first`; `Empty_or_overlong_text_is_400` (gräns 10 000 tecken); `Future_date_is_400` och `Today_in_Stockholm_is_allowed` (klockan satt strax efter midnatt svensk tid, UTC-datum före); `Unknown_job_is_404`; `Employee_cannot_edit_or_delete_others_entry_but_admin_can` (403); `Author_can_edit_own`; `Stale_version_is_409`.
- [ ] **Step 2:** Kör `--filter StatusEntryTests`. Förväntat: FAIL.
- [ ] **Step 3:** Implementera. Datumregeln som i `TimeEntryEndpoints` (läs den först och återanvänd dess hjälpare om den finns).
- [ ] **Step 4:** Kör testerna. Förväntat: PASS.
- [ ] **Step 5:** Commit: `feat: add status report entries`.

### Task 5: Bilder på lägesrapportposter

**Files:**

- Modify: `src/M29.Api/FollowUp/StatusEntryEndpoints.cs`, `src/M29.Api/Files/JobFolders.cs` (ny `EnsureSubfolderAsync(customerNumber, customerName, jobNumber, jobTitle, folderKey, string subfolder)` som `EnsureAsync` men med ett extra led)
- Test: `tests/M29.Api.Tests/StatusImageTests.cs`, `tests/M29.Api.Tests/JobFoldersTests.cs`, `tests/M29.Api.Tests/FailingFileStore.cs` (återanvänds)

**Interfaces:**

- Consumes: `JobFolders`, `IFileStore`, `FileRules.SafeName/Validate/Unique`, `FileFolder.Reports` (`FolderNames.Sub` → `Rapporter`).
- Produces endpoints: `POST /api/status-entries/{id}/images` (multipart `file`, 201 med filnamnet), `GET /api/status-entries/{id}/images/{name}` (nedladdning), `DELETE` på samma väg. Bilden ligger som `Rapporter/Bilder/<postId>-<namn>` och kopplas i `job_status_images`. Radering av en post tar först bort bildfilerna, sedan raden.

- [ ] **Step 1: Failing tests:** `Upload_stores_file_under_reports_images_and_lists_it_on_the_entry`; `Download_returns_bytes_and_delete_removes_file_and_row`; `Wrong_type_empty_or_oversize_is_400_and_nothing_stored`; `Eleventh_image_is_400`; `Traversal_names_stay_inside_the_folder` (`../x.png`, `a\..\b.png` rensas, hämtning av `../x` ger 400); `Same_name_twice_gets_suffix`; `Deleting_entry_removes_its_images`; `Employee_cannot_upload_to_others_entry` (403); `File_server_down_gives_502_and_keeps_entry` (upload och borttag, via `FailingFileStore`); `Unknown_entry_is_404`. Folder-test: `EnsureSubfolderAsync` skapar `…/Rapporter/Bilder` och hittar mappen igen efter namnbyte av uppdragsmappen.
- [ ] **Step 2:** Kör `--filter "StatusImageTests|JobFoldersTests"`. Förväntat: FAIL.
- [ ] **Step 3:** Implementera. Samma 502-mönster som `FileEndpoints.WithFolderAsync` (fånga `FileStoreException`). Namnkrock hanteras som i etapp 4 (`TryCreateAsync` i loop).
- [ ] **Step 4:** Kör testerna. Förväntat: PASS.
- [ ] **Step 5:** Commit: `feat: add images to status report entries`.

### Task 6: Extern PDF-rapport

**Files:**

- Create: `src/M29.Api/FollowUp/StatusReportPdf.cs`
- Modify: `src/M29.Api/FollowUp/StatusEntryEndpoints.cs` (endpointen), `src/M29.Contracts/FollowUp.cs`
- Test: `tests/M29.Api.Tests/StatusReportPdfTests.cs`

**Interfaces:**

- Produces: `StatusReportRequest(IReadOnlyList<int> EntryIds)`; `POST /api/jobs/{jobId}/status-reports/pdf` returnerar PDF:en (`application/pdf`, filnamn `Lägesrapport <uppdragsnr> <datum>.pdf`) och sparar samma bytes i `Rapporter`.
- Produces: `static class StatusReportPdf { static byte[] Render(JobDto job, CustomerDto customer, IReadOnlyList<ReportEntry> entries, DateOnly date) }` med `record ReportEntry(DateOnly Date, string AuthorName, string Text, IReadOnlyList<byte[]> Images)`. Samma sidlayout, logga (`Offers/logo.png` via samma resurs som `OfferPdf`) och sidfot som `OfferPdf`; rubrik "Lägesrapport", uppdragsnummer, titel, kund, därefter posterna i datumordning (äldst först) med datum, författare, text och bilder (`FitWidth`). Bild som inte går att avkoda ersätts med raden "(Bilden kunde inte visas)".

- [ ] **Step 1: Failing tests:** `Pdf_is_returned_and_saved_in_reports_folder` (börjar med `%PDF`, filen finns i `Rapporter`); `Second_run_same_day_gets_suffix`; `Selected_entries_only` (testa `Render` direkt och via textutdrag, som `OfferPdfTests` gör); `Empty_list_unknown_or_other_jobs_entry_is_400`; `Entries_are_sorted_oldest_first`; `Long_text_swedish_chars_and_many_images_render` (`Åkesson & Söner`, 20 000 tecken blir flera sidor); `Undecodable_image_does_not_crash`; `Webp_gif_png_jpg_images_render` (verifierar att QuestPDF klarar alla fyra tillåtna format, annars avgör implementatören hur webp hanteras och rapporterar); `Employee_can_generate`; `File_server_down_gives_502`; `Reports_folder_lists_the_pdf_via_existing_files_endpoint` (`GET /api/jobs/{id}/files/reports`).
- [ ] **Step 2:** Kör `--filter StatusReportPdfTests`. Förväntat: FAIL.
- [ ] **Step 3:** Implementera. Läs `OfferPdf` och `OfferPdfTests` först; bildbytes läses ur `IFileStore` per post. Datumet i filnamn och på PDF:en är dagens svenska datum.
- [ ] **Step 4:** Kör testerna, samt `dotnet test` i sin helhet. Förväntat: PASS. Granska en genererad PDF visuellt (skriv den till en tillfällig fil, öppna den) och notera resultatet.
- [ ] **Step 5:** Commit: `feat: generate the external status report pdf`.

### Task 7: Klientens API och ÄTA-/reklamationslistor

**Files:**

- Modify: `src/M29.Client/Api/IApiClient.cs`, `HttpApiClient.cs`, `ClientJson.cs` (nya typer i serialiseringskontexten), `tests/M29.Client.Tests/FakeApiClient.cs`
- Create: `src/M29.Client/ViewModels/FollowUpViewModel.cs`
- Test: `tests/M29.Client.Tests/FollowUpViewModelTests.cs`

**Interfaces:**

- Produces i `IApiClient` (en metod per endpoint i Task 1, 3, 4, 5, 6): `GetExtraWorksAsync(int jobId)`, `CreateExtraWorkAsync(int jobId, SaveExtraWorkRequest)`, `UpdateExtraWorkAsync(int id, UpdateExtraWorkRequest)`, `SetExtraWorkStatusAsync(int id, SetExtraWorkStatusRequest)`, `DeleteExtraWorkAsync(int id, int version)`; samma set för `Claim` och `StatusEntry`; `UploadStatusImageAsync(int entryId, string fileName, byte[] content)`, `DownloadStatusImageAsync(int entryId, string name)`, `DeleteStatusImageAsync(int entryId, string name)`, `CreateStatusReportAsync(int jobId, StatusReportRequest)` → `byte[]`.
- Produces: `FollowUpViewModel(IApiClient api, JobDto job, bool isAdmin, Action close)` med `Hours` (`JobHoursDto?`, återanvänd textraderna från `JobEditViewModel.HoursText` genom att flytta dem till en delad hjälpare, så att uppdragssidan och uppföljningen visar samma text), `ExtraWorks`, `Claims`, `Entries` (`ObservableCollection`), `Error`, `LoadAsync()`, och kommandon: `AddExtraWork`/`SaveExtraWork`, `ApproveExtraWork`/`DeclineExtraWork` (bara `isAdmin`), `DeleteExtraWork`, samma för reklamation. Felmeddelanden på svenska via `ErrorMessages.RunAsync`; 409 ⇒ "Någon annan har ändrat posten. Ladda om och försök igen."; 403 ⇒ "Du har inte behörighet till det här."

- [ ] **Step 1: Failing tests:** `Load_fills_all_lists_and_hours`; `Adding_extra_work_reloads_hours_so_budget_text_updates` (fejken returnerar ny `JobHoursDto` efter godkännande); `Approve_and_decline_hidden_for_employee` (`CanExecute` false); `Conflict_shows_swedish_message`; `Invalid_form_blocks_save_without_call` (tom beskrivning, negativa värden, kommatecken som decimal accepteras: `1,5` ⇒ `1.5`); samma för reklamation; `Overview_text_lists_three_deviation_kinds` (ÄTA-antal, reklamationsantal och överskriden tid, med gul/röd nivå från `Hours`).
- [ ] **Step 2:** Kör `dotnet test tests/M29.Client.Tests --filter FollowUpViewModelTests`. Förväntat: FAIL.
- [ ] **Step 3:** Implementera enligt `OffersViewModel`/`TimeReportViewModel` (formulär med textfält som parsas med `CultureInfo.GetCultureInfo("sv-SE")`).
- [ ] **Step 4:** Kör `dotnet test`. Förväntat: PASS.
- [ ] **Step 5:** Commit: `feat: add follow-up view model with extra work and claims`.

### Task 8: Lägesrapport i klienten

**Files:**

- Modify: `src/M29.Client/ViewModels/FollowUpViewModel.cs`
- Test: `tests/M29.Client.Tests/FollowUpViewModelTests.cs`

**Interfaces:**

- Consumes: Task 7.
- Produces: `NewEntryDate` (standard idag, svensk tid), `NewEntryText`, `AddEntryCommand`, `SaveEntry`/`DeleteEntry` (bara egna poster eller `isAdmin`), `AttachImageAsync(StatusEntryDto entry, string fileName, byte[] content)` (avvisar över 25 MB utan anrop, som `FilesViewModel.UploadAsync`), `DownloadImageAsync`, `DeleteImageAsync`, `SelectedForReport` (markerade poster) och `CreateReportAsync()` → `byte[]?` (inget anrop om inget är valt; meddelandet "Välj minst en post till rapporten."), `Reports` (`FileDto`-lista från `GetFilesAsync(job, FileFolder.Reports)`) och `DownloadReportAsync(FileDto)`.

- [ ] **Step 1: Failing tests:** `Adding_entry_requires_text_and_reloads`; `Edit_and_delete_only_own_for_employee`; `Oversize_image_is_rejected_without_call`; `Create_report_without_selection_gives_message_and_no_call`; `Create_report_sends_selected_ids_and_reloads_report_list`; `File_server_down_shows_file_server_message` (502).
- [ ] **Step 2:** Kör `--filter FollowUpViewModelTests`. Förväntat: FAIL.
- [ ] **Step 3:** Implementera.
- [ ] **Step 4:** Kör `dotnet test tests/M29.Client.Tests`. Förväntat: PASS.
- [ ] **Step 5:** Commit: `feat: add status report to the follow-up view model`.

### Task 9: Vy och navigering

**Files:**

- Create: `src/M29.Client/Views/FollowUpView.axaml`, `FollowUpView.axaml.cs`
- Modify: `src/M29.Client/ViewLocator.cs`, `src/M29.Client/ViewModels/JobEditViewModel.cs` (`openFollowUp`-callback och `OpenFollowUpCommand`, som `OpenFiles`), `src/M29.Client/Views/JobEditView.axaml` (knappen "Uppföljning" bredvid "Filer och länkar"), `src/M29.Client/ViewModels/MainViewModel.cs` (`OpenFollowUp`; `isAdmin` från inloggad användare, som övriga vyer)
- Test: `tests/M29.Client.Tests/JobEditViewModelTests.cs`, `tests/M29.Client.Tests/MainViewModelTests.cs`

**Interfaces:**

- Consumes: Task 7–8, mönster från `FilesView.axaml.cs` (filväljare, nedladdning, bekräftad borttagning, `ReadLimitedAsync`).
- Produces: `FollowUpView` med överkant som visar budgetraden (färgad gul/röd efter `Level`) och en sammanfattning "ÄTA: n, Reklamationer: n, Tid: …", och `TabControl` med Lägesrapport (postlista med bilder, formulär, kryssrutor, "Skapa PDF" som sparar via `SaveFilePickerAsync`, lista över tidigare PDF:er med "Ladda ner"), ÄTA (lista, formulär, Godkänn/Avböj för Admin) och Reklamationer.

- [ ] **Step 1: Failing tests:** `Open_follow_up_calls_callback_for_existing_job`, `New_job_cannot_open_follow_up`, `Open_follow_up_from_job_shows_page_and_back_returns`.
- [ ] **Step 2:** Kör `dotnet test tests/M29.Client.Tests`. Förväntat: FAIL.
- [ ] **Step 3:** Implementera vy och koppling. Läs `FilesView.axaml(.cs)` först och följ samma felhantering när filväljare saknas.
- [ ] **Step 4:** Kör `dotnet test`, `dotnet build src/M29.Client.Desktop` och `dotnet build src/M29.Client.Browser`. Förväntat: PASS, inga varningar.
- [ ] **Step 5:** Commit: `feat: add follow-up page to the client`.

### Task 10: Dokumentation och slutkontroll

**Files:**

- Modify: `docs/design.md` (ÄTA/reklamation-behörigheter, bildplats `Rapporter/Bilder`, PDF-namn, budgeten med ÄTA, tio bilder per post), `TODO.md`, `docs/deploy.md` (en rad om att `Rapporter` nu fylls)

- [ ] **Step 1:** `TODO.md`: stryk raden om att spara lägesrapporter i `Rapporter`. Lägg till: kostnad mot budget som avvikelse (kräver timkostnad), mejla lägesrapporten från appen, ÄTA och reklamation på offert-PDF eller som egen PDF, bilagor på ÄTA och reklamation, miniatyrer av rapportbilder.
- [ ] **Step 2:** `dotnet format --verify-no-changes`, `dotnet build` och `dotnet test`. Förväntat: inga ändringar, inga varningar, alla tester gröna.
- [ ] **Step 3:** Kör flödet lokalt (`Files__Root` satt, tillfällig MariaDB-container och separat compose-projekt, tas bort efteråt): Desktop-klienten med dev quick-login (`M29_DEV_EMAIL`/`M29_DEV_PASSWORD`, aldrig i repot), skapa uppdrag med godkänd offert och tid, registrera ÄTA och godkänn den, se budgetraden ändras på uppdraget och tavlan, skriv två poster med bilder, skapa PDF:en, granska den och kontrollera filerna i `Rapporter`. Webbläsarklienten: logga in som anställd (nycklar, inte `type`), skriv en post och ladda upp en bild. Rör aldrig kundens riktiga Nextcloud.
- [ ] **Step 4:** Commit: `docs: update design and todo after stage 5`.

## Medvetet utelämnat

- Överskriden kostnad som avvikelse (kräver timkostnad), mejl av rapporten, bilagor på ÄTA och reklamation, miniatyrer, omordning av poster och ändring av redan genererade PDF:er.
- ÄTA i offert-PDF:en och automatisk flytt av uppdrag på tavlan.
- Uppskjutna småfel från etapp 1–4 rörs bara om etappen ändå ändrar samma kod.
