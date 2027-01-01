namespace ErlikBorcu.Domain.Game;

/// <summary>
/// Bir katın bu inişteki ilerlemesi (Kurgu İncili › Kat kat hikâye: "Kat ilerlemesi derinlik yüzdesiyle ölçülür; yüzde
/// 100 olunca boss kapısı açılır. Enerji yoktur, ilerleme yol alındıkça gelir."). Satır (kuşak, iniş, kat) başına
/// birdir; Yeniden İniş yeni iniş numarası açtığı için ilerleme yeni inişte sıfırdan başlar.
/// <para>Derinlik sefer dönüşü toplanınca yazılır (seferin kazandığı derinlik eklenir). Boss oturumunun sayacı da
/// buradadır: boss_seed = H(descent, BOSS, kat_no, oturum_no) ve oturum_no başlatılan her oturumda bir artar.</para>
/// </summary>
public sealed class FloorProgress
{
    private FloorProgress()
    {
        LayerId = "";
    }

    internal FloorProgress(Guid accountId, Guid generationId, int descentNumber, string layerId)
        : this()
    {
        AccountId = accountId;
        GenerationId = generationId;
        DescentNumber = descentNumber;
        LayerId = layerId;
    }

    public Guid AccountId { get; private set; }

    public Guid GenerationId { get; private set; }

    public int DescentNumber { get; private set; }

    public string LayerId { get; private set; }

    /// <summary>Derinlik, onbinde bir (0-10000; Core: Depth). 10000'de boss kapısı açılır.</summary>
    [RuleProtected]
    public int Depth { get; private set; }

    /// <summary>Katın boss'u yenildi (kat ilerlemesi: sonraki katın boss kapısı bunu bekler).</summary>
    [RuleProtected]
    public bool BossDefeated { get; private set; }

    /// <summary>Bu katta başlatılan boss oturumu sayısı; bir sonraki oturumun oturum_no'su.</summary>
    public long BossSessionsStarted { get; private set; }

    [RuleProtected]
    internal void SetDepth(int basisPoints) => Depth = basisPoints;

    [RuleProtected]
    internal void MarkBossDefeated() => BossDefeated = true;

    /// <summary>Yeni oturumun oturum_no'su; sayaç bir artar (bırakılan ve süresi dolan oturumlar da sayılır).</summary>
    internal long NextBossSession() => checked(BossSessionsStarted++);
}
