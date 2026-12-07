# Stage 7: design (theme, responsive layout, accessibility) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Give the Avalonia client a professional slate theme that works in light and dark, a responsive shell and views that work from 360 px phones to wide desktops, and WCAG 2.2 AA accessibility, without changing any feature.

**Architecture:** All colours, sizes and control styles move into two resource files under `src/M29.Client/Theme/`, which `App.axaml` merges after `FluentTheme`. Views use `DynamicResource` and style classes only; no hex values stay in views or converters. Responsive behaviour uses Avalonia container queries on a `shell` container in `MainView` (breakpoint 720 px), plus `DockPanel.Dock` and `MaxWidth` instead of fixed widths. New view-model state (navigation section, job tabs, board header steps, initials, budget fraction, selected narrow column) is built test-first.

**Tech Stack:** Avalonia 12.2 (FluentTheme, compiled bindings, `ContainerQuery`), CommunityToolkit.Mvvm 8.4, xUnit v3, Avalonia.Headless 12.2 (screenshot tool only).

**Spec:** the design direction the user chose on 2026-11-26, recorded in Task 12 of this plan as `docs/design.md` § "Etapp 7: utseende". Product facts are in `docs/PRODUCT.md`.

## Global Constraints

- UI text in Swedish, code in English.
- WASM trim safety: keep the source-generated `ClientJson`, the switch-based `ViewLocator` (any new page-level view must be added there by hand) and `EnableTrimAnalyzer`. The `JobHeader` control in Task 5 is not a page and is not located through `ViewLocator`.
- `dotnet build src/M29.Client.Desktop -warnaserror` passes today and must keep passing.
- All 156 tests in `tests/M29.Client.Tests` keep passing. New view-model logic is test-first; pure XAML is verified visually with the screenshot tool from Task 1.
- WCAG 2.2 AA: text contrast at least 4.5:1 (3:1 for 18.5 px bold or larger, and for icons and focus rings) in light and dark; visible keyboard focus; status never shown by colour alone (always an icon or text too); interactive targets at least 24 × 24 px; every icon-only button has `AutomationProperties.Name` and a tooltip.
- Theme variant follows the system (`RequestedThemeVariant="Default"` stays).
- No brand logo. The mark is the word "M29" set in Inter SemiBold.
- Comments only to explain why. No AI attribution in commits or docs. Commit messages in English, conventional style.
- Never print `M29_DEV_EMAIL`/`M29_DEV_PASSWORD` or anything from `deploy/.env`.

### Design tokens (exact values)

| Key (`M29.` prefix)         | Light                                             | Dark                                              | Use                                   |
| --------------------------- | ------------------------------------------------- | ------------------------------------------------- | ------------------------------------- |
| `Ground`                    | `#FBFCFD`                                         | `#151B22`                                         | page background                       |
| `Card`                      | `#FFFFFF`                                         | `#1F2832`                                         | cards, inputs, panels                 |
| `Rail`                      | `#2E3A46`                                         | `#10151B`                                         | nav rail and bottom bar               |
| `RailSelected`              | `#3D4B59`                                         | `#1F2832`                                         | selected nav item                     |
| `RailText`                  | `#D6DEE6`                                         | `#A9B6C3`                                         | nav text                              |
| `RailTextSelected`          | `#FFFFFF`                                         | `#FFFFFF`                                         | selected nav text and its 3 px marker |
| `Border`                    | `#D5DCE3`                                         | `#2C3844`                                         | hairlines                             |
| `BorderStrong`              | `#C3CDD7`                                         | `#3E4D5C`                                         | input borders                         |
| `Text`                      | `#18212B`                                         | `#E3E9EF`                                         | body                                  |
| `TextMuted`                 | `#5B6B7A`                                         | `#8C9BAA`                                         | numbers, meta                         |
| `Primary`                   | `#2E3A46`                                         | `#C9D4DF`                                         | primary button fill                   |
| `OnPrimary`                 | `#FFFFFF`                                         | `#10151B`                                         | text on primary                       |
| `Warning`                   | `#D99A00`                                         | `#F2C46B`                                         | budget bar fill, stripe               |
| `WarningText`               | `#7A4A00`                                         | `#F2C46B`                                         | warning text                          |
| `Danger`                    | `#C0392B`                                         | `#FF6B5E`                                         | over-budget edge, danger button fill  |
| `DangerText`                | `#9B1C12`                                         | `#FF8F85`                                         | danger text                           |
| `OnDanger`                  | `#FFFFFF`                                         | `#10151B`                                         | text on danger fill                   |
| `SuccessText`               | `#1E6B3A`                                         | `#7BD39A`                                         | approved status                       |
| `Focus`                     | `#2F6FB5`                                         | `#8FB8E8`                                         | focus ring                            |
| `BarTrack`                  | `#E4E9EE`                                         | `#2C3844`                                         | budget bar track                      |
| `BarFill`                   | `#4A6A88`                                         | `#8FA9C2`                                         | budget bar under 80 %                 |
| `Header0`…`Header4`         | `#E4E9EE` `#C3CFDB` `#8A9BAD` `#5E7389` `#2E3A46` | `#2C3844` `#3A4A5A` `#4E6378` `#6F8AA5` `#A9BCCF` | board column header ramp              |
| `HeaderText0`…`HeaderText4` | `#18212B` ×3, `#FFFFFF` ×2                        | `#E3E9EF` ×3, `#10151B` ×2                        | header text                           |

