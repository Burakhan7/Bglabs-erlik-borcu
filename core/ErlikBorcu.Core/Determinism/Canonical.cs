using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ErlikBorcu.Core.Combat;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Hashing;
using ErlikBorcu.Core.Items;

namespace ErlikBorcu.Core.Determinism
{
    /// <summary>
    /// Kanonik metin biçimleri. Kurallar: alanlar <c>|</c> ile, liste öğeleri <c>,</c> ile ayrılır; tamsayılar
    /// InvariantCulture ile ondalık yazılır; mantıksal değerler 0/1; yok değer <c>-</c>; metin UTF-8 baytlarına çevrilir.
    /// Python referansları (tools/reference) aynı biçimleri üretir.
    /// </summary>
    public static class Canonical
    {
        public static string Int(long value) => value.ToString(CultureInfo.InvariantCulture);

        public static string Bool(bool value) => value ? "1" : "0";

        /// <summary>Eşyanın kanonik tanımı (item_generation_ref.describe ile aynı).</summary>
        public static string Item(ItemInstance i)
        {
            var affixes = new List<string>();
            foreach (var a in i.Affixes)
            {
                affixes.Add(a.Affix.Id.Value + "=" + Int(a.Value.Raw));
            }

            return string.Join("|", i.Id.ToString(), i.Rarity.ToString(), i.Slot.ToString(), i.BaseItem?.Id.Value ?? "-",
                i.SetId?.Value ?? "-", i.Trace?.Ancestor?.Value ?? "-", string.Join(",", affixes));
        }

        /// <summary>Eşya listesinin özeti: tanımların <c>\n</c> ile birleşiminin SHA-256'sının ilk 16 hanesi.</summary>
        public static string ItemsDigest(IEnumerable<ItemInstance> items)
        {
            var lines = new List<string>();
            foreach (var item in items)
            {
                lines.Add(Item(item));
            }

            return Sha256.HexOf(string.Join("\n", lines)).Substring(0, 16);
        }

        /// <summary>
        /// Biten seferin satırı (expedition_ref.run ile aynı): güç ham|yenilgi dakikası|dakika|öldürme|loot sayısı|loot
        /// özeti|kor|derinlik|boss kapısı|yenilgi|dönüşte yaralılar.
        /// </summary>
        public static string Expedition(ExpeditionState s)
        {
            var injured = new StringBuilder();
            foreach (var m in s.ReturningTeam())
            {
                injured.Append(m.IsInjured ? '1' : '0');
            }

            return string.Join("|", Int(s.Plan.TeamPower.Raw), s.Plan.MinutesUntilDefeat.HasValue ? Int(s.Plan.MinutesUntilDefeat.Value) : "-",
                Int(s.MinutesElapsed), Int(s.Kills), Int(s.Loot.Count), ItemsDigest(s.Loot), Int(s.Embers), Int(s.Depth.BasisPoints),
                Bool(s.BossGateOpen), Bool(s.IsDefeated), injured.ToString());
        }

        /// <summary>Boss savaşının satırı (boss_ref.fight ile aynı): sonuç|tur|boss canı|kahraman canları|girdi|olay|hash 16.</summary>
        public static string Battle(BattleResult r, int inputs)
        {
            var hps = new List<string>();
            foreach (var h in r.Final.Heroes)
            {
                hps.Add(Int(h.Hp));
            }

            return string.Join("|", r.Outcome.ToString(), Int(r.Rounds), Int(r.Final.Boss.Hp), string.Join(",", hps), Int(inputs),
                Int(r.Events.Count), r.Hash.Substring(0, 16));
        }
    }
}
