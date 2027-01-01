using System;
using System.Collections.Generic;
using ErlikBorcu.Client.Net.Contracts;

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
                    Affixes = new List<AffixView> { new AffixView { Affix = "affix_0001", Value = 12 } },
                },
            },
            Queues = new List<QueueView>
            {
                new QueueView
                {
                    Index = 0, BudgetRemainingMinutes = 1320, MinutesProcessed = 45,
                    Expedition = new ExpeditionView
                    {
                        Layer = "kat_0001", Team = new List<Guid> { Aybike, Tolun }, DurationMinutes = 120, MinutesElapsed = 45, Depth = 3700,
                        Kills = 18, Embers = 240, Loot = new List<LootView>(),
                    },
                },
                new QueueView { Index = 1, BudgetRemainingMinutes = 1440 },
            },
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
            Graveyard = new List<GraveView>
            {
                new GraveView { Hero = new Guid("d0000000-0000-0000-0000-0000000000f1"), Name = "Ulaş", Class = "vanguard", Generation = 1, DeathLayer = 1, BuriedAt = Now.AddDays(-3) },
            },
        };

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
