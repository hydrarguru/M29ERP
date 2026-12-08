using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using M29.Contracts;

namespace M29.Client.Api;

public sealed class HttpApiClient(HttpClient http, ISessionStore? sessionStore = null) : IApiClient
{
    private static ClientJson Json => ClientJson.Default;

    public event Action? Unauthorized;

    public async Task<LoginResponse> LoginAsync(LoginRequest request)
    {
        var response = await http.PostAsJsonAsync("api/auth/login", request, Json.LoginRequest);
        if (!response.IsSuccessStatusCode) throw new ApiException(response.StatusCode);
        var login = (await response.Content.ReadFromJsonAsync(Json.LoginResponse))!;
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        sessionStore?.Save(JsonSerializer.Serialize(login, Json.LoginResponse));
        return login;
    }

    public UserDto? RestoreSession()
    {
        if (sessionStore?.Load() is not { } saved) return null;
        try
        {
            var login = JsonSerializer.Deserialize(saved, Json.LoginResponse);
            if (login is null) return null;
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
            return login.User;
        }
        catch (JsonException)
        {
            sessionStore.Clear();
            return null;
        }
    }

    public void Logout()
    {
        http.DefaultRequestHeaders.Authorization = null;
        sessionStore?.Clear();
    }

    public string ServerAddress => http.BaseAddress?.ToString() ?? "okänd";

