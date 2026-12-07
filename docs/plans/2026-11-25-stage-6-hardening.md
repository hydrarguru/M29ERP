# Stage 6: Hardening Before Production Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Fix the deferred minors that a user or operator will actually hit, make the repo deployable on the VPS, and hand-test every view of the desktop and web clients.

**Architecture:** No new features. Server fixes are small and local (one shared field-length check, a few endpoint guards, one migration). Deployment work touches `deploy/`, `.dockerignore`, `docs/deploy.md` and the client XAML. The hand test runs the real API against a throwaway MariaDB container and its findings feed back into the fix tasks.

**Tech Stack:** .NET 10, ASP.NET Core minimal APIs, Dapper, MariaDB, Avalonia 12 (desktop and WASM), xUnit with Testcontainers, Docker Compose, Caddy.

**Spec:** `docs/design.md` (stage 6 is not in it; scope was chosen by the user: deferred minors, hand test, deployment readiness). Earlier plans: `docs/plans/2026-11-24-stage-1-core.md` to `2026-11-25-stage-5-follow-up.md`.

## Global Constraints

- UI text in Swedish, code and API messages in English.
- TDD: every fix starts with a test that fails on an assertion (not on compilation) before the code that makes it pass exists. Stub first where a new type is needed.
- Comments only to explain why; no TODOs in code (they go in `TODO.md`); no AI attribution anywhere (commits, docs, code).
- Never paste, echo or commit credentials. `deploy/.env` is gitignored. Never touch the customer's real Nextcloud or the real VPS. Never push, merge or deploy without the user's explicit consent (the repo has no remote).
- Docker comes from OrbStack: `export PATH="$HOME/.orbstack/bin:$PATH"`.
- After code changes run `dotnet test M29ERP.slnx`; the baseline is 458 tests green on `main` (`640cb57`). The `TreatWarningsAsErrors` setting in `Directory.Build.props` stays on.
- The PDF logo stays a placeholder (open item in `TODO.md`).

## Triage of the deferred minors

Each item was checked against the code on `main` (`640cb57`). "Still there" means the code path was read, not that it was reproduced.

**Already fixed, dropped:**

- Stage 4 note "stage 5 must fill `JobHoursDto.ExtraHours`": done, `JobHoursEndpoints` sums approved `job_extra_works`.
- Stage 5 delete of a status entry was non-atomic and report images were uncapped: fixed in `640cb57`.
- `deploy/.env.example` exists, with every secret empty. Only its coverage is checked in Task 2.

**Fix in this stage, most likely to be hit first:**

| #   | Minor                                                                                                                                                                                                                      | What a user or operator sees                                                             | Task |
| --- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------- | ---- |
| 1   | Null or overlong fields give 500 (customers, jobs, categories, columns, users, files)                                                                                                                                      | Pasting a long address or title gives a generic server error                             | 3    |
| 2   | `PUT /time-entries` without `entry` gives 500; missing `date` is saved as 0001-01-01                                                                                                                                       | Only malformed clients, but a corrupt row is permanent                                   | 3    |
| 3   | Long file name loses its extension                                                                                                                                                                                         | A 200-character `.pdf` upload becomes an extensionless file                              | 4    |
| 4   | `DELETE` on a subfolder name removes the folder (for example `Rapporter/Bilder`)                                                                                                                                           | One wrong URL deletes every status image                                                 | 4    |
| 5   | Bad PROPFIND answer gives 500                                                                                                                                                                                              | Nextcloud returns an HTML error page: user gets 500 instead of "file server unavailable" | 4    |
| 6   | `job_mails.file_name` uses a case- and accent-insensitive key                                                                                                                                                              | Two mails whose names differ only by case or accent cannot both be stored                | 4    |
| 7   | Move and 3-way approval can hit an InnoDB deadlock and return 500                                                                                                                                                          | Two people dragging cards in the same column at once                                     | 5    |
| 8   | Status image count check and INSERT are not atomic; orphan file when INSERT fails                                                                                                                                          | The 10-image cap can be exceeded; stray file in Nextcloud                                | 6    |
| 9   | Tid page "today" is fixed when the page opens; editing a row deleted elsewhere (404) stays in edit mode; job page stops reloading hours after one error                                                                    | Page left open overnight; two people editing the same row                                | 7    |
| 10  | Client: Ändra shown on decided ÄTA for employees, Lägg till bild enabled on others' entries, wrong messages for report 400 and the 11th image, save dialog name ignores the server's `(2)` suffix, undisposed PDF response | Buttons that then fail with 403 or a wrong message                                       | 8    |