Type: Inter (already loaded through `WithInterFont`). Sizes 12 (caption), 14 (body), 16 (section), 20 (page title), 24 (login). Weights 400 and 600 only. Numbers (job numbers, hours, money, dates) use `FontFeatures="+tnum"`.
Spacing: multiples of 4 (4, 8, 12, 16, 24, 32). Radius: 6 for controls and cards. Control height: 32 (minimum 24 for icon buttons).

## Review Focus

1. **An admin adds, deletes or reorders board columns.** The header ramp must follow position, not names: 1 column gives step 0, 6 columns give 0, 1, 2, 2, 3, 4, and the last column is always step 4. Tested in Task 6.
2. **A job whose responsible user is inactive, deleted or unset.** Inactive users still show initials (load with `activeOnly: false`); an unknown id or null shows the empty "–" circle, never a crash. Tested in Task 6.
3. **The theme changes from light to dark while the app is open.** Every surface follows, because views use `DynamicResource`. Column header brushes come from a converter and refresh on the next board reload; that limit is accepted and noted in a `shortcut:` comment. Checked in Task 12.
4. **A phone narrower than 360 px or a window resized across 720 px while a page is open.** No clipped controls, no horizontal scroll except the wide board. Checked with the screenshot tool at 360, 420, 1024 and 1440 in Task 12.
5. **Keyboard only.** Tab reaches every action including the board card "open" and move buttons, focus is visible on rail, cards and buttons in both themes. Checked by hand in Task 12.

---

## File Structure

- `tools/M29.Screenshots/` (new): headless console app. Logs in against a running API, drives the view models and saves PNGs per view, width and theme.
- `src/M29.Client/Theme/Tokens.axaml` (new): `ResourceDictionary` with `ThemeDictionaries` (Light, Dark) holding the token brushes, plus theme-independent doubles, thicknesses and corner radii.
- `src/M29.Client/Theme/Controls.axaml` (new): `Styles` for buttons (`primary`, `danger`, `ghost`, `icon`), inputs, tabs, focus, text classes (`h1`, `h2`, `caption`, `muted`, `num`), `Border.card`, status chips, budget bar and the hazard stripe.
- `src/M29.Client/Theme/Icons.axaml` (new): `StreamGeometry` resources for nav and status icons.
- `src/M29.Client/App.axaml`: merges the three files.
- `src/M29.Client/Views/DisplayText.cs`: brush converters resolve token keys instead of hex.
- `src/M29.Client/ViewModels/MainViewModel.cs` + `NavItem.cs` (new): nav sections and job tabs.
- `src/M29.Client/Views/JobHeader.axaml(.cs)` (new): job number, title, customer and tab strip, shared by the four job pages.
- `src/M29.Client/ViewModels/BoardViewModel.cs`: header step, initials, budget fraction, narrow column.
- All views under `src/M29.Client/Views/`: restyled and made responsive.
- `src/M29.Client/Assets/m29.ico`, `src/M29.Client.Browser/wwwroot/{index.html,app.css,favicon.ico}`: neutral wordmark branding.
- `tests/M29.Client.Tests/ThemeContrastTests.cs` (new), plus additions to `MainViewModelTests.cs`, `BoardViewModelTests.cs` and `DisplayTextTests.cs`.
- `docs/design.md`, `docs/deploy.md`, `TODO.md`: documentation.

---

### Task 1: Screenshot tool and baseline

**Files:**

- Create: `tools/M29.Screenshots/M29.Screenshots.csproj`, `tools/M29.Screenshots/Program.cs`
- Modify: `M29ERP.sln` (add project), `docs/deploy.md` (§ Testdata: how to run it), `.gitignore` (`screenshots/`)

**Interfaces:**

- Produces: `dotnet run --project tools/M29.Screenshots -- <outDir> [widths]` writes `<NN>-<view>-<width>-<light|dark>.png`. Default widths `360,420,1024,1440`; dark at 420 and 1440. Views in order: login, board, job, offers, follow-up, files, customers, customer-edit, time, admin. Later tasks use this to verify.

- [ ] **Step 1: Create the project**
      `net10.0` exe referencing `src/M29.Client` plus `Avalonia.Headless` and `Avalonia.Skia` 12.2.0. Setup: `AppBuilder.Configure<App>().UseSkia().WithInterFont().UseHeadless(new() { UseHeadlessDrawing = false }).SetupWithoutStarting()`, then `SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext())`. Pump with `Dispatcher.UIThread.RunJobs()` in a sleep loop. Never `await` on the top level (the continuation would wait on an un-pumped dispatcher and hang). Capture with `AvaloniaHeadlessPlatform.ForceRenderTimerTick()` then `window.CaptureRenderedFrame()`. Credentials come from `M29_DEV_EMAIL`/`M29_DEV_PASSWORD`, API from `M29_API_URL` (default `http://localhost/`). Navigate through the view-model commands (`LoginCommand`, `OpenJobCommand` on the card with the highest budget level, `OpenOffersCommand`, and so on). Switch theme with `Application.Current.RequestedThemeVariant`.

- [ ] **Step 2: Run it against the seeded local stack and keep the baseline**
      Run: `dotnet run --project tools/M29.Screenshots -- screenshots/before`
      Expected: 50 PNGs; `02-board-1440-dark.png` shows the dark-mode bug (white text on white cards).

