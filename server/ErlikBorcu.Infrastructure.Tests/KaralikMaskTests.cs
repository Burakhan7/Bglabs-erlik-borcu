using ErlikBorcu.Core.Lineage;
using ErlikBorcu.Domain.Game;

namespace ErlikBorcu.Infrastructure.Tests;

/// <summary>
/// Karalık satırları günlüğe ya da bir hata iletisine (ör. "{karalik}" ile yazılan bir kayıt, bir istisnanın iletisi)
/// düşerse sayı görünmez: yalnızca kuşak, kademe, sıra ve olay (F2-07).
/// </summary>
public class KaralikMaskTests
{
    // Kimlikler boş: rastgele bir GUID'in içinde "63" geçebilir.
    [Fact]
    public void Karalik_ToString_ShowsTheTierNotTheNumber()
    {
        var karalik = new Karalik(Guid.Empty, Guid.Empty, 63, DateTimeOffset.UnixEpoch);

        var text = karalik.ToString();

        Assert.Contains("tier=Master", text, StringComparison.Ordinal);
        Assert.DoesNotContain("63", text, StringComparison.Ordinal);
    }

    [Fact]
    public void KaralikLogEntry_ToString_ShowsTheEventNotTheNumbers()
    {
        var entry = new KaralikLogEntry(Guid.Empty, Guid.Empty, 7, BlackeningEvent.Floor6Bargain, "", 15, 48, 63, DateTimeOffset.UnixEpoch);

        var text = entry.ToString();

        Assert.Contains("event=Floor6Bargain", text, StringComparison.Ordinal);
        Assert.Contains("sequence=7", text, StringComparison.Ordinal);
        Assert.DoesNotContain("15", text, StringComparison.Ordinal);
        Assert.DoesNotContain("48", text, StringComparison.Ordinal);
        Assert.DoesNotContain("63", text, StringComparison.Ordinal);
    }
}
