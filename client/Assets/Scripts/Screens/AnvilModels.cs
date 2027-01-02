using System;
using System.Collections.Generic;
using System.Linq;
using ErlikBorcu.Client.Net.Contracts;

namespace ErlikBorcu.Client.Screens
{
    /// <summary>Örs ekranında bekleyen onay adımı.</summary>
    public enum AnvilStep
    {
        None = 0,
        MeltConfirm = 1,

        /// <summary>Heirloom: önce uyarı, sonra ayrı bir son onay.</summary>
        HeirloomWarning = 2,
        HeirloomConfirm = 3,
        RerollConfirm = 4,
    }

    /// <summary>Son reroll'un gösterimi: eski ve yeni hal yan yana, Crow'un satırı. Sayaç yok.</summary>
    public sealed class RerollShown
    {
        public Guid Item { get; set; }

        public ItemView Before { get; set; }

        public ItemView After { get; set; }

        public long Spent { get; set; }

        public CrowLine Crow { get; set; }
    }

    /// <summary>Son eritmenin gösterimi (eşya ya da ölüm kararında kahraman): örs bir an parlar.</summary>
    public sealed class MeltShown
    {
        /// <summary>Gösterimin kimliği (her eritme yeni): parlama her eritmede bir kez başlar.</summary>
        public Guid Id { get; set; } = Guid.NewGuid();

        public string Name { get; set; }

        /// <summary>Kahraman eritildi (ölüm kararı, kor yok).</summary>
        public bool Hero { get; set; }

        public long Embers { get; set; }

        /// <summary>Sunucunun döndüğü "sayfa yazıldı" (Ledger sayfasının numarası); yoksa null.</summary>
        public int? Page { get; set; }

        public CrowLine Crow { get; set; }
    }

    /// <summary>
    /// Örs ekranının gezinme durumu (F3-06): seçili eşya, bekleyen onay, ölüm kararında eritme onayı bekleyen kahraman ve son
    /// sonuç. Düzen değişince aynı kalır. Kural yok; sunucu her eylemi denetler.
    /// </summary>
    public sealed class AnvilSession
    {
        public Guid? Item { get; internal set; }

        public AnvilStep Step { get; internal set; }

        /// <summary>Ölüm kararında "Erit"e basılmış, onayı bekleyen kahraman.</summary>
        public Guid? Hero { get; internal set; }

        public RerollShown Reroll { get; internal set; }

        public MeltShown Melt { get; internal set; }
    }

    /// <summary>Envanter listesinin satırı.</summary>
    public sealed class AnvilItemRow
    {
        public Guid Id { get; set; }

        public string Label { get; set; }

        public bool Selected { get; set; }
    }

    /// <summary>Onay kutusu: başlık, satırlar, evet/vazgeç. <see cref="Hard"/>: geri alınamayan sert onay (Heirloom, kahraman).</summary>
    public sealed class ConfirmModel
    {
        public AnvilStep Step { get; set; }

        public string Title { get; set; }

        public IReadOnlyList<string> Lines { get; set; }

        public bool Hard { get; set; }

        public ButtonModel Yes { get; set; }

        public ButtonModel No { get; set; }
    }

    public sealed class RerollResultModel
    {
        public string Title { get; set; }

        public ItemCard Before { get; set; }

        public ItemCard After { get; set; }

        public string Spent { get; set; }

        public string Crow { get; set; }

        public bool CrowLow { get; set; }

        /// <summary>Art arda reroll: tek dokunuş, her seferinde yeni istek.</summary>
        public ButtonModel Again { get; set; }

        public ButtonModel Done { get; set; }
    }

    public sealed class MeltResultModel
    {
        public Guid Id { get; set; }

        /// <summary>"Örs bir an parlar."</summary>
        public string Glow { get; set; }

        public string Text { get; set; }

        public string Embers { get; set; }

        /// <summary>Ledger'a sayfa yazıldıysa küçük işaret; yoksa null.</summary>
        public string Page { get; set; }

        /// <summary>Yazılan sayfanın numarası ve deftere geçiş düğmesi (F3-07); sayfa yazılmadıysa null.</summary>
        public int? PageNumber { get; set; }

        public ButtonModel Ledger { get; set; }

        public string Crow { get; set; }

        public bool CrowLow { get; set; }

