using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Core.Combat;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Core.Trust;

namespace ErlikBorcu.Client.Net
{
    /// <summary>Savaş sunucunun dondurduğu takımla kurulamadı (içerik paketi farklı, bilinmeyen eşya ya da stat uyuşmazlığı).</summary>
    public sealed class BossSetupException : Exception
    {
        public BossSetupException(string message)
            : base(message)
        {
        }
    }

    /// <summary>Yerelde oynanan savaş: gönderilecek girdi kaydı, istemcinin sonucu ve hash'i. Sonucu sunucu yeniden oynatıp verir.</summary>
    public sealed class BossPlay
    {
        public BossPlay(IReadOnlyList<string> log, string outcome, string hash, int rounds)
        {
            Log = log;
            Outcome = outcome;
            Hash = hash;
            Rounds = rounds;
        }

        public IReadOnlyList<string> Log { get; }

        /// <summary>"victory" ya da "defeat".</summary>
        public string Outcome { get; }

        public string Hash { get; }

        public int Rounds { get; }
    }

    /// <summary>
    /// Boss savaşını yerelde oynatır (tools/ErlikCli'deki akışın aynısı): <c>/boss/start</c> yanıtındaki <c>boss_seed</c> ve dondurulan
    /// takım (stat, yaralılık, güven, kuşam) Core'da savaşın başlangıcına çevrilir, Core'un otomatik oyuncusu oynar, Core'un yeniden
    /// oynatıcısı kaydı sınar. İstemci kural kopyalamaz ve sonucu yazmaz: kaydı gönderir, sunucunun kararını gösterir.
    /// </summary>
    public static class BossRunner
    {
        public static BossPlay Play(ContentPack pack, BossSessionView session)
        {
            if (pack == null)
            {
                throw new ArgumentNullException(nameof(pack));
            }

            if (session == null)
            {
                throw new ArgumentNullException(nameof(session));
            }

            if (!ulong.TryParse(session.BossSeed, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var raw))
            {
                throw new BossSetupException("boss_seed okunamadı: " + session.BossSeed);
            }

            var seed = new BossSeed(raw);
            var initial = Initial(pack, session);
            var log = AutoPlayer.Play(seed, initial);
            var replay = BattleReplay.Run(seed, initial, log);
            if (!replay.IsValid)
            {
                throw new BossSetupException("Otomatik oyuncunun kaydı Core'da geçmedi (" + replay.Error + ", adım " + replay.ErrorIndex + ").");
            }

            var result = replay.Result;
            return new BossPlay(log.Select(i => i.ToString()).ToList(), result.Won ? Values.Victory : Values.Defeat, result.Hash, result.Rounds);
        }

        /// <summary>
        /// Savaşın başlangıç durumu. Core'un hesapladığı statlar sunucununkilerle (max_hp, damage, toughness, speed, boss_max_hp)
        /// birebir aynı olmalı; değilse istemci başka bir savaş oynar ve kayıt reddedilir, bu yüzden göndermeden durulur.
        /// </summary>
        public static BattleState Initial(ContentPack pack, BossSessionView session)
        {
            var layer = new LayerId(session.Layer);
            var team = session.Team ?? new List<CombatantView>();
            var members = team.Select(m => new ExpeditionMember(new HeroId(m.CombatId), ParseEnum<HeroClass>(m.Class, "sınıf"),
                (m.Equipment ?? new List<CombatItemView>()).Select((item, i) => Item(pack, layer, item, i)).ToArray(), m.Injured,
                new HeroTrust(m.Trust))).ToArray();
            if (!pack.TryGetBoss(new BossId(session.Boss), out var boss))
            {
                throw new BossSetupException(session.Boss + " içerik paketinde yok (istemcinin paketi " + pack.ContentVersion + ").");
            }

            var initial = BattleState.Create(BattleBalance.For(boss), members, Fixed.FromRaw(session.Difficulty));
            var mismatches = new List<string>();
            if (initial.Boss.MaxHp != session.BossMaxHp)
            {
                mismatches.Add("boss canı " + initial.Boss.MaxHp + " ≠ " + session.BossMaxHp);
            }

            for (var i = 0; i < team.Count && i < initial.Heroes.Count; i++)
            {
                var hero = initial.Heroes[i];
                var view = team[i];
                if (hero.MaxHp != view.MaxHp || hero.Damage.Raw != view.Damage || hero.Toughness.Raw != view.Toughness || hero.Speed.Raw != view.Speed)
                {
                    mismatches.Add(hero.Id.Value + ": yerel (" + hero.MaxHp + ", " + hero.Damage.Raw + ", " + hero.Toughness.Raw + ", " + hero.Speed.Raw +
                                   ") ≠ sunucu (" + view.MaxHp + ", " + view.Damage + ", " + view.Toughness + ", " + view.Speed + ")");
                }
            }

            if (mismatches.Count > 0)
            {
                throw new BossSetupException("Yerel savaş sunucunun dondurduğu takımla aynı başlamıyor (içerik paketi farklı olabilir): " +
                                             string.Join("; ", mismatches));
            }

            return initial;
        }

        /// <summary>
        /// Dondurulan kuşamdaki eşya. Statı yalnızca affix'ler belirler; eşyanın Core kimliği istemciye gelmez ve savaşı etkilemez,
        /// sıra numarası verilir. Affix'ler sunucunun gönderdiği değerle geri kurulur (RolledAffix.Restore); istemci affix üretmez.
        /// </summary>
        private static ItemInstance Item(ContentPack pack, LayerId layer, CombatItemView item, int index)
        {
            Item baseItem = null;
            if (!string.IsNullOrEmpty(item.Item) && !pack.TryGetItem(new ItemId(item.Item), out baseItem))
            {
                throw new BossSetupException(item.Item + " içerik paketinde yok.");
            }

            var affixes = (item.Affixes ?? new List<AffixView>()).Select(a => pack.TryGetAffix(new AffixId(a.Affix), out var affix)
                ? RolledAffix.Restore(affix, Fixed.FromRaw(a.Value))
                : throw new BossSetupException(a.Affix + " içerik paketinde yok.")).ToList();
            SetId? set = string.IsNullOrEmpty(item.Set) ? (SetId?)null : new SetId(item.Set);
            return ItemInstance.Restore(new ItemInstanceId((ulong)index + 1), layer, baseItem, ParseEnum<ItemSlot>(item.Slot, "yuva"),
                ParseEnum<Rarity>(item.Rarity, "nadirlik"), affixes, null, set, false, 0);
        }

        private static T ParseEnum<T>(string value, string what)
            where T : struct
        {
            // Sunucu değerleri snake_case yazar (ör. "vanguard", "weapon"); Core'un adları tek sözcüklük.
            var key = (value ?? "").Replace("_", "");
            return Enum.TryParse<T>(key, true, out var parsed) && Enum.IsDefined(typeof(T), parsed)
                ? parsed
                : throw new BossSetupException("Bilinmeyen " + what + ": " + value);
        }
    }
}