**Proposed to leave (user decides; each goes to `TODO.md` unless said otherwise):**

- _Customer numbers reused after deleting the newest customer._ Only customers without jobs can be deleted, and a customer's Nextcloud folder is created with its first job, so a reused number can never meet an old folder. Leave.
- _Many MKCOL round trips._ Roughly 7 requests, only when a job is created, and a failure is retried on first file access. Leave until job creation feels slow on the real server.
- _Unsaved offer row edits lost on selection change._ Needs a dirty-state prompt, a UI feature. Leave.
- _Reverted Sent→Draft PDF keeps the original sent date._ Accepted ruling from stage 2. Leave.
- _Blank gaps in the employee offer view, copy-from-missing-offer message, report selection lacks checkboxes._ Cosmetic. Leave.
- _Entry delete needs Nextcloud even without images, IOException reading an image gives 500._ Only when Nextcloud is down, which already gives a clear 502 in every other path. Leave.
- _"Levererad" cards shown as overdue._ The board identifies columns by id and admins can rename them, so "delivered" has no reliable meaning without a new column flag. Decision needed: leave, or add a `done` flag to columns (a feature, not a fix).
- _Same-column drag placement._ Not confirmed in code. Checked by hand in Task 10; fixed there if it is real.
- _Firefox and Safari PDF download._ Only Chromium is available for the hand test. Task 10 records it as unverified.

## File Structure

- Create `src/M29.Api/Validation/FieldLimits.cs`: one helper that returns the first "too long" message for a set of fields.
- Create `src/M29.Api/Db/Migrations/0008_mail_file_name_binary.sql`: case-sensitive `job_mails.file_name`.
- Create `.dockerignore`, `docs/stage-6-hand-test.md` (findings).
- Modify: `deploy/docker-compose.yml`, `docs/deploy.md`, `docs/design.md`, `TODO.md`, the seven `Watermark` lines in `src/M29.Client/Views/*.axaml`, `src/M29.Client.Browser/M29.Client.Browser.csproj`, and the endpoint files named in each task.

## Review Focus

1. A 200-character job title or a 300-character customer name: expect 400 with a message, never 500 (Task 3).
2. A file named `<150+ chars>.pdf` uploaded to Leverantörsofferter: expect it keeps `.pdf` (Task 4).
3. `DELETE /api/jobs/{id}/files/Reports/Bilder`: expect 400 or 404 and the folder stays (Task 4).
4. Two simultaneous moves in one column: expect both succeed or one gets 409, never 500 (Task 5).
5. The web container environment: expect `DOMAIN` only, none of `Jwt__Key`, `ConnectionStrings__Default`, `Nextcloud__*` (Task 1).

---

### Task 1: Web container gets only DOMAIN, and a .dockerignore

**Files:**

- Modify: `deploy/docker-compose.yml`
- Create: `.dockerignore`

**Interfaces:**

- Produces: `web` service configured with `environment: DOMAIN`; build context excludes `.git`, `**/bin`, `**/obj`, `deploy/.env`, `tests`, `docs`, `TestResults`, `.superpowers`.

