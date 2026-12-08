using M29.Client.Api;
using M29.Contracts;

namespace M29.Client.Tests;

public sealed class FakeApiClient : IApiClient
{
    public Func<LoginRequest, Task<LoginResponse>> Login { get; set; } = _ => throw new ApiException(System.Net.HttpStatusCode.Unauthorized);
    public List<UserDto> Users { get; } = [];
    public List<CustomerDto> Customers { get; } = [];
    public List<CategoryDto> Categories { get; } = [];
    public List<ActivityDto> Activities { get; } = [];
    public List<ColumnDto> Columns { get; } = [];
    public List<JobDto> Jobs { get; } = [];
    public List<OfferDto> Offers { get; } = [];
    public List<TimeEntryDto> TimeEntries { get; } = [];
    public List<JobHoursDto> JobHours { get; } = [];
    public List<object> Calls { get; } = [];
    public Exception? NextError { get; set; }
    public bool StorageOnline { get; set; } = true;
    public bool StorageConfigured { get; set; } = true;
    public bool ServerReachable { get; set; } = true;
    public bool DatabaseOnline { get; set; } = true;
    public FakeBoardLive Live { get; } = new();
    public int ColumnLoads { get; private set; }
    public SettingsDto Settings { get; set; } = SettingsDto.Defaults;

    public event Action? Unauthorized;

    public void RaiseUnauthorized() => Unauthorized?.Invoke();

    private Task<T> Record<T>(object call, T result)
    {
        Calls.Add(call);
        if (NextError is { } error)
        {
            NextError = null;
            return Task.FromException<T>(error);
        }

        return Task.FromResult(result);
    }

    private Task<T> Get<T>(T result)
    {
        if (NextError is not { } error) return Task.FromResult(result);
        NextError = null;
        return Task.FromException<T>(error);
    }

    public Task<LoginResponse> LoginAsync(LoginRequest request) => Login(request);

    public UserDto? RestoredUser { get; set; }

    public UserDto? RestoreSession() => RestoredUser;

    public bool LoggedOut { get; private set; }

    public void Logout() => LoggedOut = true;

    public Task<IReadOnlyList<UserDto>> GetUsersAsync(bool activeOnly) =>
        Task.FromResult<IReadOnlyList<UserDto>>(Users.Where(u => !activeOnly || u.Active).ToList());

    public Task<UserDto> CreateUserAsync(CreateUserRequest request) =>
        Record(request, new UserDto(Users.Count + 1, request.Username, request.Name, request.Role, true));

    public Task<UserDto> UpdateUserAsync(int id, UpdateUserRequest request) =>
        Record((id, request), new UserDto(id, Users.Single(u => u.Id == id).Username, request.Name, request.Role, request.Active));

    public Task<IReadOnlyList<CustomerDto>> GetCustomersAsync() => Get<IReadOnlyList<CustomerDto>>(Customers.ToList());

    public Task<CustomerDto> SaveCustomerAsync(int? id, SaveCustomerRequest request)
    {
        var saved = new CustomerDto(id ?? Customers.Count + 1, 1001 + Customers.Count, request.Name, request.OrgNo, request.ContactPerson, request.Email, request.Phone, request.Address);
        return Record((id, request), saved);
    }

    public Task DeleteCustomerAsync(int id) => Record(("delete-customer", id), 0);

    public Task<CustomerDto> ArchiveCustomerAsync(int id) =>
        Record(("archive-customer", id), Customers.FirstOrDefault(c => c.Id == id) ?? new CustomerDto(id, 1000 + id, "", null, null, null, null, null));

    public Task<CustomerDto> RestoreCustomerAsync(int id) =>
        Record(("restore-customer", id), Customers.FirstOrDefault(c => c.Id == id) ?? new CustomerDto(id, 1000 + id, "", null, null, null, null, null));

    public Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync() => Task.FromResult<IReadOnlyList<CategoryDto>>(Categories.ToList());

    public Task<CategoryDto> SaveCategoryAsync(int? id, SaveNameRequest request) =>
        Record(("save-category", id, request), new CategoryDto(id ?? Categories.Count + 1, request.Name));

    public Task DeleteCategoryAsync(int id) => Record(("delete-category", id), 0);

    public Task<IReadOnlyList<ActivityDto>> GetActivitiesAsync() => Get<IReadOnlyList<ActivityDto>>(Activities.ToList());

    public Task<ActivityDto> SaveActivityAsync(int? id, SaveNameRequest request) =>
        Record(("save-activity", id, request), new ActivityDto(id ?? Activities.Count + 1, request.Name));

