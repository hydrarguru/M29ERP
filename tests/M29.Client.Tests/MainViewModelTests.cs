using M29.Client.ViewModels;
using M29.Contracts;

namespace M29.Client.Tests;

public class MainViewModelTests
{
    private static async Task<(MainViewModel Main, FakeApiClient Api)> LoggedIn(string role = Roles.Employee)
    {
        var api = new FakeApiClient { Login = _ => Task.FromResult(new LoginResponse("t", new UserDto(1, "anna", "A", role, true))) };
        var main = new MainViewModel(api);
        var login = (LoginViewModel)main.CurrentPage;
        login.Username = "anna";
        login.Password = "pw";
        await login.LoginCommand.ExecuteAsync(null);
        return (main, api);
    }

    [Fact]
    public void Restored_session_skips_login_and_opens_board()
    {
        var api = new FakeApiClient { RestoredUser = new UserDto(1, "anna", "A", Roles.Employee, true) };

        var main = new MainViewModel(api);

        Assert.IsType<BoardViewModel>(main.CurrentPage);
        Assert.Equal("anna", main.CurrentUser!.Username);
    }

    [Fact]
    public void Without_restored_session_starts_on_login()
    {
        var main = new MainViewModel(new FakeApiClient());

        Assert.IsType<LoginViewModel>(main.CurrentPage);
    }

    [Fact]
    public async Task Show_time_opens_time_report()
    {
        var (main, _) = await LoggedIn();

        main.ShowTimeCommand.Execute(null);

        Assert.IsType<TimeReportViewModel>(main.CurrentPage);
    }

    [Fact]
    public async Task Opening_job_from_board_and_cancelling_returns_to_board()
    {
        var (main, _) = await LoggedIn();
        var board = (BoardViewModel)main.CurrentPage;

        board.NewJobCommand.Execute(null);
        var form = Assert.IsType<JobEditViewModel>(main.CurrentPage);
        form.CancelCommand.Execute(null);

        Assert.Same(board, main.CurrentPage);
    }

    private static async Task<JobEditViewModel> OpenBoardJob(MainViewModel main, FakeApiClient api)
    {
        api.Columns.Add(new ColumnDto(10, "Förfrågan", 0));
        api.Jobs.Add(new JobDto(9, "1001-2611-01", 1, "Kund AB", "Jobb", null, null, null, null, null, 10, 0, 1));
        var board = (BoardViewModel)main.CurrentPage;
        await board.LoadAsync();
        board.OpenJobCommand.Execute(board.Columns.SelectMany(c => c.Cards).Single());
        return Assert.IsType<JobEditViewModel>(main.CurrentPage);
    }

    [Fact]
    public async Task Board_job_offers_files_back_returns_to_board()
    {
        var (main, api) = await LoggedIn();
        var board = main.CurrentPage;
        var form = await OpenBoardJob(main, api);

        form.ShowTabCommand.Execute(JobTab.Offers);
        Assert.IsType<OffersViewModel>(main.CurrentPage).ShowTabCommand.Execute(JobTab.Files);
        Assert.IsType<FilesViewModel>(main.CurrentPage).CloseCommand.Execute(null);

        Assert.Same(board, main.CurrentPage);
    }

    [Fact]
    public async Task Customer_job_followup_back_returns_to_customer_list()
    {
        var (main, api) = await LoggedIn();
        var job = new JobDto(9, "1001-2611-01", 1, "Kund AB", "Jobb", null, null, null, null, null, 10, 0, 1);
        api.Jobs.Add(job);
        main.ShowCustomersCommand.Execute(null);
        var list = Assert.IsType<CustomerListViewModel>(main.CurrentPage);

        list.OpenJobCommand.Execute(job);
        Assert.IsType<JobEditViewModel>(main.CurrentPage).ShowTabCommand.Execute(JobTab.FollowUp);
        var followUp = Assert.IsType<FollowUpViewModel>(main.CurrentPage);
        followUp.CloseCommand.Execute(null);

        Assert.Equal(main.IsAdmin, followUp.IsAdmin);
        Assert.Same(list, main.CurrentPage);
    }

