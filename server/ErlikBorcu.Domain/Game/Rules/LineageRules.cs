using ErlikBorcu.Core.Lineage;

namespace ErlikBorcu.Domain.Game.Rules;

/// <summary>Bir kuşağın açılışında birlikte yazılan satırlar.</summary>
public sealed record GenerationStart(Generation Generation, Karalik Karalik, GenerationStats Stats);

/// <summary>Kuşak Değişimi'nde tek transaction'da yazılacaklar: kapanan kuşak güncellenir, gerisi eklenir.</summary>
public sealed record Succession(Generation Closed, GenerationStart Next, InventoryItem? Heirloom);

/// <summary>Kuşakların açılışı ve Kuşak Değişimi. Karalık başlangıcı Core'dan (<see cref="Blackening"/>) gelir.</summary>
public static class LineageRules
{
    /// <summary>Hesabın ilk kuşağı: Karalık 20 (kanon).</summary>
    public static GenerationStart StartFirst(Guid accountId, string heirName, DateTimeOffset now) =>
        Open(accountId, 1, heirName, Blackening.FirstGeneration(), now);

    /// <summary>
    /// Kuşak Değişimi (kurallar F6-01'de genişleyecek). Kanon: Taç'ta mektup "Borcu öde"dir; Toprağı Geri Ver soyu bitirir.
    /// Yeni kuşak mektuba göre 30 ya da 10 Karalıkla başlar; seçilen Yadigâr yeni kuşağa geçer (izi önceki Erlik olur:
    /// eşyanın Core durumu çağıran tarafından <see cref="ErlikBorcu.Core.Items.ItemInstance.ForSuccession"/> ile verilir).
    /// </summary>
    public static Succession Succeed(Generation current, Blackening currentBlackening, Ending ending, HeirLetter letter, string heirName,
        InventoryItem? heirloom, DateTimeOffset now)
    {
        if (ending == Ending.ReturnTheEarth)
        {
            throw new InvalidOperationException("Toprağı Geri Ver soyu bitirir; kuşak değişimi yoktur.");
        }

        if (ending == Ending.Crown && letter != HeirLetter.PayTheDebt)
        {
            throw new InvalidOperationException("Taç'ta mektubu Karga dikte eder: \"Borcu öde\".");
        }

        if (currentBlackening.Generation != current.Number)
        {
            throw new ArgumentException("Karalık durumu bu kuşağın değil.", nameof(currentBlackening));
        }

        if (heirloom != null && (heirloom.GenerationId != current.Id || !heirloom.IsHeirloom))
        {
            throw new ArgumentException("Yadigâr bu kuşağın Heirloom işaretli bir eşyası olmalı.", nameof(heirloom));
        }

        current.Close(ending, letter, heirloom?.Id, now);
        var next = Open(current.AccountId, checked(current.Number + 1), heirName, currentBlackening.NextGeneration(letter), now);
        // Sonraki kuşakların kısa girişi F6'da açılır; o zamana kadar yeni kuşak girişsizdir.
        IntroRules.Skip(next.Generation);
        heirloom?.MoveToGeneration(next.Generation.Id);
        return new Succession(current, next, heirloom);
    }

    private static GenerationStart Open(Guid accountId, int number, string heirName, Blackening blackening, DateTimeOffset now)
    {
        var generation = new Generation(Guid.NewGuid(), accountId, number, heirName, blackening.Value, now);
        return new GenerationStart(generation, new Karalik(generation.Id, accountId, blackening.Value, now), new GenerationStats(generation.Id, accountId));
    }
}