    public Task DeleteActivityAsync(int id) => Record(("delete-activity", id), 0);

    public Task<SettingsDto> GetSettingsAsync() => Get(Settings);

    public Task<SettingsDto> SaveSettingsAsync(SettingsDto settings) => Record(settings, settings);

    public byte[]? Logo { get; set; }

    public Task<byte[]?> GetLogoAsync() => Get(Logo);

    public async Task UploadLogoAsync(byte[] content)
    {
        await Record(("upload-logo", content.Length), 0);
        Logo = content;
    }

    public async Task DeleteLogoAsync()
    {
        await Record("delete-logo", 0);
        Logo = null;
    }

    public IBoardLive CreateBoardLive() => Live;

    public Task<IReadOnlyList<ColumnDto>> GetColumnsAsync()
    {
        ColumnLoads++;
        return Get<IReadOnlyList<ColumnDto>>(Columns.OrderBy(c => c.Position).ToList());
    }

    public Task<ColumnDto> SaveColumnAsync(int? id, SaveNameRequest request) =>
        Record(("save-column", id, request), new ColumnDto(id ?? Columns.Count + 1, request.Name, Columns.Count));

    public Task<ColumnDto> SetColumnFlagsAsync(int id, SetColumnFlagsRequest request) =>
        Record(("set-column-flags", id, request), Columns.Single(c => c.Id == id) with { IsDone = request.IsDone, IsApproved = request.IsApproved });

    public string ServerAddress => "http://test.local/";

    public Task<bool> IsServerReachableAsync() => Task.FromResult(ServerReachable);

    public Task<DatabaseStatusDto> GetDatabaseStatusAsync() => Get(new DatabaseStatusDto(DatabaseOnline));

    public Task<StorageStatusDto> GetStorageStatusAsync() => Get(new StorageStatusDto(StorageOnline, StorageConfigured));

    public Task DeleteColumnAsync(int id) => Record(("delete-column", id), 0);

    public Task ReorderColumnsAsync(ReorderRequest request) => Record(request, 0);

    public Task<IReadOnlyList<JobDto>> GetJobsAsync(int? customerId) =>
        Get<IReadOnlyList<JobDto>>(Jobs.Where(j => !j.Archived && (customerId is null || j.CustomerId == customerId)).ToList());

    public Task<IReadOnlyList<JobDto>> GetArchivedJobsAsync() => Get<IReadOnlyList<JobDto>>(Jobs.Where(j => j.Archived).ToList());

    public Task<JobDto> ArchiveJobAsync(int id, int version) =>
        Record(("archive-job", id, version), Jobs.Single(j => j.Id == id) with { Archived = true, Version = version + 1 });

    public Task<JobDto> RestoreJobAsync(int id, int version) =>
        Record(("restore-job", id, version), Jobs.Single(j => j.Id == id) with { Archived = false, Version = version + 1 });

    public Task DeleteJobAsync(int id, bool deleteFolder) => Record(("delete-job", id, deleteFolder), 0);

    public Task<JobDto> CreateJobAsync(SaveJobRequest request) =>
        Record(request, Job(Jobs.Count + 1, request));

    public Task<JobDto> UpdateJobAsync(int id, UpdateJobRequest request) =>
        Record((id, request), Job(id, request.Job) with { Version = request.Version + 1 });

    public Task<JobDto> MoveJobAsync(int id, MoveJobRequest request) =>
        Record((id, request), Jobs.Single(j => j.Id == id) with { ColumnId = request.ColumnId, Position = request.Position, Version = request.Version + 1 });

    public Task<IReadOnlyList<OfferDto>> GetOffersAsync(int jobId) =>
        Get<IReadOnlyList<OfferDto>>(Offers.Where(o => o.JobId == jobId).OrderBy(o => o.VersionNo).ToList());

    public Task<OfferDto> CreateOfferAsync(int jobId, CreateOfferRequest request)
    {
        var source = Offers.FirstOrDefault(o => o.Id == request.CopyFromOfferId);
        var created = new OfferDto(Offers.Count + 100, jobId, Offers.Count(o => o.JobId == jobId) + 1, OfferStatus.Draft, source?.Note,
            DateTime.UtcNow, null, source?.Rows ?? [], source?.Subtotal ?? 0, source?.Vat ?? 0, source?.Total ?? 0, 1);
        return Record((jobId, request), created);
    }

    public Task<OfferDto> UpdateOfferAsync(int id, UpdateOfferRequest request) =>
        Record((id, request), Offers.Single(o => o.Id == id) with { Note = request.Note, Version = request.Version + 1 });