- [ ] **Step 3: Document and commit**
      Add three lines under "Testdata" in `docs/deploy.md` (purpose, command, that it needs the seeded stack and the dev variables).

```bash
git add tools/M29.Screenshots M29ERP.sln docs/deploy.md .gitignore
git commit -m "chore: add a headless screenshot tool for visual checks"
```

### Task 2: Theme tokens, control styles and contrast test

**Files:**

- Create: `src/M29.Client/Theme/Tokens.axaml`, `src/M29.Client/Theme/Controls.axaml`, `tests/M29.Client.Tests/ThemeContrastTests.cs`
- Modify: `src/M29.Client/App.axaml`, `src/M29.Client/Views/DisplayText.cs`, `tests/M29.Client.Tests/DisplayTextTests.cs:33`, `tests/M29.Client.Tests/M29.Client.Tests.csproj` (copy `Tokens.axaml` to output)

**Interfaces:**

- Produces: brush keys `M29.<Token>` from the token table; style classes `Button.primary`, `Button.danger`, `Button.ghost`, `Button.icon`, `TextBlock.h1` (20/600), `TextBlock.h2` (16/600), `TextBlock.caption` (12), `TextBlock.muted`, `TextBlock.num` (`+tnum`), `Border.card`, `Border.chip.warning|danger|success`, `ProgressBar.budget`, `ProgressBar.budget.warning|over`. `DisplayText.BudgetBrushKey(string? level) -> string` returns `"M29.TextMuted"`, `"M29.WarningText"` or `"M29.DangerText"`. `DisplayText.Token(string key) -> IBrush` resolves a key for the current `ActualThemeVariant`.

- [ ] **Step 1: Write the failing contrast test**
      `ThemeContrastTests` parses `Tokens.axaml` as XML (namespace-aware, `x:Key`) for both theme dictionaries and asserts WCAG contrast (relative luminance per WCAG 2.2) for these pairs in Light and Dark:

```csharp
[Theory]
[InlineData("Text", "Ground", 4.5)] [InlineData("Text", "Card", 4.5)]
[InlineData("TextMuted", "Ground", 4.5)] [InlineData("TextMuted", "Card", 4.5)]
[InlineData("RailText", "Rail", 4.5)] [InlineData("RailTextSelected", "RailSelected", 4.5)]
[InlineData("OnPrimary", "Primary", 4.5)] [InlineData("OnDanger", "Danger", 4.5)]
[InlineData("WarningText", "Card", 4.5)] [InlineData("DangerText", "Card", 4.5)] [InlineData("SuccessText", "Card", 4.5)]
[InlineData("HeaderText0", "Header0", 4.5)] /* …through 4 */
[InlineData("Focus", "Card", 3.0)] [InlineData("Warning", "Card", 3.0)] [InlineData("Danger", "Card", 3.0)] [InlineData("BorderStrong", "Card", 1.5)]
public void Token_pair_meets_contrast(string fg, string bg, double min) { /* for each variant: Assert.True(ratio >= min, $"{variant} {fg} on {bg}: {ratio:0.00}") */ }
```

Change the `DisplayTextTests` line 33 expectation to `BudgetBrushKey`: `["M29.TextMuted", "M29.TextMuted", "M29.WarningText", "M29.DangerText"]`.

- [ ] **Step 2: Run to verify they fail**
      Run: `dotnet test tests/M29.Client.Tests --filter "ThemeContrastTests|DisplayTextTests"`
      Expected: FAIL (file not found, `BudgetBrushKey` missing).

- [ ] **Step 3: Implement**
      `Tokens.axaml` with the exact token table. Also map Fluent's own keys inside each theme dictionary so stock controls follow: `SystemAccentColor` = Focus, `SystemControlFocusVisualPrimaryBrush` = Focus. `Controls.axaml`: buttons 32 px high, radius 6, padding 12,6; default button = `Card` fill with `BorderStrong` border; `primary` and `danger` use their fill/on pairs, with pointer-over and pressed states 8 % darker in light and 8 % lighter in dark; `icon` 32 × 32 (24 minimum), transparent; focus: 2 px `M29.Focus` ring via `FocusAdorner` with 2 px offset on Button, TextBox, ComboBox, ListBoxItem, TabItem. `TabItem` headers 14/600 (down from Fluent's 20+). `Window` and `UserControl` background `M29.Ground`, foreground `M29.Text`. Budget bar: `ProgressBar.budget` height 4, track `BarTrack`, fill `BarFill`, `warning` → `Warning`, `over` → `Danger`. Hazard stripe brush `M29.WarningStripe`: `LinearGradientBrush` with `SpreadMethod="Repeat"`, start `0%,0%` end `10px,10px` absolute, hard stops `Warning` 0–0.5, `Primary`(light)/`Rail`(dark) 0.5–1. In `DisplayText` replace `BudgetColor` with `BudgetBrushKey`, and make `BudgetBrushConverter` return `Token(BudgetBrushKey(level))`. `App.axaml` merges `Tokens.axaml` as `Application.Resources` and `Controls.axaml` after `<FluentTheme />`.

- [ ] **Step 4: Run tests to verify they pass, adjust any token that fails by darkening/lightening it, and record the new value in the token table**
      Run: `dotnet test tests/M29.Client.Tests`
      Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add src/M29.Client/Theme src/M29.Client/App.axaml src/M29.Client/Views/DisplayText.cs tests/M29.Client.Tests
