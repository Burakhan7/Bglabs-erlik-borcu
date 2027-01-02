using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using ErlikBorcu.Core.Barks;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Stats;

namespace ErlikBorcu.Core.Content
{
    /// <summary>
    /// ContentBuilder'ın JSON paketinden (content/dist/content.json) yüklenen, değişmez içerik.
    /// Yükleme sırasında her satır tipli modele çevrilir ve tablolar arası başvurular çözülür; eksik alan,
    /// bilinmeyen değer, yinelenen kimlik ya da kırık başvuru <see cref="ContentPackException"/> verir ve
    /// iletisi tabloyu, satırı ve alanı söyler. Listeler kimliğe göre sıralıdır (paketteki satır sırasından
    /// bağımsız, deterministik).
    /// </summary>
    public sealed class ContentPack
    {
        /// <summary>Bu sürümün okuyabildiği paket biçimi (ContentBuilder'daki PackageWriter.FormatVersion).</summary>
        public const int SupportedFormatVersion = 1;

        // CSV'deki Türkçe anahtarlar → kod değerleri.
        private static readonly Dictionary<string, Rarity> RarityKeys = Map(
            ("siradan", Rarity.Common), ("islenmis", Rarity.Wrought), ("nadir", Rarity.Rare),
            ("destan", Rarity.Epic), ("ata", Rarity.Ancestral));

        private static readonly Dictionary<string, ItemSlot> SlotKeys = Map(
            ("silah", ItemSlot.Weapon), ("zirh", ItemSlot.Armor), ("yuzuk", ItemSlot.Ring));

        private static readonly Dictionary<string, TraceKind> TraceKeys = Map(
            ("ata", TraceKind.Ancestor), ("kahraman", TraceKind.Hero));

        private static readonly Dictionary<string, StatType> RoleKeys = Map(
            ("hasar", StatType.Damage), ("dayaniklilik", StatType.Toughness), ("hiz", StatType.Speed));

        private static readonly Dictionary<string, Region> RegionKeys = Map(("tamu", Region.Tamu));

        private static readonly Dictionary<string, HeroKind> HeroKindKeys = Map(
            ("hikayeli", HeroKind.Story), ("sablon", HeroKind.Template));

        private static readonly Dictionary<string, HeroClass> HeroClassKeys = Map(
            ("alp", HeroClass.Vanguard), ("avci", HeroClass.Hunter), ("kam", HeroClass.Shaman), ("kurt", HeroClass.Wolf));

        private static readonly Dictionary<string, GlossaryKind> GlossaryKindKeys = Map(
            ("karakter", GlossaryKind.Character), ("ata", GlossaryKind.Ancestor), ("yer", GlossaryKind.Place),
            ("nesne", GlossaryKind.Object), ("kavram", GlossaryKind.Concept), ("kaynak", GlossaryKind.Resource),
            ("dusman", GlossaryKind.Enemy), ("sinif", GlossaryKind.Class), ("nadirlik", GlossaryKind.Rarity));

        private readonly Dictionary<ItemId, Item> _items;
        private readonly Dictionary<AffixId, Affix> _affixes;
        private readonly Dictionary<LayerId, Layer> _layers;
        private readonly Dictionary<BossId, Boss> _bosses;
        private readonly Dictionary<HeroId, Hero> _heroes;
        private readonly Dictionary<BarkId, Bark> _barks;
        private readonly Dictionary<GlossaryId, GlossaryEntry> _glossary;
        private readonly Dictionary<MemoryId, Memory> _memories;

        private ContentPack(Loader l)
        {
            FormatVersion = l.FormatVersion;
            ContentVersion = l.ContentVersion;
            ContentHash = l.ContentHash;
            Sources = Array.AsReadOnly(l.Sources.ToArray());
            _items = l.Items;
            _affixes = l.Affixes;
            _layers = l.Layers;
            _bosses = l.Bosses;
            _heroes = l.Heroes;
            _barks = l.Barks;
            _glossary = l.Glossary;
            _memories = l.Memories;
            Items = Sorted(_items.Values, (a, b) => a.Id.CompareTo(b.Id));
            Affixes = Sorted(_affixes.Values, (a, b) => a.Id.CompareTo(b.Id));
            Layers = Sorted(_layers.Values, (a, b) => a.Id.CompareTo(b.Id));
            Bosses = Sorted(_bosses.Values, (a, b) => a.Id.CompareTo(b.Id));
            Heroes = Sorted(_heroes.Values, (a, b) => a.Id.CompareTo(b.Id));
            Barks = Sorted(_barks.Values, (a, b) => a.Id.CompareTo(b.Id));
            Glossary = Sorted(_glossary.Values, (a, b) => a.Id.CompareTo(b.Id));
            Memories = Sorted(_memories.Values, (a, b) => a.Id.CompareTo(b.Id));
        }