    public Task<OfferDto> SetOfferStatusAsync(int id, SetOfferStatusRequest request) =>
        Record((id, request), Offers.Single(o => o.Id == id) with { Status = request.Status, Version = request.Version + 1 });

    public Task DeleteOfferAsync(int id, int version) => Record(("delete-offer", id, version), 0);

    public byte[] Pdf { get; set; } = "%PDF"u8.ToArray();

    public Task<byte[]> GetOfferPdfAsync(int id) => Record(("pdf", id), Pdf);

    public Func<DateOnly?, Task<IReadOnlyList<TimeEntryDto>>>? TimeEntriesResponse { get; set; }

    public Task<IReadOnlyList<TimeEntryDto>> GetTimeEntriesAsync(int? userId, int? jobId, DateOnly? from, DateOnly? to) =>
        TimeEntriesResponse?.Invoke(from) ?? Get<IReadOnlyList<TimeEntryDto>>(TimeEntries
            .Where(e => (userId is null || e.UserId == userId) && (jobId is null || e.JobId == jobId) && (from is null || e.Date >= from) && (to is null || e.Date <= to))
            .ToList());

    public Task<TimeEntryDto> CreateTimeEntryAsync(SaveTimeEntryRequest request)
    {
        var created = TimeEntry(TimeEntries.Count + 100, request, 1);
        TimeEntries.Add(created);
        return Record(request, created);
    }

    public Task<TimeEntryDto> UpdateTimeEntryAsync(int id, UpdateTimeEntryRequest request) =>
        Record((id, request), TimeEntry(id, request.Entry, request.Version + 1));

    public Task DeleteTimeEntryAsync(int id, int version) => Record(("delete-time-entry", id, version), 0);

    public List<int?> JobHoursRequests { get; } = [];

    public Task<IReadOnlyList<JobHoursDto>> GetJobHoursAsync(int? jobId)
    {
        JobHoursRequests.Add(jobId);
        return Get<IReadOnlyList<JobHoursDto>>(JobHours.Where(h => jobId is null || h.JobId == jobId).ToList());
    }

    public Dictionary<string, List<FileDto>> Files { get; } = [];
    public HashSet<string> FailingFolders { get; } = [];
    public List<JobLinkDto> Links { get; } = [];
    public byte[] FileContent { get; set; } = [1, 2, 3];

    public Task<IReadOnlyList<FileDto>> GetFilesAsync(int jobId, string folder) =>
        FailingFolders.Contains(folder)
            ? Task.FromException<IReadOnlyList<FileDto>>(new ApiException(System.Net.HttpStatusCode.BadGateway))
            : Get<IReadOnlyList<FileDto>>(Files.GetValueOrDefault(folder)?.ToList() ?? []);

    public Task<FileDto> UploadFileAsync(int jobId, string folder, string fileName, byte[] content)
    {
        var uploaded = new FileDto(fileName, content.Length, DateTime.UtcNow, null, null, null);
        Calls.Add(("upload", jobId, folder, fileName, content.Length));
        if (NextError is { } error)
        {
            NextError = null;
            return Task.FromException<FileDto>(error);
        }

        if (!Files.TryGetValue(folder, out var files)) Files[folder] = files = [];
        files.Add(uploaded);
        return Task.FromResult(uploaded);
    }

    public Task<byte[]> DownloadFileAsync(int jobId, string folder, string name) => Record(("download", jobId, folder, name), FileContent);

    public Dictionary<string, List<StorageItemDto>> Storage { get; } = [];

    public Task<IReadOnlyList<StorageItemDto>> BrowseAsync(string path) =>
        Record<IReadOnlyList<StorageItemDto>>(("browse", path), Storage.GetValueOrDefault(path)?.ToList() ?? []);

    public Task<byte[]> DownloadStorageFileAsync(string path) => Record(("download-storage", path), FileContent);

    public Task DeleteFileAsync(int jobId, string folder, string name)
    {
        Files.GetValueOrDefault(folder)?.RemoveAll(f => f.Name == name);
        return Record(("delete-file", jobId, folder, name), 0);
    }

    public Task<IReadOnlyList<JobLinkDto>> GetLinksAsync(int jobId) => Get<IReadOnlyList<JobLinkDto>>(Links.Where(l => l.JobId == jobId).ToList());

    public Task<JobLinkDto> AddLinkAsync(int jobId, SaveJobLinkRequest request)
    {
        var link = new JobLinkDto(Links.Count + 1, jobId, request.Url, request.Description, DateTime.UtcNow);
        Links.Add(link);
        return Record(("add-link", jobId, request), link);
    }

