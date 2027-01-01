using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Core.Content;

namespace ErlikBorcu.Client.Screens
{
    /// <summary>Ekranın içerikten okuduğu adlar: katlar ve adlı eşyalar.</summary>
    public sealed class YardContent
    {
        public YardContent(IEnumerable<LayerName> layers, IDictionary<string, string> itemNames)
        {
            Layers = layers.OrderBy(l => l.Order).ToList();
            ItemNames = new Dictionary<string, string>(itemNames, StringComparer.Ordinal);
        }

        public IReadOnlyList<LayerName> Layers { get; }

        public IReadOnlyDictionary<string, string> ItemNames { get; }

        public static YardContent Empty { get; } = new YardContent(Array.Empty<LayerName>(), new Dictionary<string, string>());

        public static YardContent From(ContentPack pack) =>
            new YardContent(pack.Layers.Select(l => new LayerName(l.Id.Value, l.Order, l.Name)), pack.Items.ToDictionary(i => i.Id.Value, i => i.Name));

        public LayerName Layer(string id) => Layers.FirstOrDefault(l => l.Id == id);
    }

    public sealed class LayerName
    {
        public LayerName(string id, int order, string name)
        {
            Id = id;
            Order = order;
            Name = name;
        }

        public string Id { get; }

        public int Order { get; }

        public string Name { get; }

        public string Title => "Kat " + Order + " · " + Name;
    }

    /// <summary>Modelin girdisi: son bilinen durum ve istemcinin bağlantı hali (F3-01 <see cref="GameClient"/>).</summary>
    public sealed class YardInput
    {
        public SyncResponse State { get; set; }

        public bool HasAccount { get; set; }

        public bool FromCache { get; set; }

        public bool Offline { get; set; }

        /// <summary>Bir istek sürüyor (eylemler o bitene kadar kapalı).</summary>
        public bool Busy { get; set; }

        /// <summary>Sunucu saatiyle şimdi; bilinmiyorsa durumun <c>server_time</c>'ı kullanılır.</summary>
        public DateTimeOffset? ServerNow { get; set; }

        public YardContent Content { get; set; } = YardContent.Empty;

        /// <summary>Crow'un o anki satırı (<see cref="CrowVoice"/>); null = balon görünmez.</summary>
        public CrowLine Crow { get; set; }

        public static YardInput From(GameClient client, YardContent content, bool busy) => new YardInput
        {
            State = client?.State,
            HasAccount = client != null && client.Auth.HasAccount,
            FromCache = client != null && client.FromCache,
            Offline = client != null && client.Offline,
            Busy = busy,
            ServerNow = client != null && client.Clock.Known ? client.Clock.Now : (DateTimeOffset?)null,
            Content = content ?? YardContent.Empty,
        };
    }

    /// <summary>
    /// Sunucu yanıtından ekran modeli. Yalnızca gösterim: adlar, biçimler ve düğmelerin açık/kapalı hali. Sunucu yine her
    /// eylemi kendi kurallarıyla denetler; burada kapalı görünen düğme, kullanıcıya nedenini önceden söylemek içindir.
    /// </summary>
    public static class YardModels
    {
        /// <summary>Yapılacak iş olan yerin adının yanındaki sade işaret (rozet, sayı, kırmızı nokta yok).</summary>
        public const string WorkMark = "·";

        /// <summary>Geliştirici eylemi: F3-05'e kadar sefer başlatma süresi ve takımı sabit.</summary>
        public const int DebugExpeditionMinutes = 120;

