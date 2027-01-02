using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Core.Expeditions.Deep;

namespace ErlikBorcu.Client.Screens
{
    /// <summary>Başlatma formundaki sefer türü.</summary>
    public enum StartKind
    {
        Ordinary = 0,
        Deep = 1,
    }

    /// <summary>
    /// Sefer sekmesindeki başlatma formunun seçimleri (F3-05): tür, takım, kat ve derin seferde takıma söylenecek söz. Gezinme
    /// durumunun parçasıdır: düzen (dikey/yatay) değişince aynı kalır, sefer başlayınca sıfırlanır. Kural yok; sunucu denetler.
    /// </summary>
    public sealed class ExpeditionDraft
    {
        private readonly List<Guid> _team = new List<Guid>();

        public StartKind Kind { get; internal set; }

        /// <summary>Seçilen kahramanlar, seçilme sırasıyla.</summary>
        public IReadOnlyList<Guid> Team => _team;

        /// <summary>Seçilen kat; null ise üst bardaki kat.</summary>
        public string Layer { get; internal set; }

        /// <summary>Derin seferde takıma söylenen: true gerçek, false yalan, null seçilmedi (onay yok).</summary>
        public bool? Truth { get; internal set; }

        /// <summary>Crow'un derin sefer riski üzerine satırı (<c>on_deep_start_risk</c>); derin seçilince bir kez.</summary>
        public CrowLine Risk { get; internal set; }

        /// <summary>Risk satırı soruldu mu (satır yoksa da sorulmuş sayılır).</summary>
        public bool RiskAsked { get; internal set; }

        internal void Toggle(Guid hero)
        {
            if (!_team.Remove(hero))
            {
                _team.Add(hero);
            }
        }

        internal void Reset()
        {
            _team.Clear();
            Kind = StartKind.Ordinary;
            Layer = null;
            Truth = null;
            Risk = null;
            RiskAsked = false;
        }
    }

    /// <summary>Formda seçilebilen bir şey (tür, kahraman, kat, söz): seçili mi, seçilebilir mi, değilse neden.</summary>
    public sealed class ChoiceModel
    {
        public string Id { get; set; }

        public string Label { get; set; }

        public bool Selected { get; set; }

        public bool Enabled { get; set; }

        public string Reason { get; set; }
    }

    /// <summary>Başlat düğmesinin göndereceği niyet; ekran bunu istemci katmanına iletir.</summary>
    public sealed class StartCommand
    {
        public StartKind Kind { get; set; }

        public int Queue { get; set; }

        public IReadOnlyList<Guid> Team { get; set; }

        public string Layer { get; set; }

        public int Minutes { get; set; }

        public bool Truth { get; set; }
    }

    /// <summary>Sefer sekmesindeki başlatma formu.</summary>
    public sealed class StartFormModel
    {
        public string Title { get; set; }

        public IReadOnlyList<ChoiceModel> Kinds { get; set; }

        public string TeamTitle { get; set; }

        public IReadOnlyList<ChoiceModel> Team { get; set; }

        public IReadOnlyList<ChoiceModel> Layers { get; set; }

        /// <summary>Süre (ve derin seferde kanonun ×3 ganimet/kor ile tek ölüm zarı).</summary>
        public string Duration { get; set; }

        /// <summary>Günlük bütçeden kalan (yalnızca sıradan sefer).</summary>
        public string Budget { get; set; }

        public string BudgetNote { get; set; }

        /// <summary>Derin seferin risk satırı: düz metin ve Crow'un satırı.</summary>
        public string RiskFact { get; set; }

        public string Risk { get; set; }

        public IReadOnlyList<ChoiceModel> Tellings { get; set; }

        /// <summary>Başlatılamıyorsa düğme kapalıdır ve nedeni düz metindir (<see cref="ButtonModel.Reason"/>).</summary>
        public ButtonModel Start { get; set; }

        /// <summary>Düğme açıkken gönderilecek niyet; kapalıyken null.</summary>
        public StartCommand Command { get; set; }
    }

    /// <summary>Yol Tütsüsü düğmesi ve önündeki not ("yalnızca X dakika tamamlanır"). Eldeki yoksa ya da hikâye anındaysa yok.</summary>
    public sealed class IncenseModel
    {
        public string Note { get; set; }

        public ButtonModel Use { get; set; }
    }

    /// <summary>Eşya kartı (F3-05): ad, nadirlik, affix'ler ve iz. Birleştirme yok.</summary>
    public sealed class ItemCard
    {
        public string Name { get; set; }

