using System;
using ErlikBorcu.Client.Screens;
using UnityEngine;
using UnityEngine.UI;

namespace ErlikBorcu.Client.Yard
{
    /// <summary>Hub'ın eylemleri: ekran yalnızca hangi düğmeye basıldığını söyler; istek istemci katmanından gider.</summary>
    internal interface IYardActions
    {
        /// <summary>Başlatma formunun niyeti (F3-05): sıradan ya da derin sefer.</summary>
        void StartExpedition(StartCommand command);

        /// <summary>Sefer türü seçimi; derin seçilince Crow'un risk satırı sorulur.</summary>
        void SelectKind(StartKind kind);

        /// <summary>Yol Tütsüsü: yalnızca eldeki tütsü.</summary>
        void UseIncense(int queue);

        /// <summary>Dönüş raporunu kapatır (ilk gösterimse görüldü sayılır).</summary>
        void CloseReport(ReportModel report);

        void CollectOrdinary(int queue);

        void CollectDeep();

        void DecideDeath(Guid hero, bool bury);

        /// <summary>Örs (F3-06): onaydan sonra eritme; Heirloom'da ikinci onaydan sonra.</summary>
        void Melt(Guid item);

        /// <summary>Örs: reroll (ilk seferde onaydan sonra; sonuç ekranında "Bir daha döv" tek dokunuş).</summary>
        void Reroll(Guid item);

        /// <summary>Kuşanılmış eşyayı eritmeden önceki adım: kuşamdan çıkar.</summary>
        void Unequip(Guid item);

        void AcceptDoor(Guid doorHero);

        void ReplaceWithDoor(Guid doorHero, Guid hero);

        void DeclineDoor(Guid doorHero);

        /// <summary>Boss (F3-08): Kuyu'daki kapı satırı; açık oturum varsa ona döner, yoksa kapıyı (takım seçimi) açar.</summary>
        void OpenBoss();

        /// <summary>Kapıda seçilen takımla oturum açar.</summary>
        void StartBoss();

        /// <summary>Yüzleşmeden savaşa.</summary>
        void Fight();

        /// <summary>Elle savaşta sırası gelenin eylemi.</summary>
        void BossAct(BattleActionModel action);

        /// <summary>Gönderilemeyen kaydı yeniden gönderir.</summary>
        void ResubmitBoss();

        /// <summary>Yenilgi ya da retten sonra yeni oturum için kapıya döner.</summary>
        void RetryBoss();
    }

    /// <summary>Açık yerin panel içeriği: modeldeki metinleri ve düğmeleri sırayla dizer. Hesap yapmaz.</summary>
    internal sealed class YardPanel
    {
        private readonly RectTransform _content;
        private readonly YardNavigation _navigation;
        private readonly IYardActions _actions;
        private readonly Func<MirrorFaceTier?, RectTransform> _mirrorFace;

        private YardModel _model;

        /// <summary>Son çizimdeki örs parlaması kutusu ve eritmenin kimliği (hub canlandırır); yoksa null.</summary>
        public Image Glow { get; private set; }

        public Guid? GlowId { get; private set; }

        /// <summary>Yatay düzen (defter iki sütun: solda Paid, sağda sayfalar); dikeyde alt alta. Hub çizimden önce verir.</summary>
        public bool Landscape { get; set; }

        public YardPanel(RectTransform content, YardNavigation navigation, IYardActions actions, Func<MirrorFaceTier?, RectTransform> mirrorFace)
        {
            _content = content;
            _navigation = navigation;
            _actions = actions;
            _mirrorFace = mirrorFace;
        }

        public void Draw(YardModel model, YardPlace? place)
        {
            _model = model;
            Glow = null;
            GlowId = null;
            if (!model.Actions.Enabled)
            {
                Line(model.Actions.Reason, 12, Palette.Sand);
            }

            if (model.Report != null)
            {
                Report(model.Report);
                return;
            }

            if (place == null)
            {
                Line("Avludan bir yer seç.", 14, Palette.Mist);
                return;
            }

            switch (place.Value)
            {
                case YardPlace.Well when model.Boss != null:
                    Boss(model.Boss);
                    return;
                case YardPlace.Well:
                    Well(model.Well);
                    break;
                case YardPlace.Lodge:
                    Lodge(model.Lodge);
                    Reports(model.Reports);
                    break;
                case YardPlace.Anvil:
                    Anvil(model.Anvil);
                    break;
                case YardPlace.Ledger:
                    Ledger(model.Ledger);
                    Reports(model.Reports);
                    break;
                case YardPlace.Mirror:
                    Mirror(model.Mirror);
                    break;
                case YardPlace.Graveyard:
                    Graveyard(model.Graveyard);
                    break;
                case YardPlace.Door:
                    Door(model.Door);
                    break;
            }

            var hint = model.Place(place.Value).WorkHint;
            if (hint != null)
            {
                Line(YardModels.WorkMark + " " + hint, 12, Palette.Mist);
            }
        }

