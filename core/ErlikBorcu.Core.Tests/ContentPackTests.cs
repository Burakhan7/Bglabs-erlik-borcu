using System.Text;
using System.Text.Json.Nodes;
using ErlikBorcu.Core.Barks;
using ErlikBorcu.Core.Content;
using ErlikBorcu.Core.Lineage;
using ErlikBorcu.Core.Numerics;
using ErlikBorcu.Core.Random;
using ErlikBorcu.Core.Stats;
using Builder = ErlikBorcu.ContentBuilder;

namespace ErlikBorcu.Core.Tests;

public class ContentPackTests
{
    /// <summary>Unity'nin okuduğu kopya; ContentBuilder çıktısıyla bayt bayt aynı olmalı.</summary>
    internal const string UnityCopy = "client/Assets/Resources/Content/content.json";

    internal static readonly Lazy<byte[]> RealPackBytes = new(BuildRealPack);

    private static string RealJson => Encoding.UTF8.GetString(RealPackBytes.Value);

    // ---- Repodaki gerçek CSV'ler ----

    [Fact]
    public void RealPack_Loads_AndEveryTableHasTheCsvRowCount()
    {
        var pack = ContentPack.Load(RealPackBytes.Value);
        var csv = Builder.Validator.Load(Path.Combine(Repo.Root, "content", "sheets"), "content/sheets").Tables
            .ToDictionary(t => t.Schema.Name, t => t.Rows.Count);

        Assert.Equal(12, csv.Count);
        Assert.Equal(csv["anilar"], pack.Memories.Count);
        Assert.Equal(csv["kormoslar"], pack.Kormos.Count);
        Assert.Equal(csv["dalgalar"], pack.Waves.Count);
        Assert.Equal(csv["yuzlesmeler"], pack.ConfrontationLines.Count);
        Assert.Equal(csv["boss_hamleleri"], pack.Bosses.Sum(b => b.Combat?.Moves.Count ?? 0));
        Assert.Equal(csv["esyalar"], pack.Items.Count);
        Assert.Equal(csv["affixler"], pack.Affixes.Count);
        Assert.Equal(csv["katlar"], pack.Layers.Count);
        Assert.Equal(csv["bosslar"], pack.Bosses.Count);
        Assert.Equal(csv["kahramanlar"], pack.Heroes.Count);
        Assert.Equal(csv["replikler"], pack.Barks.Count);
        Assert.Equal(csv["sozluk"], pack.Glossary.Count);
        Assert.All(csv.Values, n => Assert.True(n > 0));
    }

    [Fact]
    public void RealPack_ExposesVersionHashAndSources()
    {
        var pack = ContentPack.Load(RealJson);
        var json = JsonNode.Parse(RealJson)!;

        Assert.Equal(1, pack.FormatVersion);
        Assert.Equal((string)json["contentHash"]!, pack.ContentHash);
        Assert.Equal((string)json["contentVersion"]!, pack.ContentVersion);
        Assert.Equal(64, pack.ContentHash.Length);
        Assert.Equal(pack.ContentHash[..12], pack.ContentVersion);
        Assert.Equal(12, pack.Sources.Count);
        Assert.Contains(pack.Sources, s => s.File == "esyalar.csv" && s.Sha256.Length == 64);
    }

    [Fact]
    public void RealPack_ResolvesReferencesBetweenTables()
    {
        var pack = ContentPack.Load(RealJson);

        foreach (var item in pack.Items)
        {
            Assert.Equal(item.TraceKind == TraceKind.Ancestor, item.TraceAncestor != null);
            Assert.Equal(item.TraceKind == TraceKind.Hero, item.TraceHero != null);
            Assert.Same(item, pack.GetItem(item.Id));
        }

        foreach (var layer in pack.Layers)
        {
            Assert.Same(pack.GetBoss(layer.BossId), layer.Boss);
            Assert.Same(layer, layer.Boss.Layer);
        }

        foreach (var boss in pack.Bosses)
        {
            Assert.Equal(GlossaryKind.Ancestor, boss.Glossary.Kind);
            Assert.Same(pack.GetGlossary(boss.Glossary.Id), boss.Glossary);
        }

        Assert.All(pack.Barks, b => Assert.Same(pack.GetGlossary(b.Speaker.Id), b.Speaker));

        var ring = pack.GetItem(new ItemId("item_0001"));
        Assert.Equal(ItemSlot.Ring, ring.Slot);
        Assert.Equal(Rarity.Ancestral, ring.Rarity);
        Assert.Equal(new GlossaryId("soz_0012"), ring.TraceAncestor!.Id);
        Assert.Equal(new SetId("set_0001"), ring.SetId);
        Assert.Null(pack.GetItem(new ItemId("item_0003")).SetId);

        var template = pack.GetHero(new HeroId("hero_0003"));
        Assert.Equal(HeroKind.Template, template.Kind);
        Assert.Null(template.Name);
        Assert.Equal(HeroClass.Hunter, template.Class);
    }