    [Fact]
    public async Task Overview_tab_from_offers_shows_job_form_for_same_job()
    {
        var (main, api) = await LoggedIn();
        var form = await OpenBoardJob(main, api);

        form.ShowTabCommand.Execute(JobTab.Offers);
        Assert.IsType<OffersViewModel>(main.CurrentPage).ShowTabCommand.Execute(JobTab.Overview);

        Assert.Equal(9, Assert.IsType<JobEditViewModel>(main.CurrentPage).Job?.Id);
    }

    [Fact]
    public async Task Customers_page_opens_customer_form_and_returns_to_list()
    {
        var (main, _) = await LoggedIn();

        main.ShowCustomersCommand.Execute(null);
        var list = Assert.IsType<CustomerListViewModel>(main.CurrentPage);
        list.NewCustomerCommand.Execute(null);
        var form = Assert.IsType<CustomerEditViewModel>(main.CurrentPage);
        form.CancelCommand.Execute(null);

        Assert.Same(list, main.CurrentPage);
    }

    [Fact]
    public async Task Logout_returns_to_login()
    {
        var (main, api) = await LoggedIn();

        main.LogoutCommand.Execute(null);

        Assert.True(api.LoggedOut);
        Assert.IsType<LoginViewModel>(main.CurrentPage);
        Assert.Null(main.CurrentUser);
    }

    [Fact]
    public async Task Nav_items_hide_admin_for_employee()
    {
        var (main, _) = await LoggedIn();

        Assert.Equal(["Tavla", "Kunder", "Arkiv", "Tid", "Nextcloud"], main.NavItems.Select(i => i.Label));
        Assert.Equal(["Tavla", "Kunder", "Arkiv", "Tid", "Filer"], main.NavItems.Select(i => i.ShortLabel));
    }

    [Fact]
    public async Task Nav_items_include_admin_for_admin()
    {
        var (main, _) = await LoggedIn(Roles.Admin);

        Assert.Equal([NavSection.Board, NavSection.Customers, NavSection.Archive, NavSection.Time, NavSection.Nextcloud, NavSection.Admin], main.NavItems.Select(i => i.Section));
    }

    [Fact]
    public async Task Login_selects_board_nav()
    {
        var (main, _) = await LoggedIn();

        Assert.Equal(NavSection.Board, main.SelectedNav?.Section);
        Assert.Equal("Tavla", main.PageTitle);
    }

    [Fact]
    public async Task Selecting_customers_nav_shows_customer_list()
    {
        var (main, _) = await LoggedIn();

        main.SelectedNav = main.NavItems.Single(i => i.Section == NavSection.Customers);

        Assert.IsType<CustomerListViewModel>(main.CurrentPage);
        Assert.Equal("Kunder", main.PageTitle);
    }

    [Fact]
    public async Task Show_command_selects_its_nav_item()
    {
        var (main, _) = await LoggedIn();

        main.ShowTimeCommand.Execute(null);

        Assert.Equal(NavSection.Time, main.SelectedNav?.Section);
    }

    [Fact]
    public async Task Opening_job_from_customers_keeps_customers_selected()
    {
        var (main, _) = await LoggedIn();
        main.ShowCustomersCommand.Execute(null);
        var list = (CustomerListViewModel)main.CurrentPage;

        list.NewCustomerCommand.Execute(null);

        Assert.Equal(NavSection.Customers, main.SelectedNav?.Section);
    }

    [Fact]
    public async Task Logout_clears_selected_nav()
    {
        var (main, _) = await LoggedIn();

        main.LogoutCommand.Execute(null);

        Assert.Null(main.SelectedNav);
        Assert.Empty(main.NavItems);
    }

    [Fact]
    public async Task Activating_selected_nav_on_job_page_returns_to_board()
    {
        var (main, api) = await LoggedIn();
        await OpenBoardJob(main, api);

        main.NavigateCommand.Execute(main.SelectedNav);

        Assert.IsType<BoardViewModel>(main.CurrentPage);
    }

