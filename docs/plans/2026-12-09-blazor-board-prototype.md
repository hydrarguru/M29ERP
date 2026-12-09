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
3. Blazor does not render on `INotifyPropertyChanged`. The board component subscribes to `Columns.CollectionChanged` and calls `StateHasChanged`. Card-level properties (`ViewersText`, `DragText`) change without a collection change, so presence text is rendered but does not refresh until the next rebuild. A real port needs a small change-notification bridge.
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
- Localhost hides the real cost of Blazor Server: every click, keystroke in the search box and drag event is a WebSocket round trip, and opening a job costs the API calls plus one round trip. On a 30 ms office link expect roughly the localhost figures plus 30 to 60 ms per interaction. Not measured.
- Native features that depended on canvas workarounds (password manager, text selection, browser find, accessibility, copy and paste) are plain DOM here. The login form needed no overlay.

## Recommendation

Replace the web client with Blazor, but decide Server vs WebAssembly first; the board result says the UI toolkit is the problem, not the view models.

- The view models were reused unchanged, so the investment in `M29.Client` mostly survives. The work that remains is the Razor views (about a third of the AXAML size for the board) and the host glue listed above.
- Blazor Server fits this product: desktop-browser users on an office or home connection, a server that already runs, no 16 MB first load, no AOT build. Costs: every interaction needs a live connection (a dropped connection freezes the page until it reconnects), server memory per open circuit, and the circuit state is lost on a server restart or deploy, which auto-deploy would trigger. The Caddy config needs WebSocket support.
- Blazor WebAssembly removes those costs but brings back a runtime download (about 2 to 3 MB gzip for the .NET runtime plus app, unverified) and a build that is far lighter than Avalonia's but not free. It needs the UI-free project split from point 1 above. Pick it only if offline or high-latency use matters.
- Not decided by this prototype: the other 20 view models (forms, offers, files with upload, PDF download), the desktop client (it would stay on Avalonia only if it is still wanted), and touch support (none, by design).
- Suggested next step if going ahead: port one form-heavy view (job edit) to check data entry and unsaved-changes handling, since the board is the easy case.

## How it was run

Separate Compose project (MariaDB 11.4 and the image from `deploy/Dockerfile.api`) with generated secrets outside the repo, seeded by `tools/M29.DevSeed`, then removed. `deploy/.env` was not used.
