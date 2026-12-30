using ErlikBorcu.Application.Auth;
using Microsoft.IdentityModel.JsonWebTokens;

namespace ErlikBorcu.Api.Auth;

public sealed record GuestRequest(string? InstallSecret);

public sealed record LoginRequest(string? AccountId, string? InstallSecret);

public sealed record RefreshRequest(string? RefreshToken);

public sealed record TokenResponse(Guid AccountId, string AccessToken, DateTimeOffset AccessTokenExpiresAt, string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt, string TokenType = "Bearer");

public sealed record ErrorResponse(string Error);

public sealed record MeResponse(Guid AccountId);

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this WebApplication app)
    {
        var auth = app.MapGroup("/auth");
        auth.MapPost("/guest", async (GuestRequest body, AuthService service, CancellationToken ct) =>
                Respond(await service.RegisterGuestAsync(body.InstallSecret, ct), StatusCodes.Status201Created))
            .RequireRateLimiting(RateLimits.GuestPolicy);
        auth.MapPost("/login", async (LoginRequest body, AuthService service, CancellationToken ct) =>
                Respond(await service.LoginAsync(body.AccountId, body.InstallSecret, ct), StatusCodes.Status200OK))
            .RequireRateLimiting(RateLimits.LoginPolicy);
        auth.MapPost("/refresh", async (RefreshRequest body, AuthService service, CancellationToken ct) =>
            Respond(await service.RefreshAsync(body.RefreshToken, ct), StatusCodes.Status200OK));
        auth.MapPost("/logout", async (RefreshRequest body, AuthService service, CancellationToken ct) =>
        {
            await service.LogoutAsync(body.RefreshToken, ct);
            return Results.NoContent();
        });

        app.MapGet("/me", (HttpContext context) =>
                Guid.TryParse(context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var id)
                    ? Results.Ok(new MeResponse(id))
                    : Results.Unauthorized())
            .RequireAuthorization();
    }

    private static IResult Respond(AuthResult result, int successStatus)
    {
        if (result.Succeeded)
        {
            var t = result.Tokens!;
            return Results.Json(new TokenResponse(t.AccountId, t.AccessToken, t.AccessTokenExpiresAt, t.RefreshToken, t.RefreshTokenExpiresAt),
                statusCode: successStatus);
        }

        return result.Error switch
        {
            AuthError.InvalidInstallSecret => Results.Json(new ErrorResponse("invalid_install_secret"), statusCode: StatusCodes.Status400BadRequest),
            AuthError.AlreadyRegistered => Results.Json(new ErrorResponse("already_registered"), statusCode: StatusCodes.Status409Conflict),
            AuthError.InvalidCredentials => Results.Json(new ErrorResponse("invalid_credentials"), statusCode: StatusCodes.Status401Unauthorized),
            _ => Results.Json(new ErrorResponse("invalid_refresh_token"), statusCode: StatusCodes.Status401Unauthorized),
        };
    }
}
