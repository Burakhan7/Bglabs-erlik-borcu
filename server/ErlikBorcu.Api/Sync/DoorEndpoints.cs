using ErlikBorcu.Application.Sync;

namespace ErlikBorcu.Api.Sync;

/// <summary>
/// Kapı uç noktaları (JWT, F2-08). Kurallar sefer uçlarıyla aynı (<see cref="ActionHttp"/>): <c>state_version</c>,
/// <c>request_id</c>, satır kilidi; kapıdaki kahramana sunucunun verdiği opak kimlikle (<c>lodge.door[].id</c>) başvurulur.
/// <list type="bullet">
/// <item><c>/door/accept</c>: konakta boş yuva varsa kadroya alır; yoksa 409 <c>lodge_full</c>.</item>
/// <item><c>/door/replace</c>: kadrodaki birini (<c>hero_id</c>) çıkarıp yerine alır. Seferdeki, boss oturumundaki ya da
/// göm/erit kararı bekleyen kahraman çıkarılamaz (409).</item>
/// <item><c>/door/decline</c>: geri çevirir.</item>
/// </list>
/// </summary>
public static class DoorEndpoints
{
    public static IEndpointRouteBuilder MapDoorEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/door").RequireAuthorization();

        group.MapPost("/accept", async (DoorRequest? r, HttpContext context, DoorService service, CancellationToken ct) =>
        {
            if (ActionHttp.Common(context, r?.StateVersion, r?.RequestId, out var account) is { } error)
            {
                return error;
            }

            if (r!.DoorHeroId is not { } door)
            {
                return ActionHttp.Invalid("door_hero_id_required");
            }

            return ActionHttp.Send(await service.AcceptAsync(account, r.RequestId!.Value, r.StateVersion!.Value, door, ct));
        });

        group.MapPost("/replace", async (DoorReplaceRequest? r, HttpContext context, DoorService service, CancellationToken ct) =>
        {
            if (ActionHttp.Common(context, r?.StateVersion, r?.RequestId, out var account) is { } error)
            {
                return error;
            }

            if (r!.DoorHeroId is not { } door || r.HeroId is not { } hero)
            {
                return ActionHttp.Invalid("door_hero_id_and_hero_id_required");
            }

            return ActionHttp.Send(await service.ReplaceAsync(account, r.RequestId!.Value, r.StateVersion!.Value, door, hero, ct));
        });

        group.MapPost("/decline", async (DoorRequest? r, HttpContext context, DoorService service, CancellationToken ct) =>
        {
            if (ActionHttp.Common(context, r?.StateVersion, r?.RequestId, out var account) is { } error)
            {
                return error;
            }

            if (r!.DoorHeroId is not { } door)
            {
                return ActionHttp.Invalid("door_hero_id_required");
            }

            return ActionHttp.Send(await service.DeclineAsync(account, r.RequestId!.Value, r.StateVersion!.Value, door, ct));
        });

        return app;
    }
}
