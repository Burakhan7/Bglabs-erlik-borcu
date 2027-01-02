using System;
using System.Collections.Generic;
using ErlikBorcu.Core.Barks;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Stats;

namespace ErlikBorcu.Core.Content
{
    // Sayısal değerler kayıtlı veride kullanılabilir: değiştirilmez, yeni değer sona eklenir.
    // CSV'deki Türkçe anahtarlar (siradan, silah…) ContentPack'teki eşleme tablolarındadır.

    /// <summary>Nadirlik, düşükten yükseğe: siradan, islenmis, nadir, destan, ata.</summary>
    public enum Rarity
    {
        Common = 0,
        Wrought = 1,
        Rare = 2,
        Epic = 3,
        Ancestral = 4,
    }

    /// <summary>Yuva: silah, zirh, yuzuk.</summary>
    public enum ItemSlot
    {
        Weapon = 0,
        Armor = 1,
        Ring = 2,
    }

    /// <summary>Eşyadaki iz: yok (boş), ata, kahraman.</summary>
    public enum TraceKind
    {
        None = 0,
        Ancestor = 1,
        Hero = 2,
    }

    /// <summary>Bölge: tamu.</summary>
    public enum Region
    {
        Tamu = 0,
    }

    /// <summary>Kahraman türü: hikayeli (elle yazılmış) ya da sablon.</summary>
    public enum HeroKind
    {
        Story = 0,
        Template = 1,
    }

    /// <summary>Kahraman sınıfı (sözlükteki İngilizce karşılıklar): alp, avci, kam, kurt.</summary>
    public enum HeroClass
    {
        Vanguard = 0,
        Hunter = 1,
        Shaman = 2,
        Wolf = 3,
    }

    /// <summary>Sözlük terimi türü: karakter, ata, yer, nesne, kavram, kaynak, dusman, sinif, nadirlik.</summary>
    public enum GlossaryKind
    {
        Character = 0,
        Ancestor = 1,
        Place = 2,
        Object = 3,
        Concept = 4,
        Resource = 5,
        Enemy = 6,
        Class = 7,
        Rarity = 8,
    }

    /// <summary>Paketin hangi CSV'den üretildiği.</summary>
    public sealed class ContentSource
    {
        internal ContentSource(string file, string sha256)
        {
            File = file;
            Sha256 = sha256;
        }

        public string File { get; }

        public string Sha256 { get; }
    }

    /// <summary>sozluk.csv satırı.</summary>
    public sealed class GlossaryEntry
    {
        internal GlossaryEntry(GlossaryId id, string term, GlossaryKind kind, string definition, string? englishTerm)
        {
            Id = id;
            Term = term;
            Kind = kind;
            Definition = definition;
            EnglishTerm = englishTerm;
        }

        public GlossaryId Id { get; }

        public string Term { get; }

        public GlossaryKind Kind { get; }

        public string Definition { get; }

        /// <summary>Sabit İngilizce karşılık; henüz karara bağlanmadıysa null.</summary>
        public string? EnglishTerm { get; }
    }

    /// <summary>kahramanlar.csv satırı.</summary>
    public sealed class Hero
    {
        internal Hero(HeroId id, string? name, HeroKind kind, HeroClass heroClass, string profession, string wish, string origin)
        {
            Id = id;
            Name = name;
            Kind = kind;
            Class = heroClass;
            Profession = profession;
            Wish = wish;
            Origin = origin;
        }

        public HeroId Id { get; }

        /// <summary>Hikâyeli kahramanda dolu; şablonda null (ad havuzdan üretilir).</summary>
        public string? Name { get; }

        public HeroKind Kind { get; }

        public HeroClass Class { get; }

        /// <summary>meslek</summary>
        public string Profession { get; }

        /// <summary>dilek; şablonda <c>{dilek_havuzu}</c>.</summary>
        public string Wish { get; }

        /// <summary>koken_metni</summary>
        public string Origin { get; }
    }

    /// <summary>esyalar.csv satırı.</summary>
    public sealed class Item
    {
        internal Item(ItemId id, string name, ItemSlot slot, Rarity rarity, TraceKind traceKind,
            GlossaryEntry? traceAncestor, Hero? traceHero, SetId? setId, string lore)
        {
            Id = id;
            Name = name;
            Slot = slot;
            Rarity = rarity;
            TraceKind = traceKind;
            TraceAncestor = traceAncestor;
            TraceHero = traceHero;
            SetId = setId;
            Lore = lore;
        }

        public ItemId Id { get; }

        public string Name { get; }

        public ItemSlot Slot { get; }

        public Rarity Rarity { get; }

        public TraceKind TraceKind { get; }

