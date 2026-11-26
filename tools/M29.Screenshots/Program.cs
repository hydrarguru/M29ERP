using Avalonia;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using M29.Client;
using M29.Client.Api;
using M29.Client.ViewModels;
using M29.Client.Views;

var outDir = args.Length > 0 ? args[0] : "screenshots";
var widths = (args.Length > 1 ? args[1] : "360,420,1024,1440").Split(',').Select(int.Parse).ToArray();
int[] darkWidths = [420, 1440];
var email = Environment.GetEnvironmentVariable("M29_DEV_EMAIL");
var password = Environment.GetEnvironmentVariable("M29_DEV_PASSWORD");
if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
{
    Console.Error.WriteLine("Set M29_DEV_EMAIL and M29_DEV_PASSWORD to an admin account on the local API.");
    return 1;
}
var apiUrl = Environment.GetEnvironmentVariable("M29_API_URL") is { Length: > 0 } url ? url : "http://localhost/";
Directory.CreateDirectory(outDir);

AppBuilder.Configure<App>().UseSkia().WithInterFont()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();
// Async API calls resume on this context; the loop below pumps it. Awaiting on the top level would deadlock.
SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());

var main = new MainViewModel(new HttpApiClient(new HttpClient { BaseAddress = new Uri(apiUrl.EndsWith('/') ? apiUrl : apiUrl + "/") }));
var window = new MainWindow { DataContext = main, Width = 1440, Height = 900 };
window.Show();
var shot = 0;

Pump(500);
Capture("login");
var login = (LoginViewModel)main.CurrentPage;
(login.Email, login.Password) = (email, password);
login.LoginCommand.Execute(null);
Pump(3000);
if (main.CurrentPage is not BoardViewModel board)
{
    Console.Error.WriteLine("Login failed; check the dev credentials and that the API is running.");
    return 1;
}
Capture("board");
board.OpenJobCommand.Execute(board.Columns.SelectMany(c => c.Cards).OrderByDescending(c => c.Level).First(c => c.HoursText != null));
Pump(2500);
Capture("job");
((JobEditViewModel)main.CurrentPage).OpenOffersCommand.Execute(null);
Pump(2500);
Capture("offers");
((OffersViewModel)main.CurrentPage).BackCommand.Execute(null);
Pump(1500);
((JobEditViewModel)main.CurrentPage).OpenFollowUpCommand.Execute(null);
Pump(2500);
Capture("follow-up");
((FollowUpViewModel)main.CurrentPage).CloseCommand.Execute(null);
Pump(1500);
((JobEditViewModel)main.CurrentPage).OpenFilesCommand.Execute(null);
Pump(2500);
Capture("files");
main.ShowCustomersCommand.Execute(null);
Pump(2000);
var customers = (CustomerListViewModel)main.CurrentPage;
customers.SelectedCustomer = customers.Customers.First();
Pump(2000);
Capture("customers");
customers.EditCustomerCommand.Execute(null);
Pump(1500);
Capture("customer-edit");
main.ShowTimeCommand.Execute(null);
Pump(2500);
Capture("time");
main.ShowAdminCommand.Execute(null);
Pump(2500);
Capture("admin");
Console.WriteLine($"Saved {shot} views to {Path.GetFullPath(outDir)}");
return 0;

void Pump(int ms)
{
    var end = DateTime.UtcNow.AddMilliseconds(ms);
    while (DateTime.UtcNow < end)
    {
        Dispatcher.UIThread.RunJobs();
        Thread.Sleep(20);
    }
}

void Capture(string name)
{
    shot++;
    foreach (var (variant, tag) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
    {
        foreach (var width in widths.Where(w => variant == ThemeVariant.Light || darkWidths.Contains(w)))
        {
            Application.Current!.RequestedThemeVariant = variant;
            window.Width = width;
            window.Height = width < 768 ? 860 : 900;
            Pump(300);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            window.CaptureRenderedFrame()?.Save(Path.Combine(outDir, $"{shot:D2}-{name}-{width}-{tag}.png"), PngBitmapEncoderOptions.Default);
        }
    }
    Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
    Pump(200);
}
