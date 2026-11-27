using M29.Contracts;

namespace M29.DevSeed;

internal static class Program
{
    public static async Task<int> Main()
    {
        var username = Environment.GetEnvironmentVariable("M29_DEV_USERNAME");
        var password = Environment.GetEnvironmentVariable("M29_DEV_PASSWORD");
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            Console.Error.WriteLine("Set M29_DEV_USERNAME and M29_DEV_PASSWORD to the admin in deploy/.env (Admin__Username, Admin__Password).");
            return 1;
        }

        var url = Environment.GetEnvironmentVariable("M29_API_URL") is { Length: > 0 } value ? value : "http://localhost:5080/";
        using var client = new HttpClient { BaseAddress = new Uri(url.EndsWith('/') ? url : url + "/") };
        try
        {
            await DevSeeder.RunAsync(client, new LoginRequest(username, password), DateOnly.FromDateTime(DateTime.Now));
        }
        catch (Exception e) when (e is InvalidOperationException or HttpRequestException)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }

        Console.WriteLine($"Seeded {client.BaseAddress}. Employees log in with the same password as {username}.");
        return 0;
    }
}