        public ButtonModel Done { get; set; }
    }

    /// <summary>Black Anvil (Örs sekmesi ve avludaki yer): envanter, seçili eşyanın kartı, Erit/Döv, onaylar ve sonuç.</summary>
    public sealed class AnvilModel
    {
        public string Embers { get; set; }

        public IReadOnlyList<AnvilItemRow> Items { get; set; }

        public string Empty { get; set; }

        /// <summary>Seçili eşya; seçim yoksa null (<see cref="Hint"/>).</summary>
        public Guid? Selected { get; set; }

        public string Hint { get; set; }

        public ItemCard Card { get; set; }

        /// <summary>Heirloom: Erit önce uyarıyı, sonra ayrı son onayı açar.</summary>
        public bool Heirloom { get; set; }

        /// <summary>Kuşanılmışsa kimde olduğu; değilse null.</summary>
        public string Worn { get; set; }

        public ButtonModel Melt { get; set; }

        /// <summary>Kuşanılmış eşyada eritmeden önceki adım: kuşamdan çıkar; kuşanılmamışsa null.</summary>
        public ButtonModel Unequip { get; set; }

        public ButtonModel Reroll { get; set; }

        /// <summary>Reroll'un neyi değiştireceği ve bedeli (düğmenin önünde).</summary>
        public string RerollNote { get; set; }

        public ConfirmModel Confirm { get; set; }

        public RerollResultModel RerollResult { get; set; }

        public MeltResultModel MeltResult { get; set; }
    }

    /// <summary>
    /// Örs ekranının modeli (F3-06). Fiyatlar sunucudan (<see cref="ItemView.MeltEmbers"/>, <see cref="ItemView.RerollCost"/>),
    /// reroll'un sonucu sunucu seed'inden; burada kural hesaplanmaz. Kapalı düğmenin nedeni önceden söylemek içindir. Reroll
    /// sayacı ve Karalık hiçbir metinde yok: model ikisini de görmez.
    /// </summary>
    public static class AnvilScreens
    {
        public const string NoItems = "Envanterde eşya yok: seferden dönen ganimet burada görünür.";
        public const string PickHint = "Örse koymak için bir eşya seç.";
        public const string WornClosed = "Kuşanılmış eşya eritilmez: önce kuşamdan çıkar.";
        public const string NothingToReroll = "Bu eşyada dövülecek affix yok.";
        public const string Glow = "Örs bir an parlar.";

        /// <summary>Eritme Ledger'a sayfa yazdı (sunucunun döndüğü bilgi): küçük işaret ve deftere geçiş.</summary>
        public const string PageWritten = "• Ledger'a bir sayfa yazıldı.";

        public const string ToLedger = "Deftere geç";

        public static AnvilModel Build(SyncResponse state, YardInput input, ActionGate gate, AnvilSession session)
        {
            var content = input.Content ?? YardContent.Empty;
            var inventory = state?.Inventory ?? new List<ItemView>();
            var selected = session.Item is Guid id ? inventory.FirstOrDefault(i => i.Id == id) : null;
            var embers = state?.Generation?.Embers ?? 0;
            var model = new AnvilModel
            {
                Embers = "Elde kor: " + YardModels.Group(embers),
                Items = inventory.Select(i => new AnvilItemRow { Id = i.Id, Label = Row(state, content, i), Selected = selected != null && i.Id == selected.Id })
                    .ToList(),
                Empty = inventory.Count == 0 ? NoItems : null,
                MeltResult = session.Melt != null && !session.Melt.Hero ? MeltResult(session.Melt) : null,
            };
            if (selected == null)
            {
                model.Hint = inventory.Count > 0 && model.MeltResult == null ? PickHint : null;
                return model;
            }

            var name = ExpeditionScreens.Card(content, selected).Name;
            var busy = WearerBusy(state, selected, out var wearer);
            model.Selected = selected.Id;
            model.Card = ExpeditionScreens.Card(content, selected);
            model.Heirloom = selected.Heirloom;
            model.Worn = wearer != null ? wearer + " kuşanmış" + (busy != null ? " · " + busy : "") + "." : null;
            model.Melt = ButtonModel.Gated("Erit · +" + YardModels.Group(selected.MeltEmbers) + " kor", gate, selected.EquippedHero == null, WornClosed);
            if (wearer != null)
            {
                model.Unequip = ButtonModel.Gated("Önce kuşamdan çıkar (" + wearer + ")", gate, busy == null, wearer + " " + busy + ": kuşamı değişmez.");
            }

            model.Reroll = RerollButton(selected, embers, gate, busy, wearer, "Döv");
            model.RerollNote = selected.RerollCost is long cost
                ? "Döv: " + Changes(content, selected) + " · bedel " + YardModels.Group(cost) + " kor."
                : null;
            model.Confirm = Confirm(session.Step, selected, name, embers, gate, busy, wearer, content);
            if (session.Reroll != null && session.Reroll.Item == selected.Id)
            {
                model.RerollResult = RerollResult(session.Reroll, selected, embers, gate, busy, wearer, content);
            }

            return model;
        }

