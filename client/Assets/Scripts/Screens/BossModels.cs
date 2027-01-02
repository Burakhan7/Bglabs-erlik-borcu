using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Core.Combat;
using ErlikBorcu.Core.Content;

namespace ErlikBorcu.Client.Screens
{
    /// <summary>Boss akışının adımı (F3-08).</summary>
    public enum BossStep
    {
        Closed = 0,

        /// <summary>Kapı: takım seçilir, oturum açılır.</summary>
        Gate = 1,

        /// <summary>Ata yüzleşmesi ya da Redescent karşılaması (savaştan önce).</summary>
        Confrontation = 2,

        /// <summary>Savaş (PC'de elle, mobilde otomatik izlenir).</summary>
        Battle = 3,

        /// <summary>Savaş bitti, kayıt sunucuda.</summary>
        Submitting = 4,

        /// <summary>Sunucunun kararı: zafer, yenilgi ya da ret.</summary>
        Result = 5,

        /// <summary>Açılmış bir yüzleşmeyi yeniden okuma (Kuyu'dan).</summary>
        Reading = 6,
    }

    /// <summary>
    /// Boss akışının istemci tarafı hali (F3-08): adım, kapıda seçilen takım, yüzleşmede gösterilen satır, yerelde oynanan savaş ve
    /// sunucunun kararı. Düzenden bağımsızdır (yön değişince aynı kalır). Savaşı Core oynar (<see cref="BossBattle"/>); burada kural yok.
    /// </summary>
    public sealed class BossFlow
    {
        private readonly HashSet<Guid> _passed = new HashSet<Guid>();

        public BossStep Step { get; internal set; }

        /// <summary>Kim oynar: platforma göre (PC elle, mobil otomatik); hub verir.</summary>
        public BossControl Control { get; set; }

        public string Layer { get; internal set; }

        public List<Guid> Team { get; } = new List<Guid>();

        /// <summary>Savaşın oturumu (yüzleşmesi ve kaydı buna bağlı).</summary>
        public BossSessionView Session { get; internal set; }

        /// <summary>PC sahnesinde şimdiye kadar gösterilen satır sayısı (en az 1).</summary>
        public int Line { get; internal set; }

        public BossBattle Battle { get; internal set; }

        /// <summary>Savaş kurulamadı ya da kayıt Core'da geçmedi: hiçbir şey gönderilmedi.</summary>
        public string Error { get; internal set; }

        /// <summary>Gönderim ağ yüzünden olmadı: aynı kayıt yeniden gönderilebilir.</summary>
        public bool SubmitFailed { get; internal set; }

        public BossResultView Result { get; internal set; }

        /// <summary>Sonuçtaki Crow satırı (on_boss_win / on_boss_loss); retde yok.</summary>
        public CrowLine Crow { get; internal set; }

        /// <summary>Yeniden okunan yüzleşmenin oturumu.</summary>
        public Guid? Reading { get; internal set; }

        /// <summary>Okumada tam sahne mi gösteriliyor (PC'de varsayılan), özet mi (mobilde varsayılan).</summary>
        public bool ReadingFull { get; internal set; }

        /// <summary>Bu oturumun yüzleşmesi geçildi mi (savaşa geçilince bir daha açılmaz).</summary>
        public bool Passed(Guid session) => _passed.Contains(session);

        internal void Pass(Guid session) => _passed.Add(session);
    }

    public sealed class BossModel
    {
        public BossStep Step { get; set; }

        public string Title { get; set; }

        public BossGateModel Gate { get; set; }

        public ConfrontationModel Confrontation { get; set; }

        public BattleModel Battle { get; set; }

        public BossResultModel Result { get; set; }

        /// <summary>Tütsünün boss savaşında kapalı olduğu (eldeki tütsü varsa); yoksa null.</summary>
        public IncenseModel Incense { get; set; }

        public ButtonModel Close { get; set; }
    }

    /// <summary>Kapı: takım seçimi ve "in" düğmesi.</summary>
    public sealed class BossGateModel
    {
        public string Text { get; set; }

        public string TeamTitle { get; set; }

        public IReadOnlyList<ChoiceModel> Team { get; set; } = Array.Empty<ChoiceModel>();

        public ButtonModel Start { get; set; }
    }

    /// <summary>Yüzleşmenin bir satırı: konuşan (yoksa anlatı) ve metin.</summary>
    public sealed class SpokenLine
    {
        public string Speaker { get; set; }

