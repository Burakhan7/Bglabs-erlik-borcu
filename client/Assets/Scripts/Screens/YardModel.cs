using System;
using System.Collections.Generic;

namespace ErlikBorcu.Client.Screens
{
    /// <summary>
    /// Ancestral Yard'ın ekran modeli: ekranın gösterdiği her metin ve her düğmenin açık/kapalı hali burada hazırdır, ekran
    /// yalnızca çizer. Model sunucunun yanıtından kurulur (<see cref="YardModels.Build"/>); oyun kuralı hesaplanmaz. Karalık
    /// sayısı hiçbir alanda yoktur: ayna yalnızca <c>mirror_face</c> kademesini, Crow yalnızca <c>crow_address</c>'i kullanır.
    /// </summary>
    public sealed class YardModel
    {
        public bool HasState { get; set; }

        public TopBarModel Top { get; set; }

        /// <summary>Üstteki otomatik savaş şeridi (yer tutucu: seferdeki takımın satırı).</summary>
        public string Strip { get; set; }

        /// <summary>Crow'un balonu (replik motoru, F3-03); null = bu an satır yok, balon görünmez.</summary>
        public string Crow { get; set; }

        /// <summary>Alçak ton (dördüncü kademe): balon sönük ve küçük. Metin aynıdır. Görsel fark yer tutucu (F3-09).</summary>
        public bool CrowLow { get; set; }

        /// <summary>Bağlantı durumu satırı (çevrimdışı, önbellekten…); her şey yolundaysa boş.</summary>
        public string Status { get; set; }

        /// <summary>Eylemler açık mı ve kapalıysa neden.</summary>
        public ActionGate Actions { get; set; }

        /// <summary>Giriş katmanı (F3-04): o anki sahne ve sayfa; giriş yoksa ya da bittiyse null.</summary>
        public IntroModel Intro { get; set; }

        /// <summary>Hikâye anı kilidi (<see cref="StoryMomentLock"/>): açıkken hiçbir satış yüzeyi, rozet ya da bildirim yok.</summary>
        public bool StoryMoment { get; set; }

        /// <summary>Dönüş raporu (F3-05): görülmemiş ya da Defter/Kuşam'dan açılan; yoksa null. Açıkken panel raporu gösterir.</summary>
        public ReportModel Report { get; set; }

        /// <summary>Son dönüşler (Defter ve Kuşam'da), yeniden eskiye.</summary>
        public IReadOnlyList<ReportLink> Reports { get; set; }

        public IReadOnlyList<PlaceModel> Places { get; set; }

        public WellModel Well { get; set; }

        public LodgeModel Lodge { get; set; }

        /// <summary>Black Anvil (F3-06).</summary>
        public AnvilModel Anvil { get; set; }

        /// <summary>Ledger of Debt ekranı (F3-07).</summary>
        public LedgerModel Ledger { get; set; }

        /// <summary>Boss akışı (F3-08): açıksa Kuyu'nun panelini kaplar (kapı, yüzleşme, savaş, sonuç); kapalıysa null.</summary>
        public BossModel Boss { get; set; }

        public MirrorModel Mirror { get; set; }

        public GraveyardModel Graveyard { get; set; }

        public DoorModel Door { get; set; }

        public PlaceModel Place(YardPlace id)
        {
            foreach (var place in Places)
            {
                if (place.Id == id)
                {
                    return place;
                }
            }

            throw new ArgumentOutOfRangeException(nameof(id), id, null);
        }
    }

    public sealed class TopBarModel
    {
        /// <summary>Kat ve bölge adı: "Kat 1 · Golden Pit".</summary>
        public string Floor { get; set; }

        public string Embers { get; set; }

        /// <summary>Ledger of Debt sayacı: Paid sütununun satır sayısı (F3-04'ten beri sunucuda; defter ekranı F3-07).</summary>
        public string Ledger { get; set; }
    }

    /// <summary>Eylemlerin açık olup olmadığı; kapalıysa kullanıcıya görünen neden.</summary>
    public sealed class ActionGate
    {
        private ActionGate(bool enabled, string reason)
        {
            Enabled = enabled;
            Reason = reason;
        }

        public bool Enabled { get; }

        public string Reason { get; }

        public static ActionGate Open { get; } = new ActionGate(true, null);

        public static ActionGate Closed(string reason) => new ActionGate(false, reason);
    }

    /// <summary>Bir düğme: görünür mü, basılabilir mi, basılamıyorsa neden.</summary>
    public sealed class ButtonModel
    {
        public ButtonModel(string label, bool enabled, string reason = null)
        {
            Label = label;
            Enabled = enabled;
            Reason = enabled ? null : reason;
        }

        public string Label { get; }

        public bool Enabled { get; }

        public string Reason { get; }

        /// <summary>Eylem kapısı kapalıysa onun nedeniyle kapalı; açıksa <paramref name="enabled"/>/<paramref name="reason"/>.</summary>
        public static ButtonModel Gated(string label, ActionGate gate, bool enabled = true, string reason = null) =>
            gate.Enabled ? new ButtonModel(label, enabled, reason) : new ButtonModel(label, false, gate.Reason);
    }

    /// <summary>Avludaki yer: adı ve yapılacak iş varsa adının yanındaki sade işaret.</summary>
    public sealed class PlaceModel
    {
        public YardPlace Id { get; set; }

        public string Title { get; set; }

        public bool HasWork { get; set; }

        /// <summary>İşaretin açıklaması ("kapıda bekleyen var"); iş yoksa null.</summary>
        public string WorkHint { get; set; }