    [Fact]
    public void RealPack_AffixRolesMapToStatTypes_AndValuesArePercentPoints()
    {
        var pack = ContentPack.Load(RealJson);
        var csv = Builder.Validator.Load(Path.Combine(Repo.Root, "content", "sheets"), "content/sheets").Tables
            .Single(t => t.Schema.Name == "affixler").Rows;
        var roles = new Dictionary<string, StatType>
        {
            ["hasar"] = StatType.Damage, ["dayaniklilik"] = StatType.Toughness, ["hiz"] = StatType.Speed,
        };

        foreach (var row in csv)
        {
            var affix = pack.GetAffix(new AffixId(row["id"]));
            Assert.Equal(roles[row["rol"]], affix.Stat);
            // Tam yüzde puanı → kesir: 1 puan = 0.01 = 10 000 ham değer.
            Assert.Equal(long.Parse(row["deger_min"]) * 10_000, affix.ValueMin.Raw);
            Assert.Equal(long.Parse(row["deger_max"]) * 10_000, affix.ValueMax.Raw);
        }
    }

    /// <summary>
    /// Girişin Crow satırları (F3-04, Kurgu İncili › Night of Inheritance): replik motorundan, birebir kanon metni, hitap Er
    /// (ilk kuşak 20 Blackening). Hangi seed'le olursa olsun aynı satır gelir: tetikleyici başına tek satır.
    /// </summary>
    [Theory]
    [InlineData("on_intro_name", "Adın artık Erlik. Ama ben sana bir süre daha Er diyeceğim.\nUnvan giyilir; daha omzuna oturmadı.")]
    [InlineData("on_intro_first_melt", "Gördün mü? Bir satır daha ödendi.")]
    public void RealPack_IntroCrowLines_AreTheCanonText(string trigger, string text)
    {
        var pack = ContentPack.Load(RealJson);
        var address = BlackeningTiers.AddressOf(BlackeningTiers.TierOf(Blackening.FirstGeneration().Value));
        Assert.Equal(CrowAddress.Er, address);
        Assert.Single(pack.Barks, b => b.Trigger == trigger);
        for (ulong seed = 0; seed < 50; seed++)
        {
            var result = BarkEngine.SelectCrow(pack, trigger, new BarkContext(address, null, 0), BarkHistory.Empty, new BarkSeed(seed));
            Assert.Equal(text, result.Line!.Text);
        }

        // Başka hitapta girişin satırı yoktur (giriş yalnızca ilk kuşakta, Er'e).
        Assert.True(BarkEngine.SelectCrow(pack, trigger, new BarkContext(CrowAddress.Erlik, null, 0), BarkHistory.Empty, new BarkSeed(1)).IsSilent);
    }

    [Fact]
    public void UnityCopy_IsUpToDate()
    {
        var path = Path.Combine(Repo.Root, UnityCopy);
        Assert.True(File.Exists(path), $"{UnityCopy} yok.");
        Assert.True(
            RealPackBytes.Value.AsSpan().SequenceEqual(File.ReadAllBytes(path)),
            $"{UnityCopy} güncel değil. Yeniden üret: dotnet run --project tools/ErlikBorcu.ContentBuilder -- build --out {UnityCopy}");
    }

    // ---- Kesirli değerler Fixed'e ----

    [Theory]
    [InlineData("3", "8", 30_000L, 80_000L)]           // %3–%8
    [InlineData("15", "100", 150_000L, 1_000_000L)]    // %15–%100
    [InlineData("-5", "0", -50_000L, 0L)]              // −%5–%0
    [InlineData("1", "250", 10_000L, 2_500_000L)]      // %1–%250
    public void AffixPercentPoints_ConvertToFixedRaw(string min, string max, long rawMin, long rawMax)
    {
        var pack = ContentPack.Load(Mutate(j =>
        {
            j["tables"]!["affixler"]![0]!["deger_min"] = min;
            j["tables"]!["affixler"]![0]!["deger_max"] = max;
        }));

        var affix = pack.GetAffix(new AffixId((string)JsonNode.Parse(RealJson)!["tables"]!["affixler"]![0]!["id"]!));
        Assert.Equal(rawMin, affix.ValueMin.Raw);
        Assert.Equal(rawMax, affix.ValueMax.Raw);
        Assert.Equal(Fixed.FromPercent(long.Parse(min)), affix.ValueMin);
    }