        /// <summary>Listedeki satır: ad, nadirlik, Heirloom ve kimde olduğu.</summary>
        private static string Row(SyncResponse state, YardContent content, ItemView item)
        {
            var card = ExpeditionScreens.Card(content, item);
            var wearer = item.EquippedHero is Guid hero ? YardModels.Names(state, new[] { hero }) : null;
            return card.Name + " · " + card.Rarity + (wearer != null ? " · " + wearer + "'de" : "");
        }

        /// <summary>Kuşanan seferde ya da boss savaşındaysa nedeni (gösterim; sunucu yine denetler).</summary>
        private static string WearerBusy(SyncResponse state, ItemView item, out string wearer)
        {
            wearer = null;
            if (item.EquippedHero is not Guid hero)
            {
                return null;
            }

            wearer = YardModels.Names(state, new[] { hero });
            return YardModels.Activities(state).TryGetValue(hero, out var activity) ? activity : null;
        }

        /// <summary>Reroll düğmesi: dövülecek affix yoksa, kuşanan seferdeyse ya da kor yetmiyorsa kapalı ve nedeni yazar.</summary>
        private static ButtonModel RerollButton(ItemView item, long embers, ActionGate gate, string busy, string wearer, string verb)
        {
            if (item.RerollCost is not long cost)
            {
                return ButtonModel.Gated(verb, gate, false, NothingToReroll);
            }

            var label = verb + " · " + YardModels.Group(cost) + " kor";
            if (busy != null)
            {
                return ButtonModel.Gated(label, gate, false, wearer + " " + busy + ": kuşamındaki eşya dövülmez.");
            }

            return ButtonModel.Gated(label, gate, embers >= cost,
                "Kor yetmiyor: dövmek " + YardModels.Group(cost) + " kor ister, elde " + YardModels.Group(embers) + ".");
        }

        /// <summary>Reroll'un değiştireceği: bütün affix'ler (kilit yok; Core: <c>BlackAnvil.Reroll</c>).</summary>
        private static string Changes(YardContent content, ItemView item)
        {
            var names = (item.Affixes ?? new List<AffixView>())
                .Select(a => a.Affix != null && content.AffixNames.TryGetValue(a.Affix, out var affix) ? affix : a.Affix ?? "?").ToList();
            return names.Count == 0 ? "affix'ler yeniden dövülür" : "bütün affix'ler yeniden dövülür (" + string.Join(", ", names) + ")";
        }

