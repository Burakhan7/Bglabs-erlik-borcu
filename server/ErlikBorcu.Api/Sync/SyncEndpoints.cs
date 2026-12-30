using ErlikBorcu.Api.Auth;
using ErlikBorcu.Application.Sync;
using Microsoft.IdentityModel.JsonWebTokens;

namespace ErlikBorcu.Api.Sync;

public static class SyncEndpoints
{
    /// <summary>
    /// POST /sync (JWT). İstek yalnızca <c>state_version</c> taşır; başka alanlar (istemci saati dahil) okunmaz.
    /// 200: oyun özeti + yeni state_version. 409: sürüm tutmadı, hiçbir şey yazılmadı; yanıtta güncel sürüm.
    /// </summary>
    public static IEndpointRouteBuilder MapSyncEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/sync", async (SyncRequest? request, HttpContext context, SyncService sync, CancellationToken ct) =>
            {
                if (!Guid.TryParse(context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var accountId))
                {
                    return Results.Unauthorized();
                }

                if (request?.StateVersion is not { } version)
                {
                    return Results.Json(new ErrorResponse("state_version_required"), statusCode: StatusCodes.Status400BadRequest);
                }

                var result = await sync.SyncAsync(accountId, version, ct);
                return result.Status switch
                {
                    SyncStatus.Ok => Results.Ok(result.Response),
                    SyncStatus.Conflict => Results.Json(new SyncConflict(result.CurrentVersion!.Value), statusCode: StatusCodes.Status409Conflict),
                    _ => Results.Unauthorized(),
                };
            })
            .RequireAuthorization();
        return app;
    }
}