    public Task DeleteLinkAsync(int id)
    {
        Links.RemoveAll(l => l.Id == id);
        return Record(("delete-link", id), 0);
    }

    public List<SupplierQuoteDto> SupplierQuotes { get; } = [];

    public Task<IReadOnlyList<SupplierQuoteDto>> GetSupplierQuotesAsync(int jobId) =>
        Get<IReadOnlyList<SupplierQuoteDto>>(SupplierQuotes.Where(q => q.JobId == jobId).ToList());

    public Task<SupplierQuoteDto> CreateSupplierQuoteAsync(int jobId, SaveSupplierQuoteRequest request)
    {
        var created = new SupplierQuoteDto(SupplierQuotes.Count + 1, jobId, request.Supplier, request.Amount, request.ValidUntil, request.FileName, request.Note, 1);
        SupplierQuotes.Add(created);
        return Record(("create-quote", jobId, request), created);
    }

    public Task<SupplierQuoteDto> UpdateSupplierQuoteAsync(int id, UpdateSupplierQuoteRequest request) =>
        Record(("update-quote", id, request), SupplierQuotes.Single(q => q.Id == id) with { Supplier = request.Quote.Supplier, Amount = request.Quote.Amount, Version = request.Version + 1 });

    public Task DeleteSupplierQuoteAsync(int id, int version)
    {
        SupplierQuotes.RemoveAll(q => q.Id == id);
        return Record(("delete-quote", id, version), 0);
    }

    public List<ExtraWorkDto> ExtraWorks { get; } = [];
    public List<ClaimDto> Claims { get; } = [];
    public List<StatusEntryDto> StatusEntries { get; } = [];
    public byte[] ReportPdf { get; set; } = "%PDF"u8.ToArray();
    public Exception? ReportError { get; set; }
    public string? ReportFileName { get; set; }

    public Task<IReadOnlyList<ExtraWorkDto>> GetExtraWorksAsync(int jobId) => Get<IReadOnlyList<ExtraWorkDto>>(ExtraWorks.Where(e => e.JobId == jobId).ToList());

    public Task<ExtraWorkDto> CreateExtraWorkAsync(int jobId, SaveExtraWorkRequest request)
    {
        var created = new ExtraWorkDto(ExtraWorks.Count + 1, jobId, request.Description, request.Hours, request.Amount, ExtraWorkStatus.Proposed, 1, "Anna", DateTime.UtcNow, 1);
        ExtraWorks.Add(created);
        return Record(("create-extra", jobId, request), created);
    }

    public Task<ExtraWorkDto> UpdateExtraWorkAsync(int id, UpdateExtraWorkRequest request) =>
        Record(("update-extra", id, request), ExtraWorks.Single(e => e.Id == id) with { Description = request.Extra.Description, Hours = request.Extra.Hours, Amount = request.Extra.Amount, Version = request.Version + 1 });

    public Task<ExtraWorkDto> SetExtraWorkStatusAsync(int id, SetExtraWorkStatusRequest request)
    {
        var updated = ExtraWorks.Single(e => e.Id == id) with { Status = request.Status, Version = request.Version + 1 };
        ExtraWorks[ExtraWorks.FindIndex(e => e.Id == id)] = updated;
        return Record(("extra-status", id, request), updated);
    }

    public Task DeleteExtraWorkAsync(int id, int version)
    {
        ExtraWorks.RemoveAll(e => e.Id == id);
        return Record(("delete-extra", id, version), 0);
    }

    public Task<IReadOnlyList<ClaimDto>> GetClaimsAsync(int jobId) => Get<IReadOnlyList<ClaimDto>>(Claims.Where(c => c.JobId == jobId).ToList());

    public Task<ClaimDto> CreateClaimAsync(int jobId, SaveClaimRequest request)
    {
        var created = new ClaimDto(Claims.Count + 1, jobId, request.Description, request.Cause, request.Action, request.Cost, 1, "Anna", DateTime.UtcNow, 1);
        Claims.Add(created);
        return Record(("create-claim", jobId, request), created);
    }

    public Task<ClaimDto> UpdateClaimAsync(int id, UpdateClaimRequest request) =>
        Record(("update-claim", id, request), Claims.Single(c => c.Id == id) with { Description = request.Claim.Description, Cause = request.Claim.Cause, Action = request.Claim.Action, Cost = request.Claim.Cost, Version = request.Version + 1 });

    public Task DeleteClaimAsync(int id, int version)
    {
        Claims.RemoveAll(c => c.Id == id);
        return Record(("delete-claim", id, version), 0);
    }

