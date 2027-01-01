using ErlikBorcu.Application.Sync;

namespace ErlikBorcu.Api.Sync;

/// <summary>
/// Boss oturumu uç noktaları (JWT). Kurallar sefer uçlarıyla aynı (<see cref="ActionHttp"/>): <c>state_version</c>,
/// <c>request_id</c>, satır kilidi; aynı request_id ile ikinci istek ilk yanıtı alır, ödül ikinci kez yazılmaz.
/// <list type="bullet">
/// <item><c>/boss/start</c>: oturumu açar; yanıtın <c>boss_session</c>'ı oturum kimliği, boss_seed ve dondurulan takım.</item>
/// <item><c>/boss/submit</c>: girdi kaydı + istemcinin sonucu ve hash'i; yanıtın <c>boss_result</c>'ı doğrulamanın sonucu.</item>
/// <item><c>/boss/abandon</c>: oturumu bırakır (yenilgi).</item>
/// </list>
/// </summary>
public static class BossEndpoints
{
    /// <summary>Kayıt sınırı: savaş en fazla 30 tur (Core TurnLimit) × 4 kahraman sürer; fazlası kötü niyetlidir.</summary>
    public const int MaxLogLines = 1000;

    public const int MaxLineLength = 128;

    public static IEndpointRouteBuilder MapBossEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/boss").RequireAuthorization();

        group.MapPost("/start", async (BossStartRequest? r, HttpContext context, BossService service, CancellationToken ct) =>
        {
            if (ActionHttp.Common(context, r?.StateVersion, r?.RequestId, out var account) is { } error)
            {
                return error;
            }

            if (r!.HeroIds is not { } heroes || string.IsNullOrEmpty(r.Layer))
            {
                return ActionHttp.Invalid("hero_ids_and_layer_required");
            }

            return ActionHttp.Send(await service.StartAsync(account, r.RequestId!.Value, r.StateVersion!.Value, heroes, r.Layer, ct));
        });

        group.MapPost("/submit", async (BossSubmitRequest? r, HttpContext context, BossService service, CancellationToken ct) =>
        {
            if (ActionHttp.Common(context, r?.StateVersion, r?.RequestId, out var account) is { } error)
            {
                return error;
            }

            if (r!.SessionId is not { } session || r.Log is not { } log || string.IsNullOrEmpty(r.Hash))
            {
                return ActionHttp.Invalid("session_id_log_and_hash_required");
            }

            bool? victory = r.Outcome switch { "victory" => true, "defeat" => false, _ => null };
            if (victory == null)
            {
                return ActionHttp.Invalid("outcome_must_be_victory_or_defeat");
            }

            if (log.Count > MaxLogLines || log.Any(l => l == null || l.Length > MaxLineLength))
            {
                return ActionHttp.Invalid("log_too_long");
            }

            return ActionHttp.Send(await service.SubmitAsync(account, r.RequestId!.Value, r.StateVersion!.Value, session, log, victory.Value,
                r.Hash, ct));
        });

        group.MapPost("/abandon", async (BossAbandonRequest? r, HttpContext context, BossService service, CancellationToken ct) =>
        {
            if (ActionHttp.Common(context, r?.StateVersion, r?.RequestId, out var account) is { } error)
            {
                return error;
            }

            if (r!.SessionId is not { } session)
            {
                return ActionHttp.Invalid("session_id_required");
            }

            return ActionHttp.Send(await service.AbandonAsync(account, r.RequestId!.Value, r.StateVersion!.Value, session, ct));
        });

        return app;
    }
}
