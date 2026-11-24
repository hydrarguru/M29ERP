using M29.Api.Db;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<Database>();
builder.Services.AddSingleton(TimeProvider.System);

var app = builder.Build();

await using (var connection = await app.Services.GetRequiredService<Database>().OpenAsync())
{
    Migrator.Run(connection);
}

var api = app.MapGroup("/api");
api.MapGet("/health", () => Results.Json(new { status = "ok" }));

app.Run();

public partial class Program;
