using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Core.Combat;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Expeditions;
using ErlikBorcu.Core.Items;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Core.Trust;

namespace ErlikBorcu.Client.Screens
{
    /// <summary>
    /// Sabit örnek durum: yalnızca testler ve CI ekran görüntüsü (<c>-yardDemo</c>) için. Oyun bu durumu sunucudan almış gibi
    /// gösterir; eylemler kapalıdır (hesap yok). Sunucu yanıtının biçimindedir, oyun kuralı içermez.
    /// </summary>
    public static class YardDemo
    {
        public static readonly DateTimeOffset Now = new DateTimeOffset(2052, 2, 20, 9, 30, 0, TimeSpan.Zero);

        public static readonly Guid Aybike = new Guid("d0000000-0000-0000-0000-000000000001");
        public static readonly Guid Tolun = new Guid("d0000000-0000-0000-0000-000000000002");
        public static readonly Guid Kaan = new Guid("d0000000-0000-0000-0000-000000000003");
        public static readonly Guid Bori = new Guid("d0000000-0000-0000-0000-000000000004");
        public static readonly Guid Visitor = new Guid("d0000000-0000-0000-0000-0000000000d1");
        public static readonly Guid Sword = new Guid("d0000000-0000-0000-0000-0000000000a1");
        public static readonly Guid Ring = new Guid("d0000000-0000-0000-0000-0000000000a2");
        public static readonly Guid Staff = new Guid("d0000000-0000-0000-0000-0000000000a3");
        public static readonly Guid ReportId = new Guid("d0000000-0000-0000-0000-0000000000e1");

        /// <summary>Örs (F3-06): Rare zırh (dövülebilir), Heirloom yüzük, Common yüzük (dövülecek affix yok).</summary>
        public static readonly Guid Mail = new Guid("d0000000-0000-0000-0000-0000000000a4");
        public static readonly Guid Heirloom = new Guid("d0000000-0000-0000-0000-0000000000a5");
        public static readonly Guid Trinket = new Guid("d0000000-0000-0000-0000-0000000000a6");

        /// <summary>
        /// Defter (F3-07): ikinci kuşak; birinci kuşağın iki sayfası ve satırları korunmuş. Goldblack'in üç anısı yazılmış,
        /// son eritme yalnızca Paid satırı yazdı; bir kahraman eritilmiş.
        /// </summary>
        public static LedgerView Ledger() => new LedgerView
        {
            Paid = new List<LedgerPaidView>
            {
                new LedgerPaidView { Number = 1, Source = "first_melt", Slot = "weapon", Rarity = "common", Page = 1, Generation = 1, WrittenAt = Now.AddDays(-9) },
                new LedgerPaidView { Number = 2, Source = "melt", Slot = "armor", Rarity = "rare", Page = 2, Generation = 1, WrittenAt = Now.AddDays(-8) },
                new LedgerPaidView { Number = 3, Source = "hero_melt", Hero = "Ece", Generation = 1, WrittenAt = Now.AddDays(-7) },
                new LedgerPaidView
                {
                    Number = 4, Source = "melt", Item = "item_0001", Slot = "ring", Rarity = "ancestral", Page = 3, Generation = 2, WrittenAt = Now.AddDays(-1),
                },
                new LedgerPaidView { Number = 5, Source = "melt", Slot = "weapon", Rarity = "wrought", Generation = 2, WrittenAt = Now.AddHours(-2) },
            },
            Pages = new List<LedgerPageView>
            {
                new LedgerPageView { Number = 1, Kind = "ancestor_memory", Memory = "ani_0001", Ancestor = "soz_0012", Generation = 1, WrittenAt = Now.AddDays(-9) },
                new LedgerPageView { Number = 2, Kind = "ancestor_memory", Memory = "ani_0002", Ancestor = "soz_0012", Generation = 1, WrittenAt = Now.AddDays(-8) },
                new LedgerPageView { Number = 3, Kind = "ancestor_memory", Memory = "ani_0003", Ancestor = "soz_0012", Generation = 2, WrittenAt = Now.AddDays(-1) },
            },
        };