        // ---- Yerler ----

        private void Well(WellModel well)
        {
            MeltResult(well.Melted);
            foreach (var death in well.PendingDeaths)
            {
                Line(death.Name + " düştü: göm ya da erit.", 14, Palette.Bone, FontStyle.Bold);
                Death(death);
            }

            foreach (var queue in well.Queues)
            {
                Line(queue.Title + " · " + queue.Budget, 14, Palette.Bone, FontStyle.Bold);
                Line(queue.Summary, 13, Palette.Bone);
                if (queue.Remaining != null)
                {
                    Line(queue.Remaining, 13, Palette.Mist);
                }

                var index = queue.Index;
                Incense(queue.Incense, "Incense " + index, () => _actions.UseIncense(index));
                if (queue.Collect != null)
                {
                    Button(queue.Collect, () => _actions.CollectOrdinary(index));
                }
            }

            Line("Derin sefer", 14, Palette.Bone, FontStyle.Bold);
            Line(well.Deep.Summary, 13, Palette.Bone);
            if (well.Deep.Remaining != null)
            {
                Line(well.Deep.Remaining, 13, Palette.Mist);
            }

            Incense(well.Deep.Incense, "Incense deep", null);
            if (well.Deep.Collect != null)
            {
                Button(well.Deep.Collect, _actions.CollectDeep);
            }

            if (well.BossDoor != null)
            {
                BossDoor(well.BossDoor);
                Incense(well.BossIncense, "Incense boss", null);
            }

            if (well.StartForm != null)
            {
                StartForm(well.StartForm);
            }
        }

        /// <summary>Başlatma formu: tür, takım, kat, süre ve bütçe, derinde risk ve onay; başlatılamıyorsa nedeni düz metin.</summary>
        private void StartForm(StartFormModel form)
        {
            Line(form.Title, 15, Palette.Bone, FontStyle.Bold);
            var kinds = Chips("Kinds", 32);
            foreach (var kind in form.Kinds)
            {
                var captured = kind.Id == "deep" ? StartKind.Deep : StartKind.Ordinary;
                Chip(kinds, "Kind " + kind.Id, kind, () => _actions.SelectKind(captured));
            }

            Line(form.Duration, 12, Palette.Mist);
            Line(form.TeamTitle, 13, Palette.Bone, FontStyle.Bold);
            foreach (var hero in form.Team)
            {
                var id = new Guid(hero.Id);
                var button = Chip(_content, "Pick " + hero.Label.Split(' ')[0], hero, () => _navigation.ToggleHero(id));
                button.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
                Ui.Height(button, 28);
            }

            if (form.Layers.Count > 0)
            {
                Line("Kat", 13, Palette.Bone, FontStyle.Bold);
                foreach (var layer in form.Layers)
                {
                    var id = layer.Id;
                    Ui.Height(Chip(_content, "Layer " + id, layer, () => _navigation.SelectLayer(id)), 28);
                }
            }

            Line(form.Budget, 12, Palette.Mist);
            Line(form.BudgetNote, 12, Palette.Sand);
            if (form.Tellings != null)
            {
                Line(form.RiskFact, 13, Palette.Sand, FontStyle.Bold);
                Line(form.Risk, 13, Palette.Bone, FontStyle.Italic);
                var tellings = Chips("Tellings", 32);
                foreach (var telling in form.Tellings)
                {
                    var truth = telling.Id == ErlikBorcu.Client.Net.Contracts.Values.Truth;
                    Chip(tellings, "Tell " + telling.Id, telling, () => _navigation.SelectTelling(truth));
                }
            }

            var command = form.Command;
            var start = Ui.Button("Start expedition", _content, form.Start.Label, form.Start.Enabled, () =>
            {
                if (command != null)
                {
                    _actions.StartExpedition(command);
                }
            }, Palette.Moss);
            Ui.Height(start, 34);
            Reason(form.Start);
        }

        /// <summary>Tütsü: önce not ("yalnızca X dakika tamamlanır"), sonra düğme; kapalıysa gerekçe. Model yoksa hiçbir şey.</summary>
        private void Incense(IncenseModel incense, string name, Action onUse)
        {
            if (incense == null)
            {
                return;
            }

            Line(incense.Note, 12, Palette.Gold);
            var button = Ui.Button(name, _content, incense.Use.Label, incense.Use.Enabled && onUse != null, () => onUse?.Invoke(), Palette.Leather);
            Ui.Height(button, 30);
            Reason(incense.Use);
        }

