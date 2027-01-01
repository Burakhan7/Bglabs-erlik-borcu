using ErlikBorcu.Core.Trust;

namespace ErlikBorcu.Domain.Game.Rules;

/// <summary>Kahraman güveni ve durumu; ölen kahramanın eritilmesi.</summary>
public static class HeroRules
{
    /// <summary>Core'un hesapladığı güveni yazar (<see cref="HeroTrust.Apply"/>).</summary>
    public static void RecordTrust(Hero hero, HeroTrust trust)
    {
        EnsureNotGone(hero);
        hero.SetTrust(trust.Value);
    }

    /// <summary>Sıradan yenilgiden yaralı döndü.</summary>
    public static void Wound(Hero hero)
    {
        EnsureNotGone(hero);
        hero.SetStatus(HeroStatus.Wounded);
    }

    /// <summary>Yaralı kahraman bir sonraki seferini zayıf savaştı; yeniden sağlam.</summary>
    public static void Recover(Hero hero)
    {
        EnsureNotGone(hero);
        hero.SetStatus(HeroStatus.Alive);
    }

    /// <summary>Derin seferde öldü; göm ya da erit kararı verilene kadar bekler (F2-04).</summary>
    public static void Fall(Hero hero, string layerId)
    {
        EnsureNotGone(hero);
        ArgumentException.ThrowIfNullOrEmpty(layerId);
        hero.SetStatus(HeroStatus.Fallen);
        hero.SetFallenLayer(layerId);
    }

    /// <summary>
    /// Kapıdaki kahramana yer açmak için kadrodan ayrıldı (F2-08). Ölüm değildir: Karalık olayı, mezarlık, gömme ya da
    /// eritme sayımı yok. Ölü (karar bekleyen) kahraman ayrılamaz.
    /// </summary>
    public static void Depart(Hero hero)
    {
        EnsureNotGone(hero);
        if (hero.AwaitsDeathDecision)
        {
            throw new InvalidOperationException($"{hero.Name} göm ya da erit kararı bekliyor.");
        }

        hero.SetStatus(HeroStatus.Departed);
    }

    /// <summary>Ölen kahraman eritildi. Karalık (+4) ve Ysolde (−1) ayrıca Core'dan kaydedilir.</summary>
    public static void Melt(Hero hero, GenerationStats stats)
    {
        EnsureSameGeneration(hero, stats);
        EnsureNotGone(hero);
        hero.SetStatus(HeroStatus.Melted);
        stats.AddMelted();
    }

    internal static void EnsureNotGone(Hero hero)
    {
        if (hero.IsGone)
        {
            throw new InvalidOperationException($"{hero.Name} artık kadroda değil ({hero.Status}).");
        }
    }

    internal static void EnsureSameGeneration(Hero hero, GenerationStats stats)
    {
        if (hero.GenerationId != stats.GenerationId)
        {
            throw new ArgumentException("Kahraman bu kuşağın değil.", nameof(hero));
        }
    }
}

/// <summary>Mezarlık: gömme ve "Adı yaz".</summary>
public static class GraveyardRules
{
    /// <summary>Ölen kahraman gömüldü; mezarlığa taş eklenir. Karalık (−3) ve Ysolde ayrıca Core'dan kaydedilir.</summary>
    public static GraveyardEntry Bury(Hero hero, GenerationStats stats, int deathLayer, int memoryBonusPermille, DateTimeOffset now)
    {
        HeroRules.EnsureSameGeneration(hero, stats);
        HeroRules.EnsureNotGone(hero);
        if (deathLayer < TamuLord.MinLayer || deathLayer > TamuLord.MaxLayer)
        {
            throw new ArgumentOutOfRangeException(nameof(deathLayer), "Kat 1-9.");
        }

        if (memoryBonusPermille < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(memoryBonusPermille));
        }

        hero.SetStatus(HeroStatus.Buried);
        stats.AddBuried();
        return new GraveyardEntry(Guid.NewGuid(), hero.AccountId, hero.GenerationId, hero.Id, deathLayer, memoryBonusPermille, now);
    }

    /// <summary>
    /// "Adı yaz": taş Karakız'a adanır, anı bonusu söner. Kanon: taş, o Karakız'ın katında ya da daha derinde ölmüş bir
    /// kahramanın olmalı. Karalık (−2) ayrıca Core'dan kaydedilir.
    /// </summary>
    public static void Dedicate(GraveyardEntry stone, string maidenLayerId, int maidenLayerOrder)
    {
        if (stone.DeathLayer < maidenLayerOrder)
        {
            throw new InvalidOperationException("Taş, Karakız'ın katından daha sığda ölmüş bir kahramanın.");
        }

        stone.Dedicate(maidenLayerId);
    }
}