        /// <summary>Avluda gösterilen etiket: ad, iş varsa yanında sade işaret.</summary>
        public string Label => HasWork ? Title + " " + YardModels.WorkMark : Title;
    }

    public sealed class WellModel
    {
        public IReadOnlyList<QueueModel> Queues { get; set; }

        public DeepSlotModel Deep { get; set; }

        public IReadOnlyList<DeathModel> PendingDeaths { get; set; }

        /// <summary>Boss kapısı (F3-08): kapı açık, savaş sürüyor ya da kat temizlendi; yeniden okunabilir yüzleşmeler. Yoksa null.</summary>
        public BossDoorModel BossDoor { get; set; }

        /// <summary>Açık boss oturumunda tütsünün kapalı gerekçesi (eldeki tütsü varsa); yoksa null.</summary>
        public IncenseModel BossIncense { get; set; }

        /// <summary>Başlatma formu (F3-05); durum yoksa null.</summary>
        public StartFormModel StartForm { get; set; }

        /// <summary>Ölüm kararında kahraman eritildiyse sonucu (örs parlar); yoksa null.</summary>
        public MeltResultModel Melted { get; set; }
    }

    public sealed class QueueModel
    {
        public int Index { get; set; }

        public string Title { get; set; }

        public string Budget { get; set; }

        public bool HasExpedition { get; set; }

        public string Summary { get; set; }

        /// <summary>Kalan süre (sunucu saatiyle) ya da "bitti".</summary>
        public string Remaining { get; set; }

        /// <summary>Yol Tütsüsü (F3-05); eldeki yoksa ya da hikâye anındaysa null.</summary>
        public IncenseModel Incense { get; set; }

        public ButtonModel Collect { get; set; }
    }

    public sealed class DeepSlotModel
    {
        public bool HasExpedition { get; set; }

        public string Summary { get; set; }

        public string Remaining { get; set; }

        public ButtonModel Collect { get; set; }

        /// <summary>Derin seferde tütsü kapalı: gerekçe (eldeki yoksa ya da hikâye anındaysa null).</summary>
        public IncenseModel Incense { get; set; }
    }

    public sealed class DeathModel
    {
        public Guid Hero { get; set; }

        public string Name { get; set; }

        public ButtonModel Bury { get; set; }

        public ButtonModel Melt { get; set; }

        /// <summary>"Erit"e basıldıysa sert onay (F3-06, örsün onay kutusu); yoksa null.</summary>
        public ConfirmModel Confirm { get; set; }
    }

    public sealed class LodgeModel
    {
        public string Header { get; set; }

        public IReadOnlyList<RosterRow> Roster { get; set; }

        /// <summary>Seçili kahramanın kuşamı; seçili kahraman yoksa null.</summary>
        public GearModel Selected { get; set; }
    }

    public sealed class RosterRow
    {
        public Guid Id { get; set; }

        public string Name { get; set; }

        public string Class { get; set; }

        /// <summary>yaşıyor, yaralı ya da karar bekliyor.</summary>
        public string Status { get; set; }

        /// <summary>seferde, derin seferde, boss savaşında; boştaysa null.</summary>
        public string Activity { get; set; }

        public bool Selected { get; set; }

        public string Line => Name + " · " + Class + " · " + Status + (Activity != null ? " · " + Activity : "");
    }

    public sealed class GearModel
    {
        public string Hero { get; set; }

        public IReadOnlyList<GearRow> Slots { get; set; }
    }

    public sealed class GearRow
    {
        public string Slot { get; set; }

        public string Item { get; set; }

        public string Line => Slot + ": " + Item;
    }

    public sealed class PlaceholderModel
    {
        public string Title { get; set; }

        public string Text { get; set; }
    }

    /// <summary>Aynadaki yüzün kademesi (<c>mirror_face</c>); dört kademe, sayı yok.</summary>
    public enum MirrorFaceTier
    {
        OwnFace = 0,
        AnvilSoot = 1,
        FathersLines = 2,
        UnknownFace = 3,
    }

    public sealed class MirrorModel
    {
        /// <summary>Gösterilecek kademe; durum yoksa ya da bilinmeyen değer geldiyse null (ayna boş görünür).</summary>
        public MirrorFaceTier? Tier { get; set; }

        public string Caption { get; set; }
    }

    public sealed class GraveyardModel
    {
        public IReadOnlyList<GraveRow> Stones { get; set; }

        public string Empty { get; set; }
    }

    public sealed class GraveRow
    {
        public string Name { get; set; }

        public string Detail { get; set; }
    }

    public sealed class DoorModel
    {
        public string Header { get; set; }

        public IReadOnlyList<DoorRow> Waiting { get; set; }

        public string Empty { get; set; }

        /// <summary>Kapıdan gelecek ama henüz olmayanlar (Black Maidens, Road Caravan).</summary>
        public string Later { get; set; }
    }

    public sealed class DoorRow
    {
        public Guid Id { get; set; }

        public string Name { get; set; }

        public string Detail { get; set; }

        public string Story { get; set; }

        public ButtonModel Accept { get; set; }

        public ButtonModel Replace { get; set; }

        public ButtonModel Decline { get; set; }

        /// <summary>"Değiştir" açıksa kadrodan kimin yerine alınabileceği; kapalıysa boş.</summary>
        public IReadOnlyList<ReplaceCandidate> Candidates { get; set; }
    }

    public sealed class ReplaceCandidate
    {
        public Guid Hero { get; set; }

        public ButtonModel Button { get; set; }
    }
}