        public int FormatVersion { get; }

        /// <summary>İçerik sürümü: <see cref="ContentHash"/>'in ilk 12 hanesi.</summary>
        public string ContentVersion { get; }

        /// <summary>Kaynak CSV'lerin SHA-256 özetlerinden hesaplanan içerik özeti (64 hane, küçük harf).</summary>
        public string ContentHash { get; }

        public IReadOnlyList<ContentSource> Sources { get; }

        public IReadOnlyList<Item> Items { get; }

        public IReadOnlyList<Affix> Affixes { get; }

        public IReadOnlyList<Layer> Layers { get; }

        public IReadOnlyList<Boss> Bosses { get; }

        public IReadOnlyList<Hero> Heroes { get; }

        public IReadOnlyList<Bark> Barks { get; }

        public IReadOnlyList<GlossaryEntry> Glossary { get; }

        /// <summary>Ata anıları (anilar.csv), kimliğe göre sıralı.</summary>
        public IReadOnlyList<Memory> Memories { get; }

        /// <summary>Atanın anıları, yazılma sırasıyla (sira). Anısı olmayan ata için boş.</summary>
        public IReadOnlyList<Memory> MemoriesOf(GlossaryId ancestor)
        {
            var list = new List<Memory>();
            foreach (var memory in Memories)
            {
                if (memory.Ancestor.Id == ancestor)
                {
                    list.Add(memory);
                }
            }

            list.Sort((a, b) => a.Order.CompareTo(b.Order));
            return list.AsReadOnly();
        }

        /// <summary>UTF-8 baytlarından yükler (Unity'de TextAsset.bytes, sunucuda dosya).</summary>
        public static ContentPack Load(byte[] utf8Json)
        {
            if (utf8Json == null)
            {
                throw new ArgumentNullException(nameof(utf8Json));
            }

            string text;
            try
            {
                text = new UTF8Encoding(false, true).GetString(utf8Json);
            }
            catch (DecoderFallbackException)
            {
                throw new ContentPackException("İçerik paketi geçerli UTF-8 değil.");
            }

            return Load(text);
        }

        public static ContentPack Load(string json) => new ContentPack(new Loader(JsonReader.Parse(json)));

        public Item GetItem(ItemId id) => Get(_items, id);

        public Affix GetAffix(AffixId id) => Get(_affixes, id);

        public Layer GetLayer(LayerId id) => Get(_layers, id);

        public Boss GetBoss(BossId id) => Get(_bosses, id);

        public Hero GetHero(HeroId id) => Get(_heroes, id);

        public Bark GetBark(BarkId id) => Get(_barks, id);

        public GlossaryEntry GetGlossary(GlossaryId id) => Get(_glossary, id);

        public Memory GetMemory(MemoryId id) => Get(_memories, id);

        public bool TryGetMemory(MemoryId id, out Memory memory) => _memories.TryGetValue(id, out memory!);

        public bool TryGetItem(ItemId id, out Item item) => _items.TryGetValue(id, out item!);

        public bool TryGetAffix(AffixId id, out Affix affix) => _affixes.TryGetValue(id, out affix!);

        public bool TryGetLayer(LayerId id, out Layer layer) => _layers.TryGetValue(id, out layer!);

        public bool TryGetBoss(BossId id, out Boss boss) => _bosses.TryGetValue(id, out boss!);

        public bool TryGetHero(HeroId id, out Hero hero) => _heroes.TryGetValue(id, out hero!);

        public bool TryGetBark(BarkId id, out Bark bark) => _barks.TryGetValue(id, out bark!);

        public bool TryGetGlossary(GlossaryId id, out GlossaryEntry entry) => _glossary.TryGetValue(id, out entry!);

        private static TValue Get<TKey, TValue>(Dictionary<TKey, TValue> table, TKey id)
            where TKey : notnull
        {
            if (table.TryGetValue(id, out var value))
            {
                return value;
            }

            throw new KeyNotFoundException($"İçerik paketinde yok: {id}");
        }

