using System.Net;

namespace M29.Client.Api;

public sealed class BusyTracker : DelegatingHandler
{
    private const int ChunkSize = 16 * 1024;

    private readonly Lock _gate = new();
    private int _inFlight;
    private long _totalBytes;
    private long _doneBytes;

    public bool IsBusy
    {
        get { lock (_gate) return _inFlight > 0; }
    }

    public int? Percent
    {
        get { lock (_gate) return PercentLocked(); }
    }

    public event Action? Changed;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (IsBackgroundPoll(request)) return await base.SendAsync(request, cancellationToken);
        Update(() => _inFlight++);
        try
        {
            if (request.Content?.Headers.ContentLength is > 0) request.Content = await UploadAsync(request.Content, cancellationToken);
            var response = await base.SendAsync(request, cancellationToken);
            if (response.Content.Headers.ContentLength is > 0) response.Content = await DownloadAsync(response.Content, cancellationToken);
            return response;
        }
        finally
        {
            Update(() =>
            {
                if (--_inFlight == 0) _totalBytes = _doneBytes = 0;
            });
        }
    }

    // Status polls run every 30 s and card moves finish in milliseconds; a busy bar for either would only flash.
    private static bool IsBackgroundPoll(HttpRequestMessage request) =>
        request.RequestUri?.AbsolutePath is { } path &&
        (path.EndsWith("/api/health") || path.EndsWith("/api/status/storage") || path.EndsWith("/api/status/database") ||
         (path.StartsWith("/api/jobs/") && path.EndsWith("/move")));

    private async Task<HttpContent> UploadAsync(HttpContent content, CancellationToken cancellationToken)
    {
        var bytes = await content.ReadAsByteArrayAsync(cancellationToken);
        Update(() => _totalBytes += bytes.Length);
        return CopyHeaders(content, new ReportingContent(bytes, sent => Update(() => _doneBytes += sent)));
    }

    private async Task<HttpContent> DownloadAsync(HttpContent content, CancellationToken cancellationToken)
    {
        var length = content.Headers.ContentLength!.Value;
        Update(() => _totalBytes += length);
        using var buffer = new MemoryStream();
        await using (var source = await content.ReadAsStreamAsync(cancellationToken))
        {
            var chunk = new byte[ChunkSize];
            int read;
            while ((read = await source.ReadAsync(chunk, cancellationToken)) > 0)
            {
                buffer.Write(chunk, 0, read);
                Update(() => _doneBytes += read);
            }
        }

        return CopyHeaders(content, new ByteArrayContent(buffer.ToArray()));
    }

    private static HttpContent CopyHeaders(HttpContent from, HttpContent to)
    {
        foreach (var header in from.Headers) to.Headers.TryAddWithoutValidation(header.Key, header.Value);
        from.Dispose();
        return to;
    }

    private void Update(Action change)
    {
        bool changed;
        lock (_gate)
        {
            var before = (_inFlight > 0, PercentLocked());
            change();
            changed = before != (_inFlight > 0, PercentLocked());
        }

        if (changed) Changed?.Invoke();
    }

    private int? PercentLocked() => _totalBytes > 0 ? (int)(_doneBytes * 100 / _totalBytes) : null;

    private sealed class ReportingContent(byte[] bytes, Action<int> sent) : HttpContent
    {
        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            for (var offset = 0; offset < bytes.Length; offset += ChunkSize)
            {
                var count = Math.Min(ChunkSize, bytes.Length - offset);
                await stream.WriteAsync(bytes.AsMemory(offset, count));
                sent(count);
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            length = bytes.Length;
            return true;
        }
    }
}