        /// <summary>İz bir ataya aitse sözlükteki atası (tür: ata); değilse null.</summary>
        public GlossaryEntry? TraceAncestor { get; }

        /// <summary>İz bir kahramana aitse o kahraman; değilse null.</summary>
        public Hero? TraceHero { get; }

        /// <summary>Ata setinin kimliği; set parçası değilse null.</summary>
        public SetId? SetId { get; }

        public string Lore { get; }
    }

    /// <summary>
    /// affixler.csv satırı. Değer aralığı CSV'de tam yüzde puanıdır; burada <see cref="Fixed"/> kesir olarak
    /// tutulur (3 → 0.03, <c>Fixed.FromPercent</c> ile).
    /// </summary>
    public sealed class Affix
    {
        internal Affix(AffixId id, string name, StatType stat, Fixed valueMin, Fixed valueMax,
            IReadOnlyList<ItemSlot> allowedSlots, int rarityWeight)
        {
            Id = id;
            Name = name;
            Stat = stat;
            ValueMin = valueMin;
            ValueMax = valueMax;
            AllowedSlots = allowedSlots;
            RarityWeight = rarityWeight;
        }

        public AffixId Id { get; }

        public string Name { get; }

        /// <summary>rol: hasar → Damage, dayaniklilik → Toughness, hiz → Speed.</summary>
        public StatType Stat { get; }

        public Fixed ValueMin { get; }

        public Fixed ValueMax { get; }

        /// <summary>izin_verilen_yuvalar, CSV'deki sırayla.</summary>
        public IReadOnlyList<ItemSlot> AllowedSlots { get; }

        /// <summary>nadirlik_agirligi: göreli çıkma ağırlığı.</summary>
        public int RarityWeight { get; }
    }

    /// <summary>katlar.csv satırı (sözlükte Kat = Layer).</summary>
    public sealed class Layer
    {
        internal Layer(LayerId id, int order, string name, Region region, EnemyPoolId enemyPoolId, BossId bossId)
        {
            Id = id;
            Order = order;
            Name = name;
            Region = region;
            EnemyPoolId = enemyPoolId;
            BossId = bossId;
        }

        public LayerId Id { get; }

        /// <summary>sira: 1-9.</summary>
        public int Order { get; }

        public string Name { get; }

        public Region Region { get; }

        public EnemyPoolId EnemyPoolId { get; }

        public BossId BossId { get; }

        /// <summary>Katın efendisi; yükleme sırasında çözülür.</summary>
        public Boss Boss { get; private set; } = null!;

        /// <summary>
        /// Katın dalga düzeni (düşman havuzu), sırayla (F3-08). Derinlik dalgalara eşit bölünür
        /// (<see cref="Expeditions.ExpeditionWaves"/>). Dalgası olmayan kat bu dikey dilimde oynanmaz.
        /// </summary>
        public IReadOnlyList<Wave> Waves { get; private set; } = Array.Empty<Wave>();

        internal void Link(Boss boss) => Boss = boss;

        internal void Link(IReadOnlyList<Wave> waves) => Waves = waves;
    }

    /// <summary>kormoslar.csv satırı: katın sıradan düşmanı (F3-08). Statlar yer tutucudur; sefer kuralı henüz kullanmaz.</summary>
    public sealed class Kormos
    {
        internal Kormos(KormosId id, GlossaryEntry glossary, LayerId layerId, int damage, int toughness, int speed, int maxHp)
        {
            Id = id;
            Glossary = glossary;
            LayerId = layerId;
            Damage = damage;
            Toughness = toughness;
            Speed = speed;
            MaxHp = maxHp;
        }

        public KormosId Id { get; }

        /// <summary>Sözlükteki adı (tür: düşman).</summary>
        public GlossaryEntry Glossary { get; }

        public string Name => Glossary.Term;

        public LayerId LayerId { get; }

        public int Damage { get; }

        public int Toughness { get; }

        public int Speed { get; }

        public int MaxHp { get; }
    }

    /// <summary>dalgalar.csv satırı: katın düşman havuzundaki bir dalga ve içindeki kormoslar (F3-08).</summary>
    public sealed class Wave
    {
        internal Wave(WaveId id, EnemyPoolId pool, int order, IReadOnlyList<Kormos> kormos)
        {
            Id = id;
            Pool = pool;
            Order = order;
            Kormos = kormos;
        }

        public WaveId Id { get; }

        public EnemyPoolId Pool { get; }

        /// <summary>sira: katın dalgaları arasında (1'den).</summary>
        public int Order { get; }

        /// <summary>Dalgadaki kormoslar, tablodaki sırayla (aynı tür birden çok kez olabilir).</summary>
        public IReadOnlyList<Kormos> Kormos { get; }
    }

