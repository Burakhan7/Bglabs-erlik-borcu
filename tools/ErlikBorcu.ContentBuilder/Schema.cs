namespace ErlikBorcu.ContentBuilder;

/// <summary>Bir satırın başka bir tablodaki kimliğe başvurusu. Hedefi null dönen satır denetlenmez.</summary>
public sealed record Reference(string Column, Func<Row, string?> TargetTable);

/// <param name="TextColumns">Oyuncunun okuduğu metinler: satır uzunluğu ve sözlük denetlenir.</param>
/// <param name="NameColumns">Yalnızca sözlük denetlenen alanlar (adlar, tasarım notları, tanımlar).</param>
public sealed record TableSchema(
    string Name,
    string IdPrefix,
    string[] Columns,
    string[] Required,
    string[] TextColumns,
    string[] NameColumns,
    Reference[] References)
{
    public string FileName => Name + ".csv";
}

/// <summary>content/sheets/README.md'de anlatılan tablolar.</summary>
public static class Schema
{
    public const int MaxLineLength = 90;
    public const int MinLinesPerTrigger = 5;

    public static readonly TableSchema[] Tables =
    {
        new("esyalar", "item_",
            new[] { "id", "ad", "yuva", "nadirlik", "iz_turu", "iz_sahibi", "set_id", "lore_metni" },
            Required: new[] { "id", "ad", "yuva", "nadirlik", "lore_metni" },
            TextColumns: new[] { "lore_metni" },
            NameColumns: new[] { "ad" },
            References: new[]
            {
                new Reference("iz_sahibi", r => r["iz_turu"] switch { "ata" => "sozluk", "kahraman" => "kahramanlar", _ => null }),
            }),
        new("affixler", "affix_",
            new[] { "id", "ad", "rol", "deger_min", "deger_max", "izin_verilen_yuvalar", "nadirlik_agirligi" },
            Required: new[] { "id", "ad", "rol", "deger_min", "deger_max", "izin_verilen_yuvalar", "nadirlik_agirligi" },
            TextColumns: Array.Empty<string>(),
            NameColumns: new[] { "ad" },
            References: Array.Empty<Reference>()),
        new("katlar", "kat_",
            new[] { "id", "sira", "ad", "bolge", "dusman_havuzu", "boss_id" },
            Required: new[] { "id", "sira", "ad", "bolge", "dusman_havuzu", "boss_id" },
            TextColumns: Array.Empty<string>(),
            NameColumns: new[] { "ad" },
            References: new[] { new Reference("boss_id", _ => "bosslar") }),
        new("bosslar", "boss_",
            // gercek_ad: atanın Earth'teki adı (Ledger'ın ata anısı sayfasında açılır, F3-07). Gerçek ad sözlükte aranmaz.
            new[] { "id", "ad", "kat_id", "sozluk_id", "set_id", "mekanik_notu", "ganimet_havuzu", "gercek_ad", "ad_uydurma" },
            Required: new[] { "id", "ad", "kat_id", "sozluk_id", "set_id", "mekanik_notu", "ganimet_havuzu" },
            TextColumns: Array.Empty<string>(),
            NameColumns: new[] { "ad", "mekanik_notu" },
            References: new[] { new Reference("kat_id", _ => "katlar"), new Reference("sozluk_id", _ => "sozluk") }),
        // Ledger of Debt'in ata anıları (F3-07): izli eşya eritilince atanın sıradaki anısı sayfa olur.
        new("anilar", "ani_",
            new[] { "id", "ata", "sira", "metin" },
            Required: new[] { "id", "ata", "sira", "metin" },
            TextColumns: new[] { "metin" },
            NameColumns: Array.Empty<string>(),
            References: new[] { new Reference("ata", _ => "sozluk") }),
        new("kahramanlar", "hero_",
            new[] { "id", "ad", "tur", "sinif", "meslek", "dilek", "koken_metni" },
            Required: new[] { "id", "tur", "sinif", "meslek", "dilek", "koken_metni" },
            TextColumns: new[] { "dilek", "koken_metni" },
            NameColumns: new[] { "ad" },
            References: Array.Empty<Reference>()),
        new("replikler", "rep_",
            new[] { "id", "konusan", "tetikleyici", "kosul", "agirlik", "bekleme_sn", "bekleme_tetik", "metin", "kanon_etiketleri" },
            Required: new[] { "id", "konusan", "tetikleyici", "agirlik", "bekleme_sn", "metin", "kanon_etiketleri" },
            TextColumns: new[] { "metin" },
            NameColumns: Array.Empty<string>(),
            References: new[] { new Reference("konusan", _ => "sozluk") }),
        new("sozluk", "soz_",
            new[] { "id", "terim", "tur", "tanim", "ingilizce_karsilik" },
            Required: new[] { "id", "terim", "tur", "tanim" },
            TextColumns: Array.Empty<string>(),
            NameColumns: new[] { "tanim" },
            References: Array.Empty<Reference>()),
    };

    public static TableSchema Get(string name) => Tables.Single(t => t.Name == name);
}