    [Fact]
    public async Task Activating_nav_on_its_own_page_keeps_the_page()
    {
        var (main, _) = await LoggedIn();
        var board = main.CurrentPage;

        main.NavigateCommand.Execute(main.SelectedNav);

        Assert.Same(board, main.CurrentPage);
    }

    private static async Task<OffersViewModel> OpenDirtyOffers(MainViewModel main, FakeApiClient api)
    {
        var form = await OpenBoardJob(main, api);
        api.Offers.Add(new OfferDto(1, 9, 1, OfferStatus.Draft, null, DateTime.UtcNow, null,
            [new OfferRowDto(OfferRowKind.Labour, "Montering", 1m, null, null, 650m, 650m)], 0, 0, 0, 1));
        form.ShowTabCommand.Execute(JobTab.Offers);
        var offers = Assert.IsType<OffersViewModel>(main.CurrentPage);
        await offers.LoadAsync();
        offers.Editor!.Rows[0].Description = "Ändrad";
        return offers;
    }

    [Fact]
    public async Task Leaving_the_offers_page_with_unsaved_rows_asks_and_staying_keeps_the_page()
    {
        var (main, api) = await LoggedIn(Roles.Admin);
        var offers = await OpenDirtyOffers(main, api);

        offers.BackCommand.Execute(null);

        Assert.True(offers.HasUnsavedPrompt);
        Assert.Same(offers, main.CurrentPage);
        offers.CancelPromptCommand.Execute(null);
        Assert.Same(offers, main.CurrentPage);
    }

    [Fact]
    public async Task Discarding_unsaved_rows_lets_the_page_close()
    {
        var (main, api) = await LoggedIn(Roles.Admin);
        var board = main.CurrentPage;
        var offers = await OpenDirtyOffers(main, api);
        offers.BackCommand.Execute(null);

        await offers.DiscardAndContinueCommand.ExecuteAsync(null);

        Assert.Same(board, main.CurrentPage);
    }

    [Fact]
    public async Task Choosing_another_section_with_unsaved_rows_asks_and_cancelling_restores_the_menu_selection()
    {
        var (main, api) = await LoggedIn(Roles.Admin);
        var offers = await OpenDirtyOffers(main, api);
        var boardNav = main.SelectedNav;

        main.SelectedNav = main.NavItems.Single(i => i.Section == NavSection.Time);
        Assert.True(offers.HasUnsavedPrompt);
        offers.CancelPromptCommand.Execute(null);

        Assert.Same(offers, main.CurrentPage);
        Assert.Same(boardNav, main.SelectedNav);
    }

    [Fact]
    public async Task Logging_out_with_unsaved_rows_asks_first()
    {
        var (main, api) = await LoggedIn(Roles.Admin);
        var offers = await OpenDirtyOffers(main, api);

        main.LogoutCommand.Execute(null);

        Assert.True(offers.HasUnsavedPrompt);
        Assert.NotNull(main.CurrentUser);
    }

    [Fact]
    public async Task Unsaved_state_is_published_for_the_browser_close_warning()
    {
        var (main, api) = await LoggedIn(Roles.Admin);
        var states = new List<bool>();
        void Record(bool value) => states.Add(value);
        UnsavedChanges.Changed += Record;
        try
        {
            var offers = await OpenDirtyOffers(main, api);
            offers.BackCommand.Execute(null);
            await offers.DiscardAndContinueCommand.ExecuteAsync(null);
        }
        finally
        {
            UnsavedChanges.Changed -= Record;
        }

        Assert.Contains(true, states);
    }

    [Fact]
    public async Task Storage_status_is_online_after_login_when_the_api_says_so()
    {
        var (main, _) = await LoggedIn();

        Assert.True(main.StorageOnline);
        Assert.Equal("Nextcloud: uppkopplad", main.StorageStatusText);
        Assert.Contains("Senast kontrollerad:", main.StorageStatusTooltip);
    }

