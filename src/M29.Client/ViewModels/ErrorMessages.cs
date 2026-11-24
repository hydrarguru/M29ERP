using System.Net;
using M29.Client.Api;

namespace M29.Client.ViewModels;

public static class ErrorMessages
{
    public const string Network = "Kunde inte nå servern.";
    public const string Unexpected = "Något gick fel. Försök igen.";

    public static async Task<string?> RunAsync(Func<Task> action, Func<HttpStatusCode, string?>? describe = null)
    {
        try
        {
            await action();
            return null;
        }
        catch (ApiException e)
        {
            return describe?.Invoke(e.Status) ?? Unexpected;
        }
        catch (HttpRequestException)
        {
            return Network;
        }
    }
}
