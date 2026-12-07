# Etapp 3: Tidrapport – implementationsplan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Personalen rapporterar tid per dag (person, datum, timmar, uppdrag, aktivitet och kommentar), och varje uppdrag jämför rapporterad tid med arbetstimmarna i den godkända offerten, med gul varning vid 80 % och röd vid 100 %.

**Architecture:** En ny tabell `time_entries` i migrering `0004_time_entries.sql`. Nya endpoints i `src/M29.Api/TimeEntries/`. Budgetgränserna ligger som en ren funktion i `M29.Contracts/TimeBudget.cs`, så att API och klient klassar likadant. Budgeten är `OfferedHours + ExtraHours`, där `OfferedHours` är summan av `Quantity` på arbetsraderna i uppdragets godkända offert och `ExtraHours` är 0 tills ÄTA finns (etapp 5). I klienten får toppmenyn sidan "Tid" för inmatning per dag, uppdragsformuläret visar uppdragets tid mot budget och tavlans kort visar budgetvarningen.

**Tech Stack:** Som etapp 1 och 2. Inga nya paket.

**Spec:** `docs/design.md` (avsnitten Tidrapport, Offerter, Budgetvarning och Etapper punkt 3)

## Global Constraints

- All UI-text är på svenska. Kod, identifierare och API-vägar är på engelska.
- Budgetvarning: gul vid 80 % och röd vid 100 % av offererade timmar. Gränserna är inklusiva: exakt 80 % är gul och exakt 100 % är röd.
- Bara en godkänd offert räknas mot tidrapporten (databasen tillåter redan högst en per uppdrag).
- Budgeten lämnar plats för godkända ÄTA-timmar (`ExtraHours`), men ÄTA byggs inte i den här etappen.
- Timmar lagras som `DECIMAL(4,2)`: större än 0, högst 24 och högst två decimaler. Summan för en person och dag får vara högst 24.
- Datum räknas i tidszonen `Europe/Stockholm` (`JobNumber.Stockholm`). Tid kan inte rapporteras på ett datum efter dagens.
- Anställd rapporterar, ändrar och tar bort bara sin egen tid. Admin gör det för alla aktiva användare. Alla inloggade får läsa all tid (timmar är inte marginaler).
- Samtidiga ändringar av samma tidrad: den senare nekas med HTTP 409 (heltalskolumn `version`).
- Timmar formateras med decimalkomma, t.ex. `7,50 h`, med `OfferMath.SwedishNumbers`.
- Efter kodändringar: `dotnet format`, sedan `dotnet build` (som redan har `TreatWarningsAsErrors`; `-warnaserror` faller på etapp 1:s `TextBox.Watermark`) och `dotnet test` (kräver OrbStack/Docker, `~/.orbstack/bin` på PATH).

## Review Focus

1. **Gränserna på exakt 80 % och 100 %**, och budget 0 (godkänd offert utan arbetsrader). 0 h rapporterat mot budget 0 är grön, mer än 0 h är röd. Testas i Task 1.
2. **Ingen godkänd offert** ger `OfferedHours == null` och nivån `None`, inte division med noll eller röd. En godkänd offert utan arbetsrader ger `OfferedHours == 0`, inte `null`. Testas i Task 3.
3. **Bara den godkända offerten räknas.** Utkast, skickade och avböjda offerter på samma uppdrag påverkar inte budgeten, och materialrader räknas inte som timmar. Testas i Task 3.
4. **Anställd kan inte röra någon annans tid**, varken genom att skicka en annan `UserId` när den skapar eller ändrar, eller genom att ändra eller ta bort en annans rad. Testas i Task 2.
5. **Felskrivna timmar ger 400, inte 500 eller ett orimligt värde:** 0, negativt, över 24, tre decimaler, 80 i stället för 8,0 och två rader samma dag som tillsammans blir över 24. Testas i Task 2.

---

## Filstruktur

```
src/M29.Contracts/TimeEntries.cs            records, BudgetLevel, TimeBudget
src/M29.Api/Db/Migrations/0004_time_entries.sql
src/M29.Api/TimeEntries/TimeEntryEndpoints.cs   CRUD, validering, behörighet
src/M29.Api/TimeEntries/JobHoursEndpoints.cs    rapporterat mot budget per uppdrag
src/M29.Client/ViewModels/TimeReportViewModel.cs
src/M29.Client/Views/TimeReportView.axaml(.cs)
tests/M29.Api.Tests/TimeBudgetTests.cs, TimeEntryTests.cs, JobHoursTests.cs
tests/M29.Client.Tests/TimeReportViewModelTests.cs
```