- [ ] **Step 1: Write the check (a script run, since compose has no unit test).** With a throwaway env file containing `DOMAIN=localhost`, `Jwt__Key=sentinel-key` and `Nextcloud__AppPassword=sentinel-pw`, run `docker compose -f deploy/docker-compose.yml --env-file <file> config` and assert the `web` block contains `DOMAIN` and does not contain `sentinel`.
- [ ] **Step 2: Run it on the current compose file.** Expected: FAIL, `web` lists the sentinel values through `env_file`.
- [ ] **Step 3: Replace `env_file: .env` on `web` with `environment: DOMAIN: ${DOMAIN:?Set DOMAIN in deploy/.env}`.** `api` keeps `env_file`. Compose reads `deploy/.env` for the interpolation because it sits next to the compose file.
- [ ] **Step 4: Re-run the check.** Expected: PASS. Also run it with `DOMAIN` unset: expected compose error message.
- [ ] **Step 5: Write `.dockerignore`**, then confirm the build context shrinks: `docker build -f deploy/Dockerfile.api .` prints a smaller "transferring context" size than before, and `deploy/.env` is not in the context (`docker build` of a throwaway Dockerfile that runs `ls deploy` is enough).
- [ ] **Step 6: Commit** `chore: give the web container only DOMAIN and add dockerignore`.

### Task 2: Deploy documentation and `.env.example`

**Files:**

- Modify: `docs/deploy.md`, `deploy/.env.example`, `deploy/docker-compose.yml` (named network)

**Interfaces:**

- Produces: compose network `m29` with fixed subnet `172.28.0.0/16`, used by the MariaDB grant in the docs.

- [ ] **Step 1: Pin the subnet.** Add `networks: m29: ipam: config: - subnet: 172.28.0.0/16` and attach both services. Check with `docker compose config` and a local `up` (Task 9 stack) that the API container gets a `172.28.x.x` address.
- [ ] **Step 2: Rewrite the grant in `docs/deploy.md`** from `'m29erp'@'%'` to `'m29erp'@'172.28.%'`, with `GRANT SELECT, INSERT, UPDATE, DELETE, CREATE, ALTER, INDEX, REFERENCES ON m29erp.*` (migrations need DDL) instead of `ALL PRIVILEGES`. Add the verification command `SELECT host FROM information_schema.processlist WHERE user='m29erp'` to confirm which source address MariaDB sees on the VPS, since that differs between Linux and OrbStack. This is flagged in the doc as the one deployment fact not provable locally.
- [ ] **Step 3: Document, in Swedish like the rest of the file:** the full list of required environment variables (`DOMAIN`, `ConnectionStrings__Default`, `Jwt__Key`, `Admin__*`, `Nextcloud__*`) with one line each; that migrations run at start and are not reversible, so a backup comes first on every update; a restore procedure (`gunzip < backup | mysql m29erp`) and a rule to test it once; that files live in Nextcloud and are not in the database backup; a health check (`curl https://<domain>/api/health`); and that `docker compose logs api` is where start-up errors appear.
- [ ] **Step 4: Check `.env.example`** lists every variable the docs name, with all secrets empty and the password placeholder not a usable value. Run `grep -nE '(Key|Password)=.+' deploy/.env.example` and expect only empty values. Add any missing variable.
- [ ] **Step 5: Commit** `docs: tighten database grant and document migration, backup and restore`.

### Task 3: Field limits and malformed requests give 400

**Files:**

- Create: `src/M29.Api/Validation/FieldLimits.cs`
- Modify: `Customers/CustomerEndpoints.cs`, `Jobs/JobEndpoints.cs`, `Categories/CategoryEndpoints.cs`, `Columns/ColumnEndpoints.cs`, `Users/UserEndpoints.cs`, `TimeEntries/TimeEntryEndpoints.cs`
- Test: `tests/M29.Api.Tests/FieldLimitsTests.cs`, plus a case in `CustomerTests.cs`, `JobTests.cs`, `CategoryTests.cs`, `ColumnTests.cs`, `UserTests.cs`, `TimeEntryTests.cs`

**Interfaces:**