git commit -m "feat: add slate theme tokens and control styles for light and dark"
```

### Task 3: Icons and neutral branding

**Files:**

- Create: `src/M29.Client/Theme/Icons.axaml`, `src/M29.Client/Assets/m29.ico`, `src/M29.Client/Assets/m29.png`
- Modify: `src/M29.Client/App.axaml` (merge icons), `src/M29.Client/Views/MainWindow.axaml` (`Icon="/Assets/m29.ico"`), `src/M29.Client.Browser/wwwroot/index.html`, `src/M29.Client.Browser/wwwroot/app.css`, `src/M29.Client.Browser/wwwroot/favicon.ico`, `THIRD-PARTY-NOTICES.md` (new, root)
- Delete: `src/M29.Client/Assets/avalonia-logo.ico`

**Interfaces:**

- Produces: `StreamGeometry` keys `Icon.Board`, `Icon.Customers`, `Icon.Time`, `Icon.Admin`, `Icon.Logout`, `Icon.Search`, `Icon.Add`, `Icon.ArrowLeft`, `Icon.ArrowRight`, `Icon.ChevronLeft`, `Icon.ChevronRight`, `Icon.Warning`, `Icon.Overdue`, `Icon.Over`, `Icon.Delete`, `Icon.Download`, `Icon.Upload`, `Icon.Back`. Used with `PathIcon Data="{StaticResource Icon.X}"`.

- [ ] **Step 1: Copy the geometries**
      From Fluent UI System Icons, 20 px regular style (https://github.com/microsoft/fluentui-system-icons). Confirm the repository's LICENSE is MIT before copying and record it in `THIRD-PARTY-NOTICES.md`. If it is not MIT, stop and ask.
- [ ] **Step 2: Make the wordmark assets**
      Make a 256 px square `Primary`-coloured tile with "M29" in white Inter SemiBold using `magick`, export `m29.png`, and make `m29.ico` and `favicon.ico` (16, 32, 48, 256).
- [ ] **Step 3: Update the web host**
      `index.html` gets title `M29 Projektverktyg` and `lang="sv"`. Replace the "Powered by Avalonia" splash with a centred "M29" wordmark in Inter-like system sans. `app.css` splash colours are `Ground`/`Text` for light and dark via `prefers-color-scheme`, with no external links.
- [ ] **Step 4: Verify**
      Run: `dotnet build src/M29.Client.Desktop -warnaserror`
      Expected: success.
- [ ] **Step 5: Commit**

```bash
git add -A src/M29.Client/Theme/Icons.axaml src/M29.Client/Assets src/M29.Client/App.axaml src/M29.Client/Views/MainWindow.axaml src/M29.Client.Browser/wwwroot THIRD-PARTY-NOTICES.md
git commit -m "feat: add nav and status icons and a neutral M29 wordmark"
```

### Task 4: Shell navigation (rail on wide, bottom bar on narrow)

**Files:**

- Create: `src/M29.Client/ViewModels/NavItem.cs`
- Modify: `src/M29.Client/ViewModels/MainViewModel.cs`, `src/M29.Client/Views/MainView.axaml`, `tests/M29.Client.Tests/MainViewModelTests.cs`

**Interfaces:**

- Produces: `public enum NavSection { Board, Customers, Time, Admin }`; `public sealed record NavItem(NavSection Section, string Label, string IconKey)`; on `MainViewModel`: `IReadOnlyList<NavItem> NavItems` (Admin item only when `IsAdmin`; labels "Tavla", "Kunder", "Tid", "Admin"), `[ObservableProperty] NavItem? SelectedNav` (setting it calls the matching `Show*` command), `string PageTitle`. The existing `Show*` commands set `SelectedNav` to their item without re-navigating. Job and sub-pages keep the section they were opened from.

- [ ] **Step 1: Write failing tests** in `MainViewModelTests`:
  - `Nav_items_hide_admin_for_employee` → labels `["Tavla","Kunder","Tid"]`.
  - `Nav_items_include_admin_for_admin` → 4 items.
  - `Selecting_customers_nav_shows_customer_list` → `CurrentPage is CustomerListViewModel`.
  - `Login_selects_board_nav` → `SelectedNav.Section == NavSection.Board`.
  - `Opening_job_from_customers_keeps_customers_selected`.
  - `Logout_clears_selected_nav` → `null`.
- [ ] **Step 2: Run** `dotnet test tests/M29.Client.Tests --filter MainViewModelTests`. Expected: FAIL (`NavItems` missing).
- [ ] **Step 3: Implement** the members above. Guard against re-entry when a `Show*` command sets `SelectedNav`.
- [ ] **Step 4: Run tests.** Expected: PASS.
- [ ] **Step 5: Rebuild `MainView.axaml`**
  - Root `Grid` named `Shell`, `Container.Name="shell"`, `Container.Sizing="Width"`.
  - Wide layout: a 200 px `Rail` column with the "M29" wordmark (16/600, `RailTextSelected`), a `ListBox` of `NavItems` (`PathIcon` plus label, selected item gets `RailSelected` background and a 3 px left marker), and at the bottom the user's name (`caption`) plus a ghost "Logga ut" button with `Icon.Logout`.
  - Narrow layout (`ContainerQuery Name="shell" Query="max-width:719"`): hide the rail. Show a 56 px top bar with `PageTitle` (`h2`) and a user button opening a `Flyout` (name, "Logga ut"). Show a bottom bar `ListBox` with the same items in a horizontal `UniformGrid`, icon over 12 px label, 56 px high.
  - The whole shell is hidden while `CurrentUser` is null, so login stays full screen.
  - Set `AutomationProperties.Name="Huvudmeny"` on both lists.
- [ ] **Step 6: Verify visually**
      Run: `dotnet run --project tools/M29.Screenshots -- screenshots/task4`
      Expected:
  - Board at 1440 shows the rail with "Tavla" selected.
  - At 420 the bottom bar shows and nothing overlaps.
  - In dark mode the rail is `#10151B`.