---

### Task 1: Kontrakt och budgetgränser

**Files:**

- Create: `src/M29.Contracts/TimeEntries.cs`
- Test: `tests/M29.Api.Tests/TimeBudgetTests.cs` (ren enhetstest)

**Interfaces:**

- Produces records:
  - `TimeEntryDto(int Id, int UserId, string UserName, int JobId, string JobNumber, string JobTitle, DateOnly Date, decimal Hours, string Activity, string? Comment, int Version)`
  - `SaveTimeEntryRequest(int? UserId, int JobId, DateOnly Date, decimal Hours, string Activity, string? Comment)`. `UserId == null` betyder den inloggade.
  - `UpdateTimeEntryRequest(SaveTimeEntryRequest Entry, int Version)`, i samma stil som `UpdateJobRequest`.
  - `JobHoursDto(int JobId, decimal ReportedHours, decimal? OfferedHours, decimal ExtraHours, decimal? BudgetHours, string Level)`
- Produces: `static class BudgetLevel { None, Ok, Warning, Over }` (strängkonstanter, som `OfferStatus`).
- Produces: `static class TimeBudget`, med:
  - `const decimal WarningRatio = 0.8m`
  - `static string Level(decimal reported, decimal? budget)`: `null` → `None`. `budget == 0` → `reported > 0 ? Over : Ok`. Annars `reported >= budget` → `Over`, `reported >= budget × WarningRatio` → `Warning`, annars `Ok`.
  - `static decimal? Budget(decimal? offered, decimal extra)` → `offered is null ? null : offered + extra`. ÄTA utan godkänd offert ger alltså ingen budget i den här etappen.
  - `static string Hours(decimal value)` → `"7,50 h"`.

- [ ] **Step 1: Failing tests:**
  - `[Theory] Level_boundaries` med budget 40: `31.99 → Ok`, `32 → Warning`, `39.99 → Warning`, `40 → Over`, `55 → Over`, `0 → Ok`.
  - `No_budget_is_none`: `Level(12m, null) == None`.
  - `Zero_budget`: `Level(0m, 0m) == Ok`, `Level(0.25m, 0m) == Over`.
  - `Budget_adds_extra_hours`: `Budget(40m, 8m) == 48m`, `Budget(null, 8m) == null`, och `Level(40m, Budget(40m, 8m)) == Warning` (83 %).
  - `Hours_formats_swedish`: `Hours(7.5m) == "7,50 h"`, `Hours(1234m) == "1 234,00 h"`.
- [ ] **Step 2:** Kör `dotnet test tests/M29.Api.Tests --filter TimeBudgetTests`. Förväntat: FAIL på assertion (stubbar som returnerar `Ok`, `null` och `""`).
- [ ] **Step 3:** Implementera.
- [ ] **Step 4:** Kör testerna. Förväntat: PASS.
- [ ] **Step 5:** Commit: `feat: add time entry contracts and budget levels`.

### Task 2: Schema och tidrapport-API

**Files:**

- Create: `src/M29.Api/Db/Migrations/0004_time_entries.sql`, `src/M29.Api/TimeEntries/TimeEntryEndpoints.cs`
- Modify: `src/M29.Api/Program.cs` (`api.MapTimeEntryEndpoints()`), `tests/M29.Api.Tests/ApiFixture.cs` (`ResetAsync` tömmer `time_entries` först)
- Test: `tests/M29.Api.Tests/TimeEntryTests.cs`

**Interfaces:**

- Consumes: Task 1, `JobNumber.Stockholm`, `AuthSetup`, `Roles`.
- Produces endpoints (alla kräver inloggning):
  - `GET /api/time-entries?userId=&jobId=&from=&to=`: alla filter valfria, `from`/`to` inklusiva. Sorterad på datum och sedan id.
  - `POST /api/time-entries` → 201 med `TimeEntryDto`.
  - `PUT /api/time-entries/{id}` med `UpdateTimeEntryRequest` → 200. 409 vid fel version.
  - `DELETE /api/time-entries/{id}?version=` → 204. 409 vid fel version.
  - 403 när en Employee anger en annan `UserId` eller ändrar eller tar bort en annans rad. 404 för okänd rad.

Schema (`utf8mb4_swedish_ci`, som 0003):

- `time_entries(id, user_id INT FK users, job_id INT FK jobs, work_date DATE, hours DECIMAL(4,2), activity VARCHAR(100), comment TEXT NULL, created_at DATETIME(6), version INT DEFAULT 1, KEY (job_id), KEY (user_id, work_date))`