    /// <summary>boss_hamleleri.csv satırı: boss'un savaş hamlesi (F3-08). Kod savaş kaydına ve sonuç hash'ine girer.</summary>
    public sealed class BossMoveEntry
    {
        internal BossMoveEntry(BossMoveId id, int order, string code, GlossaryEntry glossary, Combat.BossMoveKind kind, int weight, int powerPercent)
        {
            Id = id;
            Order = order;
            Code = code;
            Glossary = glossary;
            Kind = kind;
            Weight = weight;
            PowerPercent = powerPercent;
        }

        public BossMoveId Id { get; }

        public int Order { get; }

        /// <summary>kod: olay kaydındaki ad (ör. golden_claw).</summary>
        public string Code { get; }

        /// <summary>Hamlenin adı, sözlükten.</summary>
        public GlossaryEntry Glossary { get; }

        public Combat.BossMoveKind Kind { get; }

        public int Weight { get; }

        /// <summary>guc, tam yüzde: vuruşta hasar çarpanı, güçlenmede yığın başına hasar yüzdesi.</summary>
        public int PowerPercent { get; }
    }

    /// <summary>Boss'un savaş statları ve hamleleri (bosslar.csv hasar, dayaniklilik, hiz, can + boss_hamleleri.csv).</summary>
    public sealed class BossCombat
    {
        internal BossCombat(int damage, int toughness, int speed, int maxHp, IReadOnlyList<BossMoveEntry> moves)
        {
            Damage = damage;
            Toughness = toughness;
            Speed = speed;
            MaxHp = maxHp;
            Moves = moves;
        }

        public int Damage { get; }

        public int Toughness { get; }

        public int Speed { get; }

        public int MaxHp { get; }

        /// <summary>Hamleler, sira ile (seçim bu sırayla birikimli ağırlıktan yapılır).</summary>
        public IReadOnlyList<BossMoveEntry> Moves { get; }
    }

    /// <summary>Yüzleşmenin bölümü (yuzlesmeler.bolum).</summary>
    public enum ConfrontationSection
    {
        /// <summary>sahne: PC'deki tam yüzleşme (6-10 satır).</summary>
        Scene = 0,

        /// <summary>ozet: aynı yüzleşmenin mobil özeti (1-2 satır).</summary>
        Summary = 1,

        /// <summary>karsilama: Redescent'te sahnenin yerine gelen karşılama.</summary>
        Greeting = 2,
    }

    /// <summary>Redescent karşılamasının durumu (yuzlesmeler.durum). Hangisinin geleceğine sunucu karar verir.</summary>
    public enum GreetingSituation
    {
        /// <summary>ikinci_inis: "Yine mi sen?"</summary>
        SecondDescent = 0,

        /// <summary>sonraki_inis: üçüncü ve sonraki inişte ata susar.</summary>
        LaterDescent = 1,

        /// <summary>benzer: Erlik ataya benzemiş ("Sen de benim gibisin.").</summary>
        Resembling = 2,
    }

    /// <summary>yuzlesmeler.csv satırı: bir atanın yüzleşmesinden bir satır (F3-08).</summary>
    public sealed class ConfrontationLine
    {
        internal ConfrontationLine(ConfrontationLineId id, GlossaryEntry ancestor, ConfrontationSection section, GreetingSituation? situation,
            int order, GlossaryEntry? speaker, string text)
        {
            Id = id;
            Ancestor = ancestor;
            Section = section;
            Situation = situation;
            Order = order;
            Speaker = speaker;
            Text = text;
        }

        public ConfrontationLineId Id { get; }

        public GlossaryEntry Ancestor { get; }

        public ConfrontationSection Section { get; }

        /// <summary>Yalnızca karşılamada.</summary>
        public GreetingSituation? Situation { get; }

        public int Order { get; }

        /// <summary>Konuşan (sözlükten); boşsa anlatım (sahne notu).</summary>
        public GlossaryEntry? Speaker { get; }

        public string Text { get; }
    }

    /// <summary>bosslar.csv satırı.</summary>
    public sealed class Boss
    {
        internal Boss(BossId id, string name, LayerId layerId, GlossaryEntry glossary, SetId setId, string mechanicNote,
            LootPoolId lootPoolId, string? realName, bool nameInvented)
        {
            RealName = realName;
            NameInvented = nameInvented;
            Id = id;
            Name = name;
            LayerId = layerId;
            Glossary = glossary;
            SetId = setId;
            MechanicNote = mechanicNote;
            LootPoolId = lootPoolId;
        }

        public BossId Id { get; }

        public string Name { get; }

        public LayerId LayerId { get; }

        /// <summary>Oturduğu kat; yükleme sırasında çözülür.</summary>
        public Layer Layer { get; private set; } = null!;

