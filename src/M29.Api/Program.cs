using M29.Api.Activities;
using M29.Api.Auth;
using M29.Api.Categories;
using M29.Api.Columns;
using M29.Api.Customers;
using M29.Api.Files;
using M29.Api.FollowUp;
using M29.Api.Jobs;
using M29.Api.Offers;
using M29.Api.Realtime;
using M29.Api.Settings;
using M29.Api.Status;
using M29.Api.SupplierQuotes;
using M29.Api.TimeEntries;
using M29.Api.Db;
using M29.Api.Users;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<Database>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddM29Auth();
builder.Services.AddM29Files(builder.Configuration);
builder.Services.AddSingleton<JobFolders>();
builder.Services.AddSingleton<StorageStatus>();
builder.Services.AddSignalR();
builder.Services.AddSingleton<PresenceTracker>();
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();
TokenService.SigningKey(app.Configuration);

await using (var connection = await app.Services.GetRequiredService<Database>().OpenAsync())
{
    Migrator.Run(connection);
    await AdminBootstrap.EnsureAdminAsync(connection, app.Configuration);
}

app.UseForwardedHeaders();

if (app.Environment.IsDevelopment())
{
    // Only the local browser client runs on another origin; in production Caddy serves both from one domain.
    app.UseCors();
}

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseBoardNotifications();

var api = app.MapGroup("/api");
api.MapGet("/health", () => Results.Json(new { status = "ok" })).AllowAnonymous();
api.MapAuthEndpoints();
api.MapUserEndpoints();
api.MapCustomerEndpoints();
api.MapCategoryEndpoints();
api.MapActivityEndpoints();
api.MapSupplierQuoteEndpoints();
api.MapColumnEndpoints();
api.MapJobEndpoints();
api.MapOfferEndpoints();
api.MapFileEndpoints();
api.MapLinkEndpoints();
api.MapBrowseEndpoints();
api.MapTimeEntryEndpoints();
api.MapJobHoursEndpoints();
api.MapExtraWorkEndpoints();
api.MapClaimEndpoints();
api.MapStatusEntryEndpoints();
api.MapStatusReportEndpoints();
api.MapStatusEndpoints();
api.MapSettingsEndpoints();
app.MapHub<BoardHub>(BoardHub.Path);

app.Run();

public partial class Program;
