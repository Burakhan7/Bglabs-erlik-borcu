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

        void AcceptDoor(Guid doorHero);

        void ReplaceWithDoor(Guid doorHero, Guid hero);

        void DeclineDoor(Guid doorHero);
    }

    /// <summary>Açık yerin panel içeriği: modeldeki metinleri ve düğmeleri sırayla dizer. Hesap yapmaz.</summary>
    internal sealed class YardPanel
    {
        private readonly RectTransform _content;
        private readonly YardNavigation _navigation;
        private readonly IYardActions _actions;
        private readonly Func<MirrorFaceTier?, RectTransform> _mirrorFace;

        private YardModel _model;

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
                case YardPlace.Well:
                    Well(model.Well);
                    break;
                case YardPlace.Lodge:
                    Lodge(model.Lodge);
                    Reports(model.Reports);
                    break;
                case YardPlace.Anvil:
                    Line(model.Anvil.Text, 14, Palette.Mist);
                    break;
                case YardPlace.Ledger:
                    Line(model.Ledger.Text, 14, Palette.Mist);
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
            foreach (var death in well.PendingDeaths)
            {
                Line(death.Name + " düştü: göm ya da erit.", 14, Palette.Bone, FontStyle.Bold);
                Row(death.Bury, () => _actions.DecideDeath(death.Hero, true), death.Melt, () => _actions.DecideDeath(death.Hero, false));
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

            if (well.Boss != null)
            {
                Line(well.Boss, 13, Palette.Bone);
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
                var box = Ui.Box("Card", _content, Palette.Steel);
                var layout = box.gameObject.AddComponent<VerticalLayoutGroup>();
                layout.padding = new RectOffset(8, 8, 4, 4);
                layout.spacing = 2;
                layout.childControlWidth = true;
                layout.childControlHeight = true;
                layout.childForceExpandWidth = true;
                layout.childForceExpandHeight = false;
                box.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                Ui.Text("Name", box, card.Name, 13, Palette.Bone, TextAnchor.UpperLeft, FontStyle.Bold);
                Ui.Text("Rarity", box, card.Rarity, 11, Palette.Silver);
                if (!string.IsNullOrEmpty(card.Detail))
                {
                    Ui.Text("Detail", box, card.Detail, 11, Palette.Mist);
                }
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
                var death = report.Death;
                Row(death.Bury, () => _actions.DecideDeath(death.Hero, true), death.Melt, () => _actions.DecideDeath(death.Hero, false));
            }

            var close = Ui.Button("Report close", _content, report.Close.Label, true, () => _actions.CloseReport(report), Palette.Dusk);
            Ui.Height(close, 32);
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

        private void Button(ButtonModel model, Action onClick, Color? color = null)
        {
            var button = Ui.Button(model.Label, _content, model.Label, model.Enabled, () => onClick(), color ?? Palette.Deep);
            Ui.Height(button, 32);
            Reason(model);
        }

        /// <summary>İki düğme yan yana (göm/erit, değiştir/geri çevir).</summary>
        private void Row(ButtonModel left, Action onLeft, ButtonModel right, Action onRight)
        {
            var row = Ui.Rect("Row", _content);
            Ui.Height(row, 32);
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 6;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
            Ui.Button(left.Label, row, left.Label, left.Enabled, () => onLeft(), Palette.Deep);
            Ui.Button(right.Label, row, right.Label, right.Enabled, () => onRight(), Palette.Dusk);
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