        /// <param name="intro">Girişin okuma durumu (F3-04); null ise giriş katmanı her çizimde sahnesinin ilk sayfasından başlar.</param>
        public static YardModel Build(YardInput input, YardNavigation navigation, IntroFlow intro = null)
        {
            if (input == null)
            {
                throw new ArgumentNullException(nameof(input));
            }

            navigation = navigation ?? new YardNavigation();
            var state = input.State;
            var connection = Connection(input);
            var gate = connection.Enabled && IntroModels.InProgress(state) ? ActionGate.Closed(IntroClosed) : connection;
            var model = new YardModel
            {
                HasState = state != null,
                Actions = gate,
                Intro = IntroModels.Build(input, intro ?? new IntroFlow(), connection),
                StoryMoment = StoryMomentLock.IsHeld(state),
                Status = StatusLine(input),
                Top = Top(state, input.Content),
                Strip = Strip(state, input.Content),
                Crow = input.Crow != null ? CrowText(input.Crow.Text) : null,
                CrowLow = input.Crow != null && input.Crow.Low,
                Well = Well(state, input, gate),
                Lodge = Lodge(state, input.Content, navigation),
                Anvil = new PlaceholderModel { Title = "Black Anvil", Text = "Eritme, reroll ve kor burada olacak (F3-06)." },
                Ledger = new PlaceholderModel { Title = "Ledger of Debt", Text = "Ata anıları, son sözler ve Paid/Owed burada olacak (F3-07)." },
                Mirror = Mirror(state?.MirrorFace),
                Graveyard = Graveyard(state),
                Door = Door(state, gate, navigation),
            };
            if (model.Intro != null)
            {
                // Giriş katmanı açıkken Crow yalnızca sahneden konuşur; avlunun balonu katman kapanınca görünür.
                model.Crow = null;
                model.CrowLow = false;
            }

            model.Places = YardMap.Places.Select(p => Place(p, model, state)).ToList();
            return model;
        }

        // ---- Bağlantı ----

        /// <summary>Giriş sürerken avlunun eylemlerinin kapalı olma nedeni (giriş katmanının düğmesi açıktır).</summary>
        public const string IntroClosed = "Giriş sürüyor: önce hikâye.";

        /// <summary>Bağlantının izin verdiği eylemler (hesap, güncel durum, istek sürmüyor).</summary>
        private static ActionGate Connection(YardInput input)
        {
            if (!input.HasAccount)
            {
                return ActionGate.Closed("Hesap yok: geliştirici panelinden (Ağ) hesap aç.");
            }

            if (input.State == null)
            {
                return ActionGate.Closed("Durum henüz yok: sunucuyla eşitleniyor.");
            }

            if (input.Offline)
            {
                return ActionGate.Closed("Çevrimdışı: son bilinen durum salt okunur, eylemler kapalı.");
            }

            if (input.FromCache)
            {
                return ActionGate.Closed("Önbellekteki durum gösteriliyor; sunucudan güncel durum gelince eylemler açılır.");
            }

            if (input.Busy)
            {
                return ActionGate.Closed("İstek sürüyor…");
            }

            return ActionGate.Open;
        }

        private static string StatusLine(YardInput input)
        {
            if (input.State == null)
            {
                return input.HasAccount ? "Sunucuyla eşitleniyor…" : "Hesap yok.";
            }

            if (input.Offline)
            {
                return "Çevrimdışı · son bilinen durum (salt okunur)";
            }

            return input.FromCache ? "Önbellekten · sunucu bekleniyor" : null;
        }

        // ---- Üst bar, şerit, Crow ----

        private static TopBarModel Top(SyncResponse state, YardContent content)
        {
            var layer = CurrentLayer(state, content);
            return new TopBarModel
            {
                Floor = layer?.Title ?? "Kat —",
                Embers = "Kor " + (state?.Generation != null ? Group(state.Generation.Embers) : "—"),
                Ledger = "Paid " + (state?.Ledger?.Paid != null ? Group(state.Ledger.Paid.Count) : "—"),
            };
        }

        /// <summary>Üst bardaki kat: boss'u yenilmemiş ilk kat; hepsi yenildiyse sonuncusu.</summary>
        internal static LayerName CurrentLayer(SyncResponse state, YardContent content)
        {
            if (content.Layers.Count == 0)
            {
                return null;
            }

            var floors = state?.Floors ?? new List<FloorView>();
            foreach (var layer in content.Layers)
            {
                var floor = floors.FirstOrDefault(f => f.Layer == layer.Id);
                if (floor == null || !floor.BossDefeated)
                {
                    return layer;
                }
            }

            return content.Layers[content.Layers.Count - 1];
        }