        // ---- Boss (F3-08) ----

        /// <summary>Kuyu'daki boss satırı: kapı, "savaşa dön" ya da temizlenen kat; altta yeniden okunabilir yüzleşmeler.</summary>
        private void BossDoor(BossDoorModel door)
        {
            if (door.Text != null)
            {
                Line("Boss", 14, Palette.Bone, FontStyle.Bold);
                Line(door.Text, 13, Palette.Bone);
            }

            if (door.Open != null)
            {
                Button(door.Open, _actions.OpenBoss, Palette.Rust, "Boss door");
            }

            var n = 0;
            foreach (var link in door.Confrontations)
            {
                var session = link.Session;
                var button = Ui.Button("Confrontation read " + n++, _content, "Yeniden oku · " + link.Label, true, () => _navigation.ReadConfrontation(session),
                    Palette.Soot, 12);
                button.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
                Ui.Height(button, 26);
            }
        }

        /// <summary>Boss akışı: kapı, yüzleşme, savaş ya da sonuç. Satışa dair hiçbir yüzey yok; tütsü kapalı satırı (eldeyse).</summary>
        private void Boss(BossModel boss)
        {
            Line(boss.Title, 15, Palette.Gold, FontStyle.Bold);
            if (boss.Gate != null)
            {
                BossGate(boss.Gate);
            }

            if (boss.Confrontation != null)
            {
                Confrontation(boss.Confrontation);
            }

            if (boss.Battle != null)
            {
                Battle(boss.Battle);
            }

            if (boss.Result != null)
            {
                BossResult(boss.Result);
            }

            Incense(boss.Incense, "Incense boss", null);
            if (boss.Result == null)
            {
                Button(boss.Close, _navigation.CloseBoss, Palette.Dusk, "Boss close");
            }
        }

        private void BossGate(BossGateModel gate)
        {
            Line(gate.Text, 13, Palette.Bone);
            Line(gate.TeamTitle, 13, Palette.Bone, FontStyle.Bold);
            foreach (var hero in gate.Team)
            {
                var id = new Guid(hero.Id);
                var button = Chip(_content, "Boss hero " + hero.Label.Split(' ')[0], hero, () => _navigation.ToggleBossHero(id));
                button.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
                Ui.Height(button, 28);
            }

            var start = Ui.Button("Boss start", _content, gate.Start.Label, gate.Start.Enabled, _actions.StartBoss, Palette.Rust);
            Ui.Height(start, 34);
            Reason(gate.Start);
        }

        /// <summary>Yüzleşme: koyu bir sayfada satırlar (konuşanın adı kalın); PC'de "Devam" satır satır açar.</summary>
        private void Confrontation(ConfrontationModel confrontation)
        {
            var sheet = Column(_content, "Confrontation", Palette.Night, 0, false);
            Say(sheet, confrontation.Title, 14, Palette.Gold, FontStyle.Bold);
            Say(sheet, confrontation.Meta, 11, Palette.Mist);
            foreach (var line in confrontation.Lines)
            {
                Say(sheet, line.Display, 13, line.Speaker != null ? Palette.Bone : Palette.Silver, line.Speaker != null ? FontStyle.Normal : FontStyle.Italic);
            }

            if (confrontation.Next != null)
            {
                Button(confrontation.Next, _navigation.NextConfrontationLine, Palette.Steel, "Confrontation next");
            }

            if (confrontation.Fight != null)
            {
                Button(confrontation.Fight, _actions.Fight, Palette.Rust, "Confrontation fight");
            }

            if (confrontation.Toggle != null)
            {
                Button(confrontation.Toggle, _navigation.ToggleReading, Palette.Steel, "Confrontation toggle");
            }
        }

