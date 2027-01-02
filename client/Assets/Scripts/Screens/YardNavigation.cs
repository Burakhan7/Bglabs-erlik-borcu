using System;
using System.Collections.Generic;
using System.Linq;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;

namespace ErlikBorcu.Client.Screens
{
    /// <summary>Ancestral Yard'ın yedi yeri (Kurgu İncili › Ancestral Yard).</summary>
    public enum YardPlace
    {
        /// <summary>Kuyu: Tamu'ya iniş ve dönüş; seferler buradan başlar.</summary>
        Well = 0,

        /// <summary>Black Anvil: eritme, reroll, kor.</summary>
        Anvil = 1,

        /// <summary>Ledger of Debt: Paid sütunu ve ata anıları (F3-07).</summary>
        Ledger = 2,

        /// <summary>Ayna: Erlik'in yüzü Blackening'e göre değişir; sayı hiç görünmez.</summary>
        Mirror = 3,

        /// <summary>Konak: kadro, güven sahneleri, dinlenme.</summary>
        Lodge = 4,

        /// <summary>Mezarlık: gömülen kahramanların taşları.</summary>
        Graveyard = 5,

        /// <summary>Kapı: kahramanlar, Black Maidens, Road Caravan buradan gelir.</summary>
        Door = 6,
    }

    /// <summary>Alt paneldeki sekmeler (düzen kararı, 21 Ara arayüz notu). Sıra ekrandaki sıradır.</summary>
    public enum YardTab
    {
        /// <summary>Sefer: Kuyu'nun sefer paneli.</summary>
        Expedition = 0,

        /// <summary>Kuşam: Konak.</summary>
        Gear = 1,

        /// <summary>Örs: Black Anvil.</summary>
        Anvil = 2,

        /// <summary>Kuyu: avlunun kendisi; yedi yerin hepsi buradan açılır.</summary>
        Yard = 3,

        /// <summary>Defter: Ledger of Debt.</summary>
        Ledger = 4,
    }

    /// <summary>Sekme ↔ yer eşlemesi ve adlar.</summary>
    public static class YardMap
    {
        public static readonly YardTab[] Tabs = { YardTab.Expedition, YardTab.Gear, YardTab.Anvil, YardTab.Yard, YardTab.Ledger };

        public static readonly YardPlace[] Places =
            { YardPlace.Well, YardPlace.Anvil, YardPlace.Ledger, YardPlace.Mirror, YardPlace.Lodge, YardPlace.Graveyard, YardPlace.Door };

        /// <summary>Sekmenin kısayol olduğu yer; Kuyu sekmesi (avlu) için null.</summary>
        public static YardPlace? PlaceOf(YardTab tab)
        {
            switch (tab)
            {
                case YardTab.Expedition:
                    return YardPlace.Well;
                case YardTab.Gear:
                    return YardPlace.Lodge;
                case YardTab.Anvil:
                    return YardPlace.Anvil;
                case YardTab.Ledger:
                    return YardPlace.Ledger;
                default:
                    return null;
            }
        }

        /// <summary>Yerin kısayol sekmesi; Ayna, Mezarlık ve Kapı yalnızca avludan (Kuyu sekmesi) açılır.</summary>
        public static YardTab TabOf(YardPlace place)
        {
            switch (place)
            {
                case YardPlace.Well:
                    return YardTab.Expedition;
                case YardPlace.Lodge:
                    return YardTab.Gear;
                case YardPlace.Anvil:
                    return YardTab.Anvil;
                case YardPlace.Ledger:
                    return YardTab.Ledger;
                default:
                    return YardTab.Yard;
            }
        }

        public static string TitleOf(YardPlace place)
        {
            switch (place)
            {
                case YardPlace.Well:
                    return "Kuyu";
                case YardPlace.Anvil:
                    return "Black Anvil";
                case YardPlace.Ledger:
                    return "Ledger of Debt";
                case YardPlace.Mirror:
                    return "Ayna";
                case YardPlace.Lodge:
                    return "Konak";
                case YardPlace.Graveyard:
                    return "Mezarlık";
                case YardPlace.Door:
                    return "Kapı";
                default:
                    throw new ArgumentOutOfRangeException(nameof(place), place, null);
            }
        }

