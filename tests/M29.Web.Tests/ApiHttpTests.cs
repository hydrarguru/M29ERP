using M29.Web.Services;

namespace M29.Web.Tests;

public class ApiHttpTests
{
    [Fact]
    public async Task Api_calls_carry_the_browser_address()
    {
        var handler = new CapturingHandler();
        using var http = WebApp.CreateApiHttp(new Uri("http://api:8080/"), "203.0.113.9", handler);

        await http.GetAsync("/api/health", TestContext.Current.CancellationToken);

        Assert.Equal(["203.0.113.9"], handler.Request!.Headers.TryGetValues("X-Forwarded-For", out var values) ? values : []);
    }

    [Fact]
    public async Task Api_calls_without_a_known_address_add_no_header()
    {
        var handler = new CapturingHandler();
        using var http = WebApp.CreateApiHttp(new Uri("http://api:8080/"), null, handler);

        await http.GetAsync("/api/health", TestContext.Current.CancellationToken);

        Assert.False(handler.Request!.Headers.Contains("X-Forwarded-For"));
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK));
        }
    }
}
