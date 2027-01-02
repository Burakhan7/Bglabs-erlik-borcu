namespace ErlikBorcu.Domain.Game;

/// <summary>Yüzleşmenin türü: kuşakta ataya ilk inişte sahne, Redescent'te karşılama (Core: ConfrontationKind).</summary>
public enum ConfrontationType
{
    Scene = 0,
    Greeting = 1,
}

/// <summary>
/// Boss'un önünde açılan yüzleşme (F3-08). Kuşağın her inişinde her ata için bir kez, o inişin ilk boss oturumu açılırken
/// yazılır; satırlar o anda seçilir ve saklanır (Blackening sonradan değişse de aynı yüzleşme okunur). Kaç kez yenilinirse
/// yenilsin, aynı inişte tekrar açılmaz. Satırı yalnızca satır kimlikleri taşır; hangi durumun seçildiği, Blackening ya da
/// kademe saklanmaz ve istemciye gitmez. Yazan tek yol <see cref="Rules.ConfrontationWriter"/>.
/// </summary>
public sealed class Confrontation
{
    public Confrontation(Guid id, Guid accountId, Guid generationId, int descentNumber, string bossId, Guid sessionId, ConfrontationType kind,
        IReadOnlyList<string> lines, IReadOnlyList<string> summary, DateTimeOffset openedAt)
    {
        Id = id;
        AccountId = accountId;
        GenerationId = generationId;
        DescentNumber = descentNumber;
        BossId = bossId;
        SessionId = sessionId;
        Kind = kind;
        Lines = lines.ToArray();
        Summary = summary.ToArray();
        OpenedAt = openedAt;
    }

    private Confrontation()
    {
        BossId = null!;
        Lines = null!;
        Summary = null!;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Guid GenerationId { get; private set; }

    /// <summary>Kuşağın iniş_no'su (0'dan; kanondaki "kaçıncı iniş" bunun bir fazlası).</summary>
    public int DescentNumber { get; private set; }

    public string BossId { get; private set; }

    /// <summary>Yüzleşmeyi açan boss oturumu (o inişin ilk oturumu).</summary>
    public Guid SessionId { get; private set; }

    public ConfrontationType Kind { get; private set; }

    /// <summary>PC: sahnenin ya da karşılamanın satırları (yuzlesmeler.csv kimlikleri), sırayla.</summary>
    public string[] Lines { get; private set; }

    /// <summary>Mobil: özetin ya da karşılamanın satırları, sırayla.</summary>
    public string[] Summary { get; private set; }

    public DateTimeOffset OpenedAt { get; private set; }
}