        /// <summary>Sözlükteki kaydı (tür: ata); repliklerde konuşan olarak bu kullanılır.</summary>
        public GlossaryEntry Glossary { get; }

        public SetId SetId { get; }

        public string MechanicNote { get; }

        public LootPoolId LootPoolId { get; }

        /// <summary>gercek_ad: atanın Earth'teki adı; Ledger'ın ata anısı sayfasında açılır (F3-07). Boşsa null.</summary>
        public string? RealName { get; }

        /// <summary>ad_uydurma: gerçek ad oyun için uyduruldu; defterde "Blackblood'un kayıtlarından" diye geçer.</summary>
        public bool NameInvented { get; }

        /// <summary>Savaş statları ve hamleleri (F3-08); içerikte yoksa null ve boss'la savaşılamaz.</summary>
        public BossCombat? Combat { get; private set; }

        internal void Link(Layer layer) => Layer = layer;

        internal void Link(BossCombat combat) => Combat = combat;
    }

    /// <summary>
    /// anilar.csv satırı: bir atanın bir anısı (F3-07). İzli eşya eritilince atanın sıradaki anısı Ledger of Debt'e sayfa
    /// olarak yazılır; sıra 1'den boşluksuz artar.
    /// </summary>
    public sealed class Memory
    {
        internal Memory(MemoryId id, GlossaryEntry ancestor, int order, string text)
        {
            Id = id;
            Ancestor = ancestor;
            Order = order;
            Text = text;
        }

        public MemoryId Id { get; }

        /// <summary>Anısı olan ata (sözlük türü ata; bir katın efendisi).</summary>
        public GlossaryEntry Ancestor { get; }

        /// <summary>sira: atanın anıları arasında yazılma sırası (1'den).</summary>
        public int Order { get; }

        public string Text { get; }
    }

    /// <summary>replikler.csv satırı.</summary>
    public sealed class Bark
    {
        /// <summary>Satış içeren satırın kanon etiketi (kural 16). Böyle bir satır hiçbir hikâye karakterine verilmez.</summary>
        public const string SalesTag = "satis";

        /// <summary>
        /// Hikâye anı tetikleyicilerinin ön eki (F3-04, giriş: <c>on_intro_name</c>, <c>on_intro_first_melt</c>). Bunlar
        /// kanondaki sabit satırlardır: tetikleyici başına tek satır, tek hitap (giriş Er'e söylenir). Çeşitleme ve hitap
        /// kuralları (replik-sayisi, eksik-hitap) bunlara uygulanmaz.
        /// </summary>
        public const string StoryTriggerPrefix = "on_intro_";

        /// <summary>Tetikleyici bir hikâye anının mı (<see cref="StoryTriggerPrefix"/>).</summary>
        public static bool IsStoryTrigger(string trigger) =>
            trigger != null && trigger.StartsWith(StoryTriggerPrefix, System.StringComparison.Ordinal);

        internal Bark(BarkId id, GlossaryEntry speaker, string trigger, string? condition, BarkCondition conditions, int weight,
            int cooldownSeconds, int cooldownTriggers, string text, IReadOnlyList<string> canonTags)
        {
            Id = id;
            Speaker = speaker;
            Trigger = trigger;
            Condition = condition;
            Conditions = conditions;
            Weight = weight;
            CooldownSeconds = cooldownSeconds;
            CooldownTriggers = cooldownTriggers;
            Text = text;
            CanonTags = canonTags;
            IsSales = ((IList<string>)canonTags).Contains(SalesTag);
        }

        public BarkId Id { get; }

        /// <summary>konusan: sözlükteki karakter.</summary>
        public GlossaryEntry Speaker { get; }

        /// <summary>tetikleyici: kodun yayınladığı olay (on_item_melt…).</summary>
        public string Trigger { get; }

        /// <summary>kosul sütununun metni; boşsa null = her zaman.</summary>
        public string? Condition { get; }

        /// <summary>kosul, ayrıştırılmış: hitap (yoksa her hitap) ve bağlam koşulları (<see cref="BarkConditions"/>).</summary>
        public BarkCondition Conditions { get; }

        public int Weight { get; }

        /// <summary>bekleme_sn: aynı satır yeniden gelmeden önce geçmesi gereken süre (sunucu saatiyle, saniye).</summary>
        public int CooldownSeconds { get; }

        /// <summary>bekleme_tetik: aynı satır, kendi tetikleyicisinin bu kadar tetiklenmesi geçmeden yeniden gelmez (0 = hemen gelebilir).</summary>
        public int CooldownTriggers { get; }

        /// <summary>Satış etiketli mi (<see cref="SalesTag"/>).</summary>
        public bool IsSales { get; }

        public string Text { get; }

        public IReadOnlyList<string> CanonTags { get; }
    }
}