Validering (400): okänt uppdrag, okänd eller inaktiv användare, `Hours <= 0`, över 24 eller fler än två decimaler, datum efter dagens datum i Stockholm, tom aktivitet eller längre än 100 tecken, kommentar längre än 2 000 tecken, och när personens summa för dagen blir över 24 (vid ändring räknas raden själv inte med). Aktivitet och kommentar trimmas, och tom kommentar sparas som `null`.

- [ ] **Step 1: Failing tests** (en hjälpare skapar kund och uppdrag, fixturens tid är `DefaultNow` = 2026-11-15):
  - `Employee_reports_own_time`: `UserId == null` ger den anställdas id och namn, uppdragsnummer och titel i svaret.
  - `Admin_reports_for_employee`
  - `Employee_cannot_report_or_change_for_someone_else`: `UserId` = adminens id ger 403. Ändra och ta bort adminens rad ger 403. Att ändra sin egen rad till adminens `UserId` ger 403.
  - `Filters_by_user_job_and_date_range`: `from`/`to` är inklusiva.
  - `Update_changes_entry_and_bumps_version`
  - `Update_or_delete_with_stale_version_returns_409`
  - `Delete_removes_entry`
  - `Invalid_entries_return_400`: `[Theory]` med ett fall per valideringsregel ovan, bland annat timmarna 0, -1, 24.01, 7.555 och 80, datumet 2026-11-16 och okänt uppdrag.
  - `Day_total_over_24_returns_400_and_update_ignores_own_row`: 16 h + 9 h samma dag ger 400. Att ändra 16 h till 15 h när en annan rad har 9 h går igenom.
  - `Inactive_user_returns_400`
  - `Unknown_entry_returns_404`
- [ ] **Step 2:** Kör `dotnet test tests/M29.Api.Tests --filter TimeEntryTests`. Förväntat: FAIL (404 på de nya vägarna).
- [ ] **Step 3:** Implementera migreringen och endpoints. Behörigheten är en funktion `CanWrite(ClaimsPrincipal user, int ownerId)` (admin eller ägare). Användarens id läses från claimen `sub`, som i `AuthSetup.RejectStaleUserAsync`. Dagssumman kontrolleras med en `SELECT SUM` före skrivningen. `shortcut:` två samtidiga anrop kan tillsammans passera 24 h, uppgradera med `SELECT ... FOR UPDATE` om det händer.
- [ ] **Step 4:** Kör hela `dotnet test`. Förväntat: PASS, inklusive etapp 1- och 2-testerna.
- [ ] **Step 5:** Commit: `feat: add time entries api`.

### Task 3: Uppdragets tid mot budget

**Files:**

- Create: `src/M29.Api/TimeEntries/JobHoursEndpoints.cs`
- Modify: `src/M29.Api/Program.cs` (`api.MapJobHoursEndpoints()`)
- Test: `tests/M29.Api.Tests/JobHoursTests.cs`

**Interfaces:**

- Consumes: Task 1 och 2, tabellerna `offers` och `offer_rows` från etapp 2.
- Produces: `GET /api/jobs/hours?jobId=` (inloggad) → `IReadOnlyList<JobHoursDto>`, en per uppdrag (bara det uppdraget om `jobId` anges). `ReportedHours` = summan av uppdragets tidrader. `OfferedHours` = summan av `quantity` på `Labour`-raderna i den godkända offerten, 0 om den saknar arbetsrader och `null` om ingen offert är godkänd. `ExtraHours` = 0. `BudgetHours` och `Level` från `TimeBudget`.

- [ ] **Step 1: Failing tests:**
  - `Job_without_approved_offer_has_no_budget`: utkast med 8 h arbete och 10 h rapporterat ger `OfferedHours == null` och `Level == None`.
  - `Only_labour_rows_of_approved_offer_count`: v1 avböjd med 100 h arbete, v2 godkänd med arbetsraderna 30 h och 10 h och en materialrad med antal 50 ger `OfferedHours == 40m`.
  - `Warning_at_80_percent_and_over_at_100`: budget 40, 32 h rapporterat ger `Warning`, ytterligare 8 h ger `Over`.
  - `Approved_offer_without_labour_has_zero_budget`: `OfferedHours == 0m` och `Level == Over` när tid finns.
  - `Employee_sees_hours_but_no_cost`: 200 för Employee, och rå JSON innehåller inte inköpspriset.
  - `Unknown_job_returns_empty_list`