        public string Rarity { get; set; }

        public IReadOnlyList<string> Affixes { get; set; }

        public string Trace { get; set; }

        public string Line => Name + " · " + Rarity;

        public string Detail => string.Join(" · ", (Affixes ?? new List<string>()).Concat(new[] { Trace }).Where(s => !string.IsNullOrEmpty(s)));
    }

    /// <summary>Dönüş raporu (F3-05): Crow'un "sen yokken" satırı, sonuç, kor, ganimet, yaralılar ve derin seferde ölüm kararı.</summary>
    public sealed class ReportModel
    {
        public Guid Id { get; set; }

        /// <summary>İlk gösterim (görülmemiş rapor); kapatılınca görüldü sayılır.</summary>
        public bool Fresh { get; set; }

        public string Title { get; set; }

        public string Crow { get; set; }

        public bool CrowLow { get; set; }

        public string Outcome { get; set; }

        public string Embers { get; set; }

        public IReadOnlyList<ItemCard> Loot { get; set; }

        public string LootEmpty { get; set; }

        public IReadOnlyList<string> Wounded { get; set; }

        /// <summary>Derin seferde düşen için karar (hâlâ bekliyorsa); yoksa null.</summary>
        public DeathModel Death { get; set; }

        public string DeathNote { get; set; }

        /// <summary>Kahraman rapordan eritildiyse sonucu (örs parlar); yoksa null.</summary>
        public MeltResultModel Melted { get; set; }

        public ButtonModel Close { get; set; }
    }

    /// <summary>Defter ve Kuşam'daki "son dönüşler" listesinin satırı.</summary>
    public sealed class ReportLink
    {
        public Guid Id { get; set; }

        public string Label { get; set; }
    }

    /// <summary>
    /// Sefer ekranlarının modeli (F3-05): başlatma formu, tütsü, şerit ve dönüş raporu. Yalnızca gösterim; sunucu her eylemi kendi
    /// kurallarıyla denetler, buradaki kapalı düğme nedeni önceden söylemek içindir. Süreler sunucu saatiyle.
    /// </summary>
    public static class ExpeditionScreens
    {
        /// <summary>Kanon (F1-12): sıradan sefer 24 saat sürer, otomatik yenileme yok. Başlatma her zaman bu süreyle gider.</summary>
        public const int OrdinaryMinutes = 24 * 60;

        /// <summary>Takım sınırı (sunucu: MaxTeamSize); gösterim için, sunucu yine denetler.</summary>
        public const int MaxTeam = 4;

        public const string DeepRiskTrigger = "on_deep_start_risk";

        public const string TeamEmpty = "Takım boş: kadrodan en az bir kahraman seç.";
        public const string NoHeroes = "Takım boş: sefere çıkabilecek kahraman yok.";
        public const string BudgetSpent = "Bugünün yol bütçesi bitti: gün dönümünde (04:00 TR) yenilenir.";
        public const string DeathPending = "Ölüm kararı bekliyor: önce düşen kahraman için göm ya da erit.";
        public const string QueuesBusy = "Sıradan kuyruk dolu: süren sefer dönmeden yenisi başlamaz.";
        public const string DeepBusy = "Derin yuva dolu: önceki derin sefer dönmeden yenisi başlamaz.";
        public const string TellingMissing = "Onay: önce takıma ne diyeceğini seç.";
        public const string NoLayer = "İçerik yüklenmedi: kat bilinmiyor.";

        // ---- Başlatma formu ----