        /// <summary>Konak dolu (4/4), Aybike ile Tolun Golden Pit'te, kapıda biri bekliyor, mezarlıkta bir taş.</summary>
        public static SyncResponse State() => new SyncResponse
        {
            StateVersion = 42,
            ServerTime = Now,
            ContentVersion = "demo",
            GameDay = 30001,
            NextDayStartsAt = Now.AddHours(14),
            Generation = new GenerationView { Number = 2, HeirName = "Er", Embers = 12480, Descent = 0, EmberMultiplier = 1000000 },
            CrowAddress = "master",
            MirrorFace = "anvil_soot",
            BarkSeed = "5eed0f3a2c1b0d9e",
            WellLamp = new WellLampView { OfflineCapMinutes = 480 },
            Heroes = new List<HeroView>
            {
                new HeroView { Id = Aybike, Name = "Aybike", Class = "vanguard", Status = "alive", Trust = 3 },
                new HeroView { Id = Tolun, Name = "Tolun", Class = "hunter", Status = "wounded", Trust = 1 },
                new HeroView { Id = Kaan, Name = "Kaan", Class = "shaman", Status = "alive" },
                new HeroView { Id = Bori, Name = "Börü", Class = "wolf", Status = "alive" },
            },
            Inventory = new List<ItemView>
            {
                new ItemView
                {
                    Id = Sword, Item = "item_0002", Slot = "weapon", Rarity = "wrought", EquippedHero = Aybike,
                    Affixes = new List<AffixView> { new AffixView { Affix = "affix_0001", Value = 12 } }, MeltEmbers = 5, RerollCost = 4,
                },
                MailItem(),
                new ItemView
                {
                    Id = Heirloom, Slot = "ring", Rarity = "epic", Heirloom = true, MeltEmbers = 30, RerollCost = 25,
                    Affixes = new List<AffixView>
                    {
                        new AffixView { Affix = "affix_0001", Value = 7000000 }, new AffixView { Affix = "affix_0003", Value = 3000000 },
                    },
                    Trace = new ItemTraceView { Kind = "ancestor", ErlikGeneration = 1, Read = true },
                },
                new ItemView { Id = Trinket, Slot = "ring", Rarity = "common", Affixes = new List<AffixView>(), MeltEmbers = 2 },
            },
            Queues = new List<QueueView>
            {
                new QueueView
                {
                    Index = 0, BudgetRemainingMinutes = 1320, MinutesProcessed = 45,
                    Expedition = new ExpeditionView
                    {
                        Layer = "kat_0001", Team = new List<Guid> { Aybike, Tolun }, DurationMinutes = 1440, MinutesElapsed = 45, Depth = 3700,
                        Kills = 18, Embers = 240, Loot = new List<LootView>(),
                    },
                    IncenseMinutes = 120,
                },
                new QueueView { Index = 1, BudgetRemainingMinutes = 1440, IncenseClosed = Values.NoRunningExpedition },
            },
            Incense = new IncenseView { Held = 2, Minutes = 120 },
            Intro = new IntroView { Step = IntroScript.StepDone, Variant = IntroScript.FirstGeneration, StoryMoment = false },
            Locks = new LocksView { PendingDeaths = new List<Guid>(), LockedActions = new List<string>() },
            Floors = new List<FloorView> { new FloorView { Layer = "kat_0001", Depth = 3700 } },
            Lodge = new LodgeView
            {
                Roster = 4, BaseRoster = 4, Slots = 4,
                Door = new List<DoorHeroView>
                {
                    new DoorHeroView
                    {
                        Id = Visitor, Kind = "daily", Name = "Sırma", Class = "hunter", Profession = "Kürkçü", Wish = "Borcunu ödemek",
                        Origin = "Salt Pass köyleri", ArrivedAt = Now.AddHours(-2),
                    },
                },
            },
            Ledger = Ledger(),
            Graveyard = new List<GraveView>
            {
                new GraveView { Hero = new Guid("d0000000-0000-0000-0000-0000000000f1"), Name = "Ulaş", Class = "vanguard", Generation = 1, DeathLayer = 1, BuriedAt = Now.AddDays(-3) },
            },
        };