        /// <summary>Savaş: boss'un canı (çubuk), takım, sıra, son olaylar; elle savaşta eylem düğmeleri, otomatikte yalnızca izleme.</summary>
        private void Battle(BattleModel battle)
        {
            Line(battle.Mode + " · " + battle.Round, 12, Palette.Mist);
            Line(battle.Boss, 14, Palette.Bone, FontStyle.Bold);
            HpBar(battle.BossHp, battle.BossMaxHp);
            foreach (var hero in battle.Heroes)
            {
                Line(hero.Line, 12, hero.Down ? Palette.Dusk : hero.Current ? Palette.Gold : Palette.Bone, hero.Current ? FontStyle.Bold : FontStyle.Normal);
            }

            Line(battle.Turn, 13, Palette.Sand, FontStyle.Bold);
            if (battle.Actions.Count > 0)
            {
                // Üçerli sıralar: Kam'ın şifası her hedef için ayrı düğmedir, dar ekranda taşmasın.
                RectTransform row = null;
                for (var i = 0; i < battle.Actions.Count; i++)
                {
                    row = i % 3 == 0 ? Chips("Battle actions", 32) : row;
                    var captured = battle.Actions[i];
                    Ui.Button("Battle " + captured.Name, row, captured.Button.Label, captured.Button.Enabled, () => _actions.BossAct(captured), Palette.Deep, 12);
                }

                foreach (var action in battle.Actions)
                {
                    Reason(action.Button);
                }
            }

            var log = Column(_content, "Battle log", Palette.Slate, 0, false);
            foreach (var line in battle.Events)
            {
                Say(log, line, 11, Palette.Silver);
            }

            if (battle.Resubmit != null)
            {
                Button(battle.Resubmit, _actions.ResubmitBoss, Palette.Moss, "Boss resubmit");
            }

            Line(battle.Note, 11, Palette.Mist, FontStyle.Italic);
        }

        /// <summary>Canın çubuğu: dolgu genişliği canın oranı (gösterim).</summary>
        private void HpBar(long hp, long max)
        {
            var bar = Ui.Box("Boss hp", _content, Palette.Soot);
            Ui.Height(bar, 10);
            var fill = Ui.Box("Boss hp fill", bar, Palette.Rust);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(max > 0 ? Mathf.Clamp01((float)hp / max) : 0, 1);
            fill.offsetMin = Vector2.zero;
            fill.offsetMax = Vector2.zero;
        }

        private void BossResult(BossResultModel result)
        {
            Line(result.Title, 16, Palette.Gold, FontStyle.Bold);
            if (result.Crow != null)
            {
                Line(result.Crow, result.CrowLow ? 11 : 13, result.CrowLow ? Palette.Mist : Palette.Bone, FontStyle.Italic);
            }

            Line(result.Text, 13, Palette.Bone);
            Line(result.Embers, 14, Palette.Gold, FontStyle.Bold);
            foreach (var card in result.Items)
            {
                Card(_content, card, null);
            }

            Line(result.FloorCleared, 13, Palette.Sand, FontStyle.Bold);
            foreach (var line in result.Returned)
            {
                Line(line, 12, Palette.Bone);
            }

            if (result.Retry != null)
            {
                Button(result.Retry, _actions.RetryBoss, Palette.Rust, "Boss retry");
            }

            Button(result.Done, _navigation.CloseBoss, Palette.Dusk, "Boss done");
        }

        // ---- Dönüş raporu ----

        private void Report(ReportModel report)
        {
            Line(report.Title, 15, Palette.Bone, FontStyle.Bold);
            if (report.Crow != null)
            {
                Line(report.Crow, report.CrowLow ? 11 : 13, report.CrowLow ? Palette.Mist : Palette.Bone, FontStyle.Italic);
            }

            Line(report.Outcome, 14, Palette.Bone);
            Line(report.Embers, 14, Palette.Gold, FontStyle.Bold);
            Line("Ganimet", 13, Palette.Bone, FontStyle.Bold);
            Line(report.LootEmpty, 12, Palette.Mist);
            foreach (var card in report.Loot)
            {
                Card(_content, card, null);
            }

            Line("Yaralılar", 13, Palette.Bone, FontStyle.Bold);
            foreach (var wounded in report.Wounded)
            {
                Line(wounded, 12, Palette.Bone);
            }

            if (report.DeathNote != null)
            {
                Line(report.DeathNote, 13, Palette.Sand, FontStyle.Bold);
            }

            if (report.Death != null)
            {
                Death(report.Death);
            }

            MeltResult(report.Melted);

            var close = Ui.Button("Report close", _content, report.Close.Label, true, () => _actions.CloseReport(report), Palette.Dusk);
            Ui.Height(close, 32);
        }

        // ---- Örs (F3-06) ----