        private static ReadOnlyCollection<T> Sorted<T>(IEnumerable<T> values, Comparison<T> comparison)
        {
            var list = new List<T>(values);
            list.Sort(comparison);
            return list.AsReadOnly();
        }

        private static Dictionary<string, T> Map<T>(params (string Key, T Value)[] pairs)
        {
            var map = new Dictionary<string, T>(StringComparer.Ordinal);
            foreach (var (key, value) in pairs)
            {
                map.Add(key, value);
            }

            return map;
        }

        /// <summary>Paketi okuyup modelleri kuran tek kullanımlık yardımcı.</summary>
        private sealed class Loader
        {
            internal readonly List<ContentSource> Sources = new List<ContentSource>();
            internal readonly Dictionary<ItemId, Item> Items = new Dictionary<ItemId, Item>();
            internal readonly Dictionary<AffixId, Affix> Affixes = new Dictionary<AffixId, Affix>();
            internal readonly Dictionary<LayerId, Layer> Layers = new Dictionary<LayerId, Layer>();
            internal readonly Dictionary<BossId, Boss> Bosses = new Dictionary<BossId, Boss>();
            internal readonly Dictionary<HeroId, Hero> Heroes = new Dictionary<HeroId, Hero>();
            internal readonly Dictionary<BarkId, Bark> Barks = new Dictionary<BarkId, Bark>();
            internal readonly Dictionary<GlossaryId, GlossaryEntry> Glossary = new Dictionary<GlossaryId, GlossaryEntry>();
            internal readonly Dictionary<MemoryId, Memory> Memories = new Dictionary<MemoryId, Memory>();