- Produces: `public static class FieldLimits { public static string? TooLong(params (string Name, string? Value, int Max)[] fields); }` returns `"<Name> is too long (at most <Max> characters)."` for the first field whose trimmed length exceeds `Max`, else `null`. Limits mirror the column sizes in `0001_core.sql` (customer name 200, org_no 20, contact 200, email 254, phone 50, address 500; job title 200, description 20 000; category and column name 100; user name 200, email 254).

- [ ] **Step 1: Write failing unit tests** in `FieldLimitsTests`: `Returns_null_when_all_fields_fit`, `Names_the_first_field_over_its_limit`, `Counts_trimmed_length` (200 chars plus trailing spaces passes), `Null_values_pass`. Stub `FieldLimits.TooLong` to return `"stub"` so the tests fail on assertions.
- [ ] **Step 2: Run** `dotnet test tests/M29.Api.Tests --filter FullyQualifiedName~FieldLimitsTests`. Expected: FAIL on assertions.
- [ ] **Step 3: Implement `TooLong`.**
- [ ] **Step 4: Write failing endpoint tests**, one per resource: `Customer_with_overlong_address_is_rejected_with_400`, `Job_with_overlong_title_is_rejected_with_400`, `Category_with_overlong_name_is_rejected_with_400`, `Column_with_overlong_name_is_rejected_with_400`, `User_with_overlong_name_is_rejected_with_400`. Each posts a field one character over its limit and asserts 400; one boundary test per resource posts exactly the limit and asserts success. For time entries: `Put_without_entry_returns_400` (body `{"version":1}`) and `Post_with_default_date_returns_400` (body without `date`, assert the row is not created).
- [ ] **Step 5: Run them.** Expected: FAIL (500 or 201).
- [ ] **Step 6: Wire `FieldLimits.TooLong` into each endpoint's existing validation and return `Results.Problem(message, statusCode: 400)`.** In `TimeEntryEndpoints`, reject `request.Entry is null` before use (in `UpdateTimeEntryRequest` binding the property is non-nullable, so test for null explicitly) and reject `Date == default`.
- [ ] **Step 7: Run the full API suite.** Expected: PASS, and the baseline 458 plus the new tests.
- [ ] **Step 8: Client check.** For each form the 400 text is already shown through `ErrorMessages`; confirm in the Task 10 hand test that an overlong value produces a readable Swedish message, and add a mapping if it does not.
- [ ] **Step 9: Commit** `fix: reject overlong and malformed fields with 400`.

### Task 4: File fixes (extension, folder delete, bad PROPFIND, mail key)

**Files:**

- Modify: `Files/FileRules.cs`, `Files/FileEndpoints.cs`, `Files/NextcloudFileStore.cs`, create `Db/Migrations/0008_mail_file_name_binary.sql`
- Test: `FileRulesTests.cs`, `FileTests.cs`, `NextcloudFileStoreTests.cs`, `MigrationTests.cs`, `MailImportTests.cs`

**Interfaces:**

- Modifies: `FileRules.SafeName(string fileName) -> string` keeps the extension when it truncates to 150 characters in total.
- Modifies: `DELETE /api/jobs/{jobId}/files/{folder}/{name}` returns 404 when `name` is a folder in the store.
- Modifies: `NextcloudFileStore.ListAsync` throws `FileStoreException` when the response body is not a DAV multistatus document.