        /// <summary>
        /// Black Anvil: elde kor, seçili eşyanın kartı ve Erit/Döv; onay ya da sonuç açıksa onlar. Altta envanter listesi. Sonuçta Crow
        /// satırı; eritmede örs bir an parlar (kutu, hub canlandırır).
        /// </summary>
        private void Anvil(AnvilModel anvil)
        {
            Line(anvil.Embers, 13, Palette.Gold, FontStyle.Bold);
            MeltResult(anvil.MeltResult);
            if (anvil.Selected is Guid item)
            {
                if (anvil.RerollResult == null)
                {
                    // Sonuçta eşya "Önce" ve "Sonra" kartlarında durur; üstteki kart tekrar olurdu.
                    Card(_content, anvil.Card, null);
                    Line(anvil.Worn, 12, Palette.Mist);
                }

                if (anvil.RerollResult != null)
                {
                    RerollResult(anvil.RerollResult, item);
                }
                else if (anvil.Confirm != null)
                {
                    var step = anvil.Confirm.Step;
                    Confirm(anvil.Confirm, step == AnvilStep.HeirloomWarning ? (Action)_navigation.PassHeirloomWarning
                        : step == AnvilStep.RerollConfirm ? () => _actions.Reroll(item) : () => _actions.Melt(item));
                }
                else
                {
                    Line(anvil.RerollNote, 12, Palette.Mist);
                    var heirloom = anvil.Heirloom;
                    Row("Anvil melt", anvil.Melt, () => _navigation.AskMelt(heirloom), "Anvil reroll", anvil.Reroll, _navigation.AskReroll);
                    if (anvil.Unequip != null)
                    {
                        Button(anvil.Unequip, () => _actions.Unequip(item), Palette.Steel, "Anvil unequip");
                    }
                }
            }

            Line("Envanter", 13, Palette.Bone, FontStyle.Bold);
            Line(anvil.Empty, 12, Palette.Mist);
            Line(anvil.Hint, 12, Palette.Mist);
            foreach (var row in anvil.Items)
            {
                var id = row.Id;
                var button = Ui.Button("Item " + id, _content, (row.Selected ? "• " : "") + row.Label, true, () => _navigation.SelectAnvilItem(id),
                    row.Selected ? Palette.Moss : Palette.Steel, 12);
                button.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
                Ui.Height(button, 28);
            }
        }

        /// <summary>Onay kutusu (eşya, Heirloom, reroll, ölüm kararında kahraman). Sert onayda kutu pas rengi, başlık kalın.</summary>
        private void Confirm(ConfirmModel confirm, Action onYes)
        {
            var box = Stack("Confirm", confirm.Hard ? Palette.Rust : Palette.Steel);
            Ui.Text("Title", box, confirm.Title, 14, Palette.Bone, TextAnchor.UpperLeft, FontStyle.Bold);
            foreach (var line in confirm.Lines)
            {
                Ui.Text("Line", box, line, 12, confirm.Hard ? Palette.Bone : Palette.Silver);
            }

            Row("Confirm yes", confirm.Yes, onYes, "Confirm no", confirm.No, _navigation.CancelAnvil, confirm.Hard ? Palette.Leather : Palette.Deep);
        }

        /// <summary>Reroll sonucu: önce ve sonra yan yana, bedel, Crow satırı; "Bir daha döv" tek dokunuşla yeni istek.</summary>
        private void RerollResult(RerollResultModel result, Guid item)
        {
            Line(result.Title, 14, Palette.Bone, FontStyle.Bold);
            var pair = Ui.Rect("Before After", _content);
            var layout = pair.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 6;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
            pair.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            if (result.Before != null)
            {
                Card(pair, result.Before, "Önce");
            }

            Card(pair, result.After, "Sonra");
            Line(result.Spent, 12, Palette.Gold);
            if (result.Crow != null)
            {
                Line(result.Crow, result.CrowLow ? 11 : 13, result.CrowLow ? Palette.Mist : Palette.Bone, FontStyle.Italic);
            }

            Row("Reroll again", result.Again, () => _actions.Reroll(item), "Anvil done", result.Done, _navigation.ClearAnvilResult);
        }

        /// <summary>Eritmenin sonucu: örs bir an parlar (kutu), kor, "sayfa yazıldı" işareti ve Crow satırı.</summary>
        private void MeltResult(MeltResultModel result)
        {
            if (result == null)
            {
                return;
            }

            var glow = Ui.Box("Anvil Glow", _content, AnvilGlow);
            Ui.Height(glow, 30);
            var text = Ui.Text("Text", glow, result.Glow, 13, Palette.Bone, TextAnchor.MiddleCenter, FontStyle.Italic);
            Ui.Fill((RectTransform)text.transform);
            Glow = glow.GetComponent<Image>();
            GlowId = result.Id;
            Line(result.Text, 13, Palette.Bone);
            Line(result.Embers, 14, Palette.Gold, FontStyle.Bold);
            Line(result.Page, 12, Palette.Sand);
            if (result.Crow != null)
            {
                Line(result.Crow, result.CrowLow ? 11 : 13, result.CrowLow ? Palette.Mist : Palette.Bone, FontStyle.Italic);
            }

            if (result.Ledger != null && result.PageNumber is int page)
            {
                Button(result.Ledger, () => _navigation.OpenLedgerPage(page), Palette.Leather, "Anvil ledger");
            }

            Button(result.Done, _navigation.ClearAnvilResult, Palette.Dusk, "Anvil done");
        }