- [ ] **Step 2:** Kör testerna. Förväntat: FAIL.
- [ ] **Step 3:** Implementera med en fråga över `jobs` med `LEFT JOIN` mot summerade underfrågor för tid och för den godkända offerten.
- [ ] **Step 4:** Kör testerna. Förväntat: PASS.
- [ ] **Step 5:** Commit: `feat: compare reported hours with approved offer`.

### Task 4: API-klient och sidan Tid

**Files:**

- Modify: `src/M29.Client/Api/IApiClient.cs`, `src/M29.Client/Api/HttpApiClient.cs`, `src/M29.Client/Api/ClientJson.cs`, `tests/M29.Client.Tests/FakeApiClient.cs`, `src/M29.Client/ViewModels/MainViewModel.cs` (`ShowTimeCommand`), `src/M29.Client/Views/MainView.axaml` (knappen "Tid" efter "Kunder"), `src/M29.Client/ViewLocator.cs`
- Create: `src/M29.Client/ViewModels/TimeReportViewModel.cs`, `src/M29.Client/Views/TimeReportView.axaml(.cs)`
- Test: `tests/M29.Client.Tests/TimeReportViewModelTests.cs`, `tests/M29.Client.Tests/MainViewModelTests.cs`

**Interfaces:**

- Consumes: endpoints från Task 2 och 3.
- Produces in `IApiClient`:
  - `Task<IReadOnlyList<TimeEntryDto>> GetTimeEntriesAsync(int? userId, int? jobId, DateOnly? from, DateOnly? to)`
  - `Task<TimeEntryDto> CreateTimeEntryAsync(SaveTimeEntryRequest request)`
  - `Task<TimeEntryDto> UpdateTimeEntryAsync(int id, UpdateTimeEntryRequest request)`
  - `Task DeleteTimeEntryAsync(int id, int version)`
  - `Task<IReadOnlyList<JobHoursDto>> GetJobHoursAsync(int? jobId)`
- Produces: `FakeApiClient.TimeEntries` (`List<TimeEntryDto>`) och `FakeApiClient.JobHours` (`List<JobHoursDto>`). Anropen registreras i `Calls` och följer `NextError`, som i etapp 2.
- Produces: `TimeReportViewModel(IApiClient api, UserDto currentUser, TimeProvider time)`, med:
  - `DateTime Date` (dagens datum i Stockholm), `PreviousDayCommand`, `NextDayCommand` (inaktiv på dagens datum).
  - `ObservableCollection<UserDto> People` (admin: aktiva användare, anställd: bara sig själv), `UserDto? SelectedPerson` (den inloggade).
  - `ObservableCollection<JobDto> JobOptions`, `ObservableCollection<TimeEntryDto> Entries` (vald persons rader för dagen), `decimal DayTotal`.
  - Formulär: `JobDto? SelectedJob`, `decimal? Hours`, `string Activity`, `string? Comment`, `TimeEntryDto? Editing`.
  - `SaveCommand` (skapar, eller ändrar `Editing` med dess version), `EditCommand(TimeEntryDto)`, `CancelEditCommand`, `DeleteCommand(TimeEntryDto)`.
  - `Task LoadAsync()`, som laddar om när `Date` eller `SelectedPerson` ändras.
  - `string? Error`

Svensk text:

- Rubrik: "Tidrapport". Fält: Person, Datum, Uppdrag ("{nr} {titel}"), Timmar, Aktivitet, Kommentar.
- Knappar: "Föregående dag", "Nästa dag", "Spara", "Ändra", "Avbryt", "Ta bort". Summa: "Summa: 7,50 h".
- 409: "Tidraden har ändrats av någon annan. Dagen har laddats om."
- 400: "Kontrollera uppdrag, timmar och aktivitet. Högst 24 timmar per dag och inget datum framåt i tiden."

- [ ] **Step 1: Failing tests:**
  - `Load_shows_todays_entries_for_current_user`: `GetTimeEntriesAsync(egen id, null, idag, idag)` och `DayTotal`.
  - `Employee_can_only_pick_self` och `Admin_can_pick_active_people`
  - `Save_creates_entry_for_selected_person_and_date`: `SaveTimeEntryRequest` har vald persons id, datum, uppdrag och timmar. Formuläret töms efteråt.
  - `Edit_then_save_updates_with_version`
  - `Next_day_disabled_on_today`
  - `Conflict_reloads_and_shows_message`
  - `Bad_request_shows_message`
  - `MainViewModelTests.Show_time_opens_time_report`
