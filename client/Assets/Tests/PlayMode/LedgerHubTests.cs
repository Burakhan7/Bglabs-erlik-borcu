using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Client.Screens;
using ErlikBorcu.Client.Yard;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ErlikBorcu.Client.Tests
{
    /// <summary>
    /// F3-07: Ledger of Debt sahnede, iki düzende. Avludaki rahleden ve Defter sekmesinden açılır; yatayda Paid solda, sayfalar
    /// sağda, dikeyde Paid üstte. Sayfa yazan eritmeden sonra "Deftere geç" o sayfayı açar; anısı kalmayan eritme yalnızca Paid
    /// satırı ekler. Sayfanın metni gerçek içerikten (gömülü paket).
    /// </summary>
    public class LedgerHubTests
    {
        private YardContent _content;

        private YardContent Content => _content ?? (_content = YardContent.From(CoreSmokeTest.LoadContent()));

        private static YardHub Hub => UnityEngine.Object.FindAnyObjectByType<YardHub>();

        /// <summary>
        /// Sunucu gibi davranan durum: eritme Paid'e satır yazar; sıradaki anı varsa sayfa da (hangi anı olduğu burada sabit bir
        /// sıradır, kural yok: kuralı sunucu ve Core tutar). Defter birinci kuşağın bir sayfasıyla başlar.
        /// </summary>
        private sealed class FakeServer
        {
            private readonly Queue<string> _memories = new Queue<string>(new[] { "ani_0002" });

            public FakeServer(YardContent content)
            {
                Content = content;
                State = YardDemo.Input(content, online: true).State;
                var ledger = YardDemo.Ledger();
                ledger.Pages.RemoveAll(p => p.Number > 1);
                ledger.Paid.RemoveAll(r => r.Number > 1);
                State.Ledger = ledger;
            }

            public YardContent Content { get; }

            public SyncResponse State { get; }

            public YardInput Input() => new YardInput { State = State, HasAccount = true, ServerNow = State.ServerTime, Content = Content };

            public bool Apply(YardAction action)
            {
                if (action.Kind != YardActionKind.Melt)
                {
                    return false;
                }

                var item = State.Inventory.First(i => i.Id == action.Item);
                State.Inventory.Remove(item);
                State.Generation.Embers += item.MeltEmbers;
                int? page = null;
                if (_memories.Count > 0)
                {
                    page = State.Ledger.Pages.Count + 1;
                    State.Ledger.Pages.Add(new LedgerPageView
                    {
                        Number = page.Value, Kind = LedgerScreens.AncestorMemory, Memory = _memories.Dequeue(), Ancestor = "soz_0012",
                        Generation = State.Generation.Number, WrittenAt = State.ServerTime,
                    });
                }

                State.Ledger.Paid.Add(new LedgerPaidView
                {
                    Number = State.Ledger.Paid.Count + 1, Source = "melt", Item = item.Item, Slot = item.Slot, Rarity = item.Rarity, Page = page,
                    Generation = State.Generation.Number, WrittenAt = State.ServerTime,
                });
                action.Anvil = new AnvilView { Action = "melt", Item = item.Id, EmbersGained = item.MeltEmbers, PageWritten = page };
                return true;
            }
        }

        private static IEnumerator Load(YardHub.Layout layout, Func<YardInput> source, Func<YardAction, bool> intercept = null)
        {
            yield return SceneManager.LoadSceneAsync("AncestralYard");
            yield return null;
            var hub = Hub;
            Assert.IsNotNull(hub, "sahnede YardHub yok");
            hub.UseSource(source);
            hub.Intercept = intercept;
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

        private string Memory(string id) => Content.Memories[id];

        private static Rect World(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            return new Rect(corners[0].x, corners[0].y, corners[2].x - corners[0].x, corners[2].y - corners[0].y);
        }

        [UnityTest]
        public IEnumerator OpensFromTheLecternAndTheTab_PaidAndPagesInBothLayouts(
            [Values(YardHub.Layout.Portrait, YardHub.Layout.Landscape)] YardHub.Layout layout)
        {
            yield return Load(layout, () => YardDemo.Input(Content, online: true));
            var hub = Hub;

            hub.TabButton(YardTab.Yard).onClick.Invoke();
            yield return null;
            hub.PlaceArt(YardPlace.Ledger).Button.onClick.Invoke();
            yield return null;
            Assert.AreEqual(LedgerScreens.Title, hub.PanelTitle);
            var texts = hub.PanelTexts().ToList();
            Assert.IsTrue(texts.Contains(LedgerScreens.PaidTitle) && texts.Contains(LedgerScreens.PaidNote), string.Join(" | ", texts));
            Assert.IsTrue(texts.Contains("√ Ece") && texts.Contains("√ Wrought silah"), string.Join(" | ", texts));
            // Son sayfa açık; metin içerikten.
            Assert.IsTrue(texts.Contains(Memory("ani_0003")), string.Join(" | ", texts));
            Assert.AreEqual("Paid 5", hub.TopLedgerText);

            yield return Click(hub, "Page 1");
            Assert.IsTrue(hub.PanelTexts().Contains(Memory("ani_0001")));
            Assert.IsFalse(hub.PanelTexts().Contains(Memory("ani_0003")));
            // Sayfa yazan Paid satırına dokunmak o sayfayı açar.
            yield return Click(hub, "Paid 2");
            Assert.IsTrue(hub.PanelTexts().Contains(Memory("ani_0002")));
            Assert.IsNull(hub.PanelButton("Paid 3"), "sayfa yazmayan satır düğme değil");

            var paid = World(hub.PanelRect("Ledger Paid"));
            var pages = World(hub.PanelRect("Ledger Pages"));
            if (layout == YardHub.Layout.Landscape)
            {
                Assert.Less(paid.xMax, pages.xMin + 1, "yatayda Paid solda");
                Assert.AreEqual(paid.yMax, pages.yMax, 1, "iki sütun aynı hizada başlar");
            }
            else
            {
                Assert.Greater(paid.yMin, pages.yMax - 1, "dikeyde Paid üstte");
                Assert.AreEqual(paid.xMin, pages.xMin, 1);
            }

            // Defter sekmesi aynı yeri açar.
            hub.TabButton(YardTab.Expedition).onClick.Invoke();
            yield return null;
            hub.TabButton(YardTab.Ledger).onClick.Invoke();
            yield return null;
            Assert.AreEqual(LedgerScreens.Title, hub.PanelTitle);
            Assert.IsTrue(hub.PanelTexts().Contains(Memory("ani_0002")), "seçili sayfa kalır");
            Assert.IsFalse(hub.PanelTexts().Any(t => t.IndexOf("owed", StringComparison.OrdinalIgnoreCase) >= 0));
        }

        [UnityTest]
        public IEnumerator MeltThatWritesAPage_LeadsToTheLedger_ThenAMeltWithoutAMemoryOnlyTicksPaid(
            [Values(YardHub.Layout.Portrait, YardHub.Layout.Landscape)] YardHub.Layout layout)
        {
            var server = new FakeServer(Content);
            yield return Load(layout, server.Input, server.Apply);
            var hub = Hub;
            Assert.AreEqual("Paid 1", hub.TopLedgerText);

            hub.TabButton(YardTab.Anvil).onClick.Invoke();
            yield return null;
            yield return Click(hub, "Item " + YardDemo.Mail);
            yield return Click(hub, "Anvil melt");
            yield return Click(hub, "Confirm yes");
            Assert.IsTrue(hub.IsAnvilGlowing);
            Assert.IsTrue(hub.PanelTexts().Contains(AnvilScreens.PageWritten), string.Join(" | ", hub.PanelTexts()));

            yield return Click(hub, "Anvil ledger");
            Assert.AreEqual(LedgerScreens.Title, hub.PanelTitle);
            var texts = hub.PanelTexts().ToList();
            Assert.IsTrue(texts.Contains(Memory("ani_0002")), string.Join(" | ", texts));
            Assert.IsTrue(texts.Contains("• Sayfa 2 · Goldblack"), string.Join(" | ", texts));
            Assert.IsTrue(texts.Contains("√ Rare zırh"));
            Assert.AreEqual("Paid 2", hub.TopLedgerText);

            // Anısı kalmayan eritme: yalnızca Paid satırı, deftere geçiş yok.
            hub.TabButton(YardTab.Anvil).onClick.Invoke();
            yield return null;
            yield return Click(hub, "Item " + YardDemo.Trinket);
            yield return Click(hub, "Anvil melt");
            yield return Click(hub, "Confirm yes");
            Assert.IsFalse(hub.PanelTexts().Contains(AnvilScreens.PageWritten));
            Assert.IsNull(hub.PanelButton("Anvil ledger"));
            Assert.AreEqual("Paid 3", hub.TopLedgerText);
            Assert.AreEqual(2, server.State.Ledger.Pages.Count);
        }
    }
}