    // ---- Determinizm ----

    [Fact]
    public void LoadingTwice_GivesTheSameResult()
    {
        Assert.Equal(Dump(ContentPack.Load(RealJson)), Dump(ContentPack.Load(RealPackBytes.Value)));
    }

    [Fact]
    public void RowOrderInThePack_DoesNotChangeTheResult()
    {
        var reversed = Mutate(j =>
        {
            foreach (var table in j["tables"]!.AsObject().ToArray())
            {
                var rows = table.Value!.AsArray().Select(r => r!.DeepClone()).Reverse().ToArray();
                j["tables"]![table.Key] = new JsonArray(rows);
            }
        });

        Assert.Equal(Dump(ContentPack.Load(RealJson)), Dump(ContentPack.Load(reversed)));
        Assert.Equal(
            ContentPack.Load(RealJson).Items.Select(i => i.Id.Value).OrderBy(v => v, StringComparer.Ordinal),
            ContentPack.Load(reversed).Items.Select(i => i.Id.Value));
    }

    // ---- Açık hatalar ----

    [Fact]
    public void BrokenReference_IsAClearError()
    {
        var e = LoadFails(j => j["tables"]!["bosslar"]![0]!["sozluk_id"] = "soz_9999");
        Assert.Contains("bosslar, 1. satır", e.Message);
        Assert.Contains("'sozluk_id'", e.Message);
        Assert.Contains("kırık başvuru", e.Message);
        Assert.Contains("soz_9999", e.Message);

        e = LoadFails(j => j["tables"]!["katlar"]![1]!["boss_id"] = "boss_0404");
        Assert.Contains("katlar, 2. satır", e.Message);
        Assert.Contains("boss_0404", e.Message);

        e = LoadFails(j => j["tables"]!["esyalar"]![0]!["iz_sahibi"] = "soz_0404");
        Assert.Contains("'iz_sahibi'", e.Message);

        e = LoadFails(j => j["tables"]!["replikler"]![0]!["konusan"] = "soz_0404");
        Assert.Contains("'konusan'", e.Message);
    }

    [Fact]
    public void MissingField_IsAClearError()
    {
        var e = LoadFails(j => j["tables"]!["esyalar"]![1]!.AsObject().Remove("nadirlik"));
        Assert.Contains("esyalar, 2. satır", e.Message);
        Assert.Contains("'nadirlik'", e.Message);
        Assert.Contains("eksik alan", e.Message);

        e = LoadFails(j => j["tables"]!["affixler"]![0]!["deger_min"] = "");
        Assert.Contains("'deger_min'", e.Message);
        Assert.Contains("boş olamaz", e.Message);

        e = LoadFails(j => j.AsObject().Remove("contentHash"));
        Assert.Contains("contentHash", e.Message);

        e = LoadFails(j => j["tables"]!.AsObject().Remove("katlar"));
        Assert.Contains("'katlar' tablosu yok", e.Message);
    }

    [Fact]
    public void UnknownRarity_IsAClearError()
    {
        var e = LoadFails(j => j["tables"]!["esyalar"]![0]!["nadirlik"] = "efsane");
        Assert.Contains("'nadirlik'", e.Message);
        Assert.Contains("bilinmeyen değer \"efsane\"", e.Message);
        Assert.Contains("ata, destan, islenmis, nadir, siradan", e.Message);
    }

    [Fact]
    public void Rarity_UsesTheApprovedNamesInOrder()
    {
        // Onaylı ad listesi: İşlenmiş = Wrought. Sayısal değerler kayıtlı veride kullanılır, değişmez.
        Assert.Equal(new[] { "Common", "Wrought", "Rare", "Epic", "Ancestral" }, Enum.GetNames(typeof(Rarity)));
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, Enum.GetValues(typeof(Rarity)).Cast<int>().ToArray());