        public string Text { get; set; }

        public string Display => Speaker != null ? Speaker + ": " + Text : Text;
    }

    public sealed class ConfrontationModel
    {
        public string Title { get; set; }

        /// <summary>"1. kuşak · 1. iniş".</summary>
        public string Meta { get; set; }

        public IReadOnlyList<SpokenLine> Lines { get; set; } = Array.Empty<SpokenLine>();

        /// <summary>PC sahnesinde sıradaki satır; son satırda null.</summary>
        public ButtonModel Next { get; set; }

        /// <summary>Savaşa geç; okumada null.</summary>
        public ButtonModel Fight { get; set; }

        /// <summary>Okumada tam sahne / özet arası geçiş (hiçbir hikâye parçası tek platforma kilitli değil); yoksa null.</summary>
        public ButtonModel Toggle { get; set; }
    }

    public sealed class BattleHeroRow
    {
        public string Line { get; set; }

        public bool Current { get; set; }

        public bool Down { get; set; }
    }

    /// <summary>Elle savaşta bir eylem: düğme ve Core'a gidecek girdi.</summary>
    public sealed class BattleActionModel
    {
        public string Name { get; set; }

        public ButtonModel Button { get; set; }

        public TurnInput Input { get; set; }
    }

    public sealed class BattleModel
    {
        /// <summary>"Elle · sıra tabanlı" ya da "Otomatik · …".</summary>
        public string Mode { get; set; }

        public string Boss { get; set; }

        public long BossHp { get; set; }

        public long BossMaxHp { get; set; }

        public string Round { get; set; }

        public IReadOnlyList<BattleHeroRow> Heroes { get; set; } = Array.Empty<BattleHeroRow>();

        public string Turn { get; set; }

        /// <summary>Son olaylar, eskiden yeniye.</summary>
        public IReadOnlyList<string> Events { get; set; } = Array.Empty<string>();

        /// <summary>Elle savaşta sırası gelenin eylemleri; otomatikte boş.</summary>
        public IReadOnlyList<BattleActionModel> Actions { get; set; } = Array.Empty<BattleActionModel>();

        /// <summary>Savaş bitti ve gönderilmedi (ağ): yeniden gönder; yoksa null.</summary>
        public ButtonModel Resubmit { get; set; }

        public string Note { get; set; }
    }

    public sealed class BossResultModel
    {
        public string Title { get; set; }

        public string Text { get; set; }

        public string Crow { get; set; }

        public bool CrowLow { get; set; }

        public string Embers { get; set; }

        public IReadOnlyList<ItemCard> Items { get; set; } = Array.Empty<ItemCard>();

        public IReadOnlyList<string> Returned { get; set; } = Array.Empty<string>();

        /// <summary>Kat temizlendi satırı; yalnızca bu kat (sonraki kata dair hiçbir şey yok).</summary>
        public string FloorCleared { get; set; }

        /// <summary>Yenilgi ya da retten sonra yeni oturum; zaferde null.</summary>
        public ButtonModel Retry { get; set; }

        public ButtonModel Done { get; set; }
    }

    /// <summary>Kuyu'daki boss satırı: kapı açık, savaş sürüyor ya da kat temizlendi; yeniden okunabilir yüzleşmeler.</summary>
    public sealed class BossDoorModel
    {
        public string Text { get; set; }

        /// <summary>Kapıya in ya da savaşa dön; yoksa null.</summary>
        public ButtonModel Open { get; set; }

        public string Layer { get; set; }

        public IReadOnlyList<ConfrontationLink> Confrontations { get; set; } = Array.Empty<ConfrontationLink>();
    }

    public sealed class ConfrontationLink
    {
        public Guid Session { get; set; }

        public string Label { get; set; }
    }

    /// <summary>
    /// Boss ekranlarının modeli (F3-08): yalnızca F3-01 istemci katmanının durumundan, içerikten ve yerelde Core'un oynattığı savaştan
    /// okur. Hangi yüzleşmenin açılacağına, kaydın geçip geçmediğine ve ödüle sunucu karar verir; ekran kural hesaplamaz. Savaşta,
    /// yüzleşmede ve sonuçta satışa dair hiçbir yüzey, reklam ya da rozet yoktur; tütsü boss savaşında kapalıdır.
    /// </summary>
    public static class BossScreens
    {
        public const string WinTrigger = "on_boss_win";
        public const string LossTrigger = "on_boss_loss";
        public const int EventLines = 8;
        public const string MissingLine = "Bu satır okunamıyor: içerik güncel değil.";
        public const string TeamEmpty = "Takım boş: kadrodan en az bir kahraman seç.";
        public const string AutoNote = "Otomatik savaş: aynı kurallar, aynı kayıt. Hızlandırma ve atlama yok; sonucu sunucu doğrular.";
        public const string ManualNote = "Elle savaş: sırası gelen kahramanın eylemini seç. Sonucu sunucu doğrular.";
        public const string Verifying = "Savaş bitti: kayıt sunucuda doğrulanıyor…";

