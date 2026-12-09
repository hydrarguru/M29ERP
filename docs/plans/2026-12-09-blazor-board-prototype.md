# Blazor board prototype

Throwaway test of replacing the Avalonia WASM web client with Blazor, on one view (the job board). Code: `tools/M29.BlazorBoardPrototype`. Not part of `M29ERP.slnx`.

## What was built

- Blazor Server (.NET 10, interactive server render mode, no prerender). Chosen because it needs no WASM build, no AOT and no download of a runtime, and the prototype only had to answer "how good is the board in Blazor". The trade-offs are in the recommendation.
- Pages: login (`/login`, through `LoginViewModel` and `/api/auth/login`), board (`/`), job stub (`/job/{id}`, number and title, link back).
- Board: columns with counts, cards (number, title, customer, delivery date, hours text and budget bar, warning/over edge and icon, late warning, responsible initials), search box, HTML5 drag and drop (`@ondragstart`, `@ondragenter`, `@ondragover:preventDefault`, `@ondrop`) that calls `BoardViewModel.MoveAsync`, live updates through `IBoardLive`.
- Checked by script against a throwaway stack: login, 9 seeded cards in 6 columns, search filtering (a non-matching term hides all cards), a drop moving a card from column 1 to column 2, open job and back. Drag and drop was driven with synthetic `DragEvent`s, not a real mouse drag.

## View model changes

None. `BoardViewModel`, `LoginViewModel`, `HttpApiClient`, `ErrorMessages`, `BudgetText` and `M29.Contracts` are used as they are. What the host had to do around them:

1. The project references `M29.Client`, so the Avalonia packages are restored and copied to the server output (14 files). Harmless on a server. For a WASM Blazor client the view models and `Api/` would have to move to a UI-free project, otherwise the Avalonia assemblies are in the trim graph.
2. `HttpApiClient` keeps the bearer token on its `HttpClient`, so it is registered as one instance per circuit (`AddScoped`). `Session` holds the logged-in user.
3. Blazor does not render on `INotifyPropertyChanged`. The first version only hooked `Columns.CollectionChanged`, which missed card-level changes (`ViewersText`, `DragText`). Fixed by the bridge described in the job-edit section below.
4. `ISessionStore` is synchronous. Browser storage in Blazor is async, so the prototype keeps the session in circuit memory and a page refresh logs out. A real port needs a cookie or `ProtectedSessionStorage` and a changed interface.
5. Not verified: that live updates arrive from the API hub while the board is open (the hub connection is created and started, no second client was used to trigger a change).
6. Drop position is always the end of the target column. The Avalonia view computes the position from the pointer.

## Comparison

Seed data is 9 jobs. Chrome headless over CDP (puppeteer-core), Release publish, localhost (round-trip about 0 ms), cache disabled.

| | Avalonia board (AOT) | Blazor Server prototype |
|---|---|---|
| Board view source | `BoardView.axaml` 282 + `BoardView.axaml.cs` 152 = 434 lines | `Board.razor` 104 lines + `app.css` 28 lines = 132 |
| First load | 16.4 MB gzip (AOT), 5.5 min CI build | 53 KB over the wire, 6 requests, login form ready in about 1 s |
| Blocked main thread, open job | about 74 ms (AOT), 244 ms (interpreter) | 4.4 to 6.9 ms total task time, no long task (5 runs) |
| Blocked main thread, back | about 70 ms (AOT), 290 ms (interpreter) | 7.5 to 9.5 ms total task time, no long task (5 runs) |
| Click to new page visible | not measured here | open 17 to 29 ms, back 30 to 42 ms (includes the API calls) |
| Login to board visible | not measured here | 231 ms |

Notes on the numbers:

- The Avalonia lines are the whole view including drag ghost, narrow-screen picker and styles. The Blazor board has no narrow layout and no drag ghost, so the gap overstates the saving. Theme tokens for the Blazor page are the 28-line `app.css`, a fraction of what Avalonia's `Tokens.axaml` and `Controls.axaml` hold.
- The Avalonia baselines come from the task description, not re-measured, on possibly different data. The Blazor numbers are CDP `TaskDuration` deltas plus a `longtask` observer; the observer saw nothing (under 50 ms).
- Localhost hides the real cost of Blazor Server: every click, keystroke in the search box and drag event is a WebSocket round trip, and opening a job costs the API calls plus one round trip. Measured under added latency in the next section.
- Native features that depended on canvas workarounds (password manager, text selection, browser find, accessibility, copy and paste) are plain DOM here. The login form needed no overlay.

## Job edit page (second step)

`/job/{id}` is now the job edit page, Overview tab: customer, title, description, category, responsible, start and delivery dates, Save, Cancel, Archive, Restore, Delete (two-step, with the Nextcloud folder checkbox) and the hours box with time entries. The other tabs are stubs. Code: `Components/Pages/Job.razor`.