        public static string TitleOf(YardTab tab)
        {
            switch (tab)
            {
                case YardTab.Expedition:
                    return "Sefer";
                case YardTab.Gear:
                    return "Kuşam";
                case YardTab.Anvil:
                    return "Örs";
                case YardTab.Yard:
                    return "Kuyu";
                case YardTab.Ledger:
                    return "Defter";
                default:
                    throw new ArgumentOutOfRangeException(nameof(tab), tab, null);
            }
        }
    }

    /// <summary>
    /// Ekranın gezinme durumu: seçili sekme, açık yer, Konak'ta seçili kahraman, Kapı'da yerine birini seçmek için açılan
    /// kahraman. Düzenden (dikey/yatay) bağımsızdır: yön değişince aynı kalır. Açılışta Sefer sekmesi.
    /// </summary>
    public sealed class YardNavigation
    {
        public YardNavigation()
        {
            Select(YardTab.Expedition);
        }

        public YardTab Tab { get; private set; }

        /// <summary>Paneldeki yer; null ise panel avluyu gösterir (Kuyu sekmesi).</summary>
        public YardPlace? OpenPlace { get; private set; }

        public Guid? SelectedHero { get; private set; }

        /// <summary>Kapı'da "değiştir" açılmış kapı kahramanı (kadrodan kimin yerine alınacağı seçiliyor).</summary>
        public Guid? ReplaceFor { get; private set; }

        /// <summary>Sefer sekmesindeki başlatma formunun seçimleri (F3-05).</summary>
        public ExpeditionDraft Draft { get; } = new ExpeditionDraft();

        /// <summary>Örs ekranı (F3-06): seçili eşya, bekleyen onay, son sonuç.</summary>
        public AnvilSession Anvil { get; } = new AnvilSession();

        /// <summary>Boss akışı (F3-08): kapı, yüzleşme, savaş, sonuç.</summary>
        public BossFlow Boss { get; } = new BossFlow();

        /// <summary>Defterde açık sayfa (F3-07); null ise son yazılan sayfa açılır.</summary>
        public int? LedgerPage { get; private set; }

        /// <summary>Defter ya da Kuşam'dan yeniden açılan dönüş raporu; null ise görülmemiş rapor (varsa) gösterilir.</summary>
        public Guid? Report { get; private set; }

        /// <summary>Gezinme değişti (ekran yeniden çizilir).</summary>
        public event Action Changed;

        public void Select(YardTab tab)
        {
            Tab = tab;
            OpenPlace = YardMap.PlaceOf(tab);
            ReplaceFor = null;
            Changed?.Invoke();
        }

        /// <summary>Avludan bir yer açar; yerin kısayol sekmesi varsa o sekme seçili görünür.</summary>
        public void Open(YardPlace place)
        {
            Tab = YardMap.TabOf(place);
            OpenPlace = place;
            ReplaceFor = null;
            Changed?.Invoke();
        }

        /// <summary>Yeri kapatır, avluya (Kuyu sekmesi) döner.</summary>
        public void Close()
        {
            Tab = YardTab.Yard;
            OpenPlace = null;
            ReplaceFor = null;
            Changed?.Invoke();
        }

        public void SelectHero(Guid? hero)
        {
            SelectedHero = SelectedHero == hero ? null : hero;
            Changed?.Invoke();
        }

        public void BeginReplace(Guid doorHero)
        {
            ReplaceFor = ReplaceFor == doorHero ? (Guid?)null : doorHero;
            Changed?.Invoke();
        }

        public void CancelReplace()
        {
            ReplaceFor = null;
            Changed?.Invoke();
        }

        // ---- Sefer formu (F3-05) ----

        public void SelectKind(StartKind kind)
        {
            Draft.Kind = kind;
            Changed?.Invoke();
        }

        /// <summary>Kahramanı takıma ekler ya da çıkarır.</summary>
        public void ToggleHero(Guid hero)
        {
            Draft.Toggle(hero);
            Changed?.Invoke();
        }