        public static StartFormModel StartForm(SyncResponse state, YardInput input, ActionGate gate, ExpeditionDraft draft)
        {
            draft = draft ?? new ExpeditionDraft();
            var content = input.Content ?? YardContent.Empty;
            var now = input.ServerNow ?? state.ServerTime;
            var activity = YardModels.Activities(state);
            var heroes = state.Heroes ?? new List<HeroView>();
            var available = heroes.Where(h => Free(h, activity)).Select(h => h.Id).ToList();
            var team = draft.Team.Where(available.Contains).Take(MaxTeam).ToList();
            var current = YardModels.CurrentLayer(state, content);
            var open = content.Layers.Where(l => current != null && l.Open && l.Order <= current.Order).ToList();
            var layer = open.FirstOrDefault(l => l.Id == draft.Layer) ?? current;
            var deep = draft.Kind == StartKind.Deep;

            var form = new StartFormModel
            {
                Title = "Yeni sefer",
                Kinds = new[]
                {
                    new ChoiceModel { Id = "ordinary", Label = "Sıradan · 24 saat", Selected = !deep, Enabled = true },
                    new ChoiceModel { Id = "deep", Label = "Derin · " + DeepRules.DurationMinutes / 60 + " saat", Selected = deep, Enabled = true },
                },
                TeamTitle = "Takım " + team.Count + "/" + MaxTeam + " (kadrodan seç)",
                Team = heroes.Select(h => HeroChoice(h, activity, team)).ToList(),
                Layers = open.Select(l => new ChoiceModel { Id = l.Id, Label = l.Title, Selected = layer != null && l.Id == layer.Id, Enabled = true }).ToList(),
            };

            string reason;
            StartCommand command = null;
            if (!deep)
            {
                var queue = (state.Queues ?? new List<QueueView>()).FirstOrDefault(q => q.Expedition == null);
                var budget = queue?.BudgetRemainingMinutes ?? 0;
                form.Duration = "Süre: 24 saat · dönüşte yenilenmez, yenisini sen başlatırsın.";
                if (queue != null)
                {
                    form.Budget = "Bugün kalan yol: " + YardModels.Group(budget) + " / " + YardModels.Group(OrdinaryMinutes) + " dk · gün dönümü " +
                                  YardModels.Duration(Max(TimeSpan.Zero, state.NextDayStartsAt - now)) + " sonra (04:00 TR)";
                    form.BudgetNote = budget > 0 && budget < OrdinaryMinutes
                        ? "Bugünkü bütçe 24 saate yetmez: seferin kalanı gün dönümünden sonra yürür."
                        : null;
                }

                reason = queue == null ? QueuesBusy
                    : budget <= 0 ? BudgetSpent
                    : available.Count == 0 ? NoHeroes
                    : team.Count == 0 ? TeamEmpty
                    : layer == null ? NoLayer
                    : null;
                if (reason == null)
                {
                    command = new StartCommand { Kind = StartKind.Ordinary, Queue = queue.Index, Team = team, Layer = layer.Id, Minutes = OrdinaryMinutes };
                }

                form.Start = ButtonModel.Gated("Sefere gönder (24 saat)", gate, reason == null, reason);
            }
            else
            {
                form.Duration = "Süre: " + DeepRules.DurationMinutes / 60 + " saat · ganimet ve kor ×" + DeepRules.LootMultiplier + " · tek ölüm zarı %" +
                                DeepRules.DeathChancePermille / 10;
                form.RiskFact = "Derin seferde tek ölüm zarı atılır: takımdan biri dönmeyebilir.";
                form.Risk = draft.Risk != null ? YardModels.CrowText(draft.Risk.Text) : null;
                form.Tellings = new[]
                {
                    new ChoiceModel { Id = Values.Truth, Label = "Takıma gerçeği söyle", Selected = draft.Truth == true, Enabled = true },
                    new ChoiceModel { Id = Values.Lie, Label = "Takıma yalan söyle", Selected = draft.Truth == false, Enabled = true },
                };
                reason = state.Deep != null ? DeepBusy
                    : DeathLocked(state) ? DeathPending
                    : available.Count == 0 ? NoHeroes
                    : team.Count == 0 ? TeamEmpty
                    : layer == null ? NoLayer
                    : draft.Truth == null ? TellingMissing
                    : null;
                if (reason == null)
                {
                    command = new StartCommand { Kind = StartKind.Deep, Team = team, Layer = layer.Id, Minutes = DeepRules.DurationMinutes, Truth = draft.Truth.Value };
                }

                form.Start = ButtonModel.Gated("Onaylıyorum: derin sefere gönder", gate, reason == null, reason);
            }

            form.Command = form.Start.Enabled ? command : null;
            return form;
        }

        /// <summary>Ölüm kararı bekliyor mu: sunucunun kilidi (<c>locked_actions</c>: start_deep ya da pending_death_decision).</summary>
        public static bool DeathLocked(SyncResponse state) =>
            state.Locks != null && (state.Locks.PendingDeathDecision || (state.Locks.LockedActions ?? new List<string>()).Contains("start_deep"));

        private static bool Free(HeroView hero, Dictionary<Guid, string> activity) =>
            (hero.Status == Values.Alive || hero.Status == Values.Wounded) && !activity.ContainsKey(hero.Id);