        // ---- Kuyu'daki satır ----

        public static BossDoorModel Door(SyncResponse state, YardContent content, ActionGate gate)
        {
            if (state == null)
            {
                return null;
            }

            var links = (state.Confrontations ?? new List<ConfrontationView>())
                .Select(c => new ConfrontationLink { Session = c.Session, Label = LinkLabel(content, c) }).ToList();
            var session = state.BossSession;
            if (session != null)
            {
                return new BossDoorModel
                {
                    Text = "Boss savaşı açık: " + session.BossName + " · " + YardModels.LayerTitle(content, session.Layer),
                    Open = ButtonModel.Gated("Savaşa dön", gate),
                    Layer = session.Layer,
                    Confrontations = links,
                };
            }

            var layer = YardModels.CurrentLayer(state, content);
            var floor = layer == null ? null : (state.Floors ?? new List<FloorView>()).FirstOrDefault(f => f.Layer == layer.Id);
            var boss = layer?.Boss ?? "Boss";
            if (floor != null && floor.BossDefeated)
            {
                return new BossDoorModel { Text = boss + " yenildi: " + layer.Title + " temizlendi.", Layer = layer.Id, Confrontations = links };
            }

            if (floor != null && floor.BossGateOpen)
            {
                return new BossDoorModel
                {
                    Text = boss + "'in kapısı açık: " + layer.Title + "'in dibine inildi.",
                    Open = ButtonModel.Gated(boss + "'e in", gate, YardModels.FreeHeroes(state).Any(), "Boss'a inebilecek kahraman yok."),
                    Layer = layer.Id,
                    Confrontations = links,
                };
            }

            return links.Count == 0 ? null : new BossDoorModel { Confrontations = links };
        }

        public static string LinkLabel(YardContent content, ConfrontationView c) =>
            AncestorName(content, c.Boss) + " · " + (c.Kind == Values.Greeting ? "karşılama" : "yüzleşme") + " · " + Meta(c);

        // ---- Akış ----

        public static BossModel Build(SyncResponse state, YardInput input, ActionGate gate, BossFlow flow)
        {
            if (flow == null || flow.Step == BossStep.Closed || state == null)
            {
                return null;
            }

            var content = input?.Content ?? YardContent.Empty;
            var model = new BossModel
            {
                Step = flow.Step,
                Close = new ButtonModel("Kuyuya dön", true),
                Incense = ExpeditionScreens.IncenseClosedFor(state, state.BossSession?.IncenseClosed ?? Values.BossBattle, false),
            };
            var session = flow.Session ?? state.BossSession;
            var bossName = session?.BossName ?? content.Layer(flow.Layer)?.Boss ?? "Boss";
            model.Title = bossName + " · " + YardModels.LayerTitle(content, session?.Layer ?? flow.Layer);
            switch (flow.Step)
            {
                case BossStep.Gate:
                    model.Gate = Gate(state, gate, flow, bossName);
                    break;
                case BossStep.Confrontation:
                    model.Confrontation = Confrontation(content, session?.Confrontation, flow, reading: false);
                    model.Incense = null;
                    break;
                case BossStep.Reading:
                    var read = (state.Confrontations ?? new List<ConfrontationView>()).FirstOrDefault(c => c.Session == flow.Reading);
                    model.Title = read != null ? AncestorName(content, read.Boss) : "Yüzleşme";
                    model.Confrontation = Confrontation(content, read, flow, reading: true);
                    model.Incense = null;
                    model.Close = new ButtonModel("Kapat", true);
                    break;
                case BossStep.Battle:
                case BossStep.Submitting:
                    model.Battle = Battle(state, content, flow, gate, bossName);
                    break;
                case BossStep.Result:
                    model.Result = Result(state, content, flow, gate);
                    model.Incense = null;
                    break;
            }

            return model;
        }