        private static ConfirmModel Confirm(AnvilStep step, ItemView item, string name, long embers, ActionGate gate, string busy, string wearer,
            YardContent content)
        {
            var melt = YardModels.Group(item.MeltEmbers);
            var no = new ButtonModel("Vazgeç", true);
            switch (step)
            {
                case AnvilStep.MeltConfirm:
                    return new ConfirmModel
                    {
                        Step = step,
                        Title = "Erit: " + name,
                        Lines = Lines("Eşya yok olur; örs +" + melt + " kor verir.", item.Trace != null && !item.Trace.Read ? "İzi henüz okunmadı." : null),
                        Yes = ButtonModel.Gated("Erit · +" + melt + " kor", gate, item.EquippedHero == null, WornClosed),
                        No = no,
                    };
                case AnvilStep.HeirloomWarning:
                    return new ConfirmModel
                    {
                        Step = step,
                        Hard = true,
                        Title = "Heirloom: " + name,
                        Lines = Lines("Bu bir Heirloom: soyun yadigârı, kuşaktan kuşağa geçer.", "Eritilirse geri gelmez."),
                        Yes = ButtonModel.Gated("Yine de eritmek istiyorum", gate, item.EquippedHero == null, WornClosed),
                        No = no,
                    };
                case AnvilStep.HeirloomConfirm:
                    return new ConfirmModel
                    {
                        Step = step,
                        Hard = true,
                        Title = "Son onay",
                        Lines = Lines(name + " örste eritilecek. Bu geri alınamaz."),
                        Yes = ButtonModel.Gated("Heirloom'u erit · +" + melt + " kor", gate, item.EquippedHero == null, WornClosed),
                        No = no,
                    };
                case AnvilStep.RerollConfirm:
                    return new ConfirmModel
                    {
                        Step = step,
                        Title = "Döv: " + name,
                        Lines = Lines("Değişecek: " + Changes(content, item) + ".",
                            item.RerollCost is long cost ? "Bedel: " + YardModels.Group(cost) + " kor · elde " + YardModels.Group(embers) + " kor." : null,
                            "Sonuç örsün kaderinden gelir; uygulamayı kapatıp açmak değiştirmez."),
                        Yes = RerollButton(item, embers, gate, busy, wearer, "Döv"),
                        No = no,
                    };
                default:
                    return null;
            }
        }

        private static RerollResultModel RerollResult(RerollShown shown, ItemView current, long embers, ActionGate gate, string busy, string wearer,
            YardContent content)
        {
            return new RerollResultModel
            {
                Title = "Örs dövdü",
                Before = shown.Before != null ? ExpeditionScreens.Card(content, shown.Before) : null,
                After = ExpeditionScreens.Card(content, shown.After ?? current),
                Spent = "Kor −" + YardModels.Group(shown.Spent),
                Crow = shown.Crow != null ? YardModels.CrowText(shown.Crow.Text) : null,
                CrowLow = shown.Crow != null && shown.Crow.Low,
                Again = RerollButton(current, embers, gate, busy, wearer, "Bir daha döv"),
                Done = new ButtonModel("Tamam", true),
            };
        }

        public static MeltResultModel MeltResult(MeltShown shown) => new MeltResultModel
        {
            Id = shown.Id,
            Glow = Glow,
            Text = shown.Hero ? shown.Name + " örste eritildi." : shown.Name + " eritildi.",
            Embers = shown.Hero ? null : "Kor +" + YardModels.Group(shown.Embers),
            Page = shown.Page != null ? PageWritten : null,
            PageNumber = shown.Page,
            Ledger = shown.Page != null ? new ButtonModel(ToLedger, true) : null,
            Crow = shown.Crow != null ? YardModels.CrowText(shown.Crow.Text) : null,
            CrowLow = shown.Crow != null && shown.Crow.Low,
            Done = new ButtonModel("Tamam", true),
        };

        // ---- Ölüm kararı (F3-05'in Erit düğmesi aynı akıştan) ----

        /// <summary>
        /// Düşen kahraman için göm/erit. "Erit" önce sert onayı açar (eşya eritmeyle aynı onay kutusu), onaylanınca karar gider ve
        /// örs parlar. Kuyu'daki bekleyen kararlar ve dönüş raporu bunu kullanır.
        /// </summary>
        public static DeathModel Death(Guid hero, string name, ActionGate gate, AnvilSession session) => new DeathModel
        {
            Hero = hero,
            Name = name,
            Bury = ButtonModel.Gated("Göm", gate),
            Melt = ButtonModel.Gated("Erit", gate),
            Confirm = session.Hero == hero
                ? new ConfirmModel
                {
                    Hard = true,
                    Title = "Erit: " + name,
                    Lines = Lines(name + " örste eritilir; mezarlıkta taşı olmaz.", "Bu geri alınamaz."),
                    Yes = ButtonModel.Gated("Erit: " + name, gate),
                    No = new ButtonModel("Vazgeç", true),
                }
                : null,
        };

        /// <summary>Kahraman eritildiyse sonucu (Kuyu ve rapor); değilse null.</summary>
        public static MeltResultModel HeroMelted(AnvilSession session) => session.Melt != null && session.Melt.Hero ? MeltResult(session.Melt) : null;

        private static IReadOnlyList<string> Lines(params string[] lines) => lines.Where(l => !string.IsNullOrEmpty(l)).ToList();
    }
}
