using System;
using ErlikBorcu.Client.Screens;
using UnityEngine;
using UnityEngine.UI;

namespace ErlikBorcu.Client.Yard
{
    /// <summary>Hub'ın eylemleri: ekran yalnızca hangi düğmeye basıldığını söyler; istek istemci katmanından gider.</summary>
    internal interface IYardActions
    {
        void StartOrdinary(QueueModel queue);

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
                    break;
                case YardPlace.Anvil:
                    Line(model.Anvil.Text, 14, Palette.Mist);
                    break;
                case YardPlace.Ledger:
                    Line(model.Ledger.Text, 14, Palette.Mist);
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

                if (queue.Start != null)
                {
                    var captured = queue;
                    Button(queue.Start, () => _actions.StartOrdinary(captured));
                }

                if (queue.Collect != null)
                {
                    var index = queue.Index;
                    Button(queue.Collect, () => _actions.CollectOrdinary(index));
                }
            }

            Line("Derin sefer", 14, Palette.Bone, FontStyle.Bold);
            Line(well.Deep.Summary, 13, Palette.Bone);
            if (well.Deep.Remaining != null)
            {
                Line(well.Deep.Remaining, 13, Palette.Mist);
            }

            if (well.Deep.Collect != null)
            {
                Button(well.Deep.Collect, _actions.CollectDeep);
            }

            if (!well.Deep.HasExpedition && well.Deep.StartNote != null)
            {
                Line(well.Deep.StartNote, 12, Palette.Mist);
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