        private static BossGateModel Gate(SyncResponse state, ActionGate gate, BossFlow flow, string boss)
        {
            var free = YardModels.FreeHeroes(state).ToList();
            var team = flow.Team.Where(id => free.Any(h => h.Id == id)).Take(ExpeditionScreens.MaxTeam).ToList();
            var reason = free.Count == 0 ? "Boss'a inebilecek kahraman yok." : team.Count == 0 ? TeamEmpty : null;
            return new BossGateModel
            {
                Text = boss + " tahtında bekliyor. Savaşta tütsü yanmaz; yenilirsen takım yaralı döner, yeniden inebilirsin.",
                TeamTitle = "Takım " + team.Count + "/" + ExpeditionScreens.MaxTeam + " (kadrodan seç)",
                Team = (state.Heroes ?? new List<HeroView>()).Where(h => h.Status != Values.Fallen).Select(h => new ChoiceModel
                {
                    Id = h.Id.ToString(),
                    Label = h.Name + " · " + YardModels.ClassName(h.Class) + (h.Status == Values.Wounded ? " · yaralı" : ""),
                    Selected = team.Contains(h.Id),
                    Enabled = free.Any(f => f.Id == h.Id),
                    Reason = free.Any(f => f.Id == h.Id) ? null : "meşgul",
                }).ToList(),
                Start = ButtonModel.Gated(boss + "'e in", gate, reason == null, reason),
            };
        }

        // ---- Yüzleşme ----

        private static ConfrontationModel Confrontation(YardContent content, ConfrontationView view, BossFlow flow, bool reading)
        {
            if (view == null)
            {
                return new ConfrontationModel { Title = "Yüzleşme", Lines = new[] { new SpokenLine { Text = MissingLine } }, Fight = reading ? null : new ButtonModel("Savaşa", true) };
            }

            var greeting = view.Kind == Values.Greeting;
            var full = reading ? flow.ReadingFull : flow.Control == BossControl.Manual;
            var ids = full ? view.Lines ?? new List<string>() : view.Summary ?? new List<string>();
            var lines = ids.Select(id => Spoken(content, id)).ToList();
            var model = new ConfrontationModel
            {
                Title = AncestorName(content, view.Boss) + " · " + (greeting ? "karşılama" : full ? "yüzleşme" : "yüzleşme (özet)"),
                Meta = Meta(view),
            };
            if (reading)
            {
                model.Lines = lines;
                model.Toggle = greeting ? null : new ButtonModel(full ? "Özeti oku" : "Tam sahneyi oku", true);
                return model;
            }

            // PC sahnesi satır satır açılır; mobil özeti ve karşılama bir kerede.
            var shown = full && !greeting ? Math.Max(1, Math.Min(flow.Line, lines.Count)) : lines.Count;
            model.Lines = lines.Take(shown).ToList();
            model.Next = shown < lines.Count ? new ButtonModel("Devam", true) : null;
            model.Fight = shown >= lines.Count ? new ButtonModel("Savaşa", true) : null;
            return model;
        }

        public static SpokenLine Spoken(YardContent content, string id)
        {
            if (id == null || !content.ConfrontationLines.TryGetValue(id, out var line))
            {
                return new SpokenLine { Text = MissingLine };
            }

            return new SpokenLine { Speaker = line.Speaker, Text = line.Text };
        }

        private static string Meta(ConfrontationView view) =>
            (view.Generation > 0 ? view.Generation + ". kuşak · " : "") + (view.Descent + 1) + ". iniş";

        // ---- Savaş ----

