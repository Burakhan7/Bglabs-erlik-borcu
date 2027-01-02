using System;
using System.Collections.Generic;
using System.Linq;
using ErlikBorcu.Client.Net.Contracts;

namespace ErlikBorcu.Client.Screens
{
    /// <summary>Paid sütununda bir satır: tik, neyin eritildiği ve (varsa) yazdığı sayfa.</summary>
    public sealed class LedgerPaidLine
    {
        public int Number { get; set; }

        /// <summary>"√ Goldblack's Oath Ring" gibi.</summary>
        public string Text { get; set; }

        /// <summary>"1. kuşak · sayfa 2" gibi; sayfa yazmadıysa yalnızca kuşak.</summary>
        public string Meta { get; set; }

        /// <summary>Bu satırın yazdığı sayfa (dokununca açılır); yoksa null.</summary>
        public int? Page { get; set; }
    }

    /// <summary>Sayfa listesinde bir satır.</summary>
    public sealed class LedgerPageLine
    {
        public int Number { get; set; }

        public string Label { get; set; }

        public bool Selected { get; set; }
    }

    /// <summary>Açık sayfa: başlık, atanın Earth'teki adı (ya da "Blackblood'un kayıtlarından"), anının metni, kuşak.</summary>
    public sealed class LedgerPageModel
    {
        public int Number { get; set; }

        public string Title { get; set; }

        /// <summary>"Ata anısı · Goldblack" gibi.</summary>
        public string Kind { get; set; }

        /// <summary>Atanın gerçek adı satırı; içerikte ad yoksa null.</summary>
        public string Name { get; set; }

        public string Text { get; set; }

        public string Meta { get; set; }
    }

    /// <summary>
    /// Ledger of Debt ekranı (F3-07). Solda (dikeyde üstte) Crow'un tuttuğu Paid sütunu, her satırda tik; yanında sayfalar ve
    /// açık sayfa. Yalnızca Paid vardır: borcun öteki sütunu bu ekranda kilitli sekme, boş sütun ya da soru işareti olarak da
    /// görünmez. Hiçbir metin "borç azaldı" demez; satışa dair hiçbir şey, rozet ya da defter kabı seçimi yoktur.
    /// </summary>
    public sealed class LedgerModel
    {
        public string Title { get; set; }

        public string PaidTitle { get; set; }

        /// <summary>"Bu sütunu Crow tutar." gibi tek satır.</summary>
        public string PaidNote { get; set; }

        public IReadOnlyList<LedgerPaidLine> Paid { get; set; } = Array.Empty<LedgerPaidLine>();

        public string PaidEmpty { get; set; }

        public string PagesTitle { get; set; }

        public IReadOnlyList<LedgerPageLine> Pages { get; set; } = Array.Empty<LedgerPageLine>();

        public string PagesEmpty { get; set; }

        /// <summary>Açık sayfa: seçilen, yoksa son yazılan; defter boşsa null.</summary>
        public LedgerPageModel Open { get; set; }
    }

    /// <summary>
    /// Defter ekranının modeli: yalnızca F3-01 istemci katmanının durumundan (ledger) ve içerikten (ContentPack) okur. Hangi
    /// eritmenin hangi sayfayı yazdığına sunucu karar verir; ekran kural hesaplamaz, sayfa kimliğiyle metni içerikten bulur.
    /// </summary>
    public static class LedgerScreens
    {
        public const string Title = "Ledger of Debt";
        public const string PaidTitle = "Paid";
        public const string PaidNote = "Bu sütunu Crow tutar.";
        public const string PaidEmpty = "Sütun boş: örste eritilen her şey buraya bir satır yazar.";
        public const string PagesTitle = "Sayfalar";
        public const string PagesEmpty = "Henüz sayfa yok: izli bir eşya eritilince atanın bir anısı buraya yazılır.";
        public const string Tick = "√";
        public const string MissingMemory = "Bu sayfa okunamıyor: içerik güncel değil.";
        public const string InventedName = "Blackblood'un kayıtlarından";
        public const string AncestorMemory = "ancestor_memory";

