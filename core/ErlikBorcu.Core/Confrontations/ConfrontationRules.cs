using System;
using System.Collections.Generic;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Lineage;

namespace ErlikBorcu.Core.Confrontations
{
    /// <summary>Boss'un önünde açılan yüzleşmenin türü.</summary>
    public enum ConfrontationKind
    {
        /// <summary>Bu kuşakta ataya ilk iniş: tam sahne (PC) ya da özeti (mobil).</summary>
        Scene = 0,

        /// <summary>Redescent: sahne tekrar oynatılmaz, atanın karşılaması gelir.</summary>
        Greeting = 1,
    }

    /// <summary>
    /// Açılan yüzleşme: PC'de <see cref="Lines"/>, mobilde <see cref="Summary"/> gösterilir. İkisi aynı yüzleşmedir; hiçbir parça
    /// tek platforma kilitli değildir. Karşılamada ikisi aynı satırlardır.
    /// </summary>
    public sealed class ConfrontationOpening
    {
        internal ConfrontationOpening(ConfrontationKind kind, IReadOnlyList<ConfrontationLine> lines, IReadOnlyList<ConfrontationLine> summary)
        {
            Kind = kind;
            Lines = lines;
            Summary = summary;
        }

        public ConfrontationKind Kind { get; }

        /// <summary>PC: sahnenin 6-10 satırı ya da karşılama.</summary>
        public IReadOnlyList<ConfrontationLine> Lines { get; }

        /// <summary>Mobil: özetin 1-2 satırı ya da karşılama.</summary>
        public IReadOnlyList<ConfrontationLine> Summary { get; }
    }

    /// <summary>
    /// Hangi yüzleşmenin açılacağı (F3-08). Seçimi sunucu yapar; istemciye yalnızca satır kimlikleri gider, Blackening ya da kademe
    /// gitmez.
    /// <list type="bullet">
    /// <item>1. iniş (kuşakta ataya ilk kez gelinir): sahne ve özeti.</item>
    /// <item>Sonraki inişler (Redescent): karşılama. Kademe Master ya da Abyss ise (Blackening 61+) "benzer" ("Sen de benim
    /// gibisin."); değilse 2. inişte "ikinci_inis" ("Yine mi sen?"), 3. ve sonrakinde "sonraki_inis" (ata susar).</item>
    /// </list>
    /// Yeni kuşak yeni bir Erlik'tir: sayaç kuşakla başlar, sahne yeniden oynar.
    /// </summary>
    public static class ConfrontationRules
    {
        /// <summary>Atanın yüzleşmesi; içerikte satırı yoksa null (o ata için yüzleşme yazılmamış).</summary>
        /// <param name="descent">Kuşağın kaçıncı inişi (1'den).</param>
        /// <param name="tier">Kuşağın o anki Blackening kademesi (yalnızca sunucuda bilinir).</param>
        public static ConfrontationOpening? Open(ContentPack pack, Boss boss, int descent, BlackeningTier tier)
        {
            if (pack == null)
            {
                throw new ArgumentNullException(nameof(pack));
            }

            if (boss == null)
            {
                throw new ArgumentNullException(nameof(boss));
            }

            if (descent < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(descent), "İniş sayısı 1'den başlar.");
            }

            var ancestor = boss.Glossary.Id;
            if (descent == 1)
            {
                var scene = pack.ConfrontationOf(ancestor, ConfrontationSection.Scene);
                return scene.Count == 0 ? null : new ConfrontationOpening(ConfrontationKind.Scene, scene, pack.ConfrontationOf(ancestor, ConfrontationSection.Summary));
            }

            var greeting = pack.ConfrontationOf(ancestor, ConfrontationSection.Greeting, SituationOf(descent, tier));
            return greeting.Count == 0 ? null : new ConfrontationOpening(ConfrontationKind.Greeting, greeting, greeting);
        }

        /// <summary>Karşılamanın durumu: yüksek Blackening önce gelir, sonra iniş sayısı.</summary>
        public static GreetingSituation SituationOf(int descent, BlackeningTier tier)
        {
            if (descent < 2)
            {
                throw new ArgumentOutOfRangeException(nameof(descent), "Karşılama 2. inişten başlar.");
            }

            return tier >= BlackeningTier.Master ? GreetingSituation.Resembling
                : descent == 2 ? GreetingSituation.SecondDescent
                : GreetingSituation.LaterDescent;
        }
    }
}