        private static BattleModel Battle(SyncResponse state, YardContent content, BossFlow flow, ActionGate gate, string bossName)
        {
            var battle = flow.Battle;
            if (battle == null)
            {
                return new BattleModel { Boss = bossName, Note = flow.Error ?? Verifying };
            }

            var s = battle.State;
            var names = Names(state, content, battle.Session, bossName);
            var current = s.IsOver ? null : s.CurrentHero;
            var model = new BattleModel
            {
                Mode = battle.Control == BossControl.Manual ? "Elle · sıra tabanlı" : "Otomatik · izleniyor",
                Boss = bossName + " · can " + YardModels.Group(s.Boss.Hp) + "/" + YardModels.Group(s.Boss.MaxHp) +
                       (s.Boss.Stacks > 0 ? " · güçlendi ×" + s.Boss.Stacks : "") + (s.Boss.Trapped ? " · tuzakta" : ""),
                BossHp = s.Boss.Hp,
                BossMaxHp = s.Boss.MaxHp,
                Round = "Tur " + s.Round,
                Heroes = s.Heroes.Select(h => new BattleHeroRow
                {
                    Current = current != null && h.Id == current.Id,
                    Down = h.IsDown,
                    Line = (current != null && h.Id == current.Id ? "▶ " : "") + Name(names, h.Id.Value) + " · " + YardModels.ClassName(Snake(h.Class)) + " · can " +
                           YardModels.Group(h.Hp) + "/" + YardModels.Group(h.MaxHp) + (h.IsDown ? " · yerde" : "") + (h.Guarding ? " · siperde" : h.Defending ? " · savunmada" : "") +
                           (!h.IsDown && h.Cooldown > 0 ? " · beceri " + h.Cooldown + " tur" : ""),
                }).ToList(),
                Turn = s.IsOver ? Verifying : (battle.Control == BossControl.Manual ? "Sıra: " : "Sıra (otomatik): ") + Name(names, current?.Id.Value),
                Events = Last(battle.Events.Select(e => EventText(e, names, content)).Where(t => t != null).ToList(), EventLines),
                Note = battle.Control == BossControl.Manual ? ManualNote : AutoNote,
            };
            if (battle.Control == BossControl.Manual && current != null)
            {
                model.Actions = Actions(s, current, names);
            }

            if (s.IsOver && flow.SubmitFailed)
            {
                model.Resubmit = ButtonModel.Gated("Kaydı yeniden gönder", gate);
            }

            return model;
        }

        private static IReadOnlyList<string> Last(List<string> lines, int count) => lines.Skip(Math.Max(0, lines.Count - count)).ToList();

        private static IReadOnlyList<BattleActionModel> Actions(BattleState s, CombatHero hero, IReadOnlyDictionary<string, string> names)
        {
            var actions = new List<BattleActionModel>
            {
                Action("Attack", "Saldır", TurnInput.Attack(hero.Id), true, null),
                Action("Defend", "Savun", TurnInput.Defend(hero.Id), true, null),
            };
            var reason = hero.SkillReady ? null : "Beceri " + hero.Cooldown + " tur sonra hazır.";
            switch (hero.Class)
            {
                case HeroClass.Shaman:
                    foreach (var ally in s.Heroes.Where(h => !h.IsDown))
                    {
                        actions.Add(Action("Skill " + ally.Id.Value, "Şifa → " + Name(names, ally.Id.Value),
                            new TurnInput(hero.Id, BattleAction.Skill, BattleTarget.OnHero(ally.Id)), hero.SkillReady, reason));
                    }

                    break;
                case HeroClass.Hunter:
                    actions.Add(Action("Skill", "Nişan", new TurnInput(hero.Id, BattleAction.Skill, BattleTarget.Boss), hero.SkillReady, reason));
                    break;
                case HeroClass.Vanguard:
                    actions.Add(Action("Skill", "Siper", new TurnInput(hero.Id, BattleAction.Skill, BattleTarget.None), hero.SkillReady, reason));
                    break;
                default:
                    actions.Add(Action("Skill", "Tuzak", new TurnInput(hero.Id, BattleAction.Skill, BattleTarget.None), hero.SkillReady, reason));
                    break;
            }

            return actions;
        }

        private static BattleActionModel Action(string name, string label, TurnInput input, bool enabled, string reason) =>
            new BattleActionModel { Name = name, Button = new ButtonModel(label, enabled, reason), Input = input };

        /// <summary>Savaştaki adlar: combat_id → kahramanın adı (durumdan), "boss" → boss'un adı.</summary>
        private static IReadOnlyDictionary<string, string> Names(SyncResponse state, YardContent content, BossSessionView session, string bossName)
        {
            var names = new Dictionary<string, string>(StringComparer.Ordinal) { [BattleRules.BossActor] = bossName };
            foreach (var member in session?.Team ?? new List<CombatantView>())
            {
                var hero = (state.Heroes ?? new List<HeroView>()).FirstOrDefault(h => h.Id == member.Hero);
                names[member.CombatId] = hero?.Name ?? (content.HeroNames.TryGetValue(member.CombatId, out var n) ? n : member.CombatId);
            }

            return names;
        }

        private static string Name(IReadOnlyDictionary<string, string> names, string id) => id != null && names.TryGetValue(id, out var name) ? name : id ?? "—";

