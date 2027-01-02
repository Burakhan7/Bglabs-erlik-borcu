using System;
using System.Collections.Generic;
using ErlikBorcu.Client.Net.Contracts;

namespace ErlikBorcu.Client.Screens
{
    /// <summary>
    /// Girişin adımlarındaki örnek durumlar (F3-04): yalnızca testler ve CI ekran görüntüsü için. Sunucu yanıtının biçimindedir;
    /// adımlar arasındaki geçişi sunucu yapar, burada kural yoktur. İlk kuşak, hitap Er, kadro girişten önce boş.
    /// </summary>
    public static class IntroDemo
    {
        public static readonly DateTimeOffset Now = new DateTimeOffset(2052, 2, 20, 0, 5, 0, TimeSpan.Zero);

        public static readonly Guid Hero = new Guid("e0000000-0000-0000-0000-000000000001");
        public static readonly Guid DoorHero = new Guid("e0000000-0000-0000-0000-0000000000d1");
        public static readonly Guid Item = new Guid("e0000000-0000-0000-0000-0000000000a1");

        public const string Seed = "1a2b3c4d5e6f7081";

        public static readonly string[] Steps =
        {
            IntroScript.StepDeath, IntroScript.StepName, IntroScript.StepFirstHero, IntroScript.StepTutorial, IntroScript.StepFirstMelt,
            IntroScript.StepDone,
        };

        /// <param name="step">Sunucunun adımı.</param>
        /// <param name="tutorialSeconds">Öğretici sefer adımında seferin başlamasının üstünden geçen saniye; null: başlamadı.</param>
        public static SyncResponse State(string step, int? tutorialSeconds = null)
        {
            var index = Array.IndexOf(Steps, step);
            if (index < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(step), step, null);
            }

            var state = new SyncResponse
            {
                StateVersion = 10 + index,
                ServerTime = Now,
                ContentVersion = "demo",
                GameDay = 30001,
                NextDayStartsAt = Now.AddHours(24),
                Generation = new GenerationView { Number = 1, HeirName = "Er", Embers = index >= 4 ? 5 : 0, EmberMultiplier = 1000000 },
                CrowAddress = "er",
                MirrorFace = "own_face",
                BarkSeed = Seed,
                WellLamp = new WellLampView { OfflineCapMinutes = 480 },
                Heroes = new List<HeroView>(),
                Inventory = new List<ItemView>(),
                Queues = new List<QueueView> { new QueueView { Index = 0, BudgetRemainingMinutes = 1440 }, new QueueView { Index = 1, BudgetRemainingMinutes = 1440 } },
                Locks = new LocksView { PendingDeaths = new List<Guid>(), LockedActions = new List<string>() },
                Floors = new List<FloorView>(),
                Lodge = new LodgeView { Roster = 0, BaseRoster = 4, Slots = 4, Door = new List<DoorHeroView>() },
                Graveyard = new List<GraveView>(),
                Intro = new IntroView { Step = step, Variant = IntroScript.FirstGeneration, StoryMoment = true },
                Ledger = new LedgerView { Paid = new List<LedgerPaidView>(), Pages = new List<LedgerPageView>() },
            };

            if (step == IntroScript.StepFirstHero)
            {
                state.Lodge.Door.Add(new DoorHeroView
                {
                    Id = DoorHero, Kind = "intro", Name = "Aybike", Class = "vanguard", Profession = "Demirci çırağı",
                    Wish = "[PH] Kardeşini kuyudan geri getirmek", Origin = "Golden Pit eteği", ArrivedAt = Now,
                });
            }

            if (index >= 3)
            {
                state.Heroes.Add(new HeroView { Id = Hero, Name = "Aybike", Class = "vanguard", Status = "alive", Story = true });
                state.Lodge.Roster = 1;
            }

            if (step == IntroScript.StepTutorial)
            {
                var started = tutorialSeconds != null ? Now.AddSeconds(-tutorialSeconds.Value) : (DateTimeOffset?)null;
                state.Intro.Tutorial = new TutorialView
                {
                    Hero = Hero, Layer = "kat_0001", DurationSeconds = 60, StartedAt = started, EndsAt = started?.AddSeconds(60),
                    Finished = tutorialSeconds >= 60,
                };
            }

            if (step == IntroScript.StepFirstMelt)
            {
                state.Inventory.Add(new ItemView { Id = Item, Slot = "weapon", Rarity = "common", Affixes = new List<AffixView>() });
            }

            if (step == IntroScript.StepDone)
            {
                state.Ledger.Paid.Add(new LedgerPaidView
                {
                    Number = 1, Source = "first_melt", Slot = "weapon", Rarity = "common", Page = 1, Generation = 1, WrittenAt = Now,
                });
                state.Ledger.Pages.Add(new LedgerPageView
                {
                    Number = 1, Kind = LedgerScreens.AncestorMemory, Memory = "ani_0001", Ancestor = "soz_0012", Generation = 1, WrittenAt = Now,
                });
            }

            return state;
        }

        /// <summary>Örnek durum, sunucu saati bilinir; <paramref name="online"/>: hesap var, eylemler açık.</summary>
        public static YardInput Input(YardContent content, string step, bool online = false, int? tutorialSeconds = null) => new YardInput
        {
            State = State(step, tutorialSeconds),
            HasAccount = online,
            ServerNow = Now,
            Content = content ?? YardContent.Empty,
        };
    }
}
