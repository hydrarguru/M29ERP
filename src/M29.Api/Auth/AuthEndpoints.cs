using M29.Api.Db;
using M29.Api.Users;
using M29.Contracts;

namespace M29.Api.Auth;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapPost("/auth/login", async (Database db, TokenService tokens, LoginRequest request) =>
        {
            await using var connection = await db.OpenAsync();
            var user = await UserStore.VerifyAsync(connection, request.Username.Trim(), request.Password);
            return user is null ? Results.Unauthorized() : Results.Ok(new LoginResponse(tokens.Create(user), user));
        }).AllowAnonymous().RequireRateLimiting(AuthSetup.LoginPolicy);
    }
}
