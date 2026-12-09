using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using M29.Client.Api;
using M29.Client.Theme;
using M29.Contracts;

namespace M29.Client.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    public const string LoggedOutMessage = "Du har loggats ut. Logga in igen.";

    private static readonly TimeSpan StatusInterval = TimeSpan.FromSeconds(30);

    private readonly IApiClient _api;
    private CancellationTokenSource? _storagePolling;
    private IBoardLive? _live;

    private readonly ThemeService _theme;

    public MainViewModel(IApiClient api, ThemeService? theme = null)
    {
        _api = api;
        _theme = theme ?? new ThemeService(new MemoryThemeStore(), _ => { });
        _api.Unauthorized += OnUnauthorized;
        CurrentPage = new LoginViewModel(api, OnLoggedIn);
        if (api.RestoreSession() is { } user) OnLoggedIn(user);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NavToggleLabel))]
    public partial bool IsNavCollapsed { get; set; }

    public string NavToggleLabel => IsNavCollapsed ? "Visa menyn" : "Dölj menyn";

    [RelayCommand]
    private void ToggleNav() => IsNavCollapsed = !IsNavCollapsed;

    public string VersionText => AppVersion.Text;

    public bool IsDarkTheme => _theme.IsDark;

    public string ThemeToggleLabel => IsDarkTheme ? "Byt till ljust tema" : "Byt till mörkt tema";

    [RelayCommand]
    private void ToggleTheme()
    {
        _theme.Toggle();
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(ThemeToggleLabel));
    }

    [ObservableProperty]
    public partial ViewModelBase CurrentPage { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BusyText), nameof(HasBusyPercent))]
    public partial int? BusyPercent { get; set; }

    public bool HasBusyPercent => BusyPercent is > 0 and < 100;

    public string BusyText => BusyPercent switch
    {
        >= 100 => "Bearbetar…",
        > 0 => $"{BusyPercent} %",
        _ => "Arbetar…",
    };

    public void ShowBusy(bool busy, int? percent)
    {
        IsBusy = busy;
        BusyPercent = percent;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAdmin))]
    [NotifyPropertyChangedFor(nameof(NavItems))]
    [NotifyCanExecuteChangedFor(nameof(ShowAdminCommand))]
    public partial UserDto? CurrentUser { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StorageStateText), nameof(StorageStatusText), nameof(StorageStatusTooltip), nameof(IsStorageOnline), nameof(IsStorageOffline), nameof(IsStorageUnknown), nameof(IsStorageNotConfigured), nameof(StorageLevel))]
    public partial bool? StorageOnline { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StorageStateText), nameof(StorageStatusText), nameof(StorageStatusTooltip), nameof(IsStorageOnline), nameof(IsStorageOffline), nameof(IsStorageUnknown), nameof(IsStorageNotConfigured), nameof(StorageLevel))]
    public partial bool StorageConfigured { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StorageStatusTooltip))]
    public partial DateTime? StorageCheckedAt { get; set; }

    public string StorageStateText => !StorageConfigured ? "Ej konfigurerad" : StorageOnline switch
    {
        true => "Uppkopplad",
        false => "Ej uppkopplad",
        _ => "Okänd",
    };

    public string StorageStatusText => $"Nextcloud: {StorageStateText.ToLowerInvariant()}";

    public string StorageStatusTooltip => string.Join('\n',
        "Nextcloud (filservern)",
        $"Status: {StorageStateText}",
        !StorageConfigured ? "Nextcloud är inte konfigurerat. Filer sparas lokalt på servern." : StorageOnline switch
        {
            true => "Filer kan öppnas och sparas.",
            false => "Filer kan inte öppnas eller sparas just nu.",
            _ => "Det går inte att avgöra uppkopplingen just nu.",
        },
        StorageCheckedAt is { } checkedAt ? $"Senast kontrollerad: {checkedAt:HH:mm:ss}" : "Inte kontrollerad ännu",
        $"Kontrolleras var {StatusInterval.TotalSeconds:0}:e sekund");

    public bool IsStorageOnline => StorageConfigured && StorageOnline == true;

    public bool IsStorageOffline => StorageConfigured && StorageOnline == false;

    public bool IsStorageUnknown => StorageConfigured && StorageOnline is null;

    public bool IsStorageNotConfigured => !StorageConfigured;

    public StatusLevel StorageLevel => !StorageConfigured ? StatusLevel.Warning : StorageOnline switch
    {
        true => StatusLevel.Ok,
        false => StatusLevel.Error,
        _ => StatusLevel.Warning,
    };

    public StatusLevel CombinedStatusLevel
    {
        get
        {
            StatusLevel[] levels = [StorageLevel, ServerLevel, DatabaseLevel];
            if (levels.Contains(StatusLevel.Error)) return StatusLevel.Error;
            return levels.Contains(StatusLevel.Warning) ? StatusLevel.Warning : StatusLevel.Ok;
        }
    }

    public string CombinedStatusText => CombinedStatusLevel switch
    {
        StatusLevel.Ok => "Allt fungerar",
        StatusLevel.Error => "Problem",
        _ => "Kontrollera",
    };

    public string CombinedStatusTooltip => $"{ServerStatusTooltip}\n\n{DatabaseStatusTooltip}\n\n{StorageStatusTooltip}";

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(StorageLevel) or nameof(ServerLevel) or nameof(DatabaseLevel))
        {
            OnPropertyChanged(nameof(CombinedStatusLevel));
            OnPropertyChanged(nameof(CombinedStatusText));
        }

        if (e.PropertyName is nameof(StorageStatusTooltip) or nameof(ServerStatusTooltip) or nameof(DatabaseStatusTooltip)) OnPropertyChanged(nameof(CombinedStatusTooltip));
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ServerStateText), nameof(ServerStatusTooltip), nameof(ServerLevel))]
    public partial bool? ServerOnline { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ServerStatusTooltip))]
    public partial DateTime? ServerCheckedAt { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ServerStatusTooltip))]
    public partial long? ServerResponseMs { get; set; }

    public string ServerStateText => ServerOnline switch
    {
        true => "Uppkopplad",
        false => "Ej uppkopplad",
        _ => "Okänd",
    };

    public StatusLevel ServerLevel => ServerOnline switch
    {
        true => StatusLevel.Ok,
        false => StatusLevel.Error,
        _ => StatusLevel.Warning,
    };

    public string ServerStatusTooltip => string.Join('\n', new[]
    {
        "Server (API)",
        $"Status: {ServerStateText}",
        $"Adress: {_api.ServerAddress}",
        ServerResponseMs is { } ms ? $"Svarstid: {ms} ms" : null,
        ServerCheckedAt is { } checkedAt ? $"Senast kontrollerad: {checkedAt:HH:mm:ss}" : "Inte kontrollerad ännu",
        $"Kontrolleras var {StatusInterval.TotalSeconds:0}:e sekund",
    }.OfType<string>());

    public async Task RefreshStorageStatusAsync(CancellationToken token = default)
    {
        StorageStatusDto? status = null;
        await ErrorMessages.RunAsync(async () => status = await _api.GetStorageStatusAsync());
        if (token.IsCancellationRequested) return;
        StorageConfigured = status?.Configured ?? true;
        StorageOnline = status?.Online;
        StorageCheckedAt = DateTime.Now;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DatabaseStateText), nameof(DatabaseStatusTooltip), nameof(DatabaseLevel))]
    public partial bool? DatabaseOnline { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DatabaseStatusTooltip))]
    public partial DateTime? DatabaseCheckedAt { get; set; }

    public string DatabaseStateText => DatabaseOnline switch
    {
        true => "Uppkopplad",
        false => "Ej uppkopplad",
        _ => "Okänd",
    };

    public StatusLevel DatabaseLevel => DatabaseOnline switch
    {
        true => StatusLevel.Ok,
        false => StatusLevel.Error,
        _ => StatusLevel.Warning,
    };

    public string DatabaseStatusTooltip => string.Join('\n',
        "Databas",
        $"Status: {DatabaseStateText}",
        DatabaseOnline switch
        {
            true => "Uppdrag, kunder och tider kan läsas och sparas.",
            false => "Servern når inte databasen. Inget kan läsas eller sparas just nu.",
            _ => "Det går inte att avgöra uppkopplingen just nu.",
        },
        DatabaseCheckedAt is { } checkedAt ? $"Senast kontrollerad: {checkedAt:HH:mm:ss}" : "Inte kontrollerad ännu",
        $"Kontrolleras var {StatusInterval.TotalSeconds:0}:e sekund");

    public async Task RefreshDatabaseStatusAsync(CancellationToken token = default)
    {
        DatabaseStatusDto? status = null;
        await ErrorMessages.RunAsync(async () => status = await _api.GetDatabaseStatusAsync());
        if (token.IsCancellationRequested) return;
        DatabaseOnline = status?.Online;
        DatabaseCheckedAt = DateTime.Now;
    }

    public async Task RefreshServerStatusAsync(CancellationToken token = default)
    {
        var watch = Stopwatch.StartNew();
        var online = await _api.IsServerReachableAsync();
        watch.Stop();
        if (token.IsCancellationRequested) return;
        ServerOnline = online;
        ServerResponseMs = online ? watch.ElapsedMilliseconds : null;
        ServerCheckedAt = DateTime.Now;
    }

    private void StartStoragePolling()
    {
        StopStoragePolling();
        var source = _storagePolling = new CancellationTokenSource();
        _ = PollStorageAsync(source.Token);
    }

    private void StopStoragePolling()
    {
        _storagePolling?.Cancel();
        _storagePolling = null;
        StorageOnline = null;
        StorageConfigured = true;
        StorageCheckedAt = null;
        ServerOnline = null;
        ServerResponseMs = null;
        ServerCheckedAt = null;
        DatabaseOnline = null;
        DatabaseCheckedAt = null;
    }

    private Task RefreshStatusAsync(CancellationToken token) => Task.WhenAll(RefreshServerStatusAsync(token), RefreshDatabaseStatusAsync(token), RefreshStorageStatusAsync(token));

    private async Task PollStorageAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(StatusInterval);
        await RefreshStatusAsync(token);
        try
        {
            while (await timer.WaitForNextTickAsync(token)) await RefreshStatusAsync(token);
        }
        catch (OperationCanceledException)
        {
        }
    }

    public bool IsAdmin => CurrentUser?.Role == Roles.Admin;

    private static readonly NavItem[] AllNavItems =
    [
        new(NavSection.Board, "Tavla", "Icon.Board"),
        new(NavSection.Customers, "Kunder", "Icon.Customers"),
        new(NavSection.Archive, "Arkiv", "Icon.Archive"),
        new(NavSection.Time, "Tid", "Icon.Time"),
        new(NavSection.Nextcloud, "Nextcloud", "Icon.Folder", "Filer"),
        new(NavSection.Admin, "Admin", "Icon.Admin"),
    ];

    private bool _selectingNav;

    public IReadOnlyList<NavItem> NavItems =>
        CurrentUser is null ? [] : [.. AllNavItems.Where(i => i.Section != NavSection.Admin || IsAdmin)];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageTitle))]
    public partial NavItem? SelectedNav { get; set; }

    public string PageTitle => SelectedNav?.Label ?? "";

    partial void OnSelectedNavChanged(NavItem? oldValue, NavItem? newValue)
    {
        if (_selectingNav || newValue is null) return;
        Leave(() => Open(newValue.Section), () => Select(oldValue?.Section));
    }

    partial void OnCurrentPageChanged(ViewModelBase value)
    {
        UnsavedChanges.Set(value is IUnsavedGuard { HasUnsavedChanges: true });
        _ = _live?.ViewAsync(value is IJobPage { Job: { } job } ? job.Id : null);
    }

    public const string JobNotFoundNotice = "Uppdraget finns inte längre.";

    private void Leave(Action proceed, Action? cancelled = null)
    {
        if (CurrentPage is IUnsavedGuard guard) guard.ConfirmLeave(proceed, cancelled);
        else proceed();
    }

    private void Open(NavSection section)
    {
        switch (section)
        {
            case NavSection.Board: ShowBoard(); break;
            case NavSection.Customers: ShowCustomers(); break;
            case NavSection.Archive: ShowArchive(); break;
            case NavSection.Time: ShowTime(); break;
            case NavSection.Nextcloud: ShowNextcloud(); break;
            case NavSection.Admin when IsAdmin: ShowAdmin(); break;
        }
    }

    [RelayCommand]
    private void Navigate(NavItem? item)
    {
        if (item is null || IsSectionRoot(item.Section)) return;
        Leave(() => Open(item.Section));
    }

    private bool IsSectionRoot(NavSection section) => (section, CurrentPage) switch
    {
        (NavSection.Board, BoardViewModel) => true,
        (NavSection.Customers, CustomerListViewModel) => true,
        (NavSection.Archive, ArchiveViewModel) => true,
        (NavSection.Time, TimeReportViewModel) => true,
        (NavSection.Nextcloud, NextcloudViewModel) => true,
        (NavSection.Admin, AdminViewModel) => true,
        _ => false,
    };

    private void Select(NavSection? section)
    {
        _selectingNav = true;
        SelectedNav = section is null ? null : NavItems.FirstOrDefault(i => i.Section == section);
        _selectingNav = false;
    }

    public void Navigate(ViewModelBase page) => CurrentPage = page;

    [RelayCommand]
    private void ShowBoard()
    {
        Select(NavSection.Board);
        CurrentPage = new BoardViewModel(_api, TimeProvider.System, OpenJobFrom, _live!);
    }

    [RelayCommand]
    private void ShowCustomers()
    {
        Select(NavSection.Customers);
        CustomerListViewModel? list = null;
        list = new CustomerListViewModel(_api,
            customer => CurrentPage = new CustomerEditViewModel(_api, customer, _ => CurrentPage = list!, IsAdmin),
            OpenJob);
        CurrentPage = list;
    }

    [RelayCommand]
    private void ShowArchive()
    {
        Select(NavSection.Archive);
        CurrentPage = new ArchiveViewModel(_api, job => OpenJob(job, null));
    }

    [RelayCommand]
    private void ShowNextcloud()
    {
        Select(NavSection.Nextcloud);
        CurrentPage = new NextcloudViewModel(_api);
    }

    [RelayCommand]
    private void ShowTime()
    {
        Select(NavSection.Time);
        CurrentPage = new TimeReportViewModel(_api, CurrentUser!, TimeProvider.System);
    }

    [RelayCommand(CanExecute = nameof(IsAdmin))]
    private void ShowAdmin()
    {
        Select(NavSection.Admin);
        CurrentPage = new AdminViewModel(_api);
    }

    [RelayCommand]
    private void Logout()
    {
        Leave(() =>
        {
            _api.Logout();
            StopStoragePolling();
            StopLive();
            Select(null);
            CurrentUser = null;
            CurrentPage = new LoginViewModel(_api, OnLoggedIn);
        });
    }

    private ViewModelBase? _jobOrigin;
    private JobEditViewModel? _jobOverview;

    private void OpenJobFrom(JobDto? job) => OpenJob(job, null);

    private void OpenJob(JobDto? job, int? customerId)
    {
        _jobOrigin = CurrentPage;
        Action<JobTab>? showTab = job is null ? null : tab => ShowJobTab(job, tab);
        _jobOverview = new JobEditViewModel(_api, job, customerId, _ => BackToJobOrigin(), showTab, IsAdmin);
        CurrentPage = _jobOverview;
    }

    private void ShowJobTab(JobDto job, JobTab tab)
    {
        if (CurrentPage is IJobPage { } page && page.Tab == tab) return;
        Leave(() => SetJobTab(job, tab));
    }

    private void SetJobTab(JobDto job, JobTab tab)
    {
        Action<JobTab> showTab = next => ShowJobTab(job, next);
        CurrentPage = tab switch
        {
            JobTab.Offers => new OffersViewModel(_api, job, IsAdmin, BackToJobOrigin, showTab),
            JobTab.Files => new FilesViewModel(_api, job, BackToJobOrigin, showTab),
            JobTab.FollowUp => new FollowUpViewModel(_api, job, CurrentUser!, BackToJobOrigin, null, showTab),
            _ => _jobOverview!,
        };
    }

    private Task<bool> ConfirmLeaveAsync() => CurrentPage is IUnsavedGuard guard ? guard.ConfirmLeaveAsync() : Task.FromResult(true);

    public async Task<bool> GoToSectionAsync(NavSection section)
    {
        if (section == NavSection.Admin && !IsAdmin) section = NavSection.Board;
        if (IsSectionRoot(section)) return true;
        if (!await ConfirmLeaveAsync()) return false;
        Open(section);
        return true;
    }

    public async Task<bool> GoToJobAsync(string number, JobTab tab)
    {
        if (CurrentPage is IJobPage { Job: { } current } page && current.Number == number)
        {
            if (page.Tab == tab) return true;
            if (!await ConfirmLeaveAsync()) return false;
            SetJobTab(current, tab);
            return true;
        }

        if (!await ConfirmLeaveAsync()) return false;
        JobDto? job = null;
        var error = await ErrorMessages.RunAsync(async () =>
            job = (await _api.GetJobsAsync(null)).Concat(await _api.GetArchivedJobsAsync()).FirstOrDefault(j => j.Number == number));
        ShowBoard();
        if (job is null)
        {
            ((BoardViewModel)CurrentPage).NoticeOnLoad = error ?? JobNotFoundNotice;
            return true;
        }

        OpenJob(job, null);
        if (tab != JobTab.Overview) SetJobTab(job, tab);
        return true;
    }

    private void BackToJobOrigin() => Leave(() => CurrentPage = _jobOrigin!);


    private void OnLoggedIn(UserDto user)
    {
        CurrentUser = user;
        StartStoragePolling();
        StartLive();
        ShowBoard();
    }

    private void StartLive()
    {
        _live = _api.CreateBoardLive();
        _ = _live.StartAsync();
    }

    private void StopLive()
    {
        _ = _live?.DisposeAsync();
        _live = null;
    }

    public void Shutdown()
    {
        _api.Unauthorized -= OnUnauthorized;
        StopStoragePolling();
        StopLive();
    }

    private void OnUnauthorized()
    {
        StopStoragePolling();
        StopLive();
        Select(null);
        CurrentUser = null;
        CurrentPage = new LoginViewModel(_api, OnLoggedIn, LoggedOutMessage);
    }
}
