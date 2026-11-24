using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using M29.Contracts;

namespace M29.Client.Api;

public sealed class HttpApiClient(HttpClient http) : IApiClient
{
    public event Action? Unauthorized;

    public async Task<LoginResponse> LoginAsync(LoginRequest request)
    {
        var response = await http.PostAsJsonAsync("api/auth/login", request);
        if (!response.IsSuccessStatusCode) throw new ApiException(response.StatusCode);
        var login = (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        return login;
    }

    public void Logout() => http.DefaultRequestHeaders.Authorization = null;

    public Task<IReadOnlyList<UserDto>> GetUsersAsync(bool activeOnly) => GetAsync<IReadOnlyList<UserDto>>($"api/users?activeOnly={activeOnly}");

    public Task<UserDto> CreateUserAsync(CreateUserRequest request) => SendAsync<UserDto>(HttpMethod.Post, "api/users", request);

    public Task<UserDto> UpdateUserAsync(int id, UpdateUserRequest request) => SendAsync<UserDto>(HttpMethod.Put, $"api/users/{id}", request);

    public Task<IReadOnlyList<CustomerDto>> GetCustomersAsync() => GetAsync<IReadOnlyList<CustomerDto>>("api/customers");

    public Task<CustomerDto> SaveCustomerAsync(int? id, SaveCustomerRequest request) =>
        id is null
            ? SendAsync<CustomerDto>(HttpMethod.Post, "api/customers", request)
            : SendAsync<CustomerDto>(HttpMethod.Put, $"api/customers/{id}", request);

    public Task DeleteCustomerAsync(int id) => SendAsync(HttpMethod.Delete, $"api/customers/{id}", null);

    public Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync() => GetAsync<IReadOnlyList<CategoryDto>>("api/categories");

    public Task<CategoryDto> SaveCategoryAsync(int? id, SaveNameRequest request) =>
        id is null
            ? SendAsync<CategoryDto>(HttpMethod.Post, "api/categories", request)
            : SendAsync<CategoryDto>(HttpMethod.Put, $"api/categories/{id}", request);

    public Task DeleteCategoryAsync(int id) => SendAsync(HttpMethod.Delete, $"api/categories/{id}", null);

    public Task<IReadOnlyList<ColumnDto>> GetColumnsAsync() => GetAsync<IReadOnlyList<ColumnDto>>("api/columns");

    public Task<ColumnDto> SaveColumnAsync(int? id, SaveNameRequest request) =>
        id is null
            ? SendAsync<ColumnDto>(HttpMethod.Post, "api/columns", request)
            : SendAsync<ColumnDto>(HttpMethod.Put, $"api/columns/{id}", request);

    public Task DeleteColumnAsync(int id) => SendAsync(HttpMethod.Delete, $"api/columns/{id}", null);

    public Task ReorderColumnsAsync(ReorderRequest request) => SendAsync(HttpMethod.Put, "api/columns/order", request);

    public Task<IReadOnlyList<JobDto>> GetJobsAsync(int? customerId) =>
        GetAsync<IReadOnlyList<JobDto>>(customerId is null ? "api/jobs" : $"api/jobs?customerId={customerId}");

    public Task<JobDto> CreateJobAsync(SaveJobRequest request) => SendAsync<JobDto>(HttpMethod.Post, "api/jobs", request);

    public Task<JobDto> UpdateJobAsync(int id, UpdateJobRequest request) => SendAsync<JobDto>(HttpMethod.Put, $"api/jobs/{id}", request);

    public Task<JobDto> MoveJobAsync(int id, MoveJobRequest request) => SendAsync<JobDto>(HttpMethod.Post, $"api/jobs/{id}/move", request);

    private Task<T> GetAsync<T>(string path) => SendAsync<T>(HttpMethod.Get, path, null);

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body)
    {
        var response = await SendAsync(method, path, body);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body, body.GetType()) };
        var response = await http.SendAsync(request);
        if (response.StatusCode == HttpStatusCode.Unauthorized) Unauthorized?.Invoke();
        if (!response.IsSuccessStatusCode) throw new ApiException(response.StatusCode);
        return response;
    }
}