        public static LedgerModel Build(SyncResponse state, YardInput input, int? selected)
        {
            var content = input?.Content ?? YardContent.Empty;
            var ledger = state?.Ledger;
            var paid = (ledger?.Paid ?? new List<LedgerPaidView>()).OrderBy(r => r.Number).ToList();
            // Bilinmeyen tür (sonraki sürümün sayfası) listelenmez: boş başlık da görünmez.
            var pages = (ledger?.Pages ?? new List<LedgerPageView>()).Where(p => p.Kind == AncestorMemory).OrderBy(p => p.Number).ToList();
            var open = pages.FirstOrDefault(p => p.Number == selected) ?? pages.LastOrDefault();
            return new LedgerModel
            {
                Title = Title,
                PaidTitle = PaidTitle,
                PaidNote = PaidNote,
                Paid = paid.Select(r => PaidLine(content, r, pages)).ToList(),
                PaidEmpty = paid.Count == 0 ? PaidEmpty : null,
                PagesTitle = PagesTitle,
                Pages = pages.Select(p => new LedgerPageLine { Number = p.Number, Label = PageLabel(content, p), Selected = p == open }).ToList(),
                PagesEmpty = pages.Count == 0 ? PagesEmpty : null,
                Open = open == null ? null : Page(content, open),
            };
        }

        /// <summary>Sayfanın listedeki adı: "Sayfa 2 · Goldblack".</summary>
        public static string PageLabel(YardContent content, LedgerPageView page) => "Sayfa " + page.Number + " · " + Ancestor(content, page.Ancestor);

        /// <summary>Anının metni içerikten; içerikte yoksa (eski içerik) açık bir uyarı.</summary>
        public static string MemoryText(YardContent content, LedgerPageView page) =>
            page.Memory != null && content.Memories.TryGetValue(page.Memory, out var text) ? text : MissingMemory;

        public static LedgerPageModel Page(YardContent content, LedgerPageView page)
        {
            var ancestor = Ancestor(content, page.Ancestor);
            content.Lords.TryGetValue(page.Ancestor ?? "", out var lord);
            return new LedgerPageModel
            {
                Number = page.Number,
                Title = "Sayfa " + page.Number,
                Kind = "Ata anısı · " + ancestor,
                Name = lord?.RealName == null ? null : (lord.Invented ? InventedName + ": " : "Earth'teki adı: ") + lord.RealName,
                Text = MemoryText(content, page),
                Meta = Generation(page.Generation),
            };
        }

        private static LedgerPaidLine PaidLine(YardContent content, LedgerPaidView row, IReadOnlyCollection<LedgerPageView> pages)
        {
            var page = row.Page is int number && pages.Any(p => p.Number == number) ? row.Page : null;
            return new LedgerPaidLine
            {
                Number = row.Number,
                Text = Tick + " " + Subject(content, row),
                Meta = Generation(row.Generation) + (page != null ? " · sayfa " + page : ""),
                Page = page,
            };
        }

        /// <summary>Satırın andığı şey: kahramanın adı, içerikteki eşyanın adı ya da nadirlik ve yuva.</summary>
        private static string Subject(YardContent content, LedgerPaidView row)
        {
            if (row.Hero != null)
            {
                return row.Hero;
            }

            if (row.Item != null && content.ItemNames.TryGetValue(row.Item, out var named))
            {
                return named;
            }

            if (row.Slot != null && row.Rarity != null)
            {
                return YardModels.RarityName(row.Rarity) + " " + YardModels.SlotName(row.Slot).ToLowerInvariant();
            }

            // F3-07'den önceki ilk eritme satırı: eritilen eşya kaydedilmemişti.
            return "İlk eritme";
        }

        private static string Ancestor(YardContent content, string id) =>
            id != null && content.Terms.TryGetValue(id, out var term) ? term : id ?? "?";

        private static string Generation(int generation) => generation > 0 ? generation + ". kuşak" : "";
    }
}