            internal Loader(JsonValue root)
            {
                if (root.Kind != JsonKind.Object)
                {
                    throw new ContentPackException("İçerik paketi bir JSON nesnesi olmalı.");
                }

                FormatVersion = ReadFormatVersion(root);
                ContentHash = ReadHex(root, "contentHash", 64);
                ContentVersion = ReadHex(root, "contentVersion", 12);
                if (!ContentHash.StartsWith(ContentVersion, StringComparison.Ordinal))
                {
                    throw new ContentPackException("contentVersion, contentHash'in ilk 12 hanesi olmalı.");
                }

                ReadSources(root);

                if (!root.TryGet("tables", out var tables) || tables.Kind != JsonKind.Object)
                {
                    throw new ContentPackException("İçerik paketinde 'tables' nesnesi yok.");
                }

                // Başvurular sırayla çözülür: önce başvurulan tablolar.
                foreach (var row in Rows(tables, "sozluk"))
                {
                    var e = new GlossaryEntry(row.Id(s => new GlossaryId(s)), row.Required("terim"),
                        row.Enum("tur", GlossaryKindKeys), row.Required("tanim"), row.Optional("ingilizce_karsilik"));
                    Add(Glossary, e.Id, e, row);
                }

                foreach (var row in Rows(tables, "kahramanlar"))
                {
                    var kind = row.Enum("tur", HeroKindKeys);
                    var name = row.Optional("ad");
                    if (kind == HeroKind.Story && name == null)
                    {
                        throw row.Error("ad", "hikâyeli kahramanın adı boş olamaz");
                    }

                    var h = new Hero(row.Id(s => new HeroId(s)), name, kind, row.Enum("sinif", HeroClassKeys),
                        row.Required("meslek"), row.Required("dilek"), row.Required("koken_metni"));
                    Add(Heroes, h.Id, h, row);
                }

                foreach (var row in Rows(tables, "esyalar"))
                {
                    var id = row.Id(s => new ItemId(s));
                    var traceKey = row.Optional("iz_turu");
                    var traceKind = traceKey == null ? TraceKind.None : row.Enum("iz_turu", TraceKeys);
                    var owner = row.Optional("iz_sahibi");
                    GlossaryEntry? ancestor = null;
                    Hero? hero = null;
                    switch (traceKind)
                    {
                        case TraceKind.None:
                            if (owner != null)
                            {
                                throw row.Error("iz_sahibi", "iz_turu boşken iz sahibi olamaz");
                            }

                            break;
                        case TraceKind.Ancestor:
                            ancestor = Resolve(Glossary, row.Ref("iz_sahibi", s => new GlossaryId(s)), row, "iz_sahibi", "sozluk");
                            RequireAncestor(ancestor, row, "iz_sahibi");
                            break;
                        case TraceKind.Hero:
                            hero = Resolve(Heroes, row.Ref("iz_sahibi", s => new HeroId(s)), row, "iz_sahibi", "kahramanlar");
                            break;
                    }

                    var item = new Item(id, row.Required("ad"), row.Enum("yuva", SlotKeys), row.Enum("nadirlik", RarityKeys),
                        traceKind, ancestor, hero, row.OptionalRef("set_id", s => new SetId(s)), row.Required("lore_metni"));
                    Add(Items, id, item, row);
                }

                foreach (var row in Rows(tables, "affixler"))
                {
                    var id = row.Id(s => new AffixId(s));
                    var min = Fixed.FromPercent(row.Int("deger_min", int.MinValue));
                    var max = Fixed.FromPercent(row.Int("deger_max", int.MinValue));
                    if (min > max)
                    {
                        throw row.Error("deger_max", "deger_min'den küçük olamaz");
                    }

                    var slots = new List<ItemSlot>();
                    foreach (var key in row.Required("izin_verilen_yuvalar").Split('|'))
                    {
                        if (!SlotKeys.TryGetValue(key, out var slot))
                        {
                            throw row.Error("izin_verilen_yuvalar", $"bilinmeyen yuva \"{key}\"");
                        }

                        if (slots.Contains(slot))
                        {
                            throw row.Error("izin_verilen_yuvalar", $"yinelenen yuva \"{key}\"");
                        }

                        slots.Add(slot);
                    }

                    var affix = new Affix(id, row.Required("ad"), row.Enum("rol", RoleKeys), min, max,
                        slots.AsReadOnly(), row.Int("nadirlik_agirligi", 0));
                    Add(Affixes, id, affix, row);
                }

                foreach (var row in Rows(tables, "bosslar"))
                {
                    var id = row.Id(s => new BossId(s));
                    var glossary = Resolve(Glossary, row.Ref("sozluk_id", s => new GlossaryId(s)), row, "sozluk_id", "sozluk");
                    RequireAncestor(glossary, row, "sozluk_id");
                    var invented = row.Optional("ad_uydurma");
                    if (invented != null && invented != "evet")
                    {
                        throw row.Error("ad_uydurma", $"boş ya da evet olmalı: \"{invented}\"");
                    }

                    var boss = new Boss(id, row.Required("ad"), row.Ref("kat_id", s => new LayerId(s)), glossary,
                        row.Ref("set_id", s => new SetId(s)), row.Required("mekanik_notu"),
                        row.Ref("ganimet_havuzu", s => new LootPoolId(s)), row.Optional("gercek_ad"), invented != null);
                    Add(Bosses, id, boss, row);
                }

                var orders = new Dictionary<int, LayerId>();
                foreach (var row in Rows(tables, "katlar"))
                {
                    var id = row.Id(s => new LayerId(s));
                    var order = row.Int("sira", 1);
                    if (order > 9)
                    {
                        throw row.Error("sira", "1-9 arasında olmalı");
                    }

                    if (orders.TryGetValue(order, out var other))
                    {
                        throw row.Error("sira", $"{order} sırası {other} ile aynı");
                    }

                    orders.Add(order, id);
                    var bossId = row.Ref("boss_id", s => new BossId(s));
                    var boss = Resolve(Bosses, bossId, row, "boss_id", "bosslar");
                    var layer = new Layer(id, order, row.Required("ad"), row.Enum("bolge", RegionKeys),
                        row.Ref("dusman_havuzu", s => new EnemyPoolId(s)), bossId);
                    layer.Link(boss);
                    Add(Layers, id, layer, row);
                }

                // Kat ↔ boss iki yönlü olmalı: bossun kat_id'si, onu boss_id olarak gösteren kat olmalı.
                foreach (var boss in Bosses.Values)
                {
                    if (!Layers.TryGetValue(boss.LayerId, out var layer))
                    {
                        throw new ContentPackException(
                            $"bosslar ({boss.Id}), 'kat_id': kırık başvuru, katlar tablosunda {boss.LayerId} yok.");
                    }

                    if (layer.BossId != boss.Id)
                    {
                        throw new ContentPackException(
                            $"bosslar ({boss.Id}), 'kat_id': {layer.Id} katının boss'u {layer.BossId}, {boss.Id} değil.");
                    }

                    boss.Link(layer);
                }

                // Ata anıları: ata bir katın efendisidir; her atanın sırası 1'den boşluksuz artar.
                var lords = new HashSet<GlossaryId>();
                foreach (var boss in Bosses.Values)
                {
                    lords.Add(boss.Glossary.Id);
                }

                var memoryOrders = new Dictionary<GlossaryId, List<int>>();
                foreach (var row in Rows(tables, "anilar"))
                {
                    var id = row.Id(s => new MemoryId(s));
                    var ancestor = Resolve(Glossary, row.Ref("ata", s => new GlossaryId(s)), row, "ata", "sozluk");
                    RequireAncestor(ancestor, row, "ata");
                    if (!lords.Contains(ancestor.Id))
                    {
                        throw row.Error("ata", $"{ancestor.Id} hiçbir boss'un sözlük kaydı değil");
                    }

                    var order = row.Int("sira", 1);
                    if (!memoryOrders.TryGetValue(ancestor.Id, out var seen))
                    {
                        memoryOrders.Add(ancestor.Id, seen = new List<int>());
                    }

                    if (seen.Contains(order))
                    {
                        throw row.Error("sira", $"{ancestor.Id} için {order} sırası yineleniyor");
                    }

                    seen.Add(order);
                    Add(Memories, id, new Memory(id, ancestor, order, row.Required("metin")), row);
                }

                foreach (var pair in memoryOrders)
                {
                    pair.Value.Sort();
                    for (var i = 0; i < pair.Value.Count; i++)
                    {
                        if (pair.Value[i] != i + 1)
                        {
                            throw new ContentPackException($"anilar: {pair.Key} anılarının sırası 1'den boşluksuz artmalı ({i + 1} eksik).");
                        }
                    }
                }

                foreach (var row in Rows(tables, "replikler"))
                {
                    var id = row.Id(s => new BarkId(s));
                    var speaker = Resolve(Glossary, row.Ref("konusan", s => new GlossaryId(s)), row, "konusan", "sozluk");
                    var tags = new List<string>(row.Required("kanon_etiketleri").Split('|'));
                    if (tags.Contains(string.Empty))
                    {
                        throw row.Error("kanon_etiketleri", "boş etiket");
                    }

                    var condition = row.Optional("kosul");
                    BarkCondition parsed;
                    try
                    {
                        parsed = BarkConditions.Parse(condition);
                    }
                    catch (FormatException e)
                    {
                        throw row.Error("kosul", e.Message);
                    }

                    var bark = new Bark(id, speaker, row.Required("tetikleyici"), condition, parsed, row.Int("agirlik", 0),
                        row.Int("bekleme_sn", 0), row.OptionalInt("bekleme_tetik", 0, 0), row.Required("metin"), tags.AsReadOnly());
                    Add(Barks, id, bark, row);
                }
            }