    [Fact]
    public async Task Storage_status_follows_the_latest_answer()
    {
        var (main, api) = await LoggedIn();
        api.StorageOnline = false;

        await main.RefreshStorageStatusAsync(TestContext.Current.CancellationToken);

        Assert.False(main.StorageOnline);
        Assert.Equal("Nextcloud: ej uppkopplad", main.StorageStatusText);
        Assert.True(main.IsStorageOffline);
    }

    [Fact]
    public async Task Storage_status_is_unknown_when_the_api_cannot_be_reached()
    {
        var (main, api) = await LoggedIn();
        api.NextError = new HttpRequestException();

        await main.RefreshStorageStatusAsync(TestContext.Current.CancellationToken);

        Assert.Null(main.StorageOnline);
        Assert.Equal("Nextcloud: okänd", main.StorageStatusText);
        Assert.True(main.IsStorageUnknown);
    }

    [Fact]
    public async Task Storage_status_is_not_configured_when_the_api_says_so_even_if_it_answers()
    {
        var (main, api) = await LoggedIn();
        api.StorageConfigured = false;
        api.StorageOnline = false;

        await main.RefreshStorageStatusAsync(TestContext.Current.CancellationToken);

        Assert.Equal("Ej konfigurerad", main.StorageStateText);
        Assert.True(main.IsStorageNotConfigured);
        Assert.False(main.IsStorageOffline);
        Assert.Contains("inte konfigurerat", main.StorageStatusTooltip);
    }

    [Fact]
    public async Task Not_configured_storage_is_a_warning_and_online_storage_is_ok()
    {
        var (main, api) = await LoggedIn();
        var online = main.StorageLevel;
        api.StorageConfigured = false;

        await main.RefreshStorageStatusAsync(TestContext.Current.CancellationToken);

        Assert.Equal((StatusLevel.Ok, StatusLevel.Warning), (online, main.StorageLevel));
    }

    [Fact]
    public async Task Server_status_is_ok_after_login_and_the_tooltip_describes_the_connection()
    {
        var (main, _) = await LoggedIn();

        Assert.Equal((true, StatusLevel.Ok, "Uppkopplad"), (main.ServerOnline, main.ServerLevel, main.ServerStateText));
        Assert.Contains("Adress: http://test.local/", main.ServerStatusTooltip);
        Assert.Contains("Svarstid:", main.ServerStatusTooltip);
        Assert.Contains("Senast kontrollerad:", main.ServerStatusTooltip);
    }

    [Fact]
    public async Task Server_status_is_an_error_when_the_server_cannot_be_reached()
    {
        var (main, api) = await LoggedIn();
        api.ServerReachable = false;

        await main.RefreshServerStatusAsync(TestContext.Current.CancellationToken);

        Assert.Equal((false, StatusLevel.Error, "Ej uppkopplad"), (main.ServerOnline, main.ServerLevel, main.ServerStateText));
        Assert.DoesNotContain("Svarstid:", main.ServerStatusTooltip);
    }

    [Theory]
    [InlineData(null, "Arbetar…")]
    [InlineData(42, "42 %")]
    [InlineData(100, "Bearbetar…")]
    public void Busy_text_shows_percent_only_while_bytes_are_moving(int? percent, string expected)
    {
        var main = new MainViewModel(new FakeApiClient());

        main.ShowBusy(true, percent);

        Assert.Equal((true, expected, percent is > 0 and < 100), (main.IsBusy, main.BusyText, main.HasBusyPercent));
    }

    [Fact]
    public async Task Database_status_follows_the_latest_answer()
    {
        var (main, api) = await LoggedIn();
        var online = (main.DatabaseOnline, main.DatabaseLevel);
        api.DatabaseOnline = false;

        await main.RefreshDatabaseStatusAsync(TestContext.Current.CancellationToken);

        Assert.Equal((true, StatusLevel.Ok), online);
        Assert.Equal((false, StatusLevel.Error, "Ej uppkopplad"), (main.DatabaseOnline, main.DatabaseLevel, main.DatabaseStateText));
        Assert.Equal(StatusLevel.Error, main.CombinedStatusLevel);
    }