- [ ] **Step 1: Write failing tests.** `SafeName_keeps_extension_when_name_is_too_long` (200-character stem plus `.pdf`, expect length at most 150, ends with `.pdf`); `Delete_of_a_subfolder_name_returns_404_and_keeps_the_folder` (create `Rapporter/Bilder` through the status image path, then DELETE `.../Reports/Bilder`, assert 404 and that listing still shows the images); `List_with_non_xml_answer_throws_FileStoreException` against the fake WebDAV handler already used in `NextcloudFileStoreTests`; `Mail_names_differing_only_by_case_are_stored_separately` (upload `Test.eml` and `test.eml`, assert two rows in `job_mails`; on Linux file stores the names are already distinct).
- [ ] **Step 2: Run them.** Expected: each FAIL on its assertion.
- [ ] **Step 3: Implement.** `SafeName`: truncate the stem, not the whole name. Delete: look the name up with `store.ListAsync(path)` and return 404 for a folder item. `ListAsync`: wrap `XDocument.Parse` and the `href` handling in a catch of `XmlException` and `UriFormatException` that throws `FileStoreException`. Migration `0008`: `ALTER TABLE job_mails MODIFY file_name VARCHAR(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL`; the unique key rebuilds with it.
- [ ] **Step 4: Run the full API suite.** Expected: PASS, including `MigrationTests` on a fresh database and on one migrated from 0007.
- [ ] **Step 5: Commit** `fix: keep file extensions, protect subfolders and treat bad WebDAV answers as unavailable`.

### Task 5: Retry deadlocks on move and approval

**Files:**

- Modify: `Jobs/JobEndpoints.cs` (move), `Offers/OfferEndpoints.cs` (status change), `Db/DuplicateKey.cs` if its name or signature must widen
- Test: `JobTests.cs`, `OfferTests.cs`

**Interfaces:**

- Consumes: `DuplicateKey.RetryAsync<T>(Func<Task<T>>, int attempts = 10)` already retries `MySqlErrorCode.LockDeadlock`.
- Produces: the move transaction and the offer approval run inside that retry; a deadlock victim retries instead of returning 500.

- [ ] **Step 1: Write failing tests.** `Concurrent_moves_in_one_column_never_return_500`: start 8 parallel `POST /jobs/{id}/move` calls for different jobs into the same column; assert every status is 200 or 409. `Concurrent_approvals_of_three_offers_never_return_500`: three drafts for one job, approve all at once; assert exactly one 200 and the rest 409.
- [ ] **Step 2: Run them several times** (`--filter` plus `for i in 1 2 3`). Deadlocks are probabilistic: if neither test fails in 5 runs on the current code, record that in the commit message and keep the tests as regression guards, then add the retry anyway (the code path is the documented InnoDB behavior).
- [ ] **Step 3: Wrap the transaction bodies in `DuplicateKey.RetryAsync`.** The lambda must open its own transaction each attempt. If the name `DuplicateKey` now misleads, rename it `TransientDb` in the same commit.
- [ ] **Step 4: Run the full API suite.** Expected: PASS.
- [ ] **Step 5: Commit** `fix: retry deadlocked moves and approvals`.

### Task 6: Status images: atomic cap and no orphan file

**Files:**

- Modify: `FollowUp/StatusEntryEndpoints.cs`
- Test: `StatusImageTests.cs`

**Interfaces:**

- Modifies: `POST /api/status-entries/{id}/images` reserves its slot before writing the file: insert the `job_status_images` row inside a transaction that first locks the entry row (`SELECT ... FOR UPDATE`), counts, inserts, commits, then writes the file; if the write fails the row is deleted again.

- [ ] **Step 1: Write failing tests.** `Parallel_uploads_never_exceed_ten_images` (12 parallel uploads to an entry with 0 images; afterwards the entry has at most 10 rows and exactly the successful responses were 201). `Failed_file_write_leaves_no_image_row` using `FailingFileStore` (assert 502 and zero rows).
- [ ] **Step 2: Run them.** Expected: FAIL on the count and on the leftover row.
- [ ] **Step 3: Implement the reserve, write, release-on-failure order** described above.
- [ ] **Step 4: Run the full API suite.** Expected: PASS.
- [ ] **Step 5: Commit** `fix: make the status image cap atomic and clean up on failed uploads`.

### Task 7: Client resilience on the Tid and job pages

**Files:**

- Modify: `src/M29.Client/ViewModels/TimeReportViewModel.cs`, `JobEditViewModel.cs`
- Test: `tests/M29.Client.Tests/TimeReportViewModelTests.cs`, `JobEditViewModelTests.cs`

**Interfaces:**

