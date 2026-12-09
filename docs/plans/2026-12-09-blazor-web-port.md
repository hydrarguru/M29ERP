# Blazor Server web client port

Goal: replace the Avalonia WASM web client with a Blazor Server client (interactive server render mode) at feature parity, reusing the view models in `src/M29.Client`. Evidence for the choice: [the prototype report](2026-12-09-blazor-board-prototype.md).

Out of scope for this PR: switching production (Docker image, Caddy WebSocket routing, publish workflow, data-protection key volume) and deleting `src/M29.Client.Browser`. Neither `deploy/` nor `src/M29.Client.Browser` is touched. The Avalonia desktop app stays for local testing, so every shared view-model change must keep it and `tests/M29.Client.Tests` working.

## Shape

- New project `src/M29.Web` (Blazor Server, .NET 10), promoted from `tools/M29.BlazorBoardPrototype`, which is deleted in the same commit. Added to `M29ERP.slnx`, so CI builds it. New test project `tests/M29.Web.Tests` for non-Razor logic.
- Navigation stays view-model driven, as in the current web client: one route, and `MainViewModel` keeps owning nav items, section selection, job origin and tabs, the 30 s status polling, busy state and logout on 401. A `PageHost` component maps `MainViewModel.CurrentPage` to a page component, the way `ViewLocator` does for Avalonia. Reason: it reuses the navigation and leave-guard logic and its tests instead of duplicating them in routes. Per-page URLs are a thin layer on top (last step below): `MainViewModel` stays the navigator and the address follows it, and an incoming address maps to a `MainViewModel` navigation through the same leave guard.
- The prototype's routed pages (`/`, `/job/{id}`, `/login`) are replaced by this host; the board, job edit and login components keep their markup.
- Styling: plain CSS, no framework. `wwwroot/theme.css` holds the tokens from `src/M29.Client/Theme/Tokens.axaml` as CSS custom properties (light default, `[data-theme=dark]`, and `prefers-color-scheme` when the choice is System). Controls follow `Controls.axaml`. A test parses both files and fails if a token differs, so the two clients cannot drift. Icons from `Icons.axaml` become one `Icon` component with inline SVG paths.
- Narrow layout (phones, read-only look-ups): container-query CSS equivalent to the Avalonia ones: board shows one column at a time behind a column picker, nav collapses to a toggle, tables become stacked rows.
- Bridge: `ObservingComponent.Watch` from the prototype, unchanged, is the base for every page.

## Views and order

Each step is one commit or a small group, followed by `dotnet build M29ERP.slnx -c Release`, `dotnet test`, a push, and a headless-Chrome check against a throwaway stack.

1. Project promotion and shell: `src/M29.Web`, slnx, CI; Login (real form, so password managers work and the HTML overlay is not needed); Main shell (nav rail with role-based items, collapse toggle, theme toggle, busy bar, status badge with the Nextcloud/database tooltip, logout); session, theme and reconnect pieces below; Board with job card (from the prototype, plus narrow column picker, "Nytt uppdrag", reload).
2. JobEdit with JobHeader (tabs, hours box, guard), including create-new-job.
3. CustomerList and CustomerEdit; Archive (archived jobs and customers).
4. Files (upload, download, delete confirm, image preview, links) and Nextcloud browser.
5. Offers with the offer editor and PDF download; SupplierQuotes.
6. FollowUp (status reports, claims, extra work, status images, PDF).
7. TimeReport.
8. Admin (users, categories, activities, columns incl. reorder, settings, logo upload).
9. Per-page URLs: `/`, `/customers`, `/archive`, `/time`, `/nextcloud`, `/admin` and `/job/{number}/{overview|offers|files|followup}`. A page change updates the address (push); Back, Forward, bookmarks, pasted links and refresh map to `MainViewModel.GoToSectionAsync` / `GoToJobAsync`, which ask the unsaved guard first. When the user cancels, the navigation is prevented and the address stays. An unknown or removed job opens the board with a notice. No URLs for filters, scroll or dialogs; customer edit and new job keep the address of the page they came from.
10. Report update, sweep for parity against the AXAML list, remaining tests.

## Cross-cutting pieces

**Session that survives a refresh.** The token must live in the browser, but `ISessionStore` is synchronous and Blazor storage is async. Decision: keep the interface and prime it. `PrimedSessionStore` is an in-memory `ISessionStore` that the host fills from `ProtectedLocalStorage` once, before it builds the API client and `MainViewModel`; `Save` and `Clear` update memory at once and write through to protected storage. No interface change, no async ripple into `HttpApiClient.RestoreSession` or the `MainViewModel` constructor. Protected storage encrypts with ASP.NET data protection, so the key ring must persist across restarts or every deploy logs users out; this PR makes the key directory configurable (`DataProtection:KeysPath`), and mounting a volume for it belongs to the deploy PR. The token is no more exposed than the current `localStorage` value. Unit-tested: prime, save writes through, clear, corrupt value.