    [Fact]
    public async Task Database_status_is_unknown_when_the_api_cannot_be_reached()
    {
        var (main, api) = await LoggedIn();
        api.NextError = new HttpRequestException("offline");

        await main.RefreshDatabaseStatusAsync(TestContext.Current.CancellationToken);

        Assert.Equal((null, StatusLevel.Warning), (main.DatabaseOnline, main.DatabaseLevel));
    }

    [Fact]
    public async Task Combined_status_is_ok_when_both_connections_are_ok()
    {
        var (main, _) = await LoggedIn();

        Assert.Equal(StatusLevel.Ok, main.CombinedStatusLevel);
    }

    [Fact]
    public async Task Combined_status_is_a_warning_when_storage_is_not_configured()
    {
        var (main, api) = await LoggedIn();
        api.StorageConfigured = false;

        await main.RefreshStorageStatusAsync(TestContext.Current.CancellationToken);

        Assert.Equal(StatusLevel.Warning, main.CombinedStatusLevel);
    }

    [Fact]
    public async Task Combined_status_is_an_error_when_either_connection_is_down_and_the_tooltip_lists_both()
    {
        var (main, api) = await LoggedIn();
        api.ServerReachable = false;
        api.StorageConfigured = false;

        await main.RefreshServerStatusAsync(TestContext.Current.CancellationToken);
        await main.RefreshStorageStatusAsync(TestContext.Current.CancellationToken);

        Assert.Equal(StatusLevel.Error, main.CombinedStatusLevel);
        Assert.Contains("Server (API)", main.CombinedStatusTooltip);
        Assert.Contains("Nextcloud (filservern)", main.CombinedStatusTooltip);
        Assert.Contains("Databas", main.CombinedStatusTooltip);
    }

    [Fact]
    public async Task Logging_out_clears_the_server_status()
    {
        var (main, _) = await LoggedIn();

        main.LogoutCommand.Execute(null);

        Assert.Null(main.ServerOnline);
        Assert.Equal(StatusLevel.Warning, main.ServerLevel);
    }

    [Fact]
    public async Task Toggling_the_menu_collapses_and_expands_it()
    {
        var (main, _) = await LoggedIn();

        main.ToggleNavCommand.Execute(null);
        var collapsed = (main.IsNavCollapsed, main.NavToggleLabel);
        main.ToggleNavCommand.Execute(null);

        Assert.Equal((true, "Visa menyn"), collapsed);
        Assert.False(main.IsNavCollapsed);
    }

    [Fact]
    public async Task Logging_out_clears_the_storage_status()
    {
        var (main, _) = await LoggedIn();

        main.LogoutCommand.Execute(null);

        Assert.Null(main.StorageOnline);
    }

    [Fact]
    public async Task An_answer_for_a_cancelled_poll_is_ignored()
    {
        var (main, api) = await LoggedIn();
        api.StorageOnline = false;

        await main.RefreshStorageStatusAsync(new CancellationToken(canceled: true));

        Assert.True(main.StorageOnline);
    }

    [Fact]
    public void The_theme_button_toggles_the_theme_and_updates_its_state_and_label()
    {
        var applied = new List<Avalonia.Styling.ThemeVariant>();
        var theme = new M29.Client.Theme.ThemeService(new NullThemeStore("Light"), applied.Add, () => false);
        theme.Load();
        var main = new MainViewModel(new FakeApiClient(), theme);
        var changes = new List<string?>();
        main.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        Assert.False(main.IsDarkTheme);
        Assert.Equal("Byt till mörkt tema", main.ThemeToggleLabel);

        main.ToggleThemeCommand.Execute(null);

        Assert.True(main.IsDarkTheme);
        Assert.Equal("Byt till ljust tema", main.ThemeToggleLabel);
        Assert.Equal(Avalonia.Styling.ThemeVariant.Dark, applied[^1]);
        Assert.Contains(nameof(MainViewModel.IsDarkTheme), changes);
    }