    public Task<IReadOnlyList<StatusEntryDto>> GetStatusEntriesAsync(int jobId) => Get<IReadOnlyList<StatusEntryDto>>(StatusEntries.Where(e => e.JobId == jobId).ToList());

    public Task<StatusEntryDto> CreateStatusEntryAsync(int jobId, SaveStatusEntryRequest request)
    {
        var created = new StatusEntryDto(StatusEntries.Count + 1, jobId, request.Date, request.Text, 1, "Anna", [], DateTime.UtcNow, 1);
        StatusEntries.Add(created);
        return Record(("create-entry", jobId, request), created);
    }

    public Task<StatusEntryDto> UpdateStatusEntryAsync(int id, UpdateStatusEntryRequest request) =>
        Record(("update-entry", id, request), StatusEntries.Single(e => e.Id == id) with { Date = request.Entry.Date, Text = request.Entry.Text, Version = request.Version + 1 });

    public Task DeleteStatusEntryAsync(int id, int version)
    {
        StatusEntries.RemoveAll(e => e.Id == id);
        return Record(("delete-entry", id, version), 0);
    }

    public Task<FileDto> UploadStatusImageAsync(int entryId, string fileName, byte[] content)
    {
        var index = StatusEntries.FindIndex(e => e.Id == entryId);
        if (index >= 0) StatusEntries[index] = StatusEntries[index] with { Images = [.. StatusEntries[index].Images, $"{entryId}-{fileName}"] };
        return Record(("upload-image", entryId, fileName, content.Length), new FileDto($"{entryId}-{fileName}", content.Length, DateTime.UtcNow, null, null, null));
    }

    public Task<byte[]> DownloadStatusImageAsync(int entryId, string name) => Record(("download-image", entryId, name), FileContent);

    public Task DeleteStatusImageAsync(int entryId, string name)
    {
        var index = StatusEntries.FindIndex(e => e.Id == entryId);
        if (index >= 0) StatusEntries[index] = StatusEntries[index] with { Images = StatusEntries[index].Images.Where(i => i != name).ToList() };
        return Record(("delete-image", entryId, name), 0);
    }

    public Task<byte[]> CreateStatusReportAsync(int jobId, StatusReportRequest request)
    {
        if (ReportError is { } error) return Task.FromException<byte[]>(error);
        if (ReportFileName is { } name)
        {
            if (!Files.TryGetValue("reports", out var reports)) Files["reports"] = reports = [];
            reports.Add(new FileDto(name, ReportPdf.Length, DateTime.UtcNow, null, null, null));
        }

        return Record(("report", jobId, request.EntryIds), ReportPdf);
    }

    private TimeEntryDto TimeEntry(int id, SaveTimeEntryRequest r, int version)
    {
        var job = Jobs.FirstOrDefault(j => j.Id == r.JobId);
        return new(id, r.UserId ?? 0, Users.FirstOrDefault(u => u.Id == r.UserId)?.Name ?? "", r.JobId, job?.Number ?? "", job?.Title ?? "",
            r.Date, r.Hours, r.Activity, r.Comment, version);
    }

    private JobDto Job(int id, SaveJobRequest r) =>
        new(id, $"1001-2611-{id:D2}", r.CustomerId, Customers.FirstOrDefault(c => c.Id == r.CustomerId)?.Name ?? "", r.Title, r.Description,
            r.CategoryId, r.ResponsibleUserId, r.StartDate, r.DeliveryDate, Columns.FirstOrDefault()?.Id ?? 1, 0, 1);
}

public sealed class FakeBoardLive : IBoardLive
{
    public event Action? Changed;

    public event Action<BoardPresence>? PresenceChanged;

    public string? ConnectionId { get; set; } = "me";

    public int Starts { get; private set; }

    public int Disposals { get; private set; }

    public List<int?> Views { get; } = [];

    public List<(int JobId, int ColumnId)> Drags { get; } = [];

    public int DragEnds { get; private set; }

    public void RaiseChanged() => Changed?.Invoke();

    public void RaisePresence(BoardPresence presence) => PresenceChanged?.Invoke(presence);

    public Task StartAsync()
    {
        Starts++;
        return Task.CompletedTask;
    }

    public Task ViewAsync(int? jobId)
    {
        Views.Add(jobId);
        return Task.CompletedTask;
    }

    public Task DragAsync(int jobId, int columnId)
    {
        Drags.Add((jobId, columnId));
        return Task.CompletedTask;
    }

    public Task EndDragAsync()
    {
        DragEnds++;
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        Disposals++;
        return ValueTask.CompletedTask;
    }
}