**Size.** `Job.razor` is 146 lines plus about 13 lines of CSS, against `JobEditView.axaml` 146 + `JobEditView.axaml.cs` 16 + `JobHeader.axaml` 57 + `JobHeader.axaml.cs` 19 = 238 lines. The saving is smaller than on the board (about 33%) because forms are mostly the same number of fields in either markup. Both leave out the offers/files/follow-up tabs.

**View model changes: none to `JobEditViewModel`.** It is used through a 41-line subclass, `GuardedJobEditViewModel`, because of the guard (below). Everything else, including validation (`Leveransdatum kan inte vara före startdatum.`), `CanSave`, version handling and the delete confirmation, comes from the view model unchanged. Needed on the Blazor side:

- Selects work on `Id` and look the object up in the option list (a 3-line `Pick` helper), because HTML selects carry strings, not objects.
- `@bind:event="oninput"` on text fields so the view model sees each keystroke and `Save` enables as it does in Avalonia. `DateTime?` binds to `<input type="date">` directly.
- `ICommand.CanExecute` is read at render time for `disabled`. `CanExecuteChanged` is not observed; it works because the property changes that affect it re-render the page anyway.

**Change-notification bridge.** `ObservingComponent` (27 lines) is a base class with one method, `Watch(x)`. It subscribes once per object (tracked in a `ConditionalWeakTable`) to `INotifyPropertyChanged` and `INotifyCollectionChanged` and calls `InvokeAsync(StateHasChanged)`. Markup calls it where it reads an object: `@foreach (var card in Watch(column.Cards))`, `@Watch(card).IsBeingMoved`. Objects created by a view-model rebuild are subscribed when first rendered, so nothing has to know about them up front, and no unsubscribing is needed because the view models are owned by the component and die with it (a `_disposed` flag stops late events). It replaced the board's own `CollectionChanged` handler, and both pages use it. Limit: it re-renders the whole component on any change; fine at this size.

**Unsaved-changes guard.** The Avalonia `JobEditViewModel` has no unsaved guard today: only `OffersViewModel` implements `IUnsavedGuard`, and the browser's `beforeunload` flag is set only from `UnsavedChanges.Set`, which only the offers view model calls. To exercise the guard, `GuardedJobEditViewModel` adds `IUnsavedGuard` to the job edit view model: it marks the form dirty on any change to a form field after load (also if the change is reverted) and clears it on save. Mapping to Blazor:

- Back link, nav links, browser back and Cancel: `NavigationLock.OnBeforeInternalNavigation` asks with `confirm()` through JS interop and calls `PreventNavigation()` on a no.
- Closing the tab or reloading: the same `NavigationLock` with `ConfirmExternalNavigation` bound to `HasUnsavedChanges`, which makes Blazor register `beforeunload` only while the form is dirty.
- `IUnsavedGuard.ConfirmLeave(Action, Action?)` is callback-style and does not fit `OnBeforeInternalNavigation`, which wants an awaited decision, so the page uses the awaited `confirm` directly and `ConfirmLeave` is only implemented for interface parity. In a port the interface would become `Task<bool> CanLeaveAsync()`. There is no separate `m29HasUnsavedChanges` JS flag or `Program.cs` hook, which makes the Avalonia browser glue unnecessary.

**Verified** (headless Chrome, two to three logged-in sessions against the throwaway stack):

- Form loads with the right customer and title; hours box shows `Tid: 12,00 h av 60,00 h (20 %)` with its time entries; opening the page takes 16 to 25 ms of main-thread time and no long task.
- Empty title disables Save; start after delivery shows the view-model error and stays on the page.
- Dirty form: Back link shows a confirm; dismissing keeps the page, accepting leaves. Navigating away with a dirty form triggers a `beforeunload` dialog and stays when dismissed. A clean form raised no dialog.
- Save returns to the board and the board shows the new title.
- Version conflict: two sessions open the same job, the first saves, the second gets `Uppdraget har ändrats av någon annan. Stäng och öppna det igen.` and stays on the page.
- Delete: first click changes the label to `Radera permanent?` and shows the folder checkbox. Not confirmed through to an actual delete.
- Tab buttons switch to the stub text.
- Live board update through the bridge: one session moved a card and a second session's open board updated its column counts without a reload (this also confirms the SignalR hub connection works from the server-side client).

**Not verified:** actual delete and archive/restore; the card-level presence texts (`ViewersText`, `DragText`) appearing on another user's board (nothing calls `ViewAsync` from the Blazor job page, and the drag text was not asserted); the guard when using the browser's own back button; native date picker typing (the test set the value directly); create-new-job; the offers, files and follow-up tabs; behaviour over a slow network.

## Network latency

Measured in the main session, not in this one. The published Release build of this prototype against the AOT web image (`deploy/Dockerfile.web`), both behind Toxiproxy, which adds latency to every TCP byte in both directions (round trip split half up, half down) and caps download bandwidth. Blazor Server ran on the host with the API on the LAN behind it. Headless Chrome over CDP, cache disabled, 9 seeded jobs, median of 5 runs.

Chrome's own `Network.emulateNetworkConditions` was rejected: at 100 ms it slowed Blazor's first load (216 to 548 ms) but not WebSocket messages (open job stayed 28 ms), so it hides Blazor Server's cost.