- Modifies: `TimeReportViewModel` reads today through its injected `TimeProvider` on each use of "default date", not once at construction.
- Modifies: a 404 on saving or deleting a row clears `Editing` and reloads the list with a Swedish notice ("Raden finns inte längre.").
- Modifies: `JobEditViewModel` retries the hours load on the next reload after a failed one.

- [ ] **Step 1: Write failing tests.** `Default_date_follows_the_clock_after_midnight` (advance `FakeTimeProvider` one day, call the new-entry command, assert the new date). `Saving_a_row_deleted_elsewhere_leaves_edit_mode_and_reloads` using `FakeApiClient` throwing `ApiException` 404. `Hours_reload_after_a_failed_load`.
- [ ] **Step 2: Run them.** Expected: FAIL on assertions.
- [ ] **Step 3: Implement** the three changes above.
- [ ] **Step 4: Run** `dotnet test tests/M29.Client.Tests`. Expected: PASS.
- [ ] **Step 5: Commit** `fix: keep the time page current and recover from deleted rows`.

### Task 8: Follow-up client polish

**Files:**

- Modify: `FollowUpViewModel.cs`, `Views/FollowUpView.axaml`, `Views/FollowUpView.axaml.cs`, `Api/HttpApiClient.cs` (dispose the offer PDF response)
- Test: `FollowUpViewModelTests.cs`

**Interfaces:**

- Produces: `public bool CanEditExtra(ExtraWorkDto extra)` (true for Admin, or for anyone when `extra.Status == ExtraWorkStatus.Proposed`); `public bool CanAttachImage(StatusEntryDto entry)` (same rule as `CanModify`); the view binds Ändra and Lägg till bild to them.
- Modifies: the report 400 and the 11th-image 400 show their own Swedish messages (`TooManyImagesMessage`, `ReportTooLargeMessage` constants); the save dialog's suggested name uses the name the server returned.

- [ ] **Step 1: Write failing tests.** `Employee_cannot_edit_a_decided_extra_work`, `Employee_cannot_attach_images_to_others_entries`, `Eleventh_image_shows_the_too_many_images_message` (fake throws 400 with the server message), `Report_over_the_size_cap_shows_its_message`.
- [ ] **Step 2: Run them.** Expected: FAIL.
- [ ] **Step 3: Implement, bind in XAML**, and make `GetOfferPdfAsync` dispose its response (`using var response = ...`).
- [ ] **Step 4: Run** `dotnet test tests/M29.Client.Tests`. Expected: PASS.
- [ ] **Step 5: Commit** `fix: hide follow-up actions the user cannot use and show specific messages`.

### Task 9: `dotnet build -warnaserror` passes

**Files:**

- Modify: the seven `Watermark=` lines in `src/M29.Client/Views/*.axaml` (AdminView, BoardView, CustomerListView and others found by `grep -rn Watermark src --include='*.axaml'`), `src/M29.Client.Browser/M29.Client.Browser.csproj`

**Interfaces:**

- Produces: `dotnet build M29ERP.slnx -warnaserror` exits 0.

Two separate causes today: `AVLN5001` for `TextBox.Watermark` (seven places), and an error from the WASM workload targets ("`@(NativeFileReference)` is not empty, but the native references won't be linked") because Skia's native libraries are referenced without `WasmBuildNative`.

- [ ] **Step 1: Run** `dotnet build M29ERP.slnx -warnaserror --no-incremental`. Expected: FAIL with the two causes above (verified on `main`).
- [ ] **Step 2: Replace `Watermark` with `PlaceholderText`** in all seven places.
- [ ] **Step 3: Set `<WasmBuildNative>true</WasmBuildNative>` in `M29.Client.Browser.csproj`** (the Docker web build already installs `wasm-tools`). If that makes the local build or the Docker web build much slower or fails, fall back to `<NoWarn>` for that single code and record why in the commit.
- [ ] **Step 4: Run the build again with `-warnaserror`, then `dotnet test M29ERP.slnx`, then a full `docker compose -f deploy/docker-compose.yml build`.** Expected: all pass. Check the placeholder text still renders in the web client during Task 10.
- [ ] **Step 5: Commit** `chore: use PlaceholderText and build the WASM client with native linking so -warnaserror passes`.

