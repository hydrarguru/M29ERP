using M29.Client.Api;
using M29.Contracts;

namespace M29.Client.Tests;

public sealed class FakeApiClient : IApiClient
{
    public Func<LoginRequest, Task<LoginResponse>> Login { get; set; } = _ => throw new ApiException(System.Net.HttpStatusCode.Unauthorized);
    public List<UserDto> Users { get; } = [];
    public List<CustomerDto> Customers { get; } = [];
    public List<CategoryDto> Categories { get; } = [];
    public List<ColumnDto> Columns { get; } = [];
    public List<JobDto> Jobs { get; } = [];
    public List<object> Calls { get; } = [];
    public Exception? NextError { get; set; }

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

    public bool LoggedOut { get; private set; }

    public void Logout() => LoggedOut = true;

    public Task<IReadOnlyList<UserDto>> GetUsersAsync(bool activeOnly) =>
        Task.FromResult<IReadOnlyList<UserDto>>(Users.Where(u => !activeOnly || u.Active).ToList());

    public Task<UserDto> CreateUserAsync(CreateUserRequest request) =>
        Record(request, new UserDto(Users.Count + 1, request.Email, request.Name, request.Role, true));

    public Task<UserDto> UpdateUserAsync(int id, UpdateUserRequest request) =>
        Record((id, request), new UserDto(id, Users.Single(u => u.Id == id).Email, request.Name, request.Role, request.Active));

    public Task<IReadOnlyList<CustomerDto>> GetCustomersAsync() => Get<IReadOnlyList<CustomerDto>>(Customers.ToList());

    public Task<CustomerDto> SaveCustomerAsync(int? id, SaveCustomerRequest request)
    {
        var saved = new CustomerDto(id ?? Customers.Count + 1, 1001 + Customers.Count, request.Name, request.OrgNo, request.ContactPerson, request.Email, request.Phone, request.Address);
        return Record((id, request), saved);
    }

    public Task DeleteCustomerAsync(int id) => Record(("delete-customer", id), 0);

    public Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync() => Task.FromResult<IReadOnlyList<CategoryDto>>(Categories.ToList());

    public Task<CategoryDto> SaveCategoryAsync(int? id, SaveNameRequest request) =>
        Record(("save-category", id, request), new CategoryDto(id ?? Categories.Count + 1, request.Name));

    public Task DeleteCategoryAsync(int id) => Record(("delete-category", id), 0);

    public Task<IReadOnlyList<ColumnDto>> GetColumnsAsync() => Get<IReadOnlyList<ColumnDto>>(Columns.OrderBy(c => c.Position).ToList());

    public Task<ColumnDto> SaveColumnAsync(int? id, SaveNameRequest request) =>
        Record(("save-column", id, request), new ColumnDto(id ?? Columns.Count + 1, request.Name, Columns.Count));

    public Task DeleteColumnAsync(int id) => Record(("delete-column", id), 0);

    public Task ReorderColumnsAsync(ReorderRequest request) => Record(request, 0);

    public Task<IReadOnlyList<JobDto>> GetJobsAsync(int? customerId) =>
        Get<IReadOnlyList<JobDto>>(Jobs.Where(j => customerId is null || j.CustomerId == customerId).ToList());

    public Task<JobDto> CreateJobAsync(SaveJobRequest request) =>
        Record(request, Job(Jobs.Count + 1, request));

    public Task<JobDto> UpdateJobAsync(int id, UpdateJobRequest request) =>
        Record((id, request), Job(id, request.Job) with { Version = request.Version + 1 });

    public Task<JobDto> MoveJobAsync(int id, MoveJobRequest request) =>
        Record((id, request), Jobs.Single(j => j.Id == id) with { ColumnId = request.ColumnId, Position = request.Position, Version = request.Version + 1 });

    private JobDto Job(int id, SaveJobRequest r) =>
        new(id, $"1001-2611-{id:D2}", r.CustomerId, Customers.FirstOrDefault(c => c.Id == r.CustomerId)?.Name ?? "", r.Title, r.Description,
            r.CategoryId, r.ResponsibleUserId, r.StartDate, r.DeliveryDate, Columns.FirstOrDefault()?.Id ?? 1, 0, 1);
}