        /// <summary>Rare zırh: iki affix, okunmamış ata izi.</summary>
        public static ItemView MailItem() => new ItemView
        {
            Id = Mail, Slot = "armor", Rarity = "rare", MeltEmbers = 12, RerollCost = 10,
            Affixes = new List<AffixView>
            {
                new AffixView { Affix = "affix_0002", Value = 6000000 }, new AffixView { Affix = "affix_0003", Value = 2000000 },
            },
            Trace = new ItemTraceView { Kind = "ancestor", Ancestor = "soz_0012" },
        };

        /// <summary>
        /// Örnek örs yanıtı (ekran görüntüsü, sunucu yok): reroll'da zırhın yeni affix'leri ve <paramref name="tone"/>; eritmede eşyanın
        /// eritme koru. Sunucu yanıtının biçimindedir; sonuç sabittir, seed yok.
        /// </summary>
        public static AnvilView AnvilReply(bool reroll, Guid item, string tone = "mocking", int? pageWritten = null)
        {
            if (!reroll)
            {
                var melted = State().Inventory.Find(i => i.Id == item);
                return new AnvilView { Action = "melt", Item = item, EmbersGained = melted?.MeltEmbers ?? 0, PageWritten = pageWritten };
            }

            var after = MailItem();
            after.Affixes = new List<AffixView>
            {
                new AffixView { Affix = "affix_0003", Value = 4000000 }, new AffixView { Affix = "affix_0002", Value = 9000000 },
            };
            return new AnvilView { Action = "reroll", Item = item, EmbersSpent = after.RerollCost ?? 0, Result = after, CrowTone = tone };
        }

        /// <summary>
        /// Örnek dönüş raporu (F3-05): derin sefer, iki eşya (biri ata izli, biri kahraman izli), Tolun yaralı, Kaan dönmedi.
        /// <paramref name="seen"/>: oyuncu kapattı mı.
        /// </summary>
        public static ReturnReport Report(bool seen = false) => new ReturnReport
        {
            Id = ReportId,
            StateVersion = 43,
            ServerTime = Now.AddMinutes(-5),
            Layer = "kat_0001",
            Seen = seen,
            Collected = new CollectedView
            {
                Kind = Values.DeepKind, Embers = 720, Fallen = Kaan,
                Items = new List<ItemView>
                {
                    new ItemView
                    {
                        Id = Staff, Item = "item_0002", Slot = "weapon", Rarity = "wrought",
                        Affixes = new List<AffixView> { new AffixView { Affix = "affix_0001", Value = 5000000 } },
                        Trace = new ItemTraceView { Kind = "ancestor", Ancestor = "soz_0003" },
                    },
                    new ItemView
                    {
                        Id = Ring, Slot = "ring", Rarity = "common", Affixes = new List<AffixView>(),
                        Trace = new ItemTraceView { Kind = "ancestor", ErlikGeneration = 1, Read = true },
                    },
                },
                Returned = new List<HeroReturnView>
                {
                    new HeroReturnView { Hero = Tolun, Status = Values.Wounded },
                    new HeroReturnView { Hero = Bori, Status = Values.Alive },
                },
            },
            Heroes = new List<HeroView>
            {
                new HeroView { Id = Tolun, Name = "Tolun", Class = "hunter", Status = Values.Wounded },
                new HeroView { Id = Kaan, Name = "Kaan", Class = "shaman", Status = Values.Fallen },
                new HeroView { Id = Bori, Name = "Börü", Class = "wolf", Status = Values.Alive },
            },
        };