        // ---- Defter (F3-07) ----

        /// <summary>Paid sütununun kaydırılan alanının yüksekliği (yatayda sütun boyu, dikeyde sayfaların üstünde).</summary>
        internal const float PaidHeightLandscape = 230;
        internal const float PaidHeightPortrait = 150;

        /// <summary>
        /// Ledger of Debt: Crow'un Paid sütunu (kaydırmalı, her satırda tik) ve sayfalar (liste + açık sayfa). Yatayda yan yana,
        /// dikeyde Paid üstte. Yalnızca Paid vardır; öteki sütun için yer, sekme ya da başlık ayrılmaz.
        /// </summary>
        private void Ledger(LedgerModel ledger)
        {
            var body = Ui.Rect("Ledger", _content);
            HorizontalOrVerticalLayoutGroup group = Landscape
                ? (HorizontalOrVerticalLayoutGroup)body.gameObject.AddComponent<HorizontalLayoutGroup>()
                : body.gameObject.AddComponent<VerticalLayoutGroup>();
            group.spacing = 8;
            group.childControlWidth = true;
            group.childControlHeight = true;
            group.childForceExpandWidth = true;
            group.childForceExpandHeight = false;
            body.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Yatayda iki sütun genişliği eşit paylaşır (metnin uzunluğu sütunu genişletmez).
            var paid = Column(body, "Ledger Paid", Palette.Slate, 1, Landscape);
            Say(paid, ledger.PaidTitle, 14, Palette.Gold, FontStyle.Bold);
            Say(paid, ledger.PaidNote, 11, Palette.Mist, FontStyle.Italic);
            var list = Ui.ScrollList("Paid List", paid, out _);
            Ui.Height((RectTransform)list.parent.parent, Landscape ? PaidHeightLandscape : PaidHeightPortrait);
            Say(list, ledger.PaidEmpty, 11, Palette.Mist);
            foreach (var row in ledger.Paid)
            {
                if (row.Page is int page)
                {
                    // Sayfa yazan satıra dokununca o sayfa açılır.
                    var button = Ui.Button("Paid " + row.Number, list, row.Text, true, () => _navigation.SelectLedgerPage(page), Palette.Steel, 12);
                    var label = button.GetComponentInChildren<Text>();
                    label.alignment = TextAnchor.MiddleLeft;
                    Ui.Height(button, 24);
                }
                else
                {
                    Ui.Text("Paid " + row.Number, list, row.Text, 12, Palette.Bone);
                }

                Say(list, row.Meta, 10, Palette.Mist);
            }

            var pages = Column(body, "Ledger Pages", Palette.Soot, 1, Landscape);
            Say(pages, ledger.PagesTitle, 14, Palette.Bone, FontStyle.Bold);
            Say(pages, ledger.PagesEmpty, 11, Palette.Mist);
            foreach (var line in ledger.Pages)
            {
                var number = line.Number;
                var button = Ui.Button("Page " + number, pages, (line.Selected ? "• " : "") + line.Label, true,
                    () => _navigation.SelectLedgerPage(number), line.Selected ? Palette.Leather : Palette.Steel, 12);
                button.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
                Ui.Height(button, 26);
            }

            if (ledger.Open != null)
            {
                var sheet = Column(pages, "Ledger Sheet", Palette.Bone, 0, false);
                Say(sheet, ledger.Open.Title, 13, Palette.Soot, FontStyle.Bold);
                Say(sheet, ledger.Open.Kind, 11, Palette.Rust);
                Say(sheet, ledger.Open.Name, 11, Palette.Rust, FontStyle.Italic);
                Say(sheet, ledger.Open.Text, 12, Palette.Night);
                Say(sheet, ledger.Open.Meta, 10, Palette.Rust);
            }
        }

