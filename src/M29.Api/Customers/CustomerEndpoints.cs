using Dapper;
using M29.Api.Auth;
using M29.Api.Db;
using M29.Api.Validation;
using M29.Contracts;
using MySqlConnector;

namespace M29.Api.Customers;

public static class CustomerEndpoints
{
    private const string Columns = "id, number, name, org_no AS OrgNo, contact_person AS ContactPerson, email, phone, address, archived_at AS ArchivedAt";

    public static void MapCustomerEndpoints(this IEndpointRouteBuilder api)
    {
        var customers = api.MapGroup("/customers");

        customers.MapGet("/", async (Database db) =>
        {
            await using var connection = await db.OpenAsync();
            return Results.Ok((await connection.QueryAsync<StoredCustomer>($"SELECT {Columns} FROM customers ORDER BY name")).Select(c => c.ToDto()));
        });

        customers.MapGet("/{id:int}", async (Database db, int id) =>
        {
            await using var connection = await db.OpenAsync();
            return await FindAsync(connection, id) is { } customer ? Results.Ok(customer) : Results.NotFound();
        });

        customers.MapPost("/", async (Database db, SaveCustomerRequest request) =>
        {
            if (Validate(request) is { } error) return Results.Problem(error, statusCode: 400);

            await using var connection = await db.OpenAsync();
            var id = await DuplicateKey.RetryAsync(async () =>
            {
                var number = await connection.ExecuteScalarAsync<int>("SELECT COALESCE(MAX(number), 1000) + 1 FROM customers");
                return await connection.ExecuteScalarAsync<int>(
                    """
                    INSERT INTO customers (number, name, org_no, contact_person, email, phone, address)
                    VALUES (@Number, @Name, @OrgNo, @ContactPerson, @Email, @Phone, @Address);
                    SELECT LAST_INSERT_ID();
                    """, Trimmed(request) with { Number = number });
            });
            return Results.Created($"/api/customers/{id}", await FindAsync(connection, id));
        });

        customers.MapPut("/{id:int}", async (Database db, int id, SaveCustomerRequest request) =>
        {
            if (Validate(request) is { } error) return Results.Problem(error, statusCode: 400);

            await using var connection = await db.OpenAsync();
            var rows = await connection.ExecuteAsync(
                """
                UPDATE customers SET name = @Name, org_no = @OrgNo, contact_person = @ContactPerson,
                    email = @Email, phone = @Phone, address = @Address
                WHERE id = @Id
                """, Trimmed(request) with { Id = id });
            return rows > 0 ? Results.Ok(await FindAsync(connection, id)) : Results.NotFound();
        });

        customers.MapPost("/{id:int}/archive", (Database db, TimeProvider time, int id) => SetArchivedAsync(db, id, time.GetUtcNow().UtcDateTime));

        customers.MapPost("/{id:int}/restore", (Database db, int id) => SetArchivedAsync(db, id, null));

        customers.MapDelete("/{id:int}", async (Database db, int id) =>
        {
            await using var connection = await db.OpenAsync();
            if (await connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM jobs WHERE customer_id = @id)", new { id }))
            {
                return Results.Problem("Customer has jobs.", statusCode: 409);
            }

            return await connection.ExecuteAsync("DELETE FROM customers WHERE id = @id", new { id }) > 0
                ? Results.NoContent()
                : Results.NotFound();
        }).RequireAuthorization(AuthSetup.AdminPolicy);
    }

    private static async Task<IResult> SetArchivedAsync(Database db, int id, DateTime? archivedAt)
    {
        await using var connection = await db.OpenAsync();
        var rows = await connection.ExecuteAsync("UPDATE customers SET archived_at = @archivedAt WHERE id = @id", new { id, archivedAt });
        return rows > 0 ? Results.Ok(await FindAsync(connection, id)) : Results.NotFound();
    }

    internal static async Task<CustomerDto?> FindAsync(MySqlConnection connection, int id) =>
        (await connection.QuerySingleOrDefaultAsync<StoredCustomer>($"SELECT {Columns} FROM customers WHERE id = @id", new { id }))?.ToDto();

    private static string? Validate(SaveCustomerRequest request) =>
        string.IsNullOrWhiteSpace(request.Name)
            ? "Name is required."
            : FieldLimits.TooLong(("Name", request.Name, 200), ("OrgNo", request.OrgNo, 20), ("ContactPerson", request.ContactPerson, 200),
                ("Email", request.Email, 254), ("Phone", request.Phone, 50), ("Address", request.Address, 500));

    private static CustomerRow Trimmed(SaveCustomerRequest r) =>
        new(0, 0, r.Name.Trim(), Blank(r.OrgNo), Blank(r.ContactPerson), Blank(r.Email), Blank(r.Phone), Blank(r.Address));

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed record StoredCustomer(int Id, int Number, string Name, string? OrgNo, string? ContactPerson, string? Email, string? Phone, string? Address, DateTime? ArchivedAt)
    {
        public CustomerDto ToDto() => new(Id, Number, Name, OrgNo, ContactPerson, Email, Phone, Address, ArchivedAt is not null);
    }

    private sealed record CustomerRow(int Id, int Number, string Name, string? OrgNo, string? ContactPerson, string? Email, string? Phone, string? Address);
}