            internal int FormatVersion { get; }

            internal string ContentVersion { get; }

            internal string ContentHash { get; }

            private static int ReadFormatVersion(JsonValue root)
            {
                if (!root.TryGet("formatVersion", out var v) || v.Kind != JsonKind.Integer)
                {
                    throw new ContentPackException("İçerik paketinde 'formatVersion' tamsayısı yok.");
                }

                if (v.Integer != SupportedFormatVersion)
                {
                    throw new ContentPackException(
                        $"İçerik paketi biçimi {v.Integer}; bu sürüm yalnızca {SupportedFormatVersion} biçimini okur.");
                }

                return (int)v.Integer;
            }

            private static string ReadHex(JsonValue obj, string key, int length)
            {
                if (!obj.TryGet(key, out var v) || v.Kind != JsonKind.String || v.Text!.Length != length || !IsLowerHex(v.Text))
                {
                    throw new ContentPackException($"İçerik paketinde '{key}' {length} haneli küçük harf onaltılık olmalı.");
                }

                return v.Text;
            }

            private void ReadSources(JsonValue root)
            {
                if (!root.TryGet("sources", out var sources) || sources.Kind != JsonKind.Array)
                {
                    throw new ContentPackException("İçerik paketinde 'sources' dizisi yok.");
                }

                foreach (var s in sources.Items!)
                {
                    if (s.Kind != JsonKind.Object || !s.TryGet("file", out var file) || file.Kind != JsonKind.String)
                    {
                        throw new ContentPackException($"JSON {s.Where}: 'sources' öğesinde 'file' yok.");
                    }

                    Sources.Add(new ContentSource(file.Text!, ReadHex(s, "sha256", 64)));
                }
            }