        /// <summary>
        /// Defterin bir sütunu: renkli kutu, dikey yerleşim; yatayda genişlik payı <paramref name="flexible"/>. <paramref name="share"/>:
        /// genişlik yalnızca paydan gelir (tercih edilen genişlik 0), uzun metin sütunu genişletip yanındakini daraltmaz.
        /// </summary>
        private static RectTransform Column(Transform parent, string name, Color color, float flexible, bool share)
        {
            var box = Ui.Box(name, parent, color);
            var layout = box.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(8, 8, 6, 8);
            layout.spacing = 3;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var element = Ui.Ensure<LayoutElement>(box.gameObject);
            element.flexibleWidth = flexible;
            element.minWidth = 0;
            if (share)
            {
                element.preferredWidth = 0;
            }

            return box;
        }

        /// <summary>Sütuna bir satır yazar; metin boşsa hiçbir şey eklemez (null döner).</summary>
        private static Text Say(Transform parent, string text, int size, Color color, FontStyle style = FontStyle.Normal) =>
            string.IsNullOrEmpty(text) ? null : Ui.Text("Line", parent, text, size, color, TextAnchor.UpperLeft, style);

        /// <summary>Örsün kızıllığı (girişteki ışıkla aynı renk).</summary>
        internal static readonly Color AnvilGlow = new Color(0.78f, 0.22f, 0.16f, 0.95f);

        /// <summary>Ölüm kararı: Göm hemen gider; Erit önce sert onayı açar (örsün onay kutusu), onaylanınca karar gider.</summary>
        private void Death(DeathModel death)
        {
            var hero = death.Hero;
            if (death.Confirm != null)
            {
                // Onay açıkken Göm/Erit yerine onay durur: örsteki gibi tek karar görünür.
                Confirm(death.Confirm, () => _actions.DecideDeath(hero, false));
                return;
            }

            Row("Bury " + death.Name, death.Bury, () => _actions.DecideDeath(hero, true), "Melt " + death.Name, death.Melt, () => _navigation.AskHeroMelt(hero));
        }

        /// <summary>Eşya kartı (dönüş raporu ve örs): ad, nadirlik, affix'ler ve iz; başlık varsa üstte.</summary>
        private static RectTransform Card(Transform parent, ItemCard card, string caption)
        {
            var box = Ui.Box("Card", parent, Palette.Steel);
            var layout = box.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(8, 8, 4, 4);
            layout.spacing = 2;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            box.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            if (caption != null)
            {
                Ui.Text("Caption", box, caption, 11, Palette.Sand, TextAnchor.UpperLeft, FontStyle.Bold);
            }

            Ui.Text("Name", box, card.Name, 13, Palette.Bone, TextAnchor.UpperLeft, FontStyle.Bold);
            Ui.Text("Rarity", box, card.Rarity, 11, Palette.Silver);
            if (!string.IsNullOrEmpty(card.Detail))
            {
                Ui.Text("Detail", box, card.Detail, 11, Palette.Mist);
            }

            return box;
        }

        /// <summary>İçeriğine göre uzayan dikey kutu (onay kutusu).</summary>
        private RectTransform Stack(string name, Color color)
        {
            var box = Ui.Box(name, _content, color);
            var layout = box.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(8, 8, 6, 6);
            layout.spacing = 3;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            box.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return box;
        }

        /// <summary>Defter ve Kuşam'daki son dönüşler: her biri raporu yeniden açar.</summary>
        private void Reports(System.Collections.Generic.IReadOnlyList<ReportLink> links)
        {
            if (links == null || links.Count == 0)
            {
                return;
            }

            Line("Son dönüşler", 13, Palette.Bone, FontStyle.Bold);
            foreach (var link in links)
            {
                var id = link.Id;
                var button = Ui.Button("Report " + id, _content, link.Label, true, () => _navigation.OpenReport(id), Palette.Steel, 12);
                button.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
                Ui.Height(button, 28);
            }
        }

        private void Lodge(LodgeModel lodge)
        {
            Line(lodge.Header, 14, Palette.Bone, FontStyle.Bold);
            foreach (var row in lodge.Roster)
            {
                var id = row.Id;
                var button = Ui.Button("Hero " + row.Name, _content, row.Line, true, () => _navigation.SelectHero(id),
                    row.Selected ? Palette.Moss : Palette.Steel);
                button.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
                Ui.Height(button, 30);
            }

            if (lodge.Selected != null)
            {
                Line(lodge.Selected.Hero + " · kuşam", 14, Palette.Bone, FontStyle.Bold);
                foreach (var slot in lodge.Selected.Slots)
                {
                    Line(slot.Line, 13, Palette.Bone);
                }
            }
            else if (lodge.Roster.Count > 0)
            {
                Line("Kuşamını görmek için bir kahraman seç.", 12, Palette.Mist);
            }
        }

