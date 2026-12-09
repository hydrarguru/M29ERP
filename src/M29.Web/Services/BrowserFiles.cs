using Microsoft.JSInterop;

namespace M29.Web.Services;

public sealed class BrowserFiles(IJSRuntime js)
{
    public const string ReadFailed = "Kunde inte läsa filen.";
    public const string SaveFailed = "Kunde inte spara filen.";

    // One byte past the limit is read so the view model can tell "too large" from "exactly at the limit".
    public static async Task<byte[]> ReadLimitedAsync(Stream stream, long maxBytes)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while (buffer.Length <= maxBytes && (read = await stream.ReadAsync(chunk)) > 0) buffer.Write(chunk, 0, read);
        return buffer.ToArray();
    }

    public async Task<bool> SaveAsync(string fileName, byte[] content)
    {
        try
        {
            using var reference = new DotNetStreamReference(new MemoryStream(content));
            await js.InvokeVoidAsync("m29.download", fileName, reference);
            return true;
        }
        catch (JSException)
        {
            return false;
        }
    }

    public async Task<string?> ObjectUrlAsync(byte[] content)
    {
        try
        {
            using var reference = new DotNetStreamReference(new MemoryStream(content));
            return await js.InvokeAsync<string>("m29.objectUrl", reference);
        }
        catch (JSException)
        {
            return null;
        }
    }

    public async Task RevokeAsync(string? url)
    {
        if (url is null) return;
        try
        {
            await js.InvokeVoidAsync("m29.revoke", url);
        }
        catch (Exception ex) when (ex is JSDisconnectedException or JSException)
        {
            // The browser tab is gone, and so are its object URLs.
        }
    }
}