        private static string Strip(SyncResponse state, YardContent content)
        {
            if (state == null)
            {
                return "—";
            }

            var active = (state.Queues ?? new List<QueueView>()).Select(q => q.Expedition).FirstOrDefault(e => e != null);
            if (active != null)
            {
                return LayerTitle(content, active.Layer) + " — " + Names(state, active.Team) + " · derinlik %" + Percent(active.Depth) + " · " +
                       active.Kills + " kormos" + (active.Finished ? " · döndüler" : "");
            }

            if (state.Deep != null)
            {
                return "Derin sefer: " + LayerTitle(content, state.Deep.Layer) + " — " + Names(state, state.Deep.Team) + (state.Deep.Finished ? " · döndüler" : "");
            }

            return "Kuyu sessiz: Tamu'da kimse yok.";
        }

        /// <summary>Balondaki biçim: "Crow: «satır»". Metin içerikten gelir, değiştirilmez.</summary>
        public static string CrowText(string line) => "Crow: «" + line + "»";

        // ---- Kuyu / Sefer ----

        private static WellModel Well(SyncResponse state, YardInput input, ActionGate gate)
        {
            if (state == null)
            {
                return new WellModel { Queues = new List<QueueModel>(), Deep = new DeepSlotModel { Summary = "—" }, PendingDeaths = new List<DeathModel>() };
            }

            var now = input.ServerNow ?? state.ServerTime;
            var idle = GameClient.IdleTeam(state);
            var layer = CurrentLayer(state, input.Content);
            var deathLock = state.Locks != null && state.Locks.PendingDeathDecision;
            var queues = (state.Queues ?? new List<QueueView>()).Select(q =>
            {
                var e = q.Expedition;
                var model = new QueueModel
                {
                    Index = q.Index,
                    Title = "Kuyruk " + (q.Index + 1),
                    Budget = "Bugün kalan yol: " + Group(q.BudgetRemainingMinutes) + " dk",
                    HasExpedition = e != null,
                };
                if (e == null)
                {
                    model.Summary = "Boş: Kuyu başında bekleniyor.";
                    model.Start = ButtonModel.Gated("Sefer başlat (" + DebugExpeditionMinutes + " dk · geliştirici)", gate, idle.Count > 0 && layer != null,
                        idle.Count > 0 ? "İçerik yüklenmedi: kat bilinmiyor." : "Sefere çıkabilecek kahraman yok.");
                    model.StartTeam = idle;
                    model.StartLayer = layer?.Id;
                }
                else
                {
                    model.Summary = LayerTitle(input.Content, e.Layer) + " · " + Names(state, e.Team) + " · " + e.DurationMinutes + " dk";
                    model.Remaining = e.Finished ? "Bitti: dönüş bekliyor." : "Kalan ≈ " + Duration(OrdinaryLeft(state, e, now));
                    model.Collect = ButtonModel.Gated("Topla", gate, e.Finished, "Sefer bitmedi.");
                }

                return model;
            }).ToList();

            var deep = state.Deep;
            var deepModel = new DeepSlotModel
            {
                HasExpedition = deep != null,
                StartNote = "Derin sefer başlatma ekranı F3-05'te.",
            };
            if (deep == null)
            {
                deepModel.Summary = "Derin yuva boş.";
            }
            else
            {
                deepModel.Summary = LayerTitle(input.Content, deep.Layer) + " · " + Names(state, deep.Team) + " · " +
                                    (deep.Telling == Values.Truth ? "doğruyu anlattın" : "yalan söyledin");
                deepModel.Remaining = deep.Finished ? "Bitti: dönüş bekliyor." : "Kalan " + Duration(Max(TimeSpan.Zero, deep.EndsAt - now));
                deepModel.Collect = ButtonModel.Gated("Topla", gate, deep.Finished, "Derin sefer bitmedi.");
            }

            var deaths = (state.Locks?.PendingDeaths ?? new List<Guid>()).Select(id => new DeathModel
            {
                Hero = id,
                Name = HeroName(state, id),
                Bury = ButtonModel.Gated("Göm", gate),
                Melt = ButtonModel.Gated("Erit", gate),
            }).ToList();

            if (deathLock)
            {
                foreach (var q in queues.Where(q => q.Start != null && q.Start.Enabled))
                {
                    q.Start = new ButtonModel(q.Start.Label, false, "Önce düşen kahraman için göm ya da erit kararı ver.");
                }
            }

            return new WellModel { Queues = queues, Deep = deepModel, PendingDeaths = deaths };
        }