- [ ] **Step 7: Commit**

```bash
git add src/M29.Client/ViewModels/NavItem.cs src/M29.Client/ViewModels/MainViewModel.cs src/M29.Client/Views/MainView.axaml tests/M29.Client.Tests/MainViewModelTests.cs
git commit -m "feat: add a nav rail on wide screens and a bottom bar on narrow screens"
```

### Task 5: Job header with tabs

**Files:**

- Create: `src/M29.Client/Views/JobHeader.axaml`, `src/M29.Client/Views/JobHeader.axaml.cs`, `src/M29.Client/ViewModels/JobTab.cs`
- Modify: `src/M29.Client/ViewModels/MainViewModel.cs` (`OpenJobFrom`, `OpenOffers`, `OpenFiles`, `OpenFollowUp`), `JobEditViewModel.cs`, `OffersViewModel.cs`, `FilesViewModel.cs`, `FollowUpViewModel.cs`, `Views/JobEditView.axaml`, `tests/M29.Client.Tests/MainViewModelTests.cs`

**Interfaces:**

- Consumes: `NavSection` from Task 4.
- Produces:
  - `public enum JobTab { Overview, Offers, Files, FollowUp }`.
  - A shared `IJobPage` interface (`JobDto? Job { get; }`, `JobTab Tab { get; }`, `IRelayCommand<JobTab> ShowTabCommand { get; }`) implemented by `JobEditViewModel`, `OffersViewModel`, `FilesViewModel` and `FollowUpViewModel`. `JobEditViewModel.ShowTabCommand` cannot execute for a new job, and `JobEditView` shows `JobHeader` only for an existing job.
  - `MainViewModel` keeps one `_jobOrigin` page, so every job tab's back action returns to where the job was opened (board or customer list). Switching tabs replaces the page and does not stack.
  - `JobHeader` binds to `IJobPage`. It shows the number (`caption num`), title (`h1`), customer (`muted`), and a tab strip of four buttons ("Översikt", "Offerter", "Filer och länkar", "Uppföljning") with the current one marked (2 px `Primary` underline, `AutomationProperties.ItemStatus="Vald"`). It also has a "Tillbaka" ghost button with `Icon.Back`.

- [ ] **Step 1: Write failing tests**
  - `Board_job_offers_files_back_returns_to_board`: open job from board → `ShowTabCommand(Offers)` → `ShowTabCommand(Files)` → `CloseCommand` → `CurrentPage is BoardViewModel`.
  - `Customer_job_followup_back_returns_to_customer_list`.
  - `Overview_tab_from_offers_shows_job_form_for_same_job`: the resulting page is a `JobEditViewModel` with the same job id.
  - `New_job_form_cannot_switch_tabs`: a `JobEditViewModel` for a new job → `ShowTabCommand.CanExecute(JobTab.Offers)` is false.
- [ ] **Step 2: Run.** Expected: FAIL.
- [ ] **Step 3: Implement.** Route all job-tab navigation through one `MainViewModel.ShowJobTab(JobDto job, JobTab tab)` that builds the page with `back: () => CurrentPage = _jobOrigin`. Remove the three tab buttons from the bottom of `JobEditView`.
- [ ] **Step 4: Run tests.** Expected: PASS.
- [ ] **Step 5: Restyle `JobEditView`.**
  - `JobHeader` on top for existing jobs, and `h1` "Nytt uppdrag" for new ones.
  - Form in a `Border.card` with `MaxWidth=640`, and the time list in a second card.
  - Wide (≥ 1024 px, via a `ContainerQuery` on a `job` container): the two cards sit side by side with `DockPanel.Dock="Right"` and the time card 360 px wide.
  - Narrow: the cards stack.
  - Hours line: `ProgressBar.budget` plus text with an icon.
  - "Spara" is `primary` and "Avbryt" the default.
- [ ] **Step 6: Verify**
      Run: `dotnet run --project tools/M29.Screenshots -- screenshots/task5`
      Expected: `03-job` shows the header with tabs at every width; at 360 the tab strip scrolls horizontally instead of clipping.
- [ ] **Step 7: Commit**

```bash
git add src/M29.Client tests/M29.Client.Tests/MainViewModelTests.cs
git commit -m "feat: give job pages a shared header with tabs"
```

### Task 6: Board view-model state

**Files:**

- Modify: `src/M29.Client/ViewModels/BoardViewModel.cs`, `tests/M29.Client.Tests/BoardViewModelTests.cs`, `tests/M29.Client.Tests/FakeApiClient.cs` (users list, if missing)

**Interfaces:**

