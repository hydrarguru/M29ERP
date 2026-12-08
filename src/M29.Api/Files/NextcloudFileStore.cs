using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace M29.Api.Files;

public sealed class NextcloudFileStore : IFileStore
{
    private static readonly XNamespace Dav = "DAV:";
    private static readonly HttpMethod Propfind = new("PROPFIND");
    private static readonly HttpMethod Mkcol = new("MKCOL");

    private readonly HttpClient _http;
    private readonly string _filesUrl;
    private readonly AuthenticationHeaderValue _auth;

    // A hung server must fail fast: job creation waits for the folder setup, and a client timeout there invites a duplicate job.
    public NextcloudFileStore(HttpClient http, string baseUrl, string user, string appPassword, TimeSpan? timeout = null)
    {
        _http = http;
        _http.Timeout = timeout ?? TimeSpan.FromSeconds(15);
        _filesUrl = $"{baseUrl.TrimEnd('/')}/remote.php/dav/files/{Uri.EscapeDataString(user)}";
        _auth = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{appPassword}")));
    }

    internal HttpClient Http => _http;

    public async Task<IReadOnlyList<StoredItem>> ListAsync(string folder)
    {
        var url = Url(folder);
        using var request = Request(Propfind, url);
        request.Headers.Add("Depth", "1");
        using var response = await SendAsync(request);
        if (response.StatusCode == HttpStatusCode.NotFound) return [];
        Require(response);

        var self = Uri.UnescapeDataString(new Uri(url).AbsolutePath).TrimEnd('/');
        try
        {
            var document = XDocument.Parse(await response.Content.ReadAsStringAsync());
            return document.Descendants(Dav + "response")
                .Select(r => (Href: Uri.UnescapeDataString(new Uri(new Uri(url), (string)r.Element(Dav + "href")!).AbsolutePath).TrimEnd('/'), Node: r))
                .Where(r => r.Href != self)
                .Select(r => ToItem(r.Href, r.Node))
                .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception e) when (e is XmlException or UriFormatException or ArgumentNullException or InvalidOperationException)
        {
            throw new FileStoreException("The file server sent an unreadable answer.", e);
        }
    }

    public async Task<bool> PingAsync()
    {
        try
        {
            using var request = Request(Propfind, _filesUrl);
            request.Headers.Add("Depth", "0");
            using var response = await SendAsync(request);
            return response.IsSuccessStatusCode;
        }
        catch (FileStoreException)
        {
            return false;
        }
    }

    public async Task EnsureFolderAsync(string folder)
    {
        var path = "";
        foreach (var segment in folder.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            path = path.Length == 0 ? segment : $"{path}/{segment}";
            using var request = Request(Mkcol, Url(path));
            using var response = await SendAsync(request);
            if (response.StatusCode != HttpStatusCode.MethodNotAllowed) Require(response);
        }
    }

    public async Task WriteAsync(string path, Stream content)
    {
        using var request = Request(HttpMethod.Put, Url(path));
        request.Content = new StreamContent(content);
        using var response = await SendAsync(request);
        Require(response);
    }

    public async Task<bool> TryCreateAsync(string path, Stream content)
    {
        using var request = Request(HttpMethod.Put, Url(path));
        request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Any);
        request.Content = new StreamContent(content);
        using var response = await SendAsync(request);
        if (response.StatusCode == HttpStatusCode.PreconditionFailed) return false;
        Require(response);
        return true;
    }

    public async Task<Stream?> OpenReadAsync(string path)
    {
        var response = await SendAsync(Request(HttpMethod.Get, Url(path)), HttpCompletionOption.ResponseHeadersRead);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            response.Dispose();
            return null;
        }

        try
        {
            Require(response);
            return await response.Content.ReadAsStreamAsync();
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    public async Task<bool> DeleteAsync(string path)
    {
        using var request = Request(HttpMethod.Delete, Url(path));
        using var response = await SendAsync(request);
        if (response.StatusCode == HttpStatusCode.NotFound) return false;
        Require(response);
        return true;
    }

    private static StoredItem ToItem(string href, XElement node)
    {
        var props = node.Descendants(Dav + "prop").First();
        var isFolder = props.Element(Dav + "resourcetype")?.Element(Dav + "collection") is not null;
        long.TryParse((string?)props.Element(Dav + "getcontentlength"), CultureInfo.InvariantCulture, out var size);
        var modified = DateTimeOffset.TryParse((string?)props.Element(Dav + "getlastmodified"), CultureInfo.InvariantCulture, out var parsed)
            ? parsed.UtcDateTime
            : DateTime.UnixEpoch;
        return new StoredItem(href[(href.LastIndexOf('/') + 1)..], isFolder, isFolder ? 0 : size, modified);
    }

    private string Url(string path) =>
        path.Length == 0
            ? _filesUrl
            : $"{_filesUrl}/{string.Join('/', path.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.EscapeDataString))}";

    private HttpRequestMessage Request(HttpMethod method, string url) => new(method, url) { Headers = { Authorization = _auth } };

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, HttpCompletionOption completion = HttpCompletionOption.ResponseContentRead)
    {
        try
        {
            return await _http.SendAsync(request, completion);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            throw new FileStoreException("The file server did not respond.", e);
        }
    }

    private static void Require(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode) throw new FileStoreException($"The file server answered {(int)response.StatusCode}.");
    }
}