        /// <summary>
        /// Sıradan seferin kalanı: sunucunun <c>server_time</c> anında bildirdiği kalan dakika, o andan bu yana sunucu saatiyle
        /// geçen süre kadar azalır. Cihaz saati kullanılmaz; bitti bilgisi yalnızca sunucudan gelir.
        /// </summary>
        private static TimeSpan OrdinaryLeft(SyncResponse state, ExpeditionView e, DateTimeOffset now)
        {
            var leftAtServerTime = TimeSpan.FromMinutes(Math.Max(0, e.DurationMinutes - e.MinutesElapsed));
            return Max(TimeSpan.Zero, leftAtServerTime - Max(TimeSpan.Zero, now - state.ServerTime));
        }

        // ---- Konak ----

        private static LodgeModel Lodge(SyncResponse state, YardContent content, YardNavigation navigation)
        {
            if (state == null)
            {
                return new LodgeModel { Header = "Konak", Roster = new List<RosterRow>() };
            }

            var activity = Activities(state);
            var roster = (state.Heroes ?? new List<HeroView>()).Select(h => new RosterRow
            {
                Id = h.Id,
                Name = h.Name,
                Class = ClassName(h.Class),
                Status = StatusName(h.Status),
                Activity = activity.TryGetValue(h.Id, out var a) ? a : null,
                Selected = navigation.SelectedHero == h.Id,
            }).ToList();
            var lodge = state.Lodge;
            var model = new LodgeModel
            {
                Header = lodge != null ? "Kadro " + lodge.Roster + " · konakta " + lodge.Slots + " yuva" : "Kadro " + roster.Count,
                Roster = roster,
            };
            var selected = roster.FirstOrDefault(r => r.Selected);
            if (selected != null)
            {
                var worn = (state.Inventory ?? new List<ItemView>()).Where(i => i.EquippedHero == selected.Id).ToList();
                model.Selected = new GearModel
                {
                    Hero = selected.Name,
                    Slots = new[] { "weapon", "armor", "ring" }.Select(slot =>
                    {
                        var item = worn.FirstOrDefault(i => i.Slot == slot);
                        return new GearRow { Slot = SlotName(slot), Item = item == null ? "boş" : ItemName(content, item) };
                    }).ToList(),
                };
            }

            return model;
        }

        private static Dictionary<Guid, string> Activities(SyncResponse state)
        {
            var map = new Dictionary<Guid, string>();
            foreach (var q in state.Queues ?? new List<QueueView>())
            {
                foreach (var id in q.Expedition?.Team ?? new List<Guid>())
                {
                    map[id] = "seferde";
                }
            }

            foreach (var id in state.Deep?.Team ?? new List<Guid>())
            {
                map[id] = "derin seferde";
            }

            foreach (var member in state.BossSession?.Team ?? new List<CombatantView>())
            {
                map[member.Hero] = "boss savaşında";
            }

            return map;
        }

        // ---- Ayna ----

        private static MirrorModel Mirror(string face)
        {
            var tier = MirrorTier(face);
            return new MirrorModel { Tier = tier, Caption = tier == null ? "Ayna buğulu." : MirrorCaption(tier.Value) };
        }

        public static MirrorFaceTier? MirrorTier(string face)
        {
            switch (face)
            {
                case "own_face":
                    return MirrorFaceTier.OwnFace;
                case "anvil_soot":
                    return MirrorFaceTier.AnvilSoot;
                case "fathers_lines":
                    return MirrorFaceTier.FathersLines;
                case "unknown_face":
                    return MirrorFaceTier.UnknownFace;
                default:
                    return null;
            }
        }

