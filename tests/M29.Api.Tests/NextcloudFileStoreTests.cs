using System.Net;
using System.Text;
using M29.Api.Files;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace M29.Api.Tests;

public class NextcloudFileStoreTests
{
    private const string Password = "s3cret-app-pw";

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Url, string? Auth, string? Depth, string? IfNoneMatch)> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.Method, request.RequestUri!.AbsoluteUri, request.Headers.Authorization?.ToString(),
                request.Headers.TryGetValues("Depth", out var depth) ? depth.Single() : null,
                request.Headers.IfNoneMatch.FirstOrDefault()?.ToString()));
            return Task.FromResult(respond(request));
        }
    }

    private static (NextcloudFileStore Store, StubHandler Handler) Create(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var handler = new StubHandler(respond);
        return (new NextcloudFileStore(new HttpClient(handler), "https://cloud.test", "svc", Password), handler);
    }

    private static HttpResponseMessage Status(HttpStatusCode code) => new(code);

    private const string Multistatus =
        """
        <?xml version="1.0"?>
        <d:multistatus xmlns:d="DAV:" xmlns:s="http://sabredav.org/ns" xmlns:oc="http://owncloud.org/ns">
          <d:response><d:href>/remote.php/dav/files/svc/M29%20ERP/1042%20%C3%85kesson/</d:href>
            <d:propstat><d:prop><d:getlastmodified>Tue, 10 Nov 2026 08:30:00 GMT</d:getlastmodified><d:resourcetype><d:collection/></d:resourcetype></d:prop><d:status>HTTP/1.1 200 OK</d:status></d:propstat></d:response>
          <d:response><d:href>/remote.php/dav/files/svc/M29%20ERP/1042%20%C3%85kesson/%C3%96%20bild%20%26%20co.png</d:href>
            <d:propstat><d:prop><d:getlastmodified>Tue, 10 Nov 2026 09:30:00 GMT</d:getlastmodified><d:getcontentlength>1234</d:getcontentlength><d:resourcetype/></d:prop><d:status>HTTP/1.1 200 OK</d:status></d:propstat></d:response>
          <d:response><d:href>/remote.php/dav/files/svc/M29%20ERP/1042%20%C3%85kesson/Bilder/</d:href>
            <d:propstat><d:prop><d:getlastmodified>Mon, 09 Nov 2026 07:00:00 GMT</d:getlastmodified><d:resourcetype><d:collection/></d:resourcetype></d:prop><d:status>HTTP/1.1 200 OK</d:status></d:propstat></d:response>
        </d:multistatus>
        """;

    [Fact]
    public async Task Writes_with_basic_auth_and_escaped_url()
    {
        var (store, handler) = Create(_ => Status(HttpStatusCode.Created));
        await store.WriteAsync("M29 ERP/1042 Åkesson & Söner/Bygg #5/a %.png", new MemoryStream([1]));
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Put, request.Method);
        Assert.Equal("https://cloud.test/remote.php/dav/files/svc/M29%20ERP/1042%20%C3%85kesson%20%26%20S%C3%B6ner/Bygg%20%235/a%20%25.png", request.Url);
        Assert.Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("svc:" + Password)), request.Auth);
    }

    [Fact]
    public async Task TryCreate_sends_if_none_match_and_treats_412_as_existing()
    {
        var (store, handler) = Create(_ => Status(HttpStatusCode.PreconditionFailed));
        Assert.False(await store.TryCreateAsync("a/b.txt", new MemoryStream([1])));
        Assert.Equal(HttpMethod.Put, handler.Requests.Single().Method);
        Assert.Equal("*", handler.Requests.Single().IfNoneMatch);
    }

    [Fact]
    public void Default_timeout_is_short() =>
        Assert.Equal(TimeSpan.FromSeconds(15), new NextcloudFileStore(new HttpClient(), "https://cloud.test", "svc", Password).Http.Timeout);

    [Fact]
    public async Task Hanging_server_becomes_FileStoreException()
    {
        var store = new NextcloudFileStore(new HttpClient(new HangingHandler()), "https://cloud.test", "svc", Password, TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAsync<FileStoreException>(() => store.ListAsync("x"));
    }

    private sealed class HangingHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage();
        }
    }

    [Fact]
    public async Task Lists_parse_multistatus()
    {
        var (store, handler) = Create(_ => new HttpResponseMessage((HttpStatusCode)207) { Content = new StringContent(Multistatus) });
        var items = await store.ListAsync("M29 ERP/1042 Åkesson");
        Assert.Equal("PROPFIND", handler.Requests.Single().Method.Method);
        Assert.Equal("1", handler.Requests.Single().Depth);
        Assert.Equal(
            new[] { ("Bilder", true, 0L), ("Ö bild & co.png", false, 1234L) },
            items.Select(i => (i.Name, i.IsFolder, i.Size)));
        var file = items.Single(i => !i.IsFolder);
        Assert.Equal(new DateTime(2026, 11, 10, 9, 30, 0, DateTimeKind.Utc), file.ModifiedUtc);
        Assert.Equal(DateTimeKind.Utc, file.ModifiedUtc.Kind);
    }

    [Fact]
    public async Task Ping_is_a_depth_zero_propfind_on_the_root_and_true_on_success()
    {
        var (store, handler) = Create(_ => new HttpResponseMessage((HttpStatusCode)207) { Content = new StringContent("<d:multistatus xmlns:d=\"DAV:\"/>") });

        Assert.True(await store.PingAsync());

        var request = Assert.Single(handler.Requests);
        Assert.Equal(("PROPFIND", "0", "https://cloud.test/remote.php/dav/files/svc"), (request.Method.Method, request.Depth, request.Url));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task Ping_is_false_when_the_server_refuses(HttpStatusCode status)
    {
        var (store, _) = Create(_ => Status(status));

        Assert.False(await store.PingAsync());
    }

    [Fact]
    public async Task Ping_is_false_when_the_server_does_not_answer()
    {
        var store = new NextcloudFileStore(new HttpClient(new HangingHandler()), "https://cloud.test", "svc", Password, TimeSpan.FromMilliseconds(100));

        Assert.False(await store.PingAsync());
    }

    [Fact]
    public async Task Ping_is_false_when_the_base_url_has_no_scheme()
    {
        var store = new NextcloudFileStore(new HttpClient(), "cloud.test", "svc", Password);

        Assert.False(await store.PingAsync());
    }

    [Fact]
    public async Task Missing_folder_lists_empty()
    {
        var (store, _) = Create(_ => Status(HttpStatusCode.NotFound));
        Assert.Empty(await store.ListAsync("x"));
    }

    [Fact]
    public async Task Read_missing_returns_null()
    {
        var (store, _) = Create(_ => Status(HttpStatusCode.NotFound));
        Assert.Null(await store.OpenReadAsync("x/a.png"));
    }

    [Fact]
    public async Task Delete_missing_returns_false()
    {
        var (store, _) = Create(_ => Status(HttpStatusCode.NotFound));
        Assert.False(await store.DeleteAsync("x/a.png"));
    }

    [Fact]
    public async Task Read_returns_content()
    {
        var (store, _) = Create(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("hej") });
        await using var stream = await store.OpenReadAsync("x/a.txt");
        Assert.Equal("hej", await new StreamReader(stream!).ReadToEndAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Ensure_treats_405_as_existing_and_creates_each_level()
    {
        var (store, handler) = Create(request => Status(request.RequestUri!.AbsolutePath.EndsWith("/b") ? HttpStatusCode.MethodNotAllowed : HttpStatusCode.Created));
        await store.EnsureFolderAsync("a/b/c");
        Assert.Equal(
            ["https://cloud.test/remote.php/dav/files/svc/a", "https://cloud.test/remote.php/dav/files/svc/a/b", "https://cloud.test/remote.php/dav/files/svc/a/b/c"],
            handler.Requests.Select(r => r.Url));
        Assert.All(handler.Requests, r => Assert.Equal("MKCOL", r.Method.Method));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Error_status_becomes_FileStoreException(HttpStatusCode code)
    {
        var (store, _) = Create(_ => Status(code));
        var error = await Assert.ThrowsAsync<FileStoreException>(() => store.ListAsync("x"));
        Assert.DoesNotContain(Password, error.Message);
    }

    [Fact]
    public async Task Network_failure_becomes_FileStoreException()
    {
        var (store, _) = Create(_ => throw new HttpRequestException("boom"));
        var error = await Assert.ThrowsAsync<FileStoreException>(() => store.WriteAsync("a.txt", new MemoryStream([1])));
        Assert.DoesNotContain(Password, error.Message);
    }

    [Fact]
    public void Setup_requires_all_three_settings()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Nextcloud:Url"] = "https://cloud.test" }).Build();
        Assert.Contains("Nextcloud:User", Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddM29Files(configuration)).Message);
    }

    [Fact]
    public async Task List_with_non_xml_answer_throws_FileStoreException()
    {
        var (store, _) = Create(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html><body>Maintenance</body>") });

        await Assert.ThrowsAsync<FileStoreException>(() => store.ListAsync("M29 ERP"));
    }

    [Fact]
    public async Task List_with_truncated_xml_throws_FileStoreException()
    {
        var (store, _) = Create(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<d:multistatus xmlns:d=\"DAV:\"><d:resp") });

        await Assert.ThrowsAsync<FileStoreException>(() => store.ListAsync("M29 ERP"));
    }
}