- Produces:
  - `BoardColumnViewModel.HeaderStep` (int 0–4) and a static `BoardViewModel.HeaderStep(int index, int count) -> int`, computed as `count <= 1 ? 0 : (int)Math.Round(index * 4.0 / (count - 1), MidpointRounding.AwayFromZero)`.
  - On `JobCardViewModel`:
    - `ResponsibleName` (string?).
    - `ResponsibleInitials` (string, "–" when there is no responsible person).
    - `HasResponsible` (bool).
    - `BudgetPercent` (double?, reported/budget × 100, capped at 100, null without a budget).
    - `IsWarning` (`Level == Warning`).
    - `IsOver` (`Level == Over`).
    - `ResponsibleLabel` ("Ansvarig: {name}" or "Ingen ansvarig").
  - On `BoardViewModel`: `[ObservableProperty] BoardColumnViewModel? NarrowColumn`. It is kept by column id across reloads and defaults to the first column.
  - A static `Initials(string name) -> string`: the first letter of the first and last words, upper-cased with `CultureInfo("sv-SE")`. A single word gives one letter.

- [ ] **Step 1: Write failing tests**
  - `HeaderStep_spreads_columns_over_five_steps`: count 1 → `[0]`; count 2 → `[0,4]`; count 6 → `[0,1,2,2,3,4]`.
  - `Initials_take_first_and_last_word`: "Sara Lindqvist" → "SL"; "Erik Åström" → "EÅ"; "Jonas" → "J"; "anna maria öberg" → "AÖ".
  - `Card_shows_initials_of_inactive_responsible`: the user is inactive in the fake and the card still shows "SL". Assert the fake was called with `activeOnly: false`.
  - `Card_without_or_with_unknown_responsible_shows_dash`: covers both `null` and id 999.
  - `BudgetPercent_caps_at_100_and_is_null_without_budget`: 27/24 → 100; 12/60 → 20; no budget → null.
  - `NarrowColumn_survives_reload_by_id`: select column 20, reload, still column 20. Default is the first column.
- [ ] **Step 2: Run** `dotnet test tests/M29.Client.Tests --filter BoardViewModelTests`. Expected: FAIL.
- [ ] **Step 3: Implement.** Load users in `LoadAsync` with `_api.GetUsersAsync(false)`, alongside columns, jobs and hours, and pass the id→name map into `Rebuild`.
- [ ] **Step 4: Run all client tests.** Expected: PASS.
- [ ] **Step 5: Commit**

```bash
git add src/M29.Client/ViewModels/BoardViewModel.cs tests/M29.Client.Tests
git commit -m "feat: add header steps, initials and budget percent to board cards"
```

### Task 7: Board view

**Files:**

- Modify: `src/M29.Client/Views/BoardView.axaml`, `src/M29.Client/Views/BoardView.axaml.cs` (only if drag-and-drop needs new element names), `src/M29.Client/Views/DisplayText.cs`

**Interfaces:**

- Consumes: Task 6 members; `M29.Header{n}`/`M29.HeaderText{n}`; `M29.WarningStripe`.
- Produces: `DisplayText.HeaderBrushConverter` and `DisplayText.HeaderTextBrushConverter` (int step → `Token($"M29.Header{step}")`). Mark them `shortcut: brush is resolved once per board rebuild, so a live theme switch updates headers on the next reload; bind per-step DynamicResource classes if that ever matters`.

- [ ] **Step 1: Rebuild the toolbar**
      Page title "Tavla" (`h1`, hidden at narrow because the top bar shows it). The search box has `Icon.Search`, `MinWidth=200`, `MaxWidth=320` and stretches at narrow. "Nytt uppdrag" is `primary` with `Icon.Add`. "Ladda om" is `ghost`.
- [ ] **Step 2: Rebuild the columns (wide)**
  - Each column is 272 px wide with no background.
  - The header is a filled block, radius 6,6,0,0, padding 8,6, showing "{Name} · {count}" (14/600) in the header brushes. There is no line above it.
  - Cards hang under the header: `Card` background, 1 px `Border`, no top border on the first card, 4 px between cards, last card radius 0,0,6,6.
- [ ] **Step 3: Rebuild the cards**
  - Grid `5,*`. The left edge is transparent normally, `M29.WarningStripe` when `IsWarning`, and `M29.Danger` when `IsOver`.
  - Content, top to bottom:
    - A top row with the number (`caption num muted`) and a 24 px initials circle on the right (`Card` fill, `BorderStrong` border, 10/600 text, dashed border and "–" when there is no responsible person, `ToolTip.Tip` and `AutomationProperties.Name` = `ResponsibleLabel`).
    - The title, as a link-style `Button` (`ghost`, left-aligned, 14/600) that runs `OpenJobCommand`. It replaces the "Öppna" button and is the keyboard target for opening.
    - The customer name.
    - The delivery date (`caption num`).
    - `ProgressBar.budget` when `BudgetPercent` is not null, with the `warning`/`over` classes.
    - The hours text with `Icon.Warning`/`Icon.Over` and the level text colour.
    - "Försenad" with `Icon.Overdue` in `DangerText`.
    - Bottom-right ← → as `Button.icon` with names and tooltips as today.
  - Drag-and-drop keeps working from the card body.
- [ ] **Step 4: Add the narrow layout**
  - `ContainerQuery` on a `board` container, max-width 719.
  - Hide the horizontal column list.
  - Show a `ComboBox` bound to `Columns`/`NarrowColumn`. Its items read "{Name} · {count}", and the box itself is styled with the column's header brush.
  - Below it, the selected column's cards stack full width with the same card template, defined once as a `DataTemplate` resource.