            private static bool IsLowerHex(string s)
            {
                foreach (var c in s)
                {
                    if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')))
                    {
                        return false;
                    }
                }

                return true;
            }

            private static IEnumerable<Row> Rows(JsonValue tables, string name)
            {
                if (!tables.TryGet(name, out var table) || table.Kind != JsonKind.Array)
                {
                    throw new ContentPackException($"İçerik paketinde '{name}' tablosu yok.");
                }

                var rows = new List<Row>();
                for (var i = 0; i < table.Items!.Count; i++)
                {
                    var value = table.Items[i];
                    if (value.Kind != JsonKind.Object)
                    {
                        throw new ContentPackException($"{name}, {i + 1}. satır: JSON nesnesi olmalı (JSON {value.Where}).");
                    }

                    rows.Add(new Row(name, i + 1, value));
                }

                return rows;
            }

            private static void Add<TKey, TValue>(Dictionary<TKey, TValue> table, TKey id, TValue value, Row row)
                where TKey : notnull
            {
                if (table.ContainsKey(id))
                {
                    throw row.Error("id", $"yinelenen kimlik {id}");
                }

                table.Add(id, value);
            }

            private static TValue Resolve<TKey, TValue>(Dictionary<TKey, TValue> table, TKey id, Row row, string column, string targetTable)
                where TKey : notnull
            {
                if (table.TryGetValue(id, out var value))
                {
                    return value;
                }

                throw row.Error(column, $"kırık başvuru, {targetTable} tablosunda {id} yok");
            }

            private static void RequireAncestor(GlossaryEntry entry, Row row, string column)
            {
                if (entry.Kind != GlossaryKind.Ancestor)
                {
                    throw row.Error(column, $"{entry.Id} sözlükte 'ata' türünde olmalı");
                }
            }
        }

        /// <summary>Bir tablo satırı; iletilerde tablo, satır numarası ve kimlik görünür.</summary>
        private sealed class Row
        {
            private readonly string _table;
            private readonly int _number;
            private readonly JsonValue _value;
            private string? _id;

            internal Row(string table, int number, JsonValue value)
            {
                _table = table;
                _number = number;
                _value = value;
            }

            internal ContentPackException Error(string column, string message)
            {
                var id = _id == null ? string.Empty : $" ({_id})";
                return new ContentPackException($"{_table}, {_number}. satır{id}, '{column}': {message}.");
            }

            internal T Id<T>(Func<string, T> create)
            {
                var id = Ref("id", create);
                _id = id!.ToString();
                return id;
            }

            /// <summary>Sütun pakette olmalı; değeri boşsa null.</summary>
            internal string? Optional(string column)
            {
                if (!_value.TryGet(column, out var v))
                {
                    throw Error(column, "eksik alan");
                }

                if (v.Kind != JsonKind.String)
                {
                    throw Error(column, "metin olmalı");
                }

                return v.Text!.Length == 0 ? null : v.Text;
            }

            internal string Required(string column) => Optional(column) ?? throw Error(column, "boş olamaz");

            internal T Ref<T>(string column, Func<string, T> create)
            {
                var text = Required(column);
                try
                {
                    return create(text);
                }
                catch (ArgumentException e)
                {
                    throw Error(column, e.Message);
                }
            }

            internal T? OptionalRef<T>(string column, Func<string, T> create)
                where T : struct =>
                Optional(column) == null ? (T?)null : Ref(column, create);

            internal int Int(string column, int min)
            {
                var text = Required(column);
                if (!int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
                {
                    throw Error(column, $"tamsayı olmalı: \"{text}\"");
                }

                if (value < min)
                {
                    throw Error(column, $"en az {min} olmalı: {value}");
                }

                return value;
            }

            /// <summary>Sütun pakette olmalı; boşsa <paramref name="empty"/>.</summary>
            internal int OptionalInt(string column, int min, int empty) => Optional(column) == null ? empty : Int(column, min);

            internal T Enum<T>(string column, Dictionary<string, T> keys)
            {
                var text = Required(column);
                if (keys.TryGetValue(text, out var value))
                {
                    return value;
                }

                var allowed = new List<string>(keys.Keys);
                allowed.Sort(StringComparer.Ordinal);
                throw Error(column, $"bilinmeyen değer \"{text}\" (izin verilenler: {string.Join(", ", allowed)})");
            }
        }
    }
}