        private void Mirror(MirrorModel mirror)
        {
            var face = _mirrorFace(mirror.Tier);
            if (face != null)
            {
                face.SetParent(_content, false);
                face.gameObject.SetActive(true);
                Ui.Height(face, 180);
            }

            Line(mirror.Caption, 14, Palette.Bone, FontStyle.Italic);
        }

        private void Graveyard(GraveyardModel graveyard)
        {
            if (graveyard.Stones.Count == 0)
            {
                Line(graveyard.Empty, 14, Palette.Mist);
                return;
            }

            foreach (var stone in graveyard.Stones)
            {
                Line(stone.Name, 14, Palette.Bone, FontStyle.Bold);
                Line(stone.Detail, 12, Palette.Mist);
            }
        }

        private void Door(DoorModel door)
        {
            if (door.Header != null)
            {
                Line(door.Header, 13, Palette.Mist);
            }

            if (door.Waiting.Count == 0)
            {
                Line(door.Empty, 14, Palette.Mist);
            }

            foreach (var row in door.Waiting)
            {
                var id = row.Id;
                Line(row.Name, 15, Palette.Bone, FontStyle.Bold);
                Line(row.Detail, 12, Palette.Mist);
                if (!string.IsNullOrEmpty(row.Story))
                {
                    Line(row.Story, 13, Palette.Bone, FontStyle.Italic);
                }

                Button(row.Accept, () => _actions.AcceptDoor(id));
                Row(row.Replace, () => _navigation.BeginReplace(id), row.Decline, () => _actions.DeclineDoor(id));
                if (row.Candidates.Count > 0)
                {
                    Line("Kimin yerine?", 13, Palette.Bone);
                    foreach (var candidate in row.Candidates)
                    {
                        var hero = candidate.Hero;
                        Button(candidate.Button, () => _actions.ReplaceWithDoor(id, hero), Palette.Steel);
                    }

                    Button(new ButtonModel("Vazgeç", true), _navigation.CancelReplace, Palette.Slate);
                }
            }

            if (door.Later != null)
            {
                Line(door.Later, 12, Palette.Mist);
            }
        }

        // ---- Parçalar ----

        /// <summary>Yan yana seçimler için satır.</summary>
        private RectTransform Chips(string name, float height)
        {
            var row = Ui.Rect(name, _content);
            Ui.Height(row, height);
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 6;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
            return row;
        }

        /// <summary>Seçim düğmesi: seçiliyse yeşil, seçilemiyorsa kapalı (neden etiketin içinde).</summary>
        private static Button Chip(Transform parent, string name, ChoiceModel choice, Action onClick) =>
            Ui.Button(name, parent, (choice.Selected ? "• " : "") + choice.Label, choice.Enabled, () => onClick(), choice.Selected ? Palette.Moss : Palette.Steel, 12);

        private void Line(string text, int size, Color color, FontStyle style = FontStyle.Normal)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            Ui.Text("Line", _content, text, size, color, TextAnchor.UpperLeft, style);
        }

        private void Button(ButtonModel model, Action onClick, Color? color = null, string name = null)
        {
            var button = Ui.Button(name ?? model.Label, _content, model.Label, model.Enabled, () => onClick(), color ?? Palette.Deep);
            Ui.Height(button, 32);
            Reason(model);
        }

        /// <summary>İki düğme yan yana (göm/erit, değiştir/geri çevir).</summary>
        private void Row(ButtonModel left, Action onLeft, ButtonModel right, Action onRight) => Row(left.Label, left, onLeft, right.Label, right, onRight);

        /// <summary>İki düğme yan yana, adlarıyla (testler düğmeyi adıyla bulur).</summary>
        private void Row(string leftName, ButtonModel left, Action onLeft, string rightName, ButtonModel right, Action onRight, Color? leftColor = null)
        {
            var row = Ui.Rect("Row", _content);
            Ui.Height(row, 32);
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 6;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
            Ui.Button(leftName, row, left.Label, left.Enabled, () => onLeft(), leftColor ?? Palette.Deep);
            Ui.Button(rightName, row, right.Label, right.Enabled, () => onRight(), Palette.Dusk);
            Reason(left);
            if (right.Reason != left.Reason)
            {
                Reason(right);
            }
        }

        /// <summary>Kapalı düğmenin nedeni; eylem kapısının nedeni panelin başında bir kez yazılır, burada tekrarlanmaz.</summary>
        private void Reason(ButtonModel model)
        {
            if (!model.Enabled && model.Reason != null && model.Reason != _model.Actions.Reason)
            {
                Line(model.Reason, 11, Palette.Sand);
            }
        }
    }
}