**Theme.** `ThemeService` and `IThemeStore` are reused. Store: another primed store over the same protected-storage mechanism, but without encryption needs, so plain `localStorage` through JS interop. The `apply` callback sets `data-theme` on `<html>` (light, dark, or removed for System). A tiny inline script in the document head applies the saved choice before first paint to avoid a flash. `systemIsDark` is read once through `matchMedia`. Unit-tested: variant mapping and stored-value priming.

**Unsaved guard as `Task<bool>`.** The one view-model change planned. `IUnsavedGuard.ConfirmLeave(Action proceed, Action? cancelled)` becomes `Task<bool> ConfirmLeaveAsync()`; `MainViewModel.Leave` awaits it. `OffersViewModel` keeps its in-view prompt and completes a `TaskCompletionSource` from the prompt's buttons. Avalonia behaviour is the same, so its tests are updated, not dropped. In Blazor the job edit guard (from the prototype's `GuardedJobEditViewModel`) moves into `JobEditViewModel` itself, so both clients get a job-edit guard; today only offers has one. The browser's `beforeunload` is a `NavigationLock` with `ConfirmExternalNavigation` bound to the current page's `HasUnsavedChanges`. Page switching inside the shell goes through `ConfirmLeaveAsync`, and the page component shows the prompt (the existing in-view prompt pattern, not `window.confirm`). Unit-tested in the client tests (dirty tracking, revert, save clears) and in the web tests (shell asks before leaving).

**File upload and download.** Upload: `InputFile` with `OpenReadStream(FileFolder.MaxBytes)`, read through a small `BrowserFiles` helper into a `byte[]` and handed to the view model's existing `UploadAsync`; the helper enforces the size limit, so the limit and the read-failure message are unit-testable. Streams are chunked over the circuit; to be checked with a file at the limit. Download (files, offer PDF, status report PDF, logo, exports): the view model's `byte[]` goes to the browser as a `DotNetStreamReference`, and a 10-line JS function makes a blob and clicks an anchor. Image previews use a blob URL created the same way, because `<img src>` cannot send the bearer token. Links (`JobLinkDto`) are plain anchors with `target="_blank" rel="noopener"`.

**Reconnect UI.** Replace the default Blazor reconnect dialog with a Swedish overlay using the `components-reconnect-state-changed` event: "Anslutningen bröts, försöker igen…" while retrying, and a "Ladda om" button when the circuit is lost (server restart or deploy). After a reload the session is restored from storage, so users land back on the board; unsaved form input is lost, and the overlay text says so when it fails. Not covered by this PR: server memory limits and circuit retention tuning for many users.

**Other host pieces.** `BusyTracker` goes in the per-circuit `HttpClient` handler chain and feeds `MainViewModel.ShowBusy`. `IBoardLive` comes from `IApiClient.CreateBoardLive()`, as in the prototype; the job page announces the viewed job with `ViewAsync`, which the prototype did not. The API client, session store, theme and `MainViewModel` are scoped per circuit. `AppVersion` shows in the login view and shell as today.

## View-model changes (as made)

1. `IUnsavedGuard.ConfirmLeave(Action, Action?)` became `Task<bool> ConfirmLeaveAsync()`, so the shell and the URL layer can await the answer. An extension method keeps the callback form for `MainViewModel` and the existing tests. `OffersViewModel` completes a `TaskCompletionSource` from its existing prompt.
2. `JobEditViewModel` implements `IUnsavedGuard`: dirty tracking over the form fields, `HasLeavePrompt`, `LeaveAnywayCommand`, `StayCommand`. Avalonia's `JobEditView` got the matching prompt card. Before this only offers had a guard.
3. `MainViewModel.Shutdown()` unsubscribes and stops polling and live updates when a circuit ends (an Avalonia app never needed it).
4. `MainViewModel.GoToSectionAsync` and `GoToJobAsync` (guarded, awaitable navigation for the URL layer), with `ShowJobTab` split into a guarded and an unguarded part. `BoardViewModel.NoticeOnLoad` carries the "job not found" notice across the first load.
5. `CustomerListViewModel.ApplySearch` clears `SelectedCustomer` when it leaves the list; the stale selection showed after deleting a customer in the browser.
6. `Icons.axaml` ArrowRight path fixed (it drew a dash in both clients).
7. `ThemeService` still imports `Avalonia.Styling.ThemeVariant`; the web project keeps referencing `M29.Client` and `DisplayText` from `M29.Client.Views`. Splitting a UI-free project is a later cleanup, not done here.

## Tests

- Keep `tests/M29.Client.Tests` green.
- `tests/M29.Web.Tests` (new): `ObservingComponent` bridge (property change, collection change, dedupe, no render after dispose), `PrimedSessionStore`, theme store and apply mapping, `BrowserFiles` limit and failure handling, theme token drift against `Tokens.axaml`.
- Component tests (bUnit) only for a page that has logic of its own, expected for the board drop handling (same column does nothing, other column moves to the end) and the shell leave flow. Plain markup pages get no component tests; they are checked in headless Chrome.

## Decisions that may need the user

- Settled with the user: browser download replaces the Avalonia save-file dialog (no folder choice); per-page URLs are included, as the last step.
- Open for the deploy PR: the data-protection key volume (otherwise each deploy logs everyone out), WebSocket support in Caddy, and deleting `src/M29.Client.Browser`.