        public void SelectLayer(string layer)
        {
            Draft.Layer = layer;
            Changed?.Invoke();
        }

        /// <summary>Derin seferde takıma söylenecek: gerçek ya da yalan (açık onayın ilk adımı).</summary>
        public void SelectTelling(bool truth)
        {
            Draft.Truth = truth;
            Changed?.Invoke();
        }

        /// <summary>Crow'un risk satırı (derin seçilince bir kez sorulur; satır yoksa null).</summary>
        public void SetRisk(CrowLine line)
        {
            Draft.Risk = line;
            Draft.RiskAsked = true;
            Changed?.Invoke();
        }

        /// <summary>Sefer başladı: form boşalır.</summary>
        public void ResetDraft()
        {
            Draft.Reset();
            Changed?.Invoke();
        }

        // ---- Dönüş raporu (F3-05) ----

        public void OpenReport(Guid report)
        {
            Report = report;
            Changed?.Invoke();
        }

        public void CloseReport()
        {
            Report = null;
            Changed?.Invoke();
        }

        // ---- Örs (F3-06) ----

        /// <summary>Örse eşya koyar; önceki onay ve sonuç kapanır.</summary>
        public void SelectAnvilItem(Guid item)
        {
            Anvil.Item = item;
            Anvil.Step = AnvilStep.None;
            Anvil.Reroll = null;
            Anvil.Melt = null;
            Changed?.Invoke();
        }

        /// <summary>Erit: Heirloom'da önce uyarı, sonra ayrı bir son onay; diğerlerinde tek onay.</summary>
        public void AskMelt(bool heirloom)
        {
            Anvil.Step = heirloom ? AnvilStep.HeirloomWarning : AnvilStep.MeltConfirm;
            Anvil.Reroll = null;
            Changed?.Invoke();
        }

        /// <summary>Heirloom uyarısı geçildi: son onay.</summary>
        public void PassHeirloomWarning()
        {
            Anvil.Step = AnvilStep.HeirloomConfirm;
            Changed?.Invoke();
        }

        public void AskReroll()
        {
            Anvil.Step = AnvilStep.RerollConfirm;
            Changed?.Invoke();
        }

        /// <summary>Ölüm kararında "Erit": kahraman için sert onay.</summary>
        public void AskHeroMelt(Guid hero)
        {
            Anvil.Hero = hero;
            Changed?.Invoke();
        }

        /// <summary>Onayı kapatır (eşya ya da kahraman).</summary>
        public void CancelAnvil()
        {
            Anvil.Step = AnvilStep.None;
            Anvil.Hero = null;
            Changed?.Invoke();
        }

        /// <summary>Reroll'un sonucu geldi: eski/yeni yan yana; eşya seçili kalır (art arda reroll).</summary>
        public void ShowReroll(RerollShown shown)
        {
            Anvil.Item = shown.Item;
            Anvil.Step = AnvilStep.None;
            Anvil.Reroll = shown;
            Anvil.Melt = null;
            Changed?.Invoke();
        }

        /// <summary>Eritme onaylandı ve kabul edildi: örs parlar; eşya artık yok.</summary>
        public void ShowMelt(MeltShown shown)
        {
            if (!shown.Hero)
            {
                Anvil.Item = null;
            }

            Anvil.Step = AnvilStep.None;
            Anvil.Hero = null;
            Anvil.Reroll = null;
            Anvil.Melt = shown;
            Changed?.Invoke();
        }

        /// <summary>Sonucu kapatır ("Tamam").</summary>
        public void ClearAnvilResult()
        {
            Anvil.Reroll = null;
            Anvil.Melt = null;
            Changed?.Invoke();
        }

        // ---- Boss (F3-08) ----

        /// <summary>Kapıyı açar: takım önerisi (boştakiler) seçili gelir; Sefer sekmesi.</summary>
        public void OpenBossGate(string layer, IEnumerable<Guid> team)
        {
            var flow = Boss;
            flow.Step = BossStep.Gate;
            flow.Layer = layer;
            flow.Team.Clear();
            flow.Team.AddRange(team ?? Enumerable.Empty<Guid>());
            flow.Session = null;
            flow.Battle = null;
            flow.Error = null;
            flow.Result = null;
            flow.Crow = null;
            flow.SubmitFailed = false;
            Open(YardPlace.Well);
        }

