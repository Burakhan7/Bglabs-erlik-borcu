using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Client.Screens;
using ErlikBorcu.Client.Yard;
using NUnit.Framework;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ErlikBorcu.Client.Tests
{
    /// <summary>
    /// F3-06: örs ekranı sahnede, iki düzende. Sahte sunucu hub'ın örs eylemlerini alır: reroll (onay → eski/yeni yan yana → tek
    /// dokunuşla bir daha), Heirloom'u iki onayla eritme (örs parlar), art arda 25 reroll'da Crow'un alaydan tedirginliğe geçmesi ve
    /// dönüş raporundaki Erit'in aynı onaydan geçmesi. Crow'un satırları gerçek replik motorundan (gömülü içerik).
    /// </summary>
    public class AnvilHubTests
    {
        private YardContent _content;

        private YardContent Content => _content ?? (_content = YardContent.From(CoreSmokeTest.LoadContent()));

        private static YardHub Hub => UnityEngine.Object.FindAnyObjectByType<YardHub>();

        /// <summary>
        /// Sunucu gibi davranan durum. Reroll sayacı yalnızca burada (sunucuda) tutulur; yanıta sayaç değil tonun bandı yazılır.
        /// Sonuç sabit bir döngüdür (seed yok); kural yok, yalnızca yanıtın biçimi.
        /// </summary>
        private sealed class FakeServer
        {
            private readonly Dictionary<Guid, int> _rerolls = new Dictionary<Guid, int>();

            public FakeServer(YardContent content, bool report = false)
            {
                Content = content;
                var input = report ? YardDemo.ReportInput(content, online: true) : YardDemo.Input(content, online: true);
                State = input.State;
                Reports = input.Reports ?? new ReturnReports(null, () => null);
            }

            public YardContent Content { get; }

            public SyncResponse State { get; }

            public ReturnReports Reports { get; }

            public List<YardActionKind> Sent { get; } = new List<YardActionKind>();

            public YardInput Input() => new YardInput
            {
                State = State, HasAccount = true, ServerNow = State.ServerTime, Content = Content, Reports = Reports,
            };

            public bool Apply(YardAction action)
            {
                Sent.Add(action.Kind);
                var item = State.Inventory.FirstOrDefault(i => i.Id == action.Item);
                switch (action.Kind)
                {
                    case YardActionKind.Reroll:
                        var n = _rerolls[item.Id] = (_rerolls.TryGetValue(item.Id, out var count) ? count : 0) + 1;
                        State.Generation.Embers -= item.RerollCost ?? 0;
                        foreach (var affix in item.Affixes)
                        {
                            affix.Value = (affix.Value + 1000000) % 9000000 + 1000000;
                        }

                        action.Anvil = new AnvilView
                        {
                            Action = "reroll", Item = item.Id, EmbersSpent = item.RerollCost ?? 0, Result = Copy(item),
                            CrowTone = n <= 9 ? "mocking" : n <= 20 ? "waning" : "uneasy",
                        };
                        return true;
                    case YardActionKind.Melt:
                        State.Inventory.Remove(item);
                        State.Generation.Embers += item.MeltEmbers;
                        action.Anvil = new AnvilView { Action = "melt", Item = item.Id, EmbersGained = item.MeltEmbers };
                        return true;
                    case YardActionKind.Unequip:
                        item.EquippedHero = null;
                        return true;
                    case YardActionKind.DeathDecision:
                        State.Locks.PendingDeaths.Remove(action.Hero);
                        State.Locks.PendingDeathDecision = State.Locks.PendingDeaths.Count > 0;
                        State.Heroes.RemoveAll(h => h.Id == action.Hero);
                        return true;
                    default:
                        return false;
                }
            }

            private static ItemView Copy(ItemView item) => ErlikJson.Deserialize<ItemView>(ErlikJson.Serialize(item));
        }

        private static IEnumerator Load(YardHub.Layout layout, FakeServer server)
        {
            yield return SceneManager.LoadSceneAsync("AncestralYard");
            yield return null;
            var hub = Hub;
            Assert.IsNotNull(hub, "sahnede YardHub yok");
            hub.UseSource(server.Input);
            hub.Intercept = server.Apply;
            hub.ForceLayout(layout);
            hub.Refresh();
            yield return null;
        }

        private static IEnumerator Click(YardHub hub, string name)
        {
            hub.Refresh();
            var button = hub.PanelButton(name);
            Assert.IsNotNull(button, name + " düğmesi yok: " + string.Join(" | ", hub.PanelTexts()));
            Assert.IsTrue(button.interactable, name + " kapalı: " + string.Join(" | ", hub.PanelTexts()));
            button.onClick.Invoke();
            yield return null;
            hub.Refresh();
            yield return null;
        }

        private static string RerollLine(YardHub hub) =>
            hub.PanelTexts().SingleOrDefault(t => t.StartsWith("Crow: «[PH] item_reroll", StringComparison.Ordinal));

        [UnityTest]
        public IEnumerator RerollAndHeirloomMelt([Values(YardHub.Layout.Portrait, YardHub.Layout.Landscape)] YardHub.Layout layout)
        {
            var server = new FakeServer(Content);
            yield return Load(layout, server);
            var hub = Hub;
            hub.TabButton(YardTab.Anvil).onClick.Invoke();
            yield return null;
            Assert.AreEqual("Black Anvil", hub.PanelTitle);
            Assert.IsTrue(hub.PanelTexts().Contains(AnvilScreens.PickHint));

            // Reroll: önce ne değişeceği ve bedel, onay; sonuç eski/yeni yan yana, Crow'un satırı.
            yield return Click(hub, "Item " + YardDemo.Mail);
            yield return Click(hub, "Anvil reroll");
            CollectionAssert.IsEmpty(server.Sent, "onaysız istek gitmez");
            Assert.AreEqual("Döv · 10 kor", hub.PanelButton("Confirm yes").GetComponentInChildren<UnityEngine.UI.Text>().text);
            yield return Click(hub, "Confirm yes");
            CollectionAssert.AreEqual(new[] { YardActionKind.Reroll }, server.Sent);
            var texts = hub.PanelTexts().ToList();
            Assert.IsTrue(texts.Contains("Önce") && texts.Contains("Sonra"), string.Join(" | ", texts));
            Assert.AreEqual(2, texts.Count(t => t == "Rare zırh"), "eşya yalnızca Önce ve Sonra kartlarında");
            Assert.IsTrue(texts.Contains("Kor −10"));
            StringAssert.EndsWith("kaderi dövmeye alay»", RerollLine(hub));
            Assert.IsFalse(hub.IsCrowVisible, "örsün sonucu açıkken balon susar");

            // Art arda: tek dokunuş, onay yok.
            yield return Click(hub, "Reroll again");
            CollectionAssert.AreEqual(new[] { YardActionKind.Reroll, YardActionKind.Reroll }, server.Sent);
            yield return Click(hub, "Anvil done");

            // Heirloom: uyarı, sonra ayrı son onay; ancak ikincisinde erir. Örs bir an parlar.
            yield return Click(hub, "Item " + YardDemo.Heirloom);
            yield return Click(hub, "Anvil melt");
            Assert.IsTrue(hub.PanelTexts().Contains("Bu bir Heirloom: soyun yadigârı, kuşaktan kuşağa geçer."));
            yield return Click(hub, "Confirm yes");
            Assert.IsFalse(server.Sent.Contains(YardActionKind.Melt), "ilk onay eritmez");
            Assert.IsTrue(hub.PanelTexts().Contains("Son onay"));
            yield return Click(hub, "Confirm yes");
            Assert.AreEqual(YardActionKind.Melt, server.Sent.Last());
            Assert.IsTrue(hub.IsAnvilGlowing, "örs bir an parlar");
            texts = hub.PanelTexts().ToList();
            Assert.IsTrue(texts.Contains(AnvilScreens.Glow) && texts.Contains("Kor +30"), string.Join(" | ", texts));
            Assert.IsTrue(texts.Any(t => t.StartsWith("Crow: «[PH] item_melt", StringComparison.Ordinal)), string.Join(" | ", texts));
            Assert.IsNull(hub.PanelButton("Item " + YardDemo.Heirloom), "eriyen eşya listede yok");
            yield return new UnityEngine.WaitForSecondsRealtime(YardHub.GlowSeconds + 0.1f);
            Assert.IsFalse(hub.IsAnvilGlowing, "parlama bir an sürer");

            // Kuşanılmış eşya: önce kuşamdan çıkar (kuşanan seferdeyken kapalı).
            yield return Click(hub, "Item " + YardDemo.Sword);
            Assert.IsFalse(hub.PanelButton("Anvil melt").interactable);
            Assert.IsFalse(hub.PanelButton("Anvil unequip").interactable);
            server.State.Queues[0].Expedition = null;
            yield return Click(hub, "Anvil unequip");
            Assert.IsTrue(hub.PanelButton("Anvil melt").interactable);

            // Avludaki Black Anvil aynı paneli açar.
            hub.PlaceArt(YardPlace.Anvil).Button.onClick.Invoke();
            yield return null;
            hub.Refresh();
            Assert.AreEqual("Black Anvil", hub.PanelTitle);
            Assert.AreEqual(YardTab.Anvil, hub.Navigation.Tab);
        }

        /// <summary>Art arda 25 reroll: 9'a kadar alay, 10-20 alay azalır, 21 ve sonrası tedirginlik. Ekranda sayaç ya da Karalık yok.</summary>
        [UnityTest]
        public IEnumerator TwentyFiveRerolls_MoveFromMockeryToUnease([Values(YardHub.Layout.Portrait, YardHub.Layout.Landscape)] YardHub.Layout layout)
        {
            var server = new FakeServer(Content);
            yield return Load(layout, server);
            var hub = Hub;
            hub.TabButton(YardTab.Anvil).onClick.Invoke();
            yield return null;
            yield return Click(hub, "Item " + YardDemo.Mail);
            yield return Click(hub, "Anvil reroll");
            yield return Click(hub, "Confirm yes");
            var lines = new List<string> { RerollLine(hub) };
            for (var n = 2; n <= 25; n++)
            {
                yield return Click(hub, "Reroll again");
                lines.Add(RerollLine(hub));
                foreach (var text in hub.PanelTexts())
                {
                    Assert.IsFalse(Regex.IsMatch(text, @"(?i)karal|blackening|sayaç|reroll sayı"), text);
                }
            }

            Assert.AreEqual(25, server.Sent.Count(k => k == YardActionKind.Reroll));
            var all = string.Join("\n", lines);
            Assert.IsTrue(lines.Take(9).All(l => l != null && l.EndsWith("kaderi dövmeye alay»")), all);
            Assert.IsTrue(lines.Skip(9).Take(11).All(l => l != null && l.EndsWith("alay azalır»")), all);
            Assert.IsTrue(lines.Skip(20).All(l => l != null && l.EndsWith("tedirginlik»")), all);
        }

        /// <summary>F3-05'in dönüş raporundaki Erit (ölüm kararı) örsün sert onayından geçer; onaylanınca örs parlar.</summary>
        [UnityTest]
        public IEnumerator ReportMelt_UsesTheSameConfirmation([Values(YardHub.Layout.Portrait, YardHub.Layout.Landscape)] YardHub.Layout layout)
        {
            var server = new FakeServer(Content, report: true);
            yield return Load(layout, server);
            var hub = Hub;
            Assert.IsTrue(hub.IsReportVisible);

            yield return Click(hub, "Melt Kaan");
            CollectionAssert.IsEmpty(server.Sent, "onaysız karar gitmez");
            Assert.IsTrue(hub.PanelTexts().Contains("Kaan örste eritilir; mezarlıkta taşı olmaz."));
            Assert.IsNull(hub.PanelButton("Bury Kaan"), "onay açıkken Göm/Erit yerine onay durur");
            yield return Click(hub, "Confirm no");
            Assert.IsNull(hub.PanelButton("Confirm yes"));
            Assert.IsNotNull(hub.PanelButton("Bury Kaan"));

            yield return Click(hub, "Melt Kaan");
            yield return Click(hub, "Confirm yes");
            CollectionAssert.AreEqual(new[] { YardActionKind.DeathDecision }, server.Sent);
            Assert.IsTrue(hub.IsAnvilGlowing);
            Assert.IsTrue(hub.PanelTexts().Contains("Kaan örste eritildi."));
            Assert.IsTrue(hub.IsReportVisible, "rapor açık kalır");
        }
    }
}