        /// <summary>Örnek durum ve görülmemiş örnek rapor; Kaan düştü, karar bekliyor.</summary>
        public static YardInput ReportInput(YardContent content, bool online = false)
        {
            var input = Input(content, online);
            input.State.Heroes.Find(h => h.Id == Kaan).Status = Values.Fallen;
            input.State.Locks.PendingDeathDecision = true;
            input.State.Locks.PendingDeaths.Add(Kaan);
            input.State.Locks.LockedActions.Add("start_deep");
            input.Reports = new ReturnReports(null, () => null);
            input.Reports.Add(Report());
            return input;
        }

        // ---- Boss (F3-08) ----

        public static readonly Guid BossSessionId = new Guid("d0000000-0000-0000-0000-0000000000b1");

        /// <summary>Örnek boss seed'i (ekran görüntüsü ve testler; gerçek oyunda sunucu verir).</summary>
        public const ulong BossSeed = 0x5EED_B055_0000_0001UL;

        /// <summary>Örnek durum, Kat 1'in dibine inilmiş: kuyruklar boş, boss kapısı açık.</summary>
        public static YardInput BossInput(YardContent content, bool online = true)
        {
            var input = Input(content, online);
            input.State.Queues[0].Expedition = null;
            input.State.Floors = new List<FloorView> { new FloorView { Layer = "kat_0001", Depth = 10000, BossGateOpen = true } };
            return input;
        }

        /// <summary>
        /// Örnek boss oturumu: Aybike, Tolun (yaralı) ve Kaan, içerikteki sınıflarının ilk kahramanıyla (Börü'nün sınıfı içerikte yoksa
        /// takımda değil), kuşamsız; statlar Core'dan (sunucunun dondurduğu gibi). <paramref name="confrontation"/>: oturumun açtığı
        /// yüzleşme (yoksa null).
        /// </summary>
        public static BossSessionView BossSession(ContentPack pack, ConfrontationView confrontation, ulong seed = BossSeed)
        {
            var layer = pack.Layers.OrderBy(l => l.Order).First();
            var heroes = new[] { (Aybike, HeroClass.Vanguard, false), (Tolun, HeroClass.Hunter, true), (Kaan, HeroClass.Shaman, false), (Bori, HeroClass.Wolf, false) }
                .Where(h => pack.Heroes.Any(p => p.Class == h.Item2)).ToArray();
            var members = heroes.Select(h => new ExpeditionMember(pack.Heroes.First(p => p.Class == h.Item2).Id, h.Item2, Array.Empty<ItemInstance>(), h.Item3,
                HeroTrust.None)).ToArray();
            var initial = BattleState.Create(BattleBalance.For(layer.Boss), members, Fixed.One);
            return new BossSessionView
            {
                Id = BossSessionId,
                Layer = layer.Id.Value,
                Boss = layer.Boss.Id.Value,
                BossName = layer.Boss.Name,
                BossSeed = seed.ToString("x16", CultureInfo.InvariantCulture),
                Difficulty = Fixed.One.Raw,
                BossMaxHp = initial.Boss.MaxHp,
                OpenedAt = Now,
                ExpiresAt = Now.AddHours(1),
                IncenseClosed = Values.BossBattle,
                Confrontation = confrontation,
                Team = initial.Heroes.Select((h, i) => new CombatantView
                {
                    Hero = heroes[i].Item1, CombatId = h.Id.Value, Class = h.Class.ToString().ToLowerInvariant(), Injured = heroes[i].Item3, Trust = 0,
                    MaxHp = h.MaxHp, Damage = h.Damage.Raw, Toughness = h.Toughness.Raw, Speed = h.Speed.Raw, Equipment = new List<CombatItemView>(),
                }).ToList(),
            };
        }