        var keys = new[] { ("siradan", Rarity.Common), ("islenmis", Rarity.Wrought), ("nadir", Rarity.Rare), ("destan", Rarity.Epic), ("ata", Rarity.Ancestral) };
        foreach (var (key, rarity) in keys)
        {
            var pack = ContentPack.Load(Mutate(j => j["tables"]!["esyalar"]![2]!["nadirlik"] = key));
            Assert.Equal(rarity, pack.GetItem(new ItemId((string)JsonNode.Parse(RealJson)!["tables"]!["esyalar"]![2]!["id"]!)).Rarity);
        }
    }

    [Theory]
    [InlineData("affixler", "rol", "zeka")]
    [InlineData("affixler", "izin_verilen_yuvalar", "silah|kalkan")]
    [InlineData("esyalar", "yuva", "kask")]
    [InlineData("kahramanlar", "sinif", "buyucu")]
    [InlineData("katlar", "bolge", "cennet")]
    [InlineData("sozluk", "tur", "renk")]
    public void UnknownEnumValues_AreClearErrors(string table, string column, string value)
    {
        var e = LoadFails(j => j["tables"]![table]![0]![column] = value);
        Assert.Contains($"{table}, 1. satır", e.Message);
        Assert.Contains($"'{column}'", e.Message);
    }

    [Fact]
    public void OtherInvalidContent_IsAClearError()
    {
        Assert.Contains("yinelenen kimlik", LoadFails(j =>
            j["tables"]!["esyalar"]![1]!["id"] = (string)j["tables"]!["esyalar"]![0]!["id"]!).Message);
        Assert.Contains("ItemId 'item_…' biçiminde", LoadFails(j => j["tables"]!["esyalar"]![0]!["id"] = "esya_1").Message);
        Assert.Contains("tamsayı olmalı", LoadFails(j => j["tables"]!["affixler"]![0]!["deger_min"] = "2.5").Message);
        Assert.Contains("deger_min'den küçük", LoadFails(j =>
        {
            j["tables"]!["affixler"]![0]!["deger_min"] = "9";
            j["tables"]!["affixler"]![0]!["deger_max"] = "3";
        }).Message);
        Assert.Contains("'ata' türünde olmalı", LoadFails(j => j["tables"]!["bosslar"]![0]!["sozluk_id"] = "soz_0001").Message);
        Assert.Contains("katının boss'u", LoadFails(j =>
        {
            j["tables"]!["bosslar"]![0]!["kat_id"] = (string)j["tables"]!["katlar"]![1]!["id"]!;
        }).Message);
        Assert.Contains("hikâyeli kahramanın adı", LoadFails(j => j["tables"]!["kahramanlar"]![0]!["ad"] = "").Message);
        Assert.Contains("biçimi 2", LoadFails(j => j["formatVersion"] = 2).Message);
        Assert.Contains("contentVersion", LoadFails(j => j["contentVersion"] = "000000000000").Message);
        Assert.Contains("boş ya da evet", LoadFails(j => j["tables"]!["bosslar"]![0]!["ad_uydurma"] = "hayir").Message);
        Assert.Contains("'ad_uydurma': eksik alan", LoadFails(j => j["tables"]!["bosslar"]![0]!.AsObject().Remove("ad_uydurma")).Message);
        Assert.Contains("'anilar' tablosu yok", LoadFails(j => j["tables"]!.AsObject().Remove("anilar")).Message);
        Assert.Contains("hiçbir boss'un sözlük kaydı değil", LoadFails(j =>
        {
            j["tables"]!["sozluk"]!.AsArray().Add(new JsonObject
            {
                ["id"] = "soz_0999", ["terim"] = "Stranger", ["tur"] = "ata", ["tanim"] = "Test.", ["ingilizce_karsilik"] = "",
            });
            j["tables"]!["anilar"]![0]!["ata"] = "soz_0999";
        }).Message);
        Assert.Contains("'ata' türünde olmalı", LoadFails(j => j["tables"]!["anilar"]![0]!["ata"] = "soz_0001").Message);
        Assert.Contains("sırası yineleniyor", LoadFails(j => j["tables"]!["anilar"]![1]!["sira"] = "1").Message);
        Assert.Contains("boşluksuz artmalı (3 eksik)", LoadFails(j => j["tables"]!["anilar"]![2]!["sira"] = "4").Message);
        Assert.Contains("en az 1", LoadFails(j => j["tables"]!["anilar"]![0]!["sira"] = "0").Message);

        // Kat içeriği (F3-08).
        Assert.Contains("birlikte dolu ya da birlikte boş", LoadFails(j => j["tables"]!["bosslar"]![0]!["can"] = "").Message);
        Assert.Contains("statları (hasar, dayaniklilik, hiz, can) boş", LoadFails(j => j["tables"]!["boss_hamleleri"]![0]!["boss_id"] = "boss_0002").Message);
        Assert.Contains("en az bir hamlesi", LoadFails(j => j["tables"]!["boss_hamleleri"]!.AsArray().Clear()).Message);
        Assert.Contains("hamlelerinin sırası 1'den boşluksuz", LoadFails(j => j["tables"]!["boss_hamleleri"]![0]!["sira"] = "4").Message);
        Assert.Contains("kodu yineleniyor", LoadFails(j => j["tables"]!["boss_hamleleri"]![1]!["kod"] = "golden_claw").Message);
        Assert.Contains("bilinmeyen değer", LoadFails(j => j["tables"]!["boss_hamleleri"]![0]!["tur"] = "kacis").Message);
        Assert.Contains("'dusman' türünde olmalı", LoadFails(j => j["tables"]!["kormoslar"]![0]!["sozluk_id"] = "soz_0005").Message);
        Assert.Contains("hiçbir katın düşman havuzu değil", LoadFails(j => j["tables"]!["dalgalar"]![0]!["dusman_havuzu"] = "dhv_0099").Message);
        Assert.Contains("kormos kimliği değil", LoadFails(j => j["tables"]!["dalgalar"]![0]!["kormoslar"] = "krm_0001|kormos").Message);
        Assert.Contains("katının kormosu", LoadFails(j => j["tables"]!["kormoslar"]![0]!["kat_id"] = "kat_0002").Message);
        Assert.Contains("dalgalarının sırası 1'den boşluksuz", LoadFails(j => j["tables"]!["dalgalar"]![0]!["sira"] = "7").Message);
        Assert.Contains("6-10 satır", LoadFails(j =>
        {
            for (var i = 0; i < 5; i++)
            {
                j["tables"]!["yuzlesmeler"]!.AsArray().RemoveAt(5);
            }
        }).Message);
        Assert.Contains("1-2 satır", LoadFails(j =>
        {
            j["tables"]!["yuzlesmeler"]!.AsArray().RemoveAt(10);
            j["tables"]!["yuzlesmeler"]!.AsArray().RemoveAt(10);
        }).Message);
        Assert.Contains("LaterDescent karşılaması yok", LoadFails(j =>
        {
            for (var i = 16; i < 18; i++)
            {
                j["tables"]!["yuzlesmeler"]![i]!["durum"] = "ikinci_inis";
                j["tables"]!["yuzlesmeler"]![i]!["sira"] = (i - 13).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }).Message);
        Assert.Contains("yalnızca karşılamada", LoadFails(j => j["tables"]!["yuzlesmeler"]![0]!["durum"] = "benzer").Message);
        Assert.Contains("'yuzlesmeler' tablosu yok", LoadFails(j => j["tables"]!.AsObject().Remove("yuzlesmeler")).Message);
    }

    [Fact]
    public void RealPack_Memories_Kat1HasOnlyGoldblack_InOrder_AndRealNamesArePlaceholders()
    {
        var pack = ContentPack.Load(RealPackBytes.Value);
        var goldblack = pack.Layers.Single(l => l.Order == 1).Boss;
        var memories = pack.MemoriesOf(goldblack.Glossary.Id);

        Assert.Equal(new[] { 1, 2, 3 }, memories.Select(m => m.Order));
        Assert.All(pack.Memories, m => Assert.Equal(goldblack.Glossary.Id, m.Ancestor.Id));
        Assert.All(pack.Memories, m => Assert.StartsWith("[PH]", m.Text, StringComparison.Ordinal));
        Assert.All(pack.Bosses, b => Assert.StartsWith("[PH]", b.RealName, StringComparison.Ordinal));
        Assert.Empty(pack.MemoriesOf(pack.Layers.Single(l => l.Order == 2).Boss.Glossary.Id));
        Assert.Equal(memories[1], pack.GetMemory(memories[1].Id));
    }

    [Fact]
    public void InvalidJson_IsAClearErrorWithPosition()
    {
        var e = Assert.Throws<ContentPackException>(() => ContentPack.Load("{\n  \"formatVersion\": 1,\n  \"x\": [1, 2,]\n}"));
        Assert.Contains("JSON 3:", e.Message);

        Assert.Throws<ContentPackException>(() => ContentPack.Load(new byte[] { 0x7B, 0xFF, 0x7D }));
    }

    [Fact]
    public void Lookups_ForMissingIds()
    {
        var pack = ContentPack.Load(RealJson);
        Assert.Throws<KeyNotFoundException>(() => pack.GetItem(new ItemId("item_9999")));
        Assert.False(pack.TryGetBoss(new BossId("boss_9999"), out _));
        Assert.True(pack.TryGetLayer(pack.Layers[0].Id, out var layer));
        Assert.Same(pack.Layers[0], layer);
        Assert.Throws<ArgumentException>(() => new HeroId("item_0001"));
        Assert.Throws<ArgumentException>(() => new HeroId("hero_"));
    }

    // ---- Yardımcılar ----

    private static ContentPackException LoadFails(Action<JsonNode> change) =>
        Assert.Throws<ContentPackException>(() => ContentPack.Load(Mutate(change)));

    private static string Mutate(Action<JsonNode> change)
    {
        var node = JsonNode.Parse(RealJson)!;
        change(node);
        return node.ToJsonString();
    }

    private static byte[] BuildRealPack()
    {
        var output = Path.Combine(Path.GetTempPath(), $"erlik-content-{Guid.NewGuid():N}.json");
        var tool = Path.Combine(Repo.Root, "tools", "ErlikBorcu.ContentBuilder");
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var code = Builder.Program.Run(
            new[]
            {
                "build", "--sheets", Path.Combine(Repo.Root, "content", "sheets"), "--out", output,
                "--exemptions", Path.Combine(tool, "exemptions.txt"), "--rule-levels", Path.Combine(tool, "rule-levels.txt"),
            },
            stdout,
            stderr);
        Assert.True(code == Builder.Program.Ok, $"ContentBuilder build başarısız ({code}):\n{stdout}\n{stderr}");
        try
        {
            return File.ReadAllBytes(output);
        }
        finally
        {
            File.Delete(output);
        }
    }

    /// <summary>Paketteki her şeyin kanonik metni: iki yükleme aynıysa bu metin de aynıdır.</summary>
    internal static string Dump(ContentPack p)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"{p.FormatVersion} {p.ContentVersion} {p.ContentHash}");
        foreach (var s in p.Sources)
        {
            sb.AppendLine($"source {s.File} {s.Sha256}");
        }

        foreach (var g in p.Glossary)
        {
            sb.AppendLine($"glossary {g.Id}|{g.Term}|{g.Kind}|{g.Definition}|{g.EnglishTerm}");
        }

        foreach (var h in p.Heroes)
        {
            sb.AppendLine($"hero {h.Id}|{h.Name}|{h.Kind}|{h.Class}|{h.Profession}|{h.Wish}|{h.Origin}");
        }

        foreach (var i in p.Items)
        {
            sb.AppendLine($"item {i.Id}|{i.Name}|{i.Slot}|{i.Rarity}|{i.TraceKind}|{i.TraceAncestor?.Id}|{i.TraceHero?.Id}|{i.SetId}|{i.Lore}");
        }

        foreach (var a in p.Affixes)
        {
            sb.AppendLine($"affix {a.Id}|{a.Name}|{a.Stat}|{a.ValueMin.Raw}|{a.ValueMax.Raw}|{string.Join(",", a.AllowedSlots)}|{a.RarityWeight}");
        }

        foreach (var l in p.Layers)
        {
            sb.AppendLine($"layer {l.Id}|{l.Order}|{l.Name}|{l.Region}|{l.EnemyPoolId}|{l.Boss.Id}");
        }

        foreach (var b in p.Bosses)
        {
            sb.AppendLine($"boss {b.Id}|{b.Name}|{b.Layer.Id}|{b.Glossary.Id}|{b.SetId}|{b.MechanicNote}|{b.LootPoolId}|{b.RealName}|{b.NameInvented}");
        }

        foreach (var m in p.Memories)
        {
            sb.AppendLine($"memory {m.Id}|{m.Ancestor.Id}|{m.Order}|{m.Text}");
        }

        foreach (var r in p.Barks)
        {
            sb.AppendLine($"bark {r.Id}|{r.Speaker.Id}|{r.Trigger}|{r.Condition}|{r.Weight}|{r.CooldownSeconds}|{r.Text}|{string.Join(",", r.CanonTags)}");
        }

        return sb.ToString();
    }
}

internal static class Repo
{
    internal static readonly string Root = Find();

    private static string Find()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "ErlikBorcu.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("ErlikBorcu.sln bulunamadı.");
    }
}