    public async Task<bool> IsServerReachableAsync()
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var response = await http.GetAsync("api/health", timeout.Token);
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            return false;
        }
    }

    public Task<IReadOnlyList<UserDto>> GetUsersAsync(bool activeOnly) => GetAsync($"api/users?activeOnly={activeOnly}", Json.IReadOnlyListUserDto);

    public Task<UserDto> CreateUserAsync(CreateUserRequest request) =>
        SendAsync(HttpMethod.Post, "api/users", JsonContent.Create(request, Json.CreateUserRequest), Json.UserDto);

    public Task<UserDto> UpdateUserAsync(int id, UpdateUserRequest request) =>
        SendAsync(HttpMethod.Put, $"api/users/{id}", JsonContent.Create(request, Json.UpdateUserRequest), Json.UserDto);

    public Task<IReadOnlyList<CustomerDto>> GetCustomersAsync() => GetAsync("api/customers", Json.IReadOnlyListCustomerDto);

    public Task<CustomerDto> SaveCustomerAsync(int? id, SaveCustomerRequest request) =>
        SendAsync(id is null ? HttpMethod.Post : HttpMethod.Put, id is null ? "api/customers" : $"api/customers/{id}",
            JsonContent.Create(request, Json.SaveCustomerRequest), Json.CustomerDto);

    public Task DeleteCustomerAsync(int id) => SendAsync(HttpMethod.Delete, $"api/customers/{id}", null);

    public Task<CustomerDto> ArchiveCustomerAsync(int id) => SendAsync(HttpMethod.Post, $"api/customers/{id}/archive", null, Json.CustomerDto);

    public Task<CustomerDto> RestoreCustomerAsync(int id) => SendAsync(HttpMethod.Post, $"api/customers/{id}/restore", null, Json.CustomerDto);

    public Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync() => GetAsync("api/categories", Json.IReadOnlyListCategoryDto);

    public Task<CategoryDto> SaveCategoryAsync(int? id, SaveNameRequest request) =>
        SendAsync(id is null ? HttpMethod.Post : HttpMethod.Put, id is null ? "api/categories" : $"api/categories/{id}",
            JsonContent.Create(request, Json.SaveNameRequest), Json.CategoryDto);

    public Task DeleteCategoryAsync(int id) => SendAsync(HttpMethod.Delete, $"api/categories/{id}", null);

    public Task<IReadOnlyList<ActivityDto>> GetActivitiesAsync() => GetAsync("api/activities", Json.IReadOnlyListActivityDto);

    public Task<ActivityDto> SaveActivityAsync(int? id, SaveNameRequest request) =>
        SendAsync(id is null ? HttpMethod.Post : HttpMethod.Put, id is null ? "api/activities" : $"api/activities/{id}",
            JsonContent.Create(request, Json.SaveNameRequest), Json.ActivityDto);

    public Task DeleteActivityAsync(int id) => SendAsync(HttpMethod.Delete, $"api/activities/{id}", null);

    public Task<IReadOnlyList<ColumnDto>> GetColumnsAsync() => GetAsync("api/columns", Json.IReadOnlyListColumnDto);

    public Task<ColumnDto> SaveColumnAsync(int? id, SaveNameRequest request) =>
        SendAsync(id is null ? HttpMethod.Post : HttpMethod.Put, id is null ? "api/columns" : $"api/columns/{id}",
            JsonContent.Create(request, Json.SaveNameRequest), Json.ColumnDto);

    public Task<SettingsDto> GetSettingsAsync() => GetAsync("api/settings", Json.SettingsDto);

    public Task<SettingsDto> SaveSettingsAsync(SettingsDto settings) =>
        SendAsync(HttpMethod.Put, "api/settings", JsonContent.Create(settings, Json.SettingsDto), Json.SettingsDto);

    public async Task<byte[]?> GetLogoAsync()
    {
        try
        {
            return await (await SendAsync(HttpMethod.Get, "api/settings/logo", null)).Content.ReadAsByteArrayAsync();
        }
        catch (ApiException e) when (e.Status == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public Task UploadLogoAsync(byte[] content) => SendAsync(HttpMethod.Put, "api/settings/logo", new ByteArrayContent(content));

    public Task DeleteLogoAsync() => SendAsync(HttpMethod.Delete, "api/settings/logo", null);

    public IBoardLive CreateBoardLive() =>
        new SignalRBoardLive(new Uri(http.BaseAddress!, "api/hubs/board"), () => http.DefaultRequestHeaders.Authorization?.Parameter);

    public Task<StorageStatusDto> GetStorageStatusAsync() => GetAsync("api/status/storage", Json.StorageStatusDto);

    public Task<DatabaseStatusDto> GetDatabaseStatusAsync() => GetAsync("api/status/database", Json.DatabaseStatusDto);

    public Task<ColumnDto> SetColumnFlagsAsync(int id, SetColumnFlagsRequest request) =>
        SendAsync(HttpMethod.Put, $"api/columns/{id}/flags", JsonContent.Create(request, Json.SetColumnFlagsRequest), Json.ColumnDto);

    public Task DeleteColumnAsync(int id) => SendAsync(HttpMethod.Delete, $"api/columns/{id}", null);

    public Task ReorderColumnsAsync(ReorderRequest request) =>
        SendAsync(HttpMethod.Put, "api/columns/order", JsonContent.Create(request, Json.ReorderRequest));

    public Task<IReadOnlyList<JobDto>> GetJobsAsync(int? customerId) =>
        GetAsync(customerId is null ? "api/jobs" : $"api/jobs?customerId={customerId}", Json.IReadOnlyListJobDto);

    public Task<JobDto> CreateJobAsync(SaveJobRequest request) =>
        SendAsync(HttpMethod.Post, "api/jobs", JsonContent.Create(request, Json.SaveJobRequest), Json.JobDto);

    public Task<JobDto> UpdateJobAsync(int id, UpdateJobRequest request) =>
        SendAsync(HttpMethod.Put, $"api/jobs/{id}", JsonContent.Create(request, Json.UpdateJobRequest), Json.JobDto);

    public Task<JobDto> MoveJobAsync(int id, MoveJobRequest request) =>
        SendAsync(HttpMethod.Post, $"api/jobs/{id}/move", JsonContent.Create(request, Json.MoveJobRequest), Json.JobDto);

    public Task<IReadOnlyList<JobDto>> GetArchivedJobsAsync() => GetAsync("api/jobs?archived=true", Json.IReadOnlyListJobDto);

    public Task<JobDto> ArchiveJobAsync(int id, int version) =>
        SendAsync(HttpMethod.Post, $"api/jobs/{id}/archive", JsonContent.Create(new JobVersionRequest(version), Json.JobVersionRequest), Json.JobDto);

    public Task<JobDto> RestoreJobAsync(int id, int version) =>
        SendAsync(HttpMethod.Post, $"api/jobs/{id}/restore", JsonContent.Create(new JobVersionRequest(version), Json.JobVersionRequest), Json.JobDto);

    public Task DeleteJobAsync(int id, bool deleteFolder) =>
        SendAsync(HttpMethod.Delete, deleteFolder ? $"api/jobs/{id}?deleteFolder=true" : $"api/jobs/{id}", null);

    public Task<IReadOnlyList<OfferDto>> GetOffersAsync(int jobId) => GetAsync($"api/jobs/{jobId}/offers", Json.IReadOnlyListOfferDto);

    public Task<OfferDto> CreateOfferAsync(int jobId, CreateOfferRequest request) =>
        SendAsync(HttpMethod.Post, $"api/jobs/{jobId}/offers", JsonContent.Create(request, Json.CreateOfferRequest), Json.OfferDto);

    public Task<OfferDto> UpdateOfferAsync(int id, UpdateOfferRequest request) =>
        SendAsync(HttpMethod.Put, $"api/offers/{id}", JsonContent.Create(request, Json.UpdateOfferRequest), Json.OfferDto);

    public Task<OfferDto> SetOfferStatusAsync(int id, SetOfferStatusRequest request) =>
        SendAsync(HttpMethod.Post, $"api/offers/{id}/status", JsonContent.Create(request, Json.SetOfferStatusRequest), Json.OfferDto);

    public Task DeleteOfferAsync(int id, int version) => SendAsync(HttpMethod.Delete, $"api/offers/{id}?version={version}", null);

    public async Task<byte[]> GetOfferPdfAsync(int id)
    {
        using var response = await SendAsync(HttpMethod.Get, $"api/offers/{id}/pdf", null);
        return await response.Content.ReadAsByteArrayAsync();
    }

    public Task<IReadOnlyList<TimeEntryDto>> GetTimeEntriesAsync(int? userId, int? jobId, DateOnly? from, DateOnly? to) =>
        GetAsync("api/time-entries" + Query(("userId", userId?.ToString()), ("jobId", jobId?.ToString()), ("from", from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("to", to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))),
            Json.IReadOnlyListTimeEntryDto);

    public Task<TimeEntryDto> CreateTimeEntryAsync(SaveTimeEntryRequest request) =>
        SendAsync(HttpMethod.Post, "api/time-entries", JsonContent.Create(request, Json.SaveTimeEntryRequest), Json.TimeEntryDto);

    public Task<TimeEntryDto> UpdateTimeEntryAsync(int id, UpdateTimeEntryRequest request) =>
        SendAsync(HttpMethod.Put, $"api/time-entries/{id}", JsonContent.Create(request, Json.UpdateTimeEntryRequest), Json.TimeEntryDto);

    public Task DeleteTimeEntryAsync(int id, int version) => SendAsync(HttpMethod.Delete, $"api/time-entries/{id}?version={version}", null);

    public Task<IReadOnlyList<JobHoursDto>> GetJobHoursAsync(int? jobId) => GetAsync("api/jobs/hours" + Query(("jobId", jobId?.ToString())), Json.IReadOnlyListJobHoursDto);

    public Task<IReadOnlyList<FileDto>> GetFilesAsync(int jobId, string folder) => GetAsync($"api/jobs/{jobId}/files/{folder}", Json.IReadOnlyListFileDto);

    public Task<FileDto> UploadFileAsync(int jobId, string folder, string fileName, byte[] content) =>
        SendAsync(HttpMethod.Post, $"api/jobs/{jobId}/files/{folder}", new MultipartFormDataContent { { new ByteArrayContent(content), "file", fileName } }, Json.FileDto);

    public async Task<byte[]> DownloadFileAsync(int jobId, string folder, string name) =>
        await (await SendAsync(HttpMethod.Get, $"api/jobs/{jobId}/files/{folder}/{Uri.EscapeDataString(name)}", null)).Content.ReadAsByteArrayAsync();

    public Task<IReadOnlyList<StorageItemDto>> BrowseAsync(string path) =>
        GetAsync($"api/browse?path={Uri.EscapeDataString(path)}", Json.IReadOnlyListStorageItemDto);

    public async Task<byte[]> DownloadStorageFileAsync(string path) =>
        await (await SendAsync(HttpMethod.Get, $"api/browse/file?path={Uri.EscapeDataString(path)}", null)).Content.ReadAsByteArrayAsync();

    public Task DeleteFileAsync(int jobId, string folder, string name) =>
        SendAsync(HttpMethod.Delete, $"api/jobs/{jobId}/files/{folder}/{Uri.EscapeDataString(name)}", null);

    public Task<IReadOnlyList<JobLinkDto>> GetLinksAsync(int jobId) => GetAsync($"api/jobs/{jobId}/links", Json.IReadOnlyListJobLinkDto);

    public Task<JobLinkDto> AddLinkAsync(int jobId, SaveJobLinkRequest request) =>
        SendAsync(HttpMethod.Post, $"api/jobs/{jobId}/links", JsonContent.Create(request, Json.SaveJobLinkRequest), Json.JobLinkDto);

    public Task DeleteLinkAsync(int id) => SendAsync(HttpMethod.Delete, $"api/links/{id}", null);

    public Task<IReadOnlyList<SupplierQuoteDto>> GetSupplierQuotesAsync(int jobId) => GetAsync($"api/jobs/{jobId}/supplier-quotes", Json.IReadOnlyListSupplierQuoteDto);

    public Task<SupplierQuoteDto> CreateSupplierQuoteAsync(int jobId, SaveSupplierQuoteRequest request) =>
        SendAsync(HttpMethod.Post, $"api/jobs/{jobId}/supplier-quotes", JsonContent.Create(request, Json.SaveSupplierQuoteRequest), Json.SupplierQuoteDto);

    public Task<SupplierQuoteDto> UpdateSupplierQuoteAsync(int id, UpdateSupplierQuoteRequest request) =>
        SendAsync(HttpMethod.Put, $"api/supplier-quotes/{id}", JsonContent.Create(request, Json.UpdateSupplierQuoteRequest), Json.SupplierQuoteDto);

    public Task DeleteSupplierQuoteAsync(int id, int version) => SendAsync(HttpMethod.Delete, $"api/supplier-quotes/{id}?version={version}", null);

    public Task<IReadOnlyList<ExtraWorkDto>> GetExtraWorksAsync(int jobId) => GetAsync($"api/jobs/{jobId}/extra-works", Json.IReadOnlyListExtraWorkDto);

    public Task<ExtraWorkDto> CreateExtraWorkAsync(int jobId, SaveExtraWorkRequest request) =>
        SendAsync(HttpMethod.Post, $"api/jobs/{jobId}/extra-works", JsonContent.Create(request, Json.SaveExtraWorkRequest), Json.ExtraWorkDto);

    public Task<ExtraWorkDto> UpdateExtraWorkAsync(int id, UpdateExtraWorkRequest request) =>
        SendAsync(HttpMethod.Put, $"api/extra-works/{id}", JsonContent.Create(request, Json.UpdateExtraWorkRequest), Json.ExtraWorkDto);

    public Task<ExtraWorkDto> SetExtraWorkStatusAsync(int id, SetExtraWorkStatusRequest request) =>
        SendAsync(HttpMethod.Post, $"api/extra-works/{id}/status", JsonContent.Create(request, Json.SetExtraWorkStatusRequest), Json.ExtraWorkDto);

    public Task DeleteExtraWorkAsync(int id, int version) => SendAsync(HttpMethod.Delete, $"api/extra-works/{id}?version={version}", null);

    public Task<IReadOnlyList<ClaimDto>> GetClaimsAsync(int jobId) => GetAsync($"api/jobs/{jobId}/claims", Json.IReadOnlyListClaimDto);

    public Task<ClaimDto> CreateClaimAsync(int jobId, SaveClaimRequest request) =>
        SendAsync(HttpMethod.Post, $"api/jobs/{jobId}/claims", JsonContent.Create(request, Json.SaveClaimRequest), Json.ClaimDto);

    public Task<ClaimDto> UpdateClaimAsync(int id, UpdateClaimRequest request) =>
        SendAsync(HttpMethod.Put, $"api/claims/{id}", JsonContent.Create(request, Json.UpdateClaimRequest), Json.ClaimDto);

    public Task DeleteClaimAsync(int id, int version) => SendAsync(HttpMethod.Delete, $"api/claims/{id}?version={version}", null);

    public Task<IReadOnlyList<StatusEntryDto>> GetStatusEntriesAsync(int jobId) => GetAsync($"api/jobs/{jobId}/status-entries", Json.IReadOnlyListStatusEntryDto);

    public Task<StatusEntryDto> CreateStatusEntryAsync(int jobId, SaveStatusEntryRequest request) =>
        SendAsync(HttpMethod.Post, $"api/jobs/{jobId}/status-entries", JsonContent.Create(request, Json.SaveStatusEntryRequest), Json.StatusEntryDto);

    public Task<StatusEntryDto> UpdateStatusEntryAsync(int id, UpdateStatusEntryRequest request) =>
        SendAsync(HttpMethod.Put, $"api/status-entries/{id}", JsonContent.Create(request, Json.UpdateStatusEntryRequest), Json.StatusEntryDto);

    public Task DeleteStatusEntryAsync(int id, int version) => SendAsync(HttpMethod.Delete, $"api/status-entries/{id}?version={version}", null);

    public Task<FileDto> UploadStatusImageAsync(int entryId, string fileName, byte[] content) =>
        SendAsync(HttpMethod.Post, $"api/status-entries/{entryId}/images", new MultipartFormDataContent { { new ByteArrayContent(content), "file", fileName } }, Json.FileDto);

    public async Task<byte[]> DownloadStatusImageAsync(int entryId, string name) =>
        await (await SendAsync(HttpMethod.Get, $"api/status-entries/{entryId}/images/{Uri.EscapeDataString(name)}", null)).Content.ReadAsByteArrayAsync();

    public Task DeleteStatusImageAsync(int entryId, string name) =>
        SendAsync(HttpMethod.Delete, $"api/status-entries/{entryId}/images/{Uri.EscapeDataString(name)}", null);

    public async Task<byte[]> CreateStatusReportAsync(int jobId, StatusReportRequest request) =>
        await (await SendAsync(HttpMethod.Post, $"api/jobs/{jobId}/status-reports/pdf", JsonContent.Create(request, Json.StatusReportRequest))).Content.ReadAsByteArrayAsync();

    private static string Query(params (string Name, string? Value)[] parameters) =>
        string.Concat(parameters.Where(p => p.Value is not null).Select((p, i) => $"{(i == 0 ? '?' : '&')}{p.Name}={p.Value}"));

    private Task<T> GetAsync<T>(string path, JsonTypeInfo<T> result) => SendAsync(HttpMethod.Get, path, null, result);

    private async Task<T> SendAsync<T>(HttpMethod method, string path, HttpContent? content, JsonTypeInfo<T> result)
    {
        var response = await SendAsync(method, path, content);
        return (await response.Content.ReadFromJsonAsync(result))!;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, HttpContent? content)
    {
        using var request = new HttpRequestMessage(method, path) { Content = content };
        var response = await http.SendAsync(request);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            sessionStore?.Clear();
            Unauthorized?.Invoke();
        }
        if (!response.IsSuccessStatusCode) throw new ApiException(response.StatusCode);
        return response;
    }
}