        /// <summary>Otomatik oyuncuyla kazanılan (<paramref name="win"/>) ya da kaybedilen ilk örnek seed (arama sabit, her koşuda aynı).</summary>
        public static ulong BossSeedFor(ContentPack pack, bool win)
        {
            for (var seed = BossSeed; seed < BossSeed + 400; seed++)
            {
                if (BossRunner.Play(pack, BossSession(pack, null, seed)).Outcome == (win ? Values.Victory : Values.Defeat))
                {
                    return seed;
                }
            }

            throw new InvalidOperationException("Uygun örnek seed bulunamadı.");
        }

        /// <summary>Örnek yüzleşme: içerikteki satır kimlikleriyle (sahne ya da karşılama), sunucunun verdiği biçimde.</summary>
        public static ConfrontationView Confrontation(ContentPack pack, bool greeting, int descent = 0, GreetingSituation situation = GreetingSituation.SecondDescent)
        {
            var boss = pack.Layers.OrderBy(l => l.Order).First().Boss;
            var lines = greeting
                ? pack.ConfrontationOf(boss.Glossary.Id, ConfrontationSection.Greeting, situation)
                : pack.ConfrontationOf(boss.Glossary.Id, ConfrontationSection.Scene, null);
            var summary = greeting ? lines : pack.ConfrontationOf(boss.Glossary.Id, ConfrontationSection.Summary, null);
            return new ConfrontationView
            {
                Session = BossSessionId, Boss = boss.Id.Value, Generation = 2, Descent = descent, Kind = greeting ? Values.Greeting : Values.Scene,
                Lines = lines.Select(l => l.Id.Value).ToList(), Summary = summary.Select(l => l.Id.Value).ToList(), OpenedAt = Now,
            };
        }

        /// <summary>
        /// Sahte sunucunun kararı (testler, ekran görüntüsü): sunucunun yaptığı gibi kaydı Core'da oturumun seed'i ve takımıyla baştan
        /// oynatır; kayıt geçmezse, sonuç ya da hash tutmazsa <c>rejected</c> ve ödül yok. Zaferde örnek kor ve katın temizlenmesi.
        /// </summary>
        public static BossResultView BossVerdict(ContentPack pack, BossSessionView session, BossPlay play)
        {
            var seed = new BossSeed(ulong.Parse(session.BossSeed, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture));
            ReplayResult replay;
            try
            {
                replay = BattleReplay.Run(seed, BossRunner.Initial(pack, session), BattleLog.Decode(string.Join("\n", play.Log)));
            }
            catch (BattleInputException e)
            {
                return new BossResultView { Session = session.Id, Status = Values.Rejected, Error = e.Error.ToString(), Items = new List<ItemView>(), Returned = new List<HeroReturnView>() };
            }

            var outcome = replay.IsValid ? (replay.Result.Won ? Values.Victory : Values.Defeat) : null;
            if (!replay.IsValid || outcome != play.Outcome || replay.Result.Hash != play.Hash)
            {
                return new BossResultView
                {
                    Session = session.Id, Status = Values.Rejected, Error = replay.IsValid ? "outcome_or_hash_mismatch" : replay.Error.ToString(),
                    ErrorIndex = replay.IsValid ? (int?)null : replay.ErrorIndex, Items = new List<ItemView>(), Returned = new List<HeroReturnView>(),
                };
            }

            var won = replay.Result.Won;
            return new BossResultView
            {
                Session = session.Id, Status = won ? Values.Won : Values.Lost, Hash = replay.Result.Hash, Embers = won ? 1500 : 0, FloorCleared = won,
                Items = won ? new List<ItemView> { MailItem() } : new List<ItemView>(),
                Returned = session.Team.Select(m => new HeroReturnView { Hero = m.Hero, Status = won && !m.Injured ? Values.Alive : Values.Wounded }).ToList(),
            };
        }

        /// <summary>Örnek durum, sunucu saati bilinir; hesap yok sayılır mı (<paramref name="online"/>: eylemler açık).</summary>
        public static YardInput Input(YardContent content, bool online = false) => new YardInput
        {
            State = State(),
            HasAccount = online,
            ServerNow = Now,
            Content = content ?? YardContent.Empty,
        };
    }
}