        private static ChoiceModel HeroChoice(HeroView hero, Dictionary<Guid, string> activity, List<Guid> team)
        {
            var selected = team.Contains(hero.Id);
            string reason = null;
            if (hero.Status == Values.Fallen)
            {
                reason = "karar bekliyor";
            }
            else if (activity.TryGetValue(hero.Id, out var busy))
            {
                reason = busy;
            }
            else if (hero.Status != Values.Alive && hero.Status != Values.Wounded)
            {
                reason = YardModels.StatusName(hero.Status);
            }
            else if (!selected && team.Count >= MaxTeam)
            {
                reason = "takım dolu";
            }

            return new ChoiceModel
            {
                Id = hero.Id.ToString(),
                Label = hero.Name + " · " + YardModels.ClassName(hero.Class) + (hero.Status == Values.Wounded ? " · yaralı" : "") +
                        (reason != null ? " · " + reason : ""),
                Selected = selected,
                Enabled = reason == null,
                Reason = reason,
            };
        }

        // ---- Yol Tütsüsü ----

        /// <summary>
        /// Kuyruğun tütsü düğmesi: eldeki tütsü yoksa ya da hikâye anı kilidi açıksa yok (null). Kapalıysa düğme kapalı ve gerekçe
        /// sunucudan (Core'un <c>IncenseClosedReason</c>'ı); açıksa not "yalnızca X dakika tamamlanır" der.
        /// </summary>
        public static IncenseModel Incense(SyncResponse state, QueueView queue, ActionGate gate, bool storyMoment)
        {
            var held = state.Incense?.Held ?? 0;
            if (held <= 0 || storyMoment || queue.Expedition == null)
            {
                return null;
            }

            var label = "Yol Tütsüsü yak · elde " + held;
            if (queue.IncenseClosed != null)
            {
                return new IncenseModel { Use = new ButtonModel(label, false, ClosedText(queue.IncenseClosed)) };
            }

            var full = state.Incense.Minutes;
            return new IncenseModel
            {
                Note = queue.IncenseMinutes < full
                    ? "Yalnızca " + queue.IncenseMinutes + " dakika tamamlanır (seferin ya da bugünkü bütçenin kalanı)."
                    : "Seferin " + queue.IncenseMinutes + " dakikası anında tamamlanır.",
                Use = ButtonModel.Gated(label, gate),
            };
        }

        /// <summary>Derin seferde ya da boss savaşında tütsü kapalı: gerekçe satırı (eldeki yoksa ya da hikâye anındaysa null).</summary>
        public static IncenseModel IncenseClosedFor(SyncResponse state, string closed, bool storyMoment)
        {
            var held = state.Incense?.Held ?? 0;
            if (held <= 0 || storyMoment || closed == null)
            {
                return null;
            }

            return new IncenseModel { Use = new ButtonModel("Yol Tütsüsü yak · elde " + held, false, ClosedText(closed)) };
        }

        public static string ClosedText(string reason)
        {
            switch (reason)
            {
                case Values.NoRunningExpedition:
                    return "Süren sefer yok: tütsü yanmaz.";
                case Values.BudgetExhausted:
                    return "Bugünün yol bütçesi bitti: tütsü yanmaz.";
                case Values.DeepExpedition:
                    return "Derin seferde tütsü yanmaz.";
                case Values.BossBattle:
                    return "Boss savaşında tütsü yanmaz.";
                default:
                    return "Tütsü şu an yanmaz.";
            }
        }

        // ---- Şerit ----

        /// <summary>
        /// Üstteki savaş şeridi: seferdeki takım, savaştığı kormos dalgası ve boss'a kalan dalga (F3-08, sunucu verir), kalan süre
        /// (sunucu saatiyle). Katta dalga yoksa boss kapısına kalan derinlik (10 000 = boss kapısı).
        /// </summary>
        public static string Strip(SyncResponse state, YardContent content, DateTimeOffset now)
        {
            if (state == null)
            {
                return "—";
            }

            var active = (state.Queues ?? new List<QueueView>()).Select(q => q.Expedition).FirstOrDefault(e => e != null);
            if (active != null)
            {
                return YardModels.LayerTitle(content, active.Layer) + " — " + YardModels.Names(state, active.Team) + " · " +
                       Waves(content, active.Wave, active.WavesLeft, active.Depth) + " · " +
                       (active.Finished ? "döndüler" : "kalan ≈ " + YardModels.Duration(OrdinaryLeft(state, active, now)));
            }

            if (state.Deep != null)
            {
                return "Derin: " + YardModels.LayerTitle(content, state.Deep.Layer) + " — " + YardModels.Names(state, state.Deep.Team) + " · " +
                       Waves(content, state.Deep.Wave, state.Deep.WavesLeft, state.Deep.Depth) + " · " + (state.Deep.Finished ? "döndüler" : "kalan " + YardModels.Duration(Max(TimeSpan.Zero, state.Deep.EndsAt - now)));
            }

            if (state.BossSession != null)
            {
                return "Boss savaşı: " + state.BossSession.BossName + " — " + YardModels.LayerTitle(content, state.BossSession.Layer);
            }

            return "Kuyu sessiz: Tamu'da kimse yok.";
        }

