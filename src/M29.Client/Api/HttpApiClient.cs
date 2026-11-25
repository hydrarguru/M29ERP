using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization.Metadata;
using M29.Contracts;

namespace M29.Client.Api;

public sealed class HttpApiClient(HttpClient http) : IApiClient
{
    private static ClientJson Json => ClientJson.Default;

    public event Action? Unauthorized;

    public async Task<LoginResponse> LoginAsync(LoginRequest request)
    {
        var response = await http.PostAsJsonAsync("api/auth/login", request, Json.LoginRequest);
        if (!response.IsSuccessStatusCode) throw new ApiException(response.StatusCode);
        var login = (await response.Content.ReadFromJsonAsync(Json.LoginResponse))!;
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        return login;
    }

    public void Logout() => http.DefaultRequestHeaders.Authorization = null;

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

    public Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync() => GetAsync("api/categories", Json.IReadOnlyListCategoryDto);

    public Task<CategoryDto> SaveCategoryAsync(int? id, SaveNameRequest request) =>
        SendAsync(id is null ? HttpMethod.Post : HttpMethod.Put, id is null ? "api/categories" : $"api/categories/{id}",
            JsonContent.Create(request, Json.SaveNameRequest), Json.CategoryDto);

    public Task DeleteCategoryAsync(int id) => SendAsync(HttpMethod.Delete, $"api/categories/{id}", null);

    public Task<IReadOnlyList<ColumnDto>> GetColumnsAsync() => GetAsync("api/columns", Json.IReadOnlyListColumnDto);

    public Task<ColumnDto> SaveColumnAsync(int? id, SaveNameRequest request) =>
        SendAsync(id is null ? HttpMethod.Post : HttpMethod.Put, id is null ? "api/columns" : $"api/columns/{id}",
            JsonContent.Create(request, Json.SaveNameRequest), Json.ColumnDto);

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

    public Task<IReadOnlyList<OfferDto>> GetOffersAsync(int jobId) => GetAsync($"api/jobs/{jobId}/offers", Json.IReadOnlyListOfferDto);

    public Task<OfferDto> CreateOfferAsync(int jobId, CreateOfferRequest request) =>
        SendAsync(HttpMethod.Post, $"api/jobs/{jobId}/offers", JsonContent.Create(request, Json.CreateOfferRequest), Json.OfferDto);

    public Task<OfferDto> UpdateOfferAsync(int id, UpdateOfferRequest request) =>
        SendAsync(HttpMethod.Put, $"api/offers/{id}", JsonContent.Create(request, Json.UpdateOfferRequest), Json.OfferDto);

    public Task<OfferDto> SetOfferStatusAsync(int id, SetOfferStatusRequest request) =>
        SendAsync(HttpMethod.Post, $"api/offers/{id}/status", JsonContent.Create(request, Json.SetOfferStatusRequest), Json.OfferDto);

    public Task DeleteOfferAsync(int id, int version) => SendAsync(HttpMethod.Delete, $"api/offers/{id}?version={version}", null);

    public async Task<byte[]> GetOfferPdfAsync(int id) =>
        await (await SendAsync(HttpMethod.Get, $"api/offers/{id}/pdf", null)).Content.ReadAsByteArrayAsync();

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

    public Task DeleteFileAsync(int jobId, string folder, string name) =>
        SendAsync(HttpMethod.Delete, $"api/jobs/{jobId}/files/{folder}/{Uri.EscapeDataString(name)}", null);

    public Task<IReadOnlyList<JobLinkDto>> GetLinksAsync(int jobId) => GetAsync($"api/jobs/{jobId}/links", Json.IReadOnlyListJobLinkDto);

    public Task<JobLinkDto> AddLinkAsync(int jobId, SaveJobLinkRequest request) =>
        SendAsync(HttpMethod.Post, $"api/jobs/{jobId}/links", JsonContent.Create(request, Json.SaveJobLinkRequest), Json.JobLinkDto);

    public Task DeleteLinkAsync(int id) => SendAsync(HttpMethod.Delete, $"api/links/{id}", null);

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
        if (response.StatusCode == HttpStatusCode.Unauthorized) Unauthorized?.Invoke();
        if (!response.IsSuccessStatusCode) throw new ApiException(response.StatusCode);
        return response;
    }
}