### Task 10: Hand-test pass (desktop and web)

**Files:**

- Create: `docs/stage-6-hand-test.md` (findings, one line each: view, role, what happened, fixed in commit or moved to `TODO.md`)

**Interfaces:**

- Consumes: Tasks 1 to 9 merged on the branch, so the hand test also exercises the fixes.

- [ ] **Step 1: Start the stack.** `docker run --rm -d --name m29-test-db -e MARIADB_ROOT_PASSWORD=<throwaway> -e MARIADB_DATABASE=m29erp -p 33307:3306 mariadb:11`, then run the API with `Files__Root` pointing at a temp folder, a throwaway `Jwt__Key` and `Admin__*` from `deploy/.env` or generated locally (never printed). Also bring up the real compose stack once (`docker compose up --build` with a throwaway `deploy/.env`, `DOMAIN=localhost`) to verify Caddy, the web bundle, the `172.28` network and `/api/health`.
- [ ] **Step 2: Seed through the UI as Admin and a second Employee user:** two customers, three jobs in different columns, an approved offer with a labour row, time entries, ÄTA, a claim, two status entries.
- [ ] **Step 3: Walk this matrix in the web client (built-in browser, key events for text entry) and the desktop client (Debug quick-login via `M29_DEV_EMAIL` and `M29_DEV_PASSWORD`; computer-use for window control if granted).** Per view, record result for Admin and Employee:
  - Login, logout, wrong password message, expired token.
  - Board: drag between columns, drag within a column, drag to an empty column, filter, budget badge colours, concurrent move from two clients.
  - Customers and job form: create, edit, overlong value, conflict message.
  - Offers: rows, totals, send, approve, new version, PDF download; Employee sees no cost columns.
  - Tid: add, edit, delete, over 24 h, future date, day change.
  - Filer: list, upload (png, eml, an oversized file, an empty file), download, delete, link add and remove. The native file picker cannot be driven from the browser pane; where it cannot be, upload through the API with `curl` and verify the list, download and delete in the UI, and say so in the findings.
  - Uppföljning: ÄTA create, approve and see the budget change, claim, status entry with image, report PDF, report download.
  - Admin: users, columns, categories.
- [ ] **Step 4: For each defect:** write the failing test, fix it, commit it with a message naming the view. Anything larger than a small fix goes to `TODO.md` and the findings file.
- [ ] **Step 5: Record what was not verified** in the findings file: Nextcloud over real WebDAV (unless the optional throwaway `nextcloud` container below is used), Firefox and Safari PDF download, Windows desktop. Optional, with the user's go-ahead: run a throwaway `nextcloud:stable` container with SQLite and point `Nextcloud__*` at it to hand-test the Filer and Uppföljning views through real WebDAV; it never touches Inleed.
- [ ] **Step 6: Tear down** the containers and temp folders. Commit `docs: record the stage 6 hand test`.

### Task 11: Wrap-up documentation

**Files:**

- Modify: `docs/design.md` (a "Hårdning (etapp 6)" paragraph: what changed, what was left), `TODO.md` (the left-over minors and any hand-test findings not fixed)

- [ ] **Step 1: Update both files in Swedish, matching the existing style.**
- [ ] **Step 2: Run** `dotnet build M29ERP.slnx -warnaserror` and `dotnet test M29ERP.slnx`. Expected: green, with the test count higher than 458.
- [ ] **Step 3: Commit** `docs: update design and todo after stage 6`.

## Finish

After Task 11: one fresh whole-branch review on the most capable model, fix what it finds with failing tests first, then `superpowers:finishing-a-development-branch`. No push, merge or deploy to the real VPS without the user's explicit consent.
