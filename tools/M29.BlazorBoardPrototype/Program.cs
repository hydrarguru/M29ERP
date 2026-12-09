using M29.BlazorBoardPrototype.Components;
using M29.Client.Api;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddScoped<Session>();
builder.Services.AddScoped<IApiClient>(services =>
{
    var http = new HttpClient { BaseAddress = new Uri(services.GetRequiredService<IConfiguration>()["ApiUrl"]!) };
    return new HttpApiClient(http);
});

var app = builder.Build();
app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.Run();