        /// <summary>
        /// Dalga: "Gilded Kormos ×2, Molten Kormos · boss'a 4 dalga". Dalgayı ve kalanı sunucu verir; ekran derinlikten dalga
        /// hesaplamaz. Dalga yoksa (içerikte dalgasız kat) derinlik yüzdesi.
        /// </summary>
        public static string Waves(YardContent content, string wave, int left, int depth)
        {
            if (depth >= 10000)
            {
                return "boss kapısı açık";
            }

            if (wave == null || left <= 0)
            {
                return Gate(depth);
            }

            var kormos = content.Waves.TryGetValue(wave, out var names) && names.Count > 0
                ? string.Join(", ", names.GroupBy(n => n).Select(g => g.Count() > 1 ? g.Key + " ×" + g.Count() : g.Key)) + " · "
                : "";
            return kormos + "boss'a " + left + " dalga";
        }

        private static string Gate(int depth) =>
            depth >= 10000 ? "boss kapısı açık" : "boss kapısına %" + ((10000 - Math.Max(0, depth) + 99) / 100).ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// Sıradan seferin kalanı: sunucunun <c>server_time</c> anında bildirdiği kalan dakika, o andan bu yana sunucu saatiyle
        /// geçen süre kadar azalır. Cihaz saati kullanılmaz; bitti bilgisi yalnızca sunucudan gelir.
        /// </summary>
        public static TimeSpan OrdinaryLeft(SyncResponse state, ExpeditionView e, DateTimeOffset now)
        {
            var leftAtServerTime = TimeSpan.FromMinutes(Math.Max(0, e.DurationMinutes - e.MinutesElapsed));
            return Max(TimeSpan.Zero, leftAtServerTime - Max(TimeSpan.Zero, now - state.ServerTime));
        }

        // ---- Dönüş raporu ----

        /// <summary>
        /// Gösterilecek rapor: gezinmede açılan (Defter/Kuşam'dan) ya da görülmemiş ilk rapor. Giriş sürerken rapor yok (girişin
        /// öğretici seferi kendi sahnesidir).
        /// </summary>
        public static ReportModel Report(YardInput input, YardNavigation navigation, ActionGate gate)
        {
            var reports = input.Reports?.All ?? (IReadOnlyList<ReturnReport>)new List<ReturnReport>();
            if (IntroModels.InProgress(input.State))
            {
                return null;
            }

            var report = navigation.Report is Guid open ? reports.FirstOrDefault(r => r.Id == open) : null;
            report = report ?? reports.FirstOrDefault(r => !r.Seen);
            return report == null ? null : Report(report, input, gate, navigation.Anvil);
        }

        public static ReportModel Report(ReturnReport report, YardInput input, ActionGate gate, AnvilSession anvil = null)
        {
            anvil = anvil ?? new AnvilSession();
            var content = input.Content ?? YardContent.Empty;
            var collected = report.Collected;
            var returned = collected.Returned ?? new List<HeroReturnView>();
            var deep = report.Deep;
            var model = new ReportModel
            {
                Id = report.Id,
                Fresh = !report.Seen,
                Title = (deep ? "Derin sefer dönüşü" : "Sefer dönüşü") + (report.Layer != null ? " · " + YardModels.LayerTitle(content, report.Layer) : ""),
                Crow = string.IsNullOrEmpty(report.Crow) ? null : YardModels.CrowText(report.Crow),
                CrowLow = report.CrowLow,
                Outcome = Outcome(report),
                Embers = "Kor +" + YardModels.Group(collected.Embers),
                Loot = (collected.Items ?? new List<ItemView>()).Select(i => Card(content, i)).ToList(),
                Wounded = returned.Where(r => r.Status == Values.Wounded).Select(r => Name(report, r.Hero) + " yaralı döndü.").ToList(),
                Close = new ButtonModel(report.Seen ? "Kapat" : "Tamam", true),
            };
            model.LootEmpty = model.Loot.Count == 0 ? "Ganimet yok." : null;
            model.Melted = AnvilScreens.HeroMelted(anvil);
            if (model.Wounded.Count == 0)
            {
                model.Wounded = new[] { returned.Count > 0 ? "Yaralı yok." : "Dönen yok." };
            }

            if (collected.Fallen is Guid fallen)
            {
                var name = Name(report, fallen);
                var pending = input.State?.Locks?.PendingDeaths ?? new List<Guid>();
                if (pending.Contains(fallen))
                {
                    model.Death = AnvilScreens.Death(fallen, name, gate, anvil);
                    model.DeathNote = name + " için göm ya da erit: karar verilmeden yeni derin sefer başlamaz.";
                }
                else
                {
                    model.DeathNote = name + " için karar verildi.";
                }
            }

            return model;
        }

