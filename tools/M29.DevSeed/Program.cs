using M29.Contracts;

namespace M29.DevSeed;

internal static class Program
{
    public static async Task<int> Main()
    {
        var email = Environment.GetEnvironmentVariable("M29_DEV_EMAIL");
        var password = Environment.GetEnvironmentVariable("M29_DEV_PASSWORD");
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            Console.Error.WriteLine("Set M29_DEV_EMAIL and M29_DEV_PASSWORD to the admin in deploy/.env (Admin__Email, Admin__Password).");
            return 1;
        }

        var url = Environment.GetEnvironmentVariable("M29_API_URL") is { Length: > 0 } value ? value : "http://localhost:5080/";
        using var client = new HttpClient { BaseAddress = new Uri(url.EndsWith('/') ? url : url + "/") };
        try
        {
            await DevSeeder.RunAsync(client, new LoginRequest(email, password), DateOnly.FromDateTime(DateTime.Now));
        }
        catch (Exception e) when (e is InvalidOperationException or HttpRequestException)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }

        Console.WriteLine($"Seeded {client.BaseAddress}. Employees log in with the same password as {email}.");
        return 0;
    }
}