"Done" differs per client. Blazor: the new DOM content appears (MutationObserver). AOT canvas: the last network response and the last long task after the action have finished, with no request in flight.

| Blazor Server / AOT | LAN 0 ms | Office, 30 ms RTT, 50 Mbit | Slow, 100 ms RTT, 10 Mbit |
|---|---|---|---|
| First load | 208 ms / 1399 ms | 336 ms / 3306 ms | 935 ms / 11404 ms |
| Open job | 25 / 134 ms | 111 / 280 ms | 339 / 644 ms |
| Back to board | 27 / 139 ms | 94 / 285 ms | 234 / 601 ms |
| Search keystroke | 3 ms / local | 37 ms / local | 112 ms / local |
| Login to board (Blazor only) | 92 ms | 176 ms | 287 ms |
| Download | 54 KB / 16.8 MB | same | same |

- Blazor Server was faster on every profile except search, which costs about one round trip per keystroke: fine at 30 ms, a slight lag at 100 ms.
- AOT's job open waits for several sequential API calls, so latency hurts it more than Blazor's single round trip.
- No HTTPS, and Toxiproxy does not delay TCP connect, so real first loads are a little slower for both.
- Not measured: dropped-connection and reconnect behaviour, and many concurrent circuits.

## Recommendation

Replace the web client with Blazor Server. The full port confirms the board result: the UI toolkit was the problem, not the view models. Switching production and deleting `src/M29.Client.Browser` are the next PR; mount a data-protection key volume and enable WebSockets in Caddy there.

- The view models were reused unchanged, so the investment in `M29.Client` mostly survives. The work that remains is the Razor views (about a third of the AXAML size for the board) and the host glue listed above.
- Blazor Server fits this product: desktop-browser users on an office or home connection, a server that already runs, no 16 MB first load, no AOT build. Costs: every interaction needs a live connection (a dropped connection freezes the page until it reconnects), server memory per open circuit, and the circuit state is lost on a server restart or deploy, which auto-deploy would trigger. The Caddy config needs WebSocket support.
- Blazor WebAssembly removes those costs but brings back a runtime download (about 2 to 3 MB gzip for the .NET runtime plus app, unverified) and a build that is far lighter than Avalonia's but not free. It needs the UI-free project split from point 1 above. Pick it only if offline or high-latency use matters.
- Now decided by the full port: every view model works unchanged apart from the changes in the port plan, including forms, offers, files with upload and PDF download. Still open: whether the desktop client stays on Avalonia, and touch support (none, by design).
- The job edit port did not change the recommendation. Data entry, validation, optimistic concurrency and the unsaved guard all work with the existing view models and about a third less markup; the two seams found (control-to-object mapping in selects, change notification) are solved in under 40 lines. The guard maps cleanly to `NavigationLock`, and is simpler than the Avalonia browser glue. What is still open is the heavier views (offers editor, files, PDF download) and the Server-specific risks that the latency run did not cover: reconnect behaviour after a dropped connection or a deploy, and many concurrent circuits. Latency itself is no longer open: Blazor Server was faster than AOT on first load, job open and back at 0, 30 and 100 ms, and only search lags slightly at 100 ms (one round trip per keystroke, which a debounce would hide).

## Full port (final step)

Every view of the web client is now a Blazor page in `src/M29.Web` on the same view models: login, board, job edit, customers, archive, files, Nextcloud, offers with the editor and supplier quotes, follow-up, time report and admin. Pages are ported to Razor at roughly a third to a half of the AXAML line count; they were checked in headless Chrome against a throwaway stack (CRUD, validation, concurrency messages, uploads up to the 25 MB limit, PDF and file downloads, the unsaved guard from the rail, Back and a reload, narrow layout).

- View-model changes and reasons are listed in [the port plan](2026-12-09-blazor-web-port.md#view-model-changes-as-made). None touches Avalonia-specific code; `tests/M29.Client.Tests` passes.
- Per-page URLs work with `MainViewModel` as the navigator. Back, Forward, a pasted link and a refresh go through the unsaved guard; a cancelled Back keeps the address; an unknown job opens the board with a notice. Route mapping and the guard are unit-tested.
- Reconnect, previously unchecked: stopping the server shows the Swedish overlay while retrying, and after the restart the circuit is rejected and the overlay offers "Ladda om"; the reload lands on the board with the session intact.
- Not covered: many concurrent circuits and server memory per circuit; a slow-network upload run (the 7 MB upload took about 0.3 s on localhost); the Esc key on the offer move dialog (the buttons work); keyboard drag alternatives on the board beyond the existing move buttons.
- Known leftovers: the web project still references `M29.Client` with its Avalonia packages and calls `DisplayText` and `ThemeService`; moving them into a UI-free project is a cleanup for after the switch.

## How it was run

Separate Compose project (MariaDB 11.4 and the image from `deploy/Dockerfile.api`) with generated secrets outside the repo, seeded by `tools/M29.DevSeed`, then removed. `deploy/.env` was not used.