        public void ToggleBossHero(Guid hero)
        {
            if (!Boss.Team.Remove(hero))
            {
                Boss.Team.Add(hero);
            }

            Changed?.Invoke();
        }

        /// <summary>
        /// Oturum açık: bu oturumun yüzleşmesi varsa ve geçilmediyse önce o (PC'de ilk satır), yoksa savaş. Savaşı hub kurar
        /// (<paramref name="battle"/>; kurulamadıysa <paramref name="error"/>).
        /// </summary>
        public void EnterBoss(BossSessionView session, BossBattle battle, string error)
        {
            var flow = Boss;
            flow.Session = session;
            flow.Layer = session.Layer;
            flow.Battle = battle;
            flow.Error = error;
            flow.Result = null;
            flow.Crow = null;
            flow.SubmitFailed = false;
            flow.Line = 1;
            flow.Step = error != null ? BossStep.Result
                : session.Confrontation != null && !flow.Passed(session.Id) ? BossStep.Confrontation
                : BossStep.Battle;
            Open(YardPlace.Well);
        }

        /// <summary>PC sahnesinde sıradaki satır.</summary>
        public void NextConfrontationLine()
        {
            Boss.Line++;
            Changed?.Invoke();
        }

        /// <summary>Yüzleşmeden savaşa: bu oturumun yüzleşmesi bir daha açılmaz (Kuyu'dan yeniden okunur).</summary>
        public void Fight()
        {
            if (Boss.Session != null)
            {
                Boss.Pass(Boss.Session.Id);
            }

            Boss.Step = BossStep.Battle;
            Changed?.Invoke();
        }

        /// <summary>Savaşın bir adımı çözüldü (ekran yeniden çizilir).</summary>
        public void BattleChanged() => Changed?.Invoke();

        public void Submitting()
        {
            Boss.Step = BossStep.Submitting;
            Boss.SubmitFailed = false;
            Changed?.Invoke();
        }

        /// <summary>Gönderim olmadı (ağ): savaş ekranı "yeniden gönder" der.</summary>
        public void SubmitFailed()
        {
            Boss.Step = BossStep.Battle;
            Boss.SubmitFailed = true;
            Changed?.Invoke();
        }

        /// <summary>Sunucunun kararı geldi.</summary>
        public void ShowBossResult(BossResultView result, CrowLine crow)
        {
            Boss.Result = result;
            Boss.Crow = crow;
            Boss.Step = BossStep.Result;
            Changed?.Invoke();
        }

        /// <summary>Yüzleşmeyi yeniden okur (Kuyu'dan); tam sahne PC'de, özet mobilde varsayılan.</summary>
        public void ReadConfrontation(Guid session)
        {
            Boss.Reading = session;
            Boss.ReadingFull = Boss.Control == BossControl.Manual;
            Boss.Step = BossStep.Reading;
            Open(YardPlace.Well);
        }

        public void ToggleReading()
        {
            Boss.ReadingFull = !Boss.ReadingFull;
            Changed?.Invoke();
        }

        /// <summary>Akışı kapatır (savaş sürüyorsa oturum sunucuda açık kalır; "Savaşa dön" aynı oturuma döner).</summary>
        public void CloseBoss()
        {
            Boss.Step = BossStep.Closed;
            Boss.Reading = null;
            Changed?.Invoke();
        }

        // ---- Defter (F3-07) ----

        public void SelectLedgerPage(int page)
        {
            LedgerPage = page;
            Changed?.Invoke();
        }

        /// <summary>Eritmenin "sayfa yazıldı" işaretinden deftere geçiş: örsün sonucu kapanır, defter o sayfada açılır.</summary>
        public void OpenLedgerPage(int page)
        {
            Anvil.Reroll = null;
            Anvil.Melt = null;
            LedgerPage = page;
            Open(YardPlace.Ledger);
        }
    }
}
