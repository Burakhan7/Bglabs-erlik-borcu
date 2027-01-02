using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ErlikBorcu.Client.Net;
using ErlikBorcu.Client.Net.Contracts;
using ErlikBorcu.Core.Barks;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Lineage;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Client.Screens
{
    /// <summary>Crow'un balonundaki satır: metin ve ton. Alçak tonda balon sönük ve küçük görünür, metin aynıdır.</summary>
    public sealed class CrowLine
    {
        public CrowLine(string text, bool low)
        {
            Text = text ?? throw new ArgumentNullException(nameof(text));
            Low = low;
        }

        public string Text { get; }

        /// <summary>Dördüncü kademe ("Master", daha alçak sesle).</summary>
        public bool Low { get; }
    }

    /// <summary>
    /// Avludaki Crow (F3-03): tetikleyicileri durumdan görür, satırı Core'un replik motoruna seçtirir (<see cref="BarkEngine"/>) ve
    /// son satırı tutar. Seçim mantığı burada değil Core'dadır; burada yalnızca ne zaman tetiklendiği ve olgular vardır. Karalık
    /// sayısı buraya hiç girmez: motor yalnızca <c>crow_address</c>'i görür.
    /// <list type="bullet">
    ///   <item><c>on_hub_enter</c>: avlu açılıp ilk durum geldiğinde (önbellekteki durum dahil), bir kez.</item>
    ///   <item><c>on_expedition_return</c>: dönüş raporu ilk gösterildiğinde, rapor başına bir kez ("sen yokken", F3-05). Satır
    ///   raporun başında görünür, avlunun balonunda değil (<see cref="SpeakReturn"/>).</item>
    ///   <item><c>on_item_reroll</c> ve <c>on_item_melt</c>: örs sonucu gelince (F3-06, <see cref="SpeakReroll"/>, <see cref="SpeakMelt"/>);
    ///   satır örsün sonucunda görünür. Reroll'da olgu sayaç değil, sunucunun verdiği tonun bandıdır (<see cref="RerollTones"/>).</item>
    /// </list>
    /// Hitap ya da bark_seed okunamazsa tetiklenme olmaz ve balon görünmez. Aday yoksa da balon görünmez (motor uydurmaz).
    /// </summary>
    public sealed class CrowVoice
    {
        public const string HubEnter = "on_hub_enter";
        public const string ExpeditionReturn = "on_expedition_return";
        public const string ItemReroll = "on_item_reroll";
        public const string ItemMelt = "on_item_melt";

        private readonly ContentPack _pack;
        private readonly BarkCache _cache;
        private readonly Func<Guid?> _account;

        private BarkHistory _history;
        private Guid? _historyOf;
        private bool _entered;

        /// <param name="pack">İçerik (ContentPack); null ise Crow hiç konuşmaz.</param>
        /// <param name="cache">Geçmişin cihazdaki yeri; null ise geçmiş yalnızca bellekte (testler).</param>
        /// <param name="account">Geçmişin sahibi hesap; yalnızca tetiklenince sorulur.</param>
        public CrowVoice(ContentPack pack, BarkCache cache = null, Func<Guid?> account = null)
        {
            _pack = pack;
            _cache = cache;
            _account = account ?? (() => null);
        }

        /// <summary>Son seçilen satır; null = sessiz (balon görünmez).</summary>
        public CrowLine Current { get; private set; }

        /// <summary>Bellekteki geçmiş (testler).</summary>
        public BarkHistory History => _history ?? BarkHistory.Empty;

        /// <summary>Durumu görür, tetiklenme varsa yeni satırı seçer; son satırı döner.</summary>
        public CrowLine Observe(YardInput input)
        {
            var state = input?.State;
            if (state == null)
            {
                return Current;
            }

            // Girişte Crow yalnızca hikâyenin kendi satırlarını söyler (Speak); avlu girişi giriş bitince tetiklenir.
            if (IntroModels.InProgress(state))
            {
                Current = null;
                return null;
            }

            if (!_entered)
            {
                // Önbellekteki eski durumda bark_seed yoksa avlu girişi güncel durum gelince tetiklenir.
                _entered = Fire(HubEnter, input, Facts(state, input.Content, null));
            }

            return Current;
        }

        /// <summary>
        /// Dönüş raporunun "sen yokken" satırı (F3-05, <c>on_expedition_return</c>): olgular raporun <c>collected</c>'ından. Balon
        /// değişmez; satır rapora yazılır ve rapor yeniden açılınca aynı satır görünür. Motor çağrılamazsa ya da satır yoksa null.
        /// </summary>
        public CrowLine SpeakReturn(ReturnReport report, YardInput input)
        {
            var state = input?.State;
            if (state == null || report?.Collected == null)
            {
                return null;
            }

            var current = Current;
            var line = Fire(ExpeditionReturn, input, Facts(state, input.Content, report.Collected)) ? Current : null;
            Current = current;
            return line;
        }

        /// <summary>
        /// Reroll'un satırı (F3-06): sunucu yalnızca tonun bandını verir (9'a kadar alay, 10-20 alay azalır, 21 ve üstü tedirginlik);
        /// motora bandın ilk değeri <c>reroll_sayisi</c> olarak gider. Sayaç istemcide yoktur. Balon değişmez.
        /// </summary>
        public CrowLine SpeakRerollTone(RerollTone tone, YardInput input)
        {
            var state = input?.State;
            if (state == null)
            {
                return null;
            }

            var facts = new Dictionary<string, long>(Facts(state, input.Content, null), StringComparer.Ordinal)
            {
                [BarkConditions.Rerolls] = RerollTones.Fact(tone),
            };
            var current = Current;
            var line = Fire(ItemReroll, input, facts) ? Current : null;
            Current = current;
            return line;
        }

        /// <summary>Yanıttaki <c>crow_tone</c> adıyla (mocking, waning, uneasy); bilinmeyen ya da boş ad: satır yok.</summary>
        public CrowLine SpeakReroll(string crowTone, YardInput input) =>
            RerollTones.Parse(crowTone) is RerollTone tone ? SpeakRerollTone(tone, input) : null;

        /// <summary>Eritmenin satırı (F3-06, <c>on_item_melt</c>); balon değişmez.</summary>
        public CrowLine SpeakMelt(YardInput input) => Speak(ItemMelt, input);

        /// <summary>
        /// Hikâye anının satırı (F3-04, <c>on_intro_…</c>): girişin sahnesi sorar, balon değişmez. Geçmiş aynı geçmiştir; motor
        /// çağrılamazsa ya da satır yoksa null.
        /// </summary>
        public CrowLine Speak(string trigger, YardInput input)
        {
            var state = input?.State;
            if (state == null)
            {
                return null;
            }

            var current = Current;
            var line = Fire(trigger, input, Facts(state, input.Content, null)) ? Current : null;
            Current = current;
            return line;
        }

        /// <summary>Motoru çağırır; hitap, seed ya da içerik yoksa çağırmaz (false) ve balon sessiz kalır.</summary>
        private bool Fire(string trigger, YardInput input, IReadOnlyDictionary<string, long> facts)
        {
            var state = input.State;
            var address = AddressOf(state.CrowAddress);
            var seed = SeedOf(state.BarkSeed);
            if (_pack == null || address == null || seed == null)
            {
                Current = null;
                return false;
            }

            var account = _account();
            LoadHistory(account);
            var now = (input.ServerNow ?? state.ServerTime).ToUnixTimeSeconds();
            var result = BarkEngine.SelectCrow(_pack, trigger, new BarkContext(address.Value, facts, now), _history, seed.Value);
            _history = result.History;
            Current = result.Line == null ? null : new CrowLine(result.Line.Text, result.Tone == BarkTone.Low);
            if (_cache != null && account != null)
            {
                try
                {
                    _cache.Save(account.Value, _history);
                }
                catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
                {
                    // Yazılamazsa geçmiş bellekte kalır; bir sonraki tetiklenme yeniden dener.
                }
            }

            return true;
        }

        private void LoadHistory(Guid? account)
        {
            if (_history != null && _historyOf == account)
            {
                return;
            }

            _historyOf = account;
            _history = _cache != null && account != null ? _cache.Load(account.Value) : BarkHistory.Empty;
        }

        /// <summary>Sunucunun hitap adı; bilinmeyen değer null (sessiz).</summary>
        public static CrowAddress? AddressOf(string crowAddress)
        {
            switch (crowAddress)
            {
                case "er":
                    return CrowAddress.Er;
                case "erlik":
                    return CrowAddress.Erlik;
                case "master":
                    return CrowAddress.Master;
                case "master_low_voice":
                    return CrowAddress.MasterLowVoice;
                default:
                    return null;
            }
        }

        /// <summary>16 haneli onaltılık bark_seed; okunamazsa null (sessiz).</summary>
        public static BarkSeed? SeedOf(string barkSeed) =>
            barkSeed != null && barkSeed.Length == 16 &&
            ulong.TryParse(barkSeed, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value)
                ? new BarkSeed(value)
                : (BarkSeed?)null;

        /// <summary>
        /// Koşulların baktığı olgular (<see cref="BarkConditions.FactKeys"/>): kat (üst bardaki katın sırası), iniş sayısı (ilk iniş 1),
        /// yaralılar; dönüşte ayrıca derin mi, yaralı dönenler ve düşen. Karalık yok.
        /// </summary>
        public static IReadOnlyDictionary<string, long> Facts(SyncResponse state, YardContent content, CollectedView collected)
        {
            var facts = new Dictionary<string, long>(StringComparer.Ordinal);
            var layer = YardModels.CurrentLayer(state, content ?? YardContent.Empty);
            if (layer != null)
            {
                facts[BarkConditions.Layer] = layer.Order;
            }

            if (state.Generation != null)
            {
                facts[BarkConditions.Descents] = state.Generation.Descent + 1;
            }

            if (collected == null)
            {
                facts[BarkConditions.Wounded] = (state.Heroes ?? new List<HeroView>()).Count(h => h.Status == Values.Wounded);
                facts[BarkConditions.Fallen] = state.Locks?.PendingDeaths?.Count ?? 0;
                return facts;
            }

            facts[BarkConditions.Deep] = collected.Kind == Values.DeepKind ? 1 : 0;
            facts[BarkConditions.Wounded] = (collected.Returned ?? new List<HeroReturnView>()).Count(r => r.Status == Values.Wounded);
            facts[BarkConditions.Fallen] = collected.Fallen != null ? 1 : 0;
            return facts;
        }
    }
}
