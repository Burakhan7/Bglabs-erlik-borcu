using ErlikBorcu.Application.Sync;

namespace ErlikBorcu.Api.Sync;

/// <summary>
/// Giriş (F3-04, JWT). Tek yeni uç: <c>POST /intro/advance</c> (<c>state_version</c>, <c>request_id</c>, <c>intent</c>).
/// Adımlar sunucuda tutulur; istemci yalnızca niyet gönderir. Kurallar sefer uçlarıyla aynı (<see cref="ActionHttp"/>).
/// <list type="bullet">
/// <item><c>witness_death</c>: death → name. <c>accept_name</c>: name → first_hero (kapıya hikâyeli kahraman gelir).</item>
/// <item><c>start_tutorial</c>: öğretici seferi başlatır (bir kez; ikincisi 409 <c>tutorial_already_started</c>).</item>
/// <item><c>collect_tutorial</c>: bitmiş seferin dönüşü (garanti Common eşya), tutorial_expedition → first_melt.</item>
/// </list>
/// first_hero ve first_melt mevcut uçlarla geçer (<c>/door/accept</c>, <c>/inventory/melt</c>): ayrı uç açmamak için.
/// Adımın olmayan niyet 409 <c>intro_step_mismatch</c>, giriş bittiyse 409 <c>intro_done</c>; bilinmeyen niyet 400.
/// </summary>
public static class IntroEndpoints
{
    public static IEndpointRouteBuilder MapIntroEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/intro").RequireAuthorization();

        group.MapPost("/advance", async (IntroRequest? r, HttpContext context, IntroService service, CancellationToken ct) =>
        {
            if (ActionHttp.Common(context, r?.StateVersion, r?.RequestId, out var account) is { } error)
            {
                return error;
            }

            if (IntroService.ParseIntent(r!.Intent) is not { } intent)
            {
                return ActionHttp.Invalid(r.Intent == null ? "intent_required" : "invalid_intent");
            }

            return ActionHttp.Send(await service.AdvanceAsync(account, r.RequestId!.Value, r.StateVersion!.Value, intent, ct));
        });

        return app;
    }
}
