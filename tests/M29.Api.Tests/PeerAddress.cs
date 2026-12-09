using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace M29.Api.Tests;

// TestServer leaves the connection's remote address empty, so tests name the peer in a header.
public sealed class PeerAddress : IStartupFilter
{
    private const string Header = "X-Test-Peer";

    public static void FromHeader(IServiceCollection services) => services.AddSingleton<IStartupFilter, PeerAddress>();

    public static HttpClient Client(WebApplicationFactory<Program> server, string peer, string forwardedFor)
    {
        var client = server.CreateClient();
        client.DefaultRequestHeaders.Add(Header, peer);
        client.DefaultRequestHeaders.Add("X-Forwarded-For", forwardedFor);
        return client;
    }

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use((context, nextMiddleware) =>
        {
            if (context.Request.Headers[Header] is [{ } peer]) context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
            return nextMiddleware(context);
        });
        next(app);
    };
}
