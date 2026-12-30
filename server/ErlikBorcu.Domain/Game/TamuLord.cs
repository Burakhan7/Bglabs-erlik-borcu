namespace ErlikBorcu.Domain.Game;

/// <summary>Bir katın efendisinin türü (kanon: yazılı, oyuncu verisi, gölge).</summary>
public enum TamuLordKind
{
    /// <summary>Birinci kuşağın yazılı atası.</summary>
    Written = 0,

    /// <summary>Oyuncunun eski bir Erlik'i, o kuşağın verisinden üretilir (F6-03).</summary>
    PlayerData = 1,

    /// <summary>Kırık Örs'ten sonra boşalan katlara oturan Gölge Ata.</summary>
    Shadow = 2,
}

/// <summary>
/// Hesabın Tamu'sunda bir katın şu anki efendisi; kat yerleşim kuralının verisi (F6-02). Kanon: Tamu'da her zaman dokuz
/// efendi vardır, bu yüzden (hesap, kat) benzersizdir.
/// </summary>
public sealed class TamuLord
{
    public const int MinLayer = 1;
    public const int MaxLayer = 9;

    private TamuLord()
    {
    }

    public TamuLord(Guid id, Guid accountId, int layer, TamuLordKind kind, Guid? sourceGenerationId, DateTimeOffset now)
    {
        if (layer < MinLayer || layer > MaxLayer)
        {
            throw new ArgumentOutOfRangeException(nameof(layer), "Kat 1-9.");
        }

        Id = id;
        AccountId = accountId;
        Layer = layer;
        Kind = kind;
        SourceGenerationId = sourceGenerationId;
        UpdatedAt = now;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    /// <summary>Kat sırası, 1-9.</summary>
    public int Layer { get; private set; }

    public TamuLordKind Kind { get; private set; }

    /// <summary>Kaynak kuşak: oyuncu verisinde zorunlu, yazılı atada boş, gölgede isteğe bağlı (örsü kıran kuşak).</summary>
    public Guid? SourceGenerationId { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Katın efendisi değişir (iniş, örse düşme, Kırık Örs).</summary>
    public void Replace(TamuLordKind kind, Guid? sourceGenerationId, DateTimeOffset now)
    {
        Kind = kind;
        SourceGenerationId = sourceGenerationId;
        UpdatedAt = now;
    }
}

/// <summary>
/// Hesap düzeyinde bir hikâye ya da dünya bayrağı (ör. Borç Defteri sayfası, açılmış hikâye parçası). Anahtar küçük
/// harf, rakam ve <c>._:-</c>; değer serbest metin.
/// </summary>
public sealed class WorldFlag
{
    private WorldFlag()
    {
        Key = "";
        Value = "";
    }

    public WorldFlag(Guid accountId, string key, string value, DateTimeOffset now)
    {
        AccountId = accountId;
        Key = key;
        Value = value;
        UpdatedAt = now;
    }

    public Guid AccountId { get; private set; }

    public string Key { get; private set; }

    public string Value { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public void Set(string value, DateTimeOffset now)
    {
        Value = value;
        UpdatedAt = now;
    }
}
