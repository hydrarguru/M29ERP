using M29.Api.Auth;
using M29.Api.Categories;
using M29.Api.Columns;
using M29.Api.Customers;
using M29.Api.Jobs;
using M29.Api.Db;
using M29.Api.Users;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<Database>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddM29Auth();

var app = builder.Build();

await using (var connection = await app.Services.GetRequiredService<Database>().OpenAsync())
{
    Migrator.Run(connection);
    await AdminBootstrap.EnsureAdminAsync(connection, app.Configuration);
}

app.UseAuthentication();
app.UseAuthorization();

var api = app.MapGroup("/api");
api.MapGet("/health", () => Results.Json(new { status = "ok" })).AllowAnonymous();
api.MapAuthEndpoints();
api.MapUserEndpoints();
api.MapCustomerEndpoints();
api.MapCategoryEndpoints();
api.MapColumnEndpoints();
api.MapJobEndpoints();

app.Run();

public partial class Program;
