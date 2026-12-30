using ErlikBorcu.Api.Auth;
using ErlikBorcu.Application.Sync;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Domain.Game.Expeditions;

namespace ErlikBorcu.Api.Sync;

/// <summary>
/// Sefer uç noktaları (JWT). Her istek <c>state_version</c> ve <c>request_id</c> (UUID) taşır. Aynı request_id ile gelen
/// ikinci istek ilk yanıtı alır (durum kodu dahil); eylem ikinci kez işlenmez.
/// <list type="bullet">
/// <item>200: oyun özeti (/sync ile aynı) + yeni state_version; toplamada <c>collected</c>.</item>
/// <item>400: geçersiz istek (<c>error</c> kodu, değişmemiş state_version).</item>
/// <item>409: kural reddi (yuva dolu, karar bekleniyor…) ya da <c>stale_state_version</c>; hiçbir şey yazılmadı.</item>
/// <item>422: <c>request_id_reused</c>: aynı kimlik başka bir eylemde kullanılmış.</item>
/// </list>
/// </summary>
public static class ExpeditionEndpoints
{
    public static IEndpointRouteBuilder MapExpeditionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/expeditions").RequireAuthorization();

        group.MapPost("/ordinary/start", async (OrdinaryStartRequest? r, HttpContext context, ExpeditionService service, CancellationToken ct) =>
        {
            if (Common(context, r?.StateVersion, r?.RequestId, out var account) is { } error)
            {
                return error;
            }

            if (r!.QueueIndex is not { } queue || r.HeroIds is not { } heroes || string.IsNullOrEmpty(r.Layer) || r.DurationMinutes is not { } minutes)
            {
                return Invalid("queue_index_hero_ids_layer_and_duration_minutes_required");
            }

            return Send(await service.StartOrdinaryAsync(account, r.RequestId!.Value, r.StateVersion!.Value, queue, heroes, r.Layer, minutes, ct));
        });

        group.MapPost("/deep/start", async (DeepStartRequest? r, HttpContext context, ExpeditionService service, CancellationToken ct) =>
        {
            if (Common(context, r?.StateVersion, r?.RequestId, out var account) is { } error)
            {
                return error;
            }

            if (r!.HeroIds is not { } heroes || string.IsNullOrEmpty(r.Layer))
            {
                return Invalid("hero_ids_and_layer_required");
            }

            DeepTelling? telling = r.Telling switch { "truth" => DeepTelling.Truth, "lie" => DeepTelling.Lie, _ => null };
            if (telling == null)
            {
                return Invalid("telling_must_be_truth_or_lie");
            }

            return Send(await service.StartDeepAsync(account, r.RequestId!.Value, r.StateVersion!.Value, heroes, r.Layer, telling.Value, ct));
        });

        group.MapPost("/collect", async (CollectRequest? r, HttpContext context, ExpeditionService service, CancellationToken ct) =>
        {
            if (Common(context, r?.StateVersion, r?.RequestId, out var account) is { } error)
            {
                return error;
            }

            CollectKind? kind = r!.Kind switch { "ordinary" => CollectKind.Ordinary, "deep" => CollectKind.Deep, _ => null };
            if (kind == null || (kind == CollectKind.Ordinary) != r.QueueIndex.HasValue)
            {
                return Invalid("kind_must_be_ordinary_with_queue_index_or_deep");
            }

            return Send(await service.CollectAsync(account, r.RequestId!.Value, r.StateVersion!.Value, kind.Value, r.QueueIndex, ct));
        });

        group.MapPost("/death-decision", async (DeathDecisionRequest? r, HttpContext context, ExpeditionService service, CancellationToken ct) =>
        {
            if (Common(context, r?.StateVersion, r?.RequestId, out var account) is { } error)
            {
                return error;
            }

            DeathDecision? decision = r!.Decision switch { "bury" => DeathDecision.Bury, "melt" => DeathDecision.Melt, _ => null };
            if (r.HeroId is not { } hero || decision == null)
            {
                return Invalid("hero_id_and_decision_bury_or_melt_required");
            }

            return Send(await service.DecideDeathAsync(account, r.RequestId!.Value, r.StateVersion!.Value, hero, decision.Value, ct));
        });

        return app;
    }

    private static IResult? Common(HttpContext context, long? version, Guid? requestId, out Guid account)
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

    private static IResult Invalid(string error) => Results.Json(new ErrorResponse(error), statusCode: StatusCodes.Status400BadRequest);

    private static IResult Send(ActionResult result) => result.Status switch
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
