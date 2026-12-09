using System.Threading.RateLimiting;
using Dapper;
using M29.Api.Db;
using M29.Api.Realtime;
using M29.Contracts;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.IdentityModel.Tokens;

namespace M29.Api.Auth;

public static class AuthSetup
{
    public const string AdminPolicy = "Admin";
    public const string LoginPolicy = "Login";
    public const int LoginAttemptsPerMinute = 10;

    public static void AddM29Auth(this IServiceCollection services)
    {
        services.AddSingleton<TokenService>();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IConfiguration, TimeProvider>((options, configuration, time) =>
            {
                options.MapInboundClaims = false;
                options.Events = new JwtBearerEvents { OnMessageReceived = ReadHubTokenFromQuery, OnTokenValidated = RejectStaleUserAsync };
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = false,
                    ValidateAudience = false,
                    IssuerSigningKey = TokenService.SigningKey(configuration),
                    NameClaimType = "name",
                    RoleClaimType = "role",
                    LifetimeValidator = (notBefore, expires, _, _) =>
                    {
                        var now = time.GetUtcNow().UtcDateTime;
                        return notBefore <= now && now < expires;
                    },
                };
            });
        services.AddOptions<ForwardedHeadersOptions>().Configure<IConfiguration>((options, configuration) =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
            // Caddy and the web app forward the browser's address from this network; anyone else could forge it.
            if (configuration["TrustedProxyNetwork"] is { Length: > 0 } network) options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
        });
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(LoginPolicy, context => context.Connection.RemoteIpAddress is { } ip
                ? RateLimitPartition.GetFixedWindowLimiter(ip.ToString(), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = LoginAttemptsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                })
                : RateLimitPartition.GetNoLimiter(""));
        });
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(AdminPolicy, policy => policy.RequireRole(Roles.Admin));
    }

    // Browsers cannot set an Authorization header on a WebSocket, so only the hub accepts the token in the query string.
    private static Task ReadHubTokenFromQuery(MessageReceivedContext context)
    {
        if (context.Request.Path.StartsWithSegments(BoardHub.Path) && context.Request.Query["access_token"] is { Count: > 0 } token)
        {
            context.Token = token;
        }

        return Task.CompletedTask;
    }

    private static async Task RejectStaleUserAsync(TokenValidatedContext context)
    {
        var principal = context.Principal!;
        await using var connection = await context.HttpContext.RequestServices.GetRequiredService<Database>().OpenAsync();
        var role = await connection.ExecuteScalarAsync<string?>(
            "SELECT role FROM users WHERE id = @id AND active", new { id = principal.FindFirst("sub")?.Value });
        if (role is null || role != principal.FindFirst("role")?.Value) context.Fail("User is inactive or their role has changed.");
    }
}