    private sealed class NullThemeStore(string? saved = null) : M29.Client.Theme.IThemeStore
    {
        public string? Load() => saved;

        public void Save(string value) => saved = value;
    }

    private static JobDto Job(int id) => new(id, $"1001-2611-{id:D2}", 1, "Kund AB", "Jobb", null, null, null, null, null, 10, 0, 1);

    [Fact]
    public async Task Logging_in_connects_live_once_for_the_whole_session()
    {
        var (_, api) = await LoggedIn();

        Assert.Equal(1, api.Live.Starts);
    }

    [Fact]
    public async Task Opening_a_job_tells_live_which_card_is_viewed_and_leaving_clears_it()
    {
        var (main, api) = await LoggedIn();
        api.Columns.Add(new ColumnDto(10, "Förfrågan", 0));
        api.Jobs.Add(Job(5));
        var board = (BoardViewModel)main.CurrentPage;
        await board.LoadAsync();
        api.Live.Views.Clear();

        board.OpenJobCommand.Execute(board.Columns[0].Cards[0]);
        var form = (JobEditViewModel)main.CurrentPage;
        form.CancelCommand.Execute(null);

        Assert.Equal([5, null], api.Live.Views);
    }

    [Fact]
    public async Task Logging_out_disconnects_live()
    {
        var (main, api) = await LoggedIn();

        main.LogoutCommand.Execute(null);

        Assert.Equal(1, api.Live.Disposals);
    }

    [Fact]
    public async Task Go_to_job_opens_the_requested_tab_with_the_board_as_origin()
    {
        var (main, api) = await LoggedIn(Roles.Admin);
        api.Jobs.Add(new JobDto(9, "1001-2611-01", 1, "Kund AB", "Jobb", null, null, 2, null, null, 10, 0, 3));

        Assert.True(await main.GoToJobAsync("1001-2611-01", JobTab.Offers));

        var offers = Assert.IsType<OffersViewModel>(main.CurrentPage);
        offers.BackCommand.Execute(null);
        Assert.IsType<BoardViewModel>(main.CurrentPage);
    }

    [Fact]
    public async Task Go_to_unknown_job_shows_the_board_with_a_notice()
    {
        var (main, _) = await LoggedIn();

        Assert.True(await main.GoToJobAsync("9999-0000-01", JobTab.Overview));

        var board = Assert.IsType<BoardViewModel>(main.CurrentPage);
        await board.LoadAsync();
        Assert.Equal(MainViewModel.JobNotFoundNotice, board.Notice);
    }

    [Fact]
    public async Task Go_to_section_is_refused_while_the_user_keeps_unsaved_rows()
    {
        var (main, api) = await LoggedIn(Roles.Admin);
        var offers = await OpenDirtyOffers(main, api);

        var going = main.GoToSectionAsync(NavSection.Customers);

        Assert.False(going.IsCompleted);
        Assert.True(offers.HasUnsavedPrompt);
        offers.CancelPromptCommand.Execute(null);
        Assert.False(await going);
        Assert.Same(offers, main.CurrentPage);
    }

    [Fact]
    public async Task Go_to_section_proceeds_after_the_user_discards_unsaved_rows()
    {
        var (main, api) = await LoggedIn(Roles.Admin);
        var offers = await OpenDirtyOffers(main, api);

        var going = main.GoToSectionAsync(NavSection.Customers);
        await offers.DiscardAndContinueCommand.ExecuteAsync(null);

        Assert.True(await going);
        Assert.IsType<CustomerListViewModel>(main.CurrentPage);
    }

    [Fact]
    public async Task Go_to_admin_as_employee_falls_back_to_the_board()
    {
        var (main, _) = await LoggedIn();
        main.ShowTimeCommand.Execute(null);

        Assert.True(await main.GoToSectionAsync(NavSection.Admin));

        Assert.IsType<BoardViewModel>(main.CurrentPage);
    }
}
