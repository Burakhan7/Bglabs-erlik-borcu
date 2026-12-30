using ErlikBorcu.Application.Sync;
using ErlikBorcu.Core.Content;

namespace ErlikBorcu.Api.Sync;

/// <summary>
/// Envanter uç noktaları (JWT, F2-05). Eşyaya hep opak kimlikle (<c>item_id</c>, envanterdeki <c>id</c>) başvurulur.
/// Her istek <c>state_version</c> ve <c>request_id</c> taşır; durum kodları sefer uçlarıyla aynı (<see cref="ActionHttp"/>).
/// <list type="bullet">
/// <item><c>POST /inventory/equip</c>: <c>item_id</c>, <c>hero_id</c>, <c>slot</c> (weapon | armor | ring).</item>
/// <item><c>POST /inventory/unequip</c>, <c>/inventory/melt</c>, <c>/inventory/reroll</c>: <c>item_id</c>.</item>
/// </list>
/// </summary>
public static class InventoryEndpoints
{
    public static IEndpointRouteBuilder MapInventoryEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/inventory").RequireAuthorization();

        group.MapPost("/equip", async (EquipRequest? r, HttpContext context, InventoryService service, CancellationToken ct) =>
        {
            if (ActionHttp.Common(context, r?.StateVersion, r?.RequestId, out var account) is { } error)
            {
                return error;
            }

            if (r!.ItemId is not { } item || r.HeroId is not { } hero)
            {
                return ActionHttp.Invalid("item_id_and_hero_id_required");
            }

            ItemSlot? slot = r.Slot switch { "weapon" => ItemSlot.Weapon, "armor" => ItemSlot.Armor, "ring" => ItemSlot.Ring, _ => null };
            if (slot == null)
            {
                return ActionHttp.Invalid("slot_must_be_weapon_armor_or_ring");
            }

            return ActionHttp.Send(await service.EquipAsync(account, r.RequestId!.Value, r.StateVersion!.Value, item, hero, slot.Value, ct));
        });

        group.MapPost("/unequip", (ItemRequest? r, HttpContext context, InventoryService service, CancellationToken ct) =>
            OnItem(r, context, (account, item) => service.UnequipAsync(account, r!.RequestId!.Value, r.StateVersion!.Value, item, ct)));

        group.MapPost("/melt", (ItemRequest? r, HttpContext context, InventoryService service, CancellationToken ct) =>
            OnItem(r, context, (account, item) => service.MeltAsync(account, r!.RequestId!.Value, r.StateVersion!.Value, item, ct)));

        group.MapPost("/reroll", (ItemRequest? r, HttpContext context, InventoryService service, CancellationToken ct) =>
            OnItem(r, context, (account, item) => service.RerollAsync(account, r!.RequestId!.Value, r.StateVersion!.Value, item, ct)));

        return app;
    }

    private static async Task<IResult> OnItem(ItemRequest? r, HttpContext context, Func<Guid, Guid, Task<ActionResult>> run)
    {
        if (ActionHttp.Common(context, r?.StateVersion, r?.RequestId, out var account) is { } error)
        {
            return error;
        }

        return r!.ItemId is { } item ? ActionHttp.Send(await run(account, item)) : ActionHttp.Invalid("item_id_required");
    }
}
