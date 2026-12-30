using ErlikBorcu.Api.Auth;
using ErlikBorcu.Application.Sync;

namespace ErlikBorcu.Api.Sync;

/// <summary>
/// Oyun eylem uçlarının (sefer, envanter) ortak HTTP kuralları: JWT'deki hesap, zorunlu <c>state_version</c> ve
/// <c>request_id</c>, eylem sonucunun durum koduna çevrilmesi (200, 400, 409, 422).
/// </summary>
internal static class ActionHttp
{
    internal static IResult? Common(HttpContext context, long? version, Guid? requestId, out Guid account)
    {
        if (!SyncEndpoints.TryGetAccount(context, out account))
        {
            return Results.Unauthorized();
        }

        if (version == null)
        {
            return Invalid("state_version_required");
        }

        return requestId is null || requestId == Guid.Empty ? Invalid("request_id_required") : null;
    }

    internal static IResult Invalid(string error) => Results.Json(new ErrorResponse(error), statusCode: StatusCodes.Status400BadRequest);

    internal static IResult Send(ActionResult result) => result.Status switch
    {
        ActionStatus.UnknownAccount => Results.Unauthorized(),
        _ => Results.Text(result.Body, "application/json", System.Text.Encoding.UTF8, result.Status switch
        {
            ActionStatus.Ok => StatusCodes.Status200OK,
            ActionStatus.Invalid => StatusCodes.Status400BadRequest,
            ActionStatus.RequestIdReused => StatusCodes.Status422UnprocessableEntity,
            _ => StatusCodes.Status409Conflict,
        }),
    };
}
