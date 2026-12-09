using System.Net;
using M29.Client.Api;

namespace M29.Client.Tests;

public class BusyTrackerTests
{
    private sealed class GatedHandler : HttpMessageHandler
    {
        public TaskCompletionSource Gate { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Gate.Task;
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private static (BusyTracker Tracker, GatedHandler Inner, HttpClient Http) Create()
    {
        var inner = new GatedHandler();
        var tracker = new BusyTracker { InnerHandler = inner };
        return (tracker, inner, new HttpClient(tracker) { BaseAddress = new Uri("http://localhost/") });
    }

    [Fact]
    public async Task Is_busy_while_a_request_is_in_flight()
    {
        var (tracker, inner, http) = Create();
        var changes = new List<bool>();
        tracker.Changed += () => changes.Add(tracker.IsBusy);

        var first = http.PostAsync("api/jobs", null, TestContext.Current.CancellationToken);
        var second = http.GetAsync("api/jobs", TestContext.Current.CancellationToken);
        Assert.True(tracker.IsBusy);

        inner.Gate.SetResult();
        await Task.WhenAll(first, second);

        Assert.False(tracker.IsBusy);
        Assert.Equal([true, false], changes);
    }

    [Theory]
    [InlineData("api/health")]
    [InlineData("api/status/storage")]
    [InlineData("api/jobs/7/move")]
    public void Background_status_polls_do_not_count(string path)
    {
        var (tracker, _, http) = Create();

        _ = http.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.False(tracker.IsBusy);
    }

    [Fact]
    public async Task Failed_request_clears_busy()
    {
        var tracker = new BusyTracker { InnerHandler = new ThrowingHandler() };
        var http = new HttpClient(tracker) { BaseAddress = new Uri("http://localhost/") };

        await Assert.ThrowsAsync<HttpRequestException>(() => http.GetAsync("api/jobs", TestContext.Current.CancellationToken));

        Assert.False(tracker.IsBusy);
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("offline");
    }

    private sealed class PayloadHandler(byte[] payload) : HttpMessageHandler
    {
        public byte[]? Received { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Content is { } body) Received = await body.ReadAsByteArrayAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) };
        }
    }

    private static (BusyTracker Tracker, HttpClient Http, List<int?> Percents) Tracked(HttpMessageHandler inner)
    {
        var tracker = new BusyTracker { InnerHandler = inner };
        var percents = new List<int?>();
        tracker.Changed += () => percents.Add(tracker.Percent);
        return (tracker, new HttpClient(tracker) { BaseAddress = new Uri("http://localhost/") }, percents);
    }

    private static byte[] Payload(int size) => [.. Enumerable.Range(0, size).Select(i => (byte)i)];

    [Fact]
    public async Task Download_reports_rising_percent_and_keeps_the_body()
    {
        var payload = Payload(200_000);
        var (tracker, http, percents) = Tracked(new PayloadHandler(payload));

        var body = await http.GetByteArrayAsync("api/files/a.pdf", TestContext.Current.CancellationToken);

        Assert.Equal(payload, body);
        var known = percents.OfType<int>().ToList();
        Assert.True(known.Count > 2);
        Assert.Equal(known.Order(), known);
        Assert.Equal(100, known[^1]);
        Assert.Null(tracker.Percent);
    }

    [Fact]
    public async Task Upload_reports_percent_and_sends_the_same_bytes()
    {
        var upload = Payload(150_000);
        var inner = new PayloadHandler([]);
        var (_, http, percents) = Tracked(inner);

        await http.PostAsync("api/files", new ByteArrayContent(upload), TestContext.Current.CancellationToken);

        Assert.Equal(upload, inner.Received);
        Assert.Contains(100, percents);
        Assert.True(percents.OfType<int>().Count() > 2);
    }
}