- [ ] **Step 2:** Kör `dotnet test tests/M29.Client.Tests`. Förväntat: FAIL.
- [ ] **Step 3:** Implementera. Timmar matas in med `NumericUpDown` med `OfferMath.SwedishNumbers` och steget 0,5, som sifferfälten i etapp 2. Datum väljs med `CalendarDatePicker`. Lägg till `[JsonSerializable]` för de nya typerna.
- [ ] **Step 4:** Kör hela `dotnet test` och `dotnet build` för Desktop och Browser. Förväntat: PASS, inga trimvarningar.
- [ ] **Step 5:** Commit: `feat: add time report page to the client`.

### Task 5: Budget på uppdraget och tavlan

**Files:**

- Modify: `src/M29.Client/ViewModels/JobEditViewModel.cs`, `src/M29.Client/Views/JobEditView.axaml`, `src/M29.Client/ViewModels/BoardViewModel.cs` (`JobCardViewModel` får `JobHoursDto? hours = null`), `src/M29.Client/Views/BoardView.axaml`, `src/M29.Client/Views/DisplayText.cs` (`BudgetBrush`-konverter)
- Test: `tests/M29.Client.Tests/JobEditViewModelTests.cs`, `tests/M29.Client.Tests/BoardViewModelTests.cs`, `tests/M29.Client.Tests/DisplayTextTests.cs`

**Interfaces:**

- Consumes: Task 4.
- Produces på `JobEditViewModel`: `JobHoursDto? Hours`, `string? HoursText`, `ObservableCollection<TimeEntryDto> TimeEntries`. Laddas för befintligt uppdrag vid varje `LoadAsync`, också när formulärets fält inte laddas om, eftersom ett godkännande på offertsidan ändrar budgeten.
- Produces på `JobCardViewModel`: `string? HoursText` och `string Level` (`None` utan data).
- Produces: `DisplayText.BudgetBrush` (`None`/`Ok` grå, `Warning` gul `#B54708`, `Over` röd `#B42318`, samma röda som "Försenad").

Text:

- Uppdrag med budget: "Tid: 34,50 h av 40,00 h (86 %)". Utan godkänd offert: "Tid: 12,00 h (ingen godkänd offert)". Procent avrundas nedåt till heltal, så att 99,9 % inte visas som 100 % medan nivån är gul.
- Kort: "34,5/40 h" (formatet `0.##` med `OfferMath.SwedishNumbers`) visas bara när det finns en budget.
- Listan på uppdraget: datum, person, timmar, aktivitet och kommentar.

- [ ] **Step 1: Failing tests:**
  - `Existing_job_shows_hours_against_budget`: `HoursText == "Tid: 34,50 h av 40,00 h (86 %)"`.
  - `Job_without_approved_offer_shows_hours_only`
  - `Hours_reload_after_returning_from_offers`: andra `LoadAsync` hämtar `GetJobHoursAsync` igen men behåller ändrad titel.
  - `New_job_loads_no_hours`: inget `GetJobHoursAsync`-anrop.
  - `Board_cards_show_budget_level`: en `GetJobHoursAsync(null)` per laddning, kortet får `Level == Warning`.
  - `DisplayTextTests.Budget_brush_per_level`
- [ ] **Step 2:** Kör testerna. Förväntat: FAIL.
- [ ] **Step 3:** Implementera.
- [ ] **Step 4:** Kör hela `dotnet test`. Förväntat: PASS.
- [ ] **Step 5:** Commit: `feat: show hours against budget on jobs and board`.

### Task 6: Slutkontroll

- [ ] **Step 1:** `dotnet format --verify-no-changes`, `dotnet build` och `dotnet test`. Förväntat: inga ändringar, inga varningar och alla tester gröna.
- [ ] **Step 2:** Kör lokalt (`docker compose up` i `deploy/`). Som admin i Desktop-klienten (dev quick-login): godkänn en offert med 40 h arbete, rapportera 32 h på uppdraget och kontrollera gul varning på uppdraget och kortet, sedan 8 h till och röd. Logga in som anställd i webbläsaren: rapportera tid för idag, ändra och ta bort den, och kontrollera att personvalet bara visar en själv.
- [ ] **Step 3:** Uppdatera `docs/design.md` om något beslut i planen har ändrat specen, och `TODO.md` med det som skjutits upp (se nedan).
- [ ] **Step 4:** Commit: `docs: update design and todo after stage 3`.

## Medvetet utelämnat

- ÄTA-timmar i budgeten. `ExtraHours` är 0 tills etapp 5.
- Låsning av tid på fakturerade uppdrag, attest och export av tidrapporter.
- Veckovy och fasta aktivitetslistor. Aktiviteten är fritext.
- Planerad tid framåt i tiden.
