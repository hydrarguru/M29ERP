using Microsoft.AspNetCore.SignalR;

namespace M29.Api.Realtime;

public static class BoardNotifier
{
    private const string AuthPath = "/api/auth";

    public static void UseBoardNotifications(this WebApplication app) =>
        app.Use(async (context, next) =>
        {
            await next();
            if (ChangesData(context)) await context.RequestServices.GetRequiredService<IHubContext<BoardHub>>().Clients.All.SendAsync(BoardHub.BoardChanged);
        });

    private static bool ChangesData(HttpContext context) =>
        !HttpMethods.IsGet(context.Request.Method)
        && !HttpMethods.IsHead(context.Request.Method)
        && !HttpMethods.IsOptions(context.Request.Method)
        && context.Response.StatusCode is >= 200 and < 300
        && context.Request.Path.StartsWithSegments("/api")
        && !context.Request.Path.StartsWithSegments(AuthPath)
        && !context.Request.Path.StartsWithSegments("/api/hubs");
}
