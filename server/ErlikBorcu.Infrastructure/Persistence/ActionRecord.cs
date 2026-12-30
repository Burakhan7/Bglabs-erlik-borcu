namespace ErlikBorcu.Infrastructure.Persistence;

/// <summary>
/// action_requests: bir eylemin istek kimliği ve istemciye verilen yanıt (Application: StoredAction). Aynı kimlikle
/// gelen ikinci istek bu yanıtı alır. Kayıtlar <see cref="GameStore.RequestRetention"/> sonra silinir.
/// </summary>
internal sealed class ActionRecord
{
    public Guid AccountId { get; set; }

    public Guid RequestId { get; set; }

    public string Action { get; set; } = "";

    /// <summary>Application.Sync.ActionStatus (0 tamam, 1 geçersiz, 2 ret).</summary>
    public int Status { get; set; }

    /// <summary>Yanıt gövdesi (JSON).</summary>
    public string Body { get; set; } = "{}";

    public DateTimeOffset CreatedAt { get; set; }
}