        public static string MirrorCaption(MirrorFaceTier tier)
        {
            switch (tier)
            {
                case MirrorFaceTier.OwnFace:
                    return "Aynada kendi yüzün.";
                case MirrorFaceTier.AnvilSoot:
                    return "Yüzünde örsün isi.";
                case MirrorFaceTier.FathersLines:
                    return "Yüzünde babanın çizgileri.";
                case MirrorFaceTier.UnknownFace:
                    return "Aynadaki yüzü tanımıyorsun.";
                default:
                    throw new ArgumentOutOfRangeException(nameof(tier), tier, null);
            }
        }

        // ---- Mezarlık ----

        private static GraveyardModel Graveyard(SyncResponse state)
        {
            var stones = (state?.Graveyard ?? new List<GraveView>()).Select(g => new GraveRow
            {
                Name = g.Name,
                Detail = ClassName(g.Class) + " · " + g.Generation + ". kuşak · Kat " + g.DeathLayer + "'de düştü",
            }).ToList();
            return new GraveyardModel { Stones = stones, Empty = stones.Count == 0 ? "Mezarlıkta taş yok." : null };
        }

        // ---- Kapı ----

        private static DoorModel Door(SyncResponse state, ActionGate gate, YardNavigation navigation)
        {
            var lodge = state?.Lodge;
            var waiting = lodge?.Door ?? new List<DoorHeroView>();
            var full = lodge != null && lodge.Roster >= lodge.Slots;
            var fullReason = lodge == null ? null : "Konak dolu (" + lodge.Roster + "/" + lodge.Slots + "): birinin yerine al ya da geri çevir.";
            var activity = state == null ? new Dictionary<Guid, string>() : Activities(state);
            var rows = waiting.Select(d => new DoorRow
            {
                Id = d.Id,
                Name = d.Name,
                Detail = ClassName(d.Class) + " · " + d.Profession + " · " + KindName(d.Kind),
                Story = Join(" · ", Sentence("Dileği", d.Wish), Sentence("Nereden", d.Origin)),
                Accept = ButtonModel.Gated("Kabul et", gate, !full, fullReason),
                Replace = ButtonModel.Gated(navigation.ReplaceFor == d.Id ? "Değiştirmeyi bırak" : "Birinin yerine al", gate,
                    (state?.Heroes ?? new List<HeroView>()).Count > 0, "Kadroda kimse yok."),
                Decline = ButtonModel.Gated("Geri çevir", gate),
                Candidates = navigation.ReplaceFor == d.Id
                    ? (state?.Heroes ?? new List<HeroView>()).Select(h => new ReplaceCandidate
                    {
                        Hero = h.Id,
                        Button = ButtonModel.Gated(h.Name + " (" + ClassName(h.Class) + ") yerine", gate, CanLeave(h, activity, out var why), why),
                    }).ToList()
                    : new List<ReplaceCandidate>(),
            }).ToList();
            return new DoorModel
            {
                Header = lodge == null ? "Kapı" : "Kapı · kadro " + lodge.Roster + "/" + lodge.Slots,
                Waiting = rows,
                Empty = rows.Count == 0 ? "Kapıda bekleyen yok." : null,
                Later = "Black Maidens ve Road Caravan da buradan gelecek (henüz yok).",
            };
        }

        /// <summary>Kadrodan ayrılabilir mi (gösterim): seferde, boss savaşında ya da karar bekleyen kahraman seçilemez.</summary>
        private static bool CanLeave(HeroView hero, Dictionary<Guid, string> activity, out string reason)
        {
            if (hero.Status == Values.Fallen)
            {
                reason = "karar bekliyor";
                return false;
            }

            if (activity.TryGetValue(hero.Id, out var busy))
            {
                reason = busy;
                return false;
            }

            reason = null;
            return true;
        }

        // ---- Yerler ----

        private static PlaceModel Place(YardPlace id, YardModel model, SyncResponse state)
        {
            var place = new PlaceModel { Id = id, Title = YardMap.TitleOf(id) };
            switch (id)
            {
                case YardPlace.Door when model.Door.Waiting.Count > 0:
                    place.HasWork = true;
                    place.WorkHint = "Kapıda bekleyen var.";
                    break;
                case YardPlace.Well when model.Well.PendingDeaths.Count > 0 || ReturnedWaiting(state):
                    place.HasWork = true;
                    place.WorkHint = model.Well.PendingDeaths.Count > 0 ? "Karar bekleyen düşen var." : "Dönen sefer toplanmayı bekliyor.";
                    break;
            }

            return place;
        }

