namespace ErlikBorcu.Domain.Game;

/// <summary>
/// Hesap düzeyindeki Yer malları: Yol Tütsüsü bakiyesi ve Kuyu Kandili hakkı. Kanon: satın alınan ürünler kuşak
/// değişiminde ve Yeniden İniş'te kaybolmaz, PC alımı hesaba kalıcı Kandil yazar. Bunlar satın alınabilir; korunan
/// alanlardan değildir.
/// </summary>
public sealed class AccountResources
{
    private AccountResources()
    {
    }

    public AccountResources(Guid accountId)
    {
        AccountId = accountId;
    }

    public Guid AccountId { get; private set; }

    /// <summary>Elde bekleyen Yol Tütsüsü (satın alma, reklam, Kandil'in günlük tütsüsü).</summary>
    public int IncenseBalance { get; private set; }

    /// <summary>Süreli Kandil (abonelik, paketlerdeki Kandil günleri) bu ana kadar.</summary>
    public DateTimeOffset? WellLampUntil { get; private set; }

    /// <summary>PC alımının verdiği kalıcı Kandil.</summary>
    public bool WellLampPermanent { get; private set; }

    public bool HasWellLamp(DateTimeOffset now) => WellLampPermanent || (WellLampUntil.HasValue && now < WellLampUntil.Value);

    public void AddIncense(int count)
    {
        if (count < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count));
        }

        IncenseBalance = checked(IncenseBalance + count);
    }

    public void SpendIncense()
    {
        if (IncenseBalance == 0)
        {
            throw new InvalidOperationException("Yol Tütsüsü yok.");
        }

        IncenseBalance--;
    }

    /// <summary>Süreli Kandil'i uzatır: bitmemişse bitişine, bitmişse şimdiye eklenir.</summary>
    public void ExtendWellLamp(TimeSpan duration, DateTimeOffset now)
    {
        var from = WellLampUntil.HasValue && WellLampUntil.Value > now ? WellLampUntil.Value : now;
        WellLampUntil = from + duration;
    }

    public void GrantPermanentWellLamp() => WellLampPermanent = true;
}

/// <summary>
/// Bir sıradan sefer kuyruğunun günlük yol bütçesi (kanon: kuyruk başına günde 24 saat; Core: ExpeditionQueue). Kuyruk
/// açıldıkça satır eklenir. Süren seferin kendisi F2-04'te bu satıra bağlanacak.
/// </summary>
public sealed class DailyBudget
{
    private DailyBudget()
    {
    }

    public DailyBudget(Guid accountId, int queueIndex, long gameDay, long nowUtcMinute)
    {
        if (queueIndex < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(queueIndex));
        }

        AccountId = accountId;
        QueueIndex = queueIndex;
        GameDay = gameDay;
        LastTickMinute = nowUtcMinute;
        LastVisitMinute = nowUtcMinute;
    }

    public Guid AccountId { get; private set; }

    /// <summary>Kuyruk sırası, 0'dan.</summary>
    public int QueueIndex { get; private set; }

    /// <summary>Bütçenin son yazıldığı oyun günü (Core: GameDay.Number, gün dönümü 04:00 TR).</summary>
    public long GameDay { get; private set; }

    /// <summary><see cref="GameDay"/> gününde kullanılan dakika, 0-1440.</summary>
    public long UsedMinutes { get; private set; }

    /// <summary>Gerçek zamanın işlendiği son an, mutlak UTC dakika.</summary>
    public long LastTickMinute { get; private set; }

    /// <summary>Oyuncunun son dönüşü, mutlak UTC dakika; çevrimdışı sınır buradan sayılır.</summary>
    public long LastVisitMinute { get; private set; }

    /// <summary>Core kuyruğunun bütçe durumunu yazar.</summary>
    public void Set(long gameDay, long usedMinutes, long lastTickMinute, long lastVisitMinute)
    {
        GameDay = gameDay;
        UsedMinutes = usedMinutes;
        LastTickMinute = lastTickMinute;
        LastVisitMinute = lastVisitMinute;
    }
}