        private static string Outcome(ReturnReport report)
        {
            var collected = report.Collected;
            if (collected.Fallen is Guid fallen)
            {
                return Name(report, fallen) + " dönmedi.";
            }

            return collected.Defeated ? "Takım yenildi, geri çekildi." : "Takım döndü.";
        }

        private static string Name(ReturnReport report, Guid hero) => report.Heroes?.FirstOrDefault(h => h.Id == hero)?.Name ?? "?";

        /// <summary>Defter ve Kuşam'daki liste: yeniden eskiye.</summary>
        public static IReadOnlyList<ReportLink> Links(YardInput input)
        {
            var content = input.Content ?? YardContent.Empty;
            var reports = input.Reports?.All ?? (IReadOnlyList<ReturnReport>)new List<ReturnReport>();
            return reports.Reverse().Select(r => new ReportLink
            {
                Id = r.Id,
                Label = Turkey(r.ServerTime) + " · " + (r.Deep ? "derin · " : "") + (r.Layer != null ? YardModels.LayerTitle(content, r.Layer) : "sefer"),
            }).ToList();
        }

        /// <summary>Sunucu saatinin Türkiye karşılığı (UTC+3, yaz saati yok): "02.01 14:05".</summary>
        private static string Turkey(DateTimeOffset at) => at.ToOffset(TimeSpan.FromHours(3)).ToString("dd.MM HH:mm", CultureInfo.InvariantCulture);

        // ---- Eşya kartı ----

        public static ItemCard Card(YardContent content, ItemView item) => new ItemCard
        {
            Name = item.Item != null && content.ItemNames.TryGetValue(item.Item, out var named)
                ? named
                : YardModels.RarityName(item.Rarity) + " " + YardModels.SlotName(item.Slot).ToLowerInvariant(),
            Rarity = YardModels.RarityName(item.Rarity) + " · " + YardModels.SlotName(item.Slot).ToLowerInvariant() + (item.Heirloom ? " · Heirloom" : ""),
            Affixes = (item.Affixes ?? new List<AffixView>()).Select(a =>
                (a.Affix != null && content.AffixNames.TryGetValue(a.Affix, out var affix) ? affix : a.Affix ?? "?") + " +" + Fixed(a.Value)).ToList(),
            Trace = Trace(content, item.Trace),
        };

        public static string Trace(YardContent content, ItemTraceView trace)
        {
            if (trace == null)
            {
                return "İz yok.";
            }

            string owner;
            if (trace.Kind == "hero")
            {
                owner = trace.Hero != null && content.HeroNames.TryGetValue(trace.Hero, out var hero) ? hero : "bir kahraman";
            }
            else if (trace.ErlikGeneration is int generation)
            {
                owner = generation + ". kuşağın Erlik'i";
            }
            else
            {
                owner = trace.Ancestor != null && content.Terms.TryGetValue(trace.Ancestor, out var term) ? term : "Tamu'daki bir ata";
            }

            return "İz: " + owner + (trace.Read ? "" : " (okunmadı)");
        }

        /// <summary>Ham Fixed (1.0 = 1 000 000) → "5" ya da "5,3"; kayan nokta yok.</summary>
        public static string Fixed(long raw)
        {
            var sign = raw < 0 ? "-" : "";
            var abs = Math.Abs(raw);
            var whole = abs / 1000000;
            var tenth = abs % 1000000 / 100000;
            return sign + whole.ToString(CultureInfo.InvariantCulture) + (tenth > 0 ? "," + tenth.ToString(CultureInfo.InvariantCulture) : "");
        }

        private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;
    }
}