        /// <summary>Sunucunun "bitti" dediği, toplanmayı bekleyen sefer var mı.</summary>
        private static bool ReturnedWaiting(SyncResponse state) =>
            state != null && ((state.Queues ?? new List<QueueView>()).Any(q => q.Expedition != null && q.Expedition.Finished) || (state.Deep?.Finished ?? false));

        // ---- Biçimler ----

        public static string ClassName(string cls)
        {
            switch (cls)
            {
                case "vanguard":
                    return "Vanguard";
                case "hunter":
                    return "Hunter";
                case "shaman":
                    return "Shaman";
                case "wolf":
                    return "Wolf";
                default:
                    return cls ?? "—";
            }
        }

        public static string StatusName(string status)
        {
            switch (status)
            {
                case Values.Alive:
                    return "yaşıyor";
                case Values.Wounded:
                    return "yaralı";
                case Values.Fallen:
                    return "düştü · karar bekliyor";
                default:
                    return status ?? "—";
            }
        }

        private static string KindName(string kind)
        {
            switch (kind)
            {
                case "daily":
                    return "günün gelen kahramanı";
                case "floor":
                    return "kadro eksik diye geldi";
                case "intro":
                    return "ilk gece kapıyı çalan";
                default:
                    return kind ?? "—";
            }
        }

        private static string SlotName(string slot)
        {
            switch (slot)
            {
                case "weapon":
                    return "Silah";
                case "armor":
                    return "Zırh";
                case "ring":
                    return "Yüzük";
                default:
                    return slot;
            }
        }

        private static string RarityName(string rarity) =>
            string.IsNullOrEmpty(rarity) ? "—" : char.ToUpperInvariant(rarity[0]) + rarity.Substring(1);

        internal static string ItemName(YardContent content, ItemView item)
        {
            var name = item.Item != null && content.ItemNames.TryGetValue(item.Item, out var named) ? named : RarityName(item.Rarity) + " " + SlotName(item.Slot).ToLowerInvariant();
            var affixes = item.Affixes?.Count ?? 0;
            return name + (affixes > 0 ? " · " + affixes + " affix" : "");
        }

        internal static string LayerTitle(YardContent content, string layerId) => content.Layer(layerId)?.Title ?? layerId ?? "—";

        private static string HeroName(SyncResponse state, Guid id) => (state.Heroes ?? new List<HeroView>()).FirstOrDefault(h => h.Id == id)?.Name ?? "?";

        private static string Names(SyncResponse state, IEnumerable<Guid> ids) => string.Join(", ", (ids ?? Enumerable.Empty<Guid>()).Select(id => HeroName(state, id)));

        /// <summary>Derinlik binde değil on binde (10 000 = %100).</summary>
        private static string Percent(int depth) => (depth / 100).ToString(System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>Binlik ayraçlı sayı (1.440); kültür verisine bağlı değil.</summary>
        public static string Group(long value)
        {
            var digits = Math.Abs(value).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var text = new StringBuilder();
            for (var i = 0; i < digits.Length; i++)
            {
                if (i > 0 && (digits.Length - i) % 3 == 0)
                {
                    text.Append('.');
                }

                text.Append(digits[i]);
            }

            return (value < 0 ? "-" : "") + text;
        }

        /// <summary>"1 sa 35 dk", "12 dk", "40 sn".</summary>
        public static string Duration(TimeSpan span)
        {
            if (span < TimeSpan.FromMinutes(1))
            {
                return Math.Max(0, (int)Math.Ceiling(span.TotalSeconds)) + " sn";
            }

            var minutes = (long)Math.Ceiling(span.TotalMinutes);
            var hours = minutes / 60;
            return hours > 0 ? hours + " sa " + (minutes % 60) + " dk" : minutes + " dk";
        }

        private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;

        private static string Sentence(string label, string text) => string.IsNullOrEmpty(text) ? null : label + ": " + text;

        private static string Join(string separator, params string[] parts) => string.Join(separator, parts.Where(p => !string.IsNullOrEmpty(p)));
    }
}