- [ ] **Step 5: Verify**
      Run: `dotnet run --project tools/M29.Screenshots -- screenshots/task7`
      Expected:
  - The 1440 light and dark shots match the approved mock: the header ramp gets darker to the right, the stripe is on 1002-2611-02, the red edge is on 1001-2611-02, and initials sit on the cards.
  - At 420 the board shows one column with the picker.
- [ ] **Step 6: Run the tests and the warnings build.** Run `dotnet test tests/M29.Client.Tests` and `dotnet build src/M29.Client.Desktop -warnaserror`. Expected: both pass.
- [ ] **Step 7: Commit**

```bash
git add src/M29.Client/Views/BoardView.axaml src/M29.Client/Views/BoardView.axaml.cs src/M29.Client/Views/DisplayText.cs
git commit -m "feat: restyle the board with ramped column headers, budget bars and initials"
```

### Task 8: Offers view

**Files:**

- Modify: `src/M29.Client/Views/OffersView.axaml`

- [ ] **Step 1: Header and list**
      `JobHeader` on top. The offer list is a 240 px side `Border.card`, docked left at ≥ 720 px and docked top at narrow (`DockPanel.Dock` set by a `ContainerQuery`). Each list item shows "v{n}", a status chip (`chip success|warning|danger` with text, never colour alone) and the total (`num`).
- [ ] **Step 2: Rows**
      Wide: keep the column grid, with right-aligned `num` headers in `caption muted` and no heavy weights. Narrow: the `ItemsControl.ItemTemplate` switches through the container query to a stacked card template. Each card shows description, then kind · quantity × price (+ markup for admins), then amount. Inputs are full width when editable. Cost fields stay hidden for employees in both templates (`ShowCost`).
- [ ] **Step 3: Actions and totals**
  - "Spara" is `primary`, "Ta bort offert" is `danger`, status changes and "Ladda ner PDF" are default buttons with `Icon.Download`.
  - Totals sit in a right-aligned card; "Att betala" is 16/600 `num`.
- [ ] **Step 4: Verify**
      Run: `dotnet run --project tools/M29.Screenshots -- screenshots/task8`
      Expected: `04-offers` at 360 and 420 has no clipped inputs, and at 1440 it looks as before but themed.
- [ ] **Step 5: Commit**

```bash
git add src/M29.Client/Views/OffersView.axaml
git commit -m "feat: make the offers view responsive and rank its actions"
```

### Task 9: Time report, files and follow-up views

**Files:**

- Modify: `src/M29.Client/Views/TimeReportView.axaml`, `src/M29.Client/Views/FilesView.axaml`, `src/M29.Client/Views/FollowUpView.axaml`

Empty-state copy (exact), shown when the bound collection's `Count` is 0:

- Time: "Ingen tid rapporterad den här dagen."
- Files, Bilder: "Inga bilder än. Ladda upp bilder här."
- Files, Mejl: "Inga mejl än. Ladda upp .eml- eller .msg-filer."
- Files, Leverantörsofferter: "Inga leverantörsofferter än."
- Files, Länkar: "Inga länkar än."
- Follow-up, Lägesrapport: "Inga poster än. Skriv den första ovan."
- Follow-up, ÄTA: "Inga ÄTA registrerade."
- Follow-up, Reklamationer: "Inga reklamationer registrerade."

- [ ] **Step 1: Time report**
  - Replace `Width=760` with `MaxWidth=760`.
  - Show the day as `‹ [date] ›` using `Button.icon` with `Icon.ChevronLeft`/`Icon.ChevronRight`, named "Föregående dag"/"Nästa dag".
  - Entries become a card list. Each row shows job number (`num muted`), title, hours (`num`, right-aligned) and activity, with "Ändra" (default) and "Ta bort" (`danger`). At narrow, hours and activity wrap under the title.
  - Show "Summa" as `h2 num`.
  - Put the form in a `card`. Hours and activity sit side by side when wide and stack when narrow (`WrapPanel` with `MinWidth` 140/260). "Spara" is `primary`.
- [ ] **Step 2: Files**
  - Add `JobHeader`.
  - Keep the tabs, styled by the theme.
  - The image preview docks right when wide and below the list when narrow.
  - "Ta bort" is `danger`, "Ladda upp" is `primary`.
  - Add the empty states.
- [ ] **Step 3: Follow-up**
  - Add `JobHeader`.
  - The hours line uses `ProgressBar.budget`, and the overview line uses chips.
  - Entry forms go in a `card` with `MaxWidth=640`.
  - Status entries become cards with date (`num`), author (`muted`), text, image list and actions (`ghost`). "Ta bort" is `danger`.
  - "Skapa PDF av valda poster" is `primary`.
  - Add the empty states.
- [ ] **Step 4: Verify**
      Run: `dotnet run --project tools/M29.Screenshots -- screenshots/task9`
      Expected:
  - `05-followup`, `06-files` and `09-time` at 360, 420, 1440 and in dark mode have nothing clipped.
  - The files tab shows its empty state.
- [ ] **Step 5: Commit**

```bash
git add src/M29.Client/Views/TimeReportView.axaml src/M29.Client/Views/FilesView.axaml src/M29.Client/Views/FollowUpView.axaml
git commit -m "feat: restyle time report, files and follow-up with empty states"
```

### Task 10: Customers, customer form, admin and login

**Files:**

