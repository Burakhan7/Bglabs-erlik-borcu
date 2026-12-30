namespace ErlikBorcu.Domain.Game.Expeditions;

/// <summary>Risk ekranında Erlik'in kahramana söylediği (Kurgu İncili › Derin sefer kuralları).</summary>
public enum DeepTelling
{
    Truth = 0,

    /// <summary>Yalan: +2 Karalık (Core: LieToHero), güven −1.</summary>
    Lie = 1,
}

/// <summary>
/// Hesabın tek derin sefer yuvasındaki sefer (sürüyor ya da bitip toplanmamış). Plan başlangıçta dondurulur; Core
/// <see cref="ErlikBorcu.Core.Expeditions.Deep.DeepSlot"/>'u her istekte bu satırdan geri kurulur. Süre çevrimdışı
/// sınırdan ve günlük bütçeden bağımsızdır: başlangıçtan 120 gerçek dakika sonra biter.
/// </summary>
public sealed class DeepExpedition
{
    private DeepExpedition()
    {
        LayerId = "";
        Team = Array.Empty<MemberSnapshot>();
    }

    internal DeepExpedition(Guid accountId, Guid generationId, long number, int descentNumber, string layerId, int startDepth,
        long emberMultiplierRaw, IReadOnlyList<MemberSnapshot> team, DeepTelling telling, long startMinute, DateTimeOffset now)
        : this()
    {
        AccountId = accountId;
        GenerationId = generationId;
        Number = number;
        DescentNumber = descentNumber;
        LayerId = layerId;
        StartDepth = startDepth;
        EmberMultiplierRaw = emberMultiplierRaw;
        Team = team;
        Telling = telling;
        StartMinute = startMinute;
        StartedAt = now;
    }

    public Guid AccountId { get; private set; }

    public Guid GenerationId { get; private set; }

    /// <summary>derin_sefer_id: iniş içindeki sıra (deep_seed = H(descent, DEEP, no)).</summary>
    public long Number { get; private set; }

    public int DescentNumber { get; private set; }

    public string LayerId { get; private set; }

    public int StartDepth { get; private set; }

    public long EmberMultiplierRaw { get; private set; }

    public IReadOnlyList<MemberSnapshot> Team { get; private set; }

    public DeepTelling Telling { get; private set; }

    /// <summary>Başlangıç, mutlak UTC dakika (Core: DeepSlot.StartMinute).</summary>
    public long StartMinute { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }
}
