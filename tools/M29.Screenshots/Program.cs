using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using M29.Client;
using M29.Client.Api;
using M29.Client.ViewModels;
using M29.Client.Views;

var outDir = args.Length > 0 ? args[0] : "screenshots";
var widths = (args.Length > 1 ? args[1] : "360,420,1024,1440").Split(',').Select(int.Parse).ToArray();
int[] darkWidths = [420, 1440];
var username = Environment.GetEnvironmentVariable("M29_DEV_USERNAME");
var password = Environment.GetEnvironmentVariable("M29_DEV_PASSWORD");
if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
{
    Console.Error.WriteLine("Set M29_DEV_USERNAME and M29_DEV_PASSWORD to an admin account on the local API.");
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
(login.Username, login.Password) = (username, password);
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
((JobEditViewModel)main.CurrentPage).ShowTabCommand.Execute(JobTab.Offers);
Pump(2500);
Capture("offers");
((OffersViewModel)main.CurrentPage).ShowTabCommand.Execute(JobTab.FollowUp);
Pump(2500);
Capture("follow-up");
((FollowUpViewModel)main.CurrentPage).ShowTabCommand.Execute(JobTab.Files);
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
CaptureCalendar();
main.ShowNextcloudCommand.Execute(null);
Pump(2000);
var nextcloud = (NextcloudViewModel)main.CurrentPage;
if (nextcloud.Items.FirstOrDefault() is { IsFolder: true } first) nextcloud.OpenCommand.Execute(first);
Pump(2000);
Capture("nextcloud");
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

void CaptureCalendar()
{
    shot++;
    var picker = window.GetVisualDescendants().OfType<CalendarDatePicker>().First();
    foreach (var (variant, tag) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
    {
        Application.Current!.RequestedThemeVariant = variant;
        picker.IsDropDownOpen = true;
        Pump(500);
        var popup = picker.GetVisualDescendants().OfType<Popup>().First();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        TopLevel.GetTopLevel(popup.Child)?.CaptureRenderedFrame()?.Save(Path.Combine(outDir, $"{shot:D2}-calendar-{tag}.png"), PngBitmapEncoderOptions.Default);
        picker.IsDropDownOpen = false;
        Pump(200);
    }
    var today = picker.SelectedDate;
    Application.Current!.RequestedThemeVariant = ThemeVariant.Light;
    picker.SelectedDate = today?.AddDays(-3);
    Pump(500);
    picker.IsDropDownOpen = true;
    Pump(500);
    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    TopLevel.GetTopLevel(picker.GetVisualDescendants().OfType<Popup>().First().Child)?.CaptureRenderedFrame()?.Save(Path.Combine(outDir, $"{shot:D2}-calendar-other-day-light.png"), PngBitmapEncoderOptions.Default);
    picker.IsDropDownOpen = false;
    picker.SelectedDate = today;
    Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
    Pump(500);
    Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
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