- Modify: `src/M29.Client/Views/CustomerListView.axaml`, `CustomerEditView.axaml`, `AdminView.axaml`, `LoginView.axaml`

- [ ] **Step 1: Customer list**
  - Wide: a 320 px list card on the left and the detail on the right.
  - Narrow: the list docks on top with `MaxHeight=280` and the detail sits under it.
  - List items show the number (`num muted`) and name.
  - Detail shows the name (`h1`), "Redigera kund" (default), "Nytt uppdrag" (`primary`) and a job list card. Job rows use the title as a link button and drop "Öppna".
- [ ] **Step 2: Customer form**
      Replace `Width=480` with `MaxWidth=560` and wrap the fields in a `card`. "Spara" is `primary`.
- [ ] **Step 3: Admin**
  - The users side panel docks right (360) when wide and on top when narrow.
  - User rows show name (600), e-mail (`muted`), and role and active state as chips. "Växla admin"/"Aktivera/inaktivera" are default buttons that wrap under the name at narrow.
  - Category and column tabs: replace `Width=` with `MaxWidth=`.
- [ ] **Step 4: Login**
  - Centre a `card`, `MaxWidth=360`, padding 24.
  - Put the "M29" wordmark (24/600) above "Projektverktyg" (`muted`).
  - Labels sit above the fields. The error has `Icon.Over` and `DangerText`.
  - "Logga in" is `primary` and stretched. The dev login is `ghost`.
  - Outside the card is `Ground`, and the shell is hidden.
- [ ] **Step 5: Verify**
      Run: `dotnet run --project tools/M29.Screenshots -- screenshots/task10`
      Expected: `01-login`, `07-customers`, `08-customer-edit` and `10-admin` look right at every width and in both themes.
- [ ] **Step 6: Commit**

```bash
git add src/M29.Client/Views/CustomerListView.axaml src/M29.Client/Views/CustomerEditView.axaml src/M29.Client/Views/AdminView.axaml src/M29.Client/Views/LoginView.axaml
git commit -m "feat: restyle customers, admin and login and make them responsive"
```

### Task 11: Sweep for leftovers

**Files:**

- Modify: any view still matching the checks below

- [ ] **Step 1: Find hard-coded colours and widths**
      Run: `grep -rnE '#[0-9A-Fa-f]{6}|Foreground="#|Background="#| Width="[0-9]{3,}"' src/M29.Client/Views`
      Expected: no output, except deliberate fixed widths that are named in a `Width` style with a container query fallback. Fix any hits.
- [ ] **Step 2: Check icon-only buttons**
      Run: `grep -rn 'Classes="icon' src/M29.Client/Views | grep -v AutomationProperties.Name`
      Expected: no output.
- [ ] **Step 3: Run the build and tests**
      Run: `dotnet build src/M29.Client.Desktop -warnaserror && dotnet test tests/M29.Client.Tests`
      Expected: success; at least 156 + the new tests pass.
- [ ] **Step 4: Commit** (only if there were fixes)

```bash
git commit -am "style: remove the last hard-coded colours and widths"
```

### Task 12: Docs and whole-app verification

**Files:**

- Modify: `docs/design.md` (new section "Etapp 7: utseende" in Swedish), `TODO.md`

- [ ] **Step 1: Write `docs/design.md` § "Etapp 7: utseende"**
  - The chosen direction: A's layout (rail, stripe for 80 %, red edge for 100 %, budget bar) in D's slate palette, E's column headers as a slate ramp by position, and an initials circle.
  - The token table (link to `Theme/Tokens.axaml` as the source of truth).
  - Type and spacing.
  - The 720 px breakpoint and what changes there.
  - The WCAG 2.2 AA bar.
  - The rule that views never hold hex values.
  - Add "7. **Design:** …" to the "Etapper" list.
- [ ] **Step 2: Update `TODO.md`**
      Add three items:
  - M29's own colours and logo when supplied (swap in `Tokens.axaml`, `Assets/m29.*`, the PDF logo).
  - A manual light/dark toggle if staff ask for one.
  - The admin bootstrap accepts passwords under 8 characters while user creation requires 8 (found while seeding).
- [ ] **Step 3: Take the final screenshots**
      Run: `dotnet run --project tools/M29.Screenshots -- screenshots/after`, then compare each `after` shot with `before`.
      Expected:
  - Every view at 360/420/1024/1440 has no clipping or overlap.
  - Dark mode is readable everywhere.
- [ ] **Step 4: Check the web build**
      Run: `docker compose -f deploy/docker-compose.yml --profile local-db up -d --build web`, then open http://localhost in the browser pane at 1440 and at 375 (mobile preset).
      Expected:
  - The new splash and the login card render, with no console errors.
  - The tab title reads "M29 Projektverktyg".
  - Typing does not work in the pane, so logged-in views are covered by the headless shots.
- [ ] **Step 5: Do the keyboard pass on desktop**
      Run: `dotnet run --project src/M29.Client.Desktop` with the dev variables set.
      Tab through the login, rail, board (title button, ← →), job tabs and the offer form.
      Expected: focus is always visible in both themes, and Enter/Space activates.
- [ ] **Step 6: Run the full suite**
      Run: `dotnet test` (needs Docker) and `dotnet format --verify-no-changes`.
      Expected: all pass, no format changes.
- [ ] **Step 7: Commit**

```bash
git add docs/design.md TODO.md
git commit -m "docs: record the stage 7 design system and follow-ups"
```
