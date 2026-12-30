using ErlikBorcu.Api.Auth;
using ErlikBorcu.Application.Sync;
using Microsoft.IdentityModel.JsonWebTokens;

namespace ErlikBorcu.Api.Sync;

public static class SyncEndpoints
{
    /// <summary>
    /// POST /sync (JWT). İstek <c>state_version</c> ve (oyun açılmadıysa) <c>heir_name</c> taşır; başka alanlar
    /// (istemci saati dahil) okunmaz. 200: oyun özeti + yeni state_version. 409: sürüm tutmadı, hiçbir şey yazılmadı;
    /// yanıtta güncel sürüm. 400: state_version ya da (ilk sync'te) geçerli bir mirasçı adı yok.
    /// </summary>
    public static IEndpointRouteBuilder MapSyncEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/sync", async (SyncRequest? request, HttpContext context, SyncService sync, CancellationToken ct) =>
            {
                if (!TryGetAccount(context, out var accountId))
                {
                    return Results.Unauthorized();
                }

                if (request?.StateVersion is not { } version)
                {
                    return Results.Json(new ErrorResponse("state_version_required"), statusCode: StatusCodes.Status400BadRequest);
                }

                var result = await sync.SyncAsync(accountId, version, request.HeirName, ct);
                return result.Status switch
                {
                    SyncStatus.Ok => Results.Ok(result.Response),
                    SyncStatus.Conflict => Results.Json(new ActionError(result.Error!, result.CurrentVersion!.Value), statusCode: StatusCodes.Status409Conflict),
                    SyncStatus.Invalid => Results.Json(new ActionError(result.Error!, result.CurrentVersion!.Value), statusCode: StatusCodes.Status400BadRequest),
                    _ => Results.Unauthorized(),
                };
            })
            .RequireAuthorization();
        return app;
    }

    internal static bool TryGetAccount(HttpContext context, out Guid accountId) =>
        Guid.TryParse(context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out accountId);
}