        /// <summary>Core'un olay satırının okunur hali (gösterim; hiçbir sayı burada hesaplanmaz).</summary>
        public static string EventText(BattleEvent e, IReadOnlyDictionary<string, string> names, YardContent content)
        {
            var actor = Name(names, e.Actor);
            var target = Name(names, e.Target);
            switch (e.Kind)
            {
                case BattleEventKind.RoundStarted:
                    return "— Tur " + e.Amount + " —";
                case BattleEventKind.Action when e.Actor == BattleRules.BossActor:
                    var move = content.BossMoves.TryGetValue(e.Detail ?? "", out var moveName) ? moveName : e.Detail;
                    return actor + ": " + move + (names.ContainsKey(e.Target ?? "") && e.Target != BattleRules.BossActor ? " → " + target : "");
                case BattleEventKind.Action:
                    switch (e.Detail)
                    {
                        case "attack":
                            return actor + " saldırdı.";
                        case "defend":
                            return actor + " savunmaya geçti.";
                        case "guard":
                            return actor + " siper aldı.";
                        case "aimed_shot":
                            return actor + " nişan aldı.";
                        case "heal":
                            return actor + " → " + target + ": şifa.";
                        case "trap":
                            return actor + " tuzak kurdu.";
                        default:
                            return actor + ": " + e.Detail;
                    }

                case BattleEventKind.Hit:
                    return "  " + target + " −" + YardModels.Group(e.Amount) + (e.Critical ? " (kritik)" : "");
                case BattleEventKind.Healed:
                    return "  " + target + " +" + YardModels.Group(e.Amount);
                case BattleEventKind.Empowered:
                    return "  " + actor + " güçlendi ×" + e.Amount;
                case BattleEventKind.Downed:
                    return "  " + target + " yere serildi.";
                case BattleEventKind.Ended:
                    return "Savaş sona erdi.";
                default:
                    return null;
            }
        }

        // ---- Sonuç ----

        private static BossResultModel Result(SyncResponse state, YardContent content, BossFlow flow, ActionGate gate)
        {
            var done = new ButtonModel("Kuyuya dön", true);
            if (flow.Error != null)
            {
                return new BossResultModel
                {
                    Title = "Savaş kurulamadı",
                    Text = flow.Error + " Kayıt gönderilmedi.",
                    Retry = ButtonModel.Gated("Yeniden dene", gate),
                    Done = done,
                };
            }

            var result = flow.Result;
            if (result == null)
            {
                return new BossResultModel { Title = "Sonuç yok", Done = done };
            }

            var returned = (result.Returned ?? new List<HeroReturnView>())
                .Select(r => YardModels.Names(state, new[] { r.Hero }) + " · " + YardModels.StatusName(r.Status)).ToList();
            var model = new BossResultModel
            {
                Crow = flow.Crow != null ? YardModels.CrowText(flow.Crow.Text) : null,
                CrowLow = flow.Crow != null && flow.Crow.Low,
                Returned = returned,
                Done = done,
            };
            switch (result.Status)
            {
                case Values.Won:
                    model.Title = "Zafer";
                    model.Text = (flow.Session?.BossName ?? "Boss") + " tahtından düştü.";
                    model.Embers = "+" + YardModels.Group(result.Embers) + " kor";
                    model.Items = (result.Items ?? new List<ItemView>()).Select(i => ExpeditionScreens.Card(content, i)).ToList();
                    model.FloorCleared = result.FloorCleared ? YardModels.LayerTitle(content, flow.Session?.Layer ?? flow.Layer) + " temizlendi." : null;
                    break;
                case Values.Lost:
                    model.Title = "Yenilgi";
                    model.Text = "Takım geri çekildi; yaralılar avluda dinlenir. Yüzleşme bu inişte tekrar açılmaz.";
                    model.Retry = ButtonModel.Gated("Yeniden dene", gate);
                    break;
                default:
                    model.Title = "Sunucu savaşı doğrulamadı";
                    model.Text = "Kayıt tutmadı: ödül yok. Yeniden deneyebilirsin.";
                    model.Crow = null;
                    model.Retry = ButtonModel.Gated("Yeniden dene", gate);
                    break;
            }

            return model;
        }

        private static string AncestorName(YardContent content, string bossId) =>
            bossId != null && content.BossNames.TryGetValue(bossId, out var name) ? name : bossId ?? "?";

        private static string Snake(HeroClass cls) => cls.ToString().ToLowerInvariant();
    }
}
