using System;

namespace ErlikBorcu.Core.Content
{
    /// <summary>İçerik paketi okunamadığında ya da tutarsız olduğunda atılır; ileti tabloyu, satırı ve alanı söyler.</summary>
    public sealed class ContentPackException : Exception
    {
        public ContentPackException(string message)
            : base(message)
        {
        }
    }

    internal static class IdRules
    {
        /// <summary>Kimlik önekle başlamalı, önekten sonra boş olmamalı ve boşluk içermemeli.</summary>
        internal static string Check(string value, string prefix, string typeName)
        {
            if (value == null)
            {
                throw new ArgumentNullException(nameof(value));
            }

            if (value.Length <= prefix.Length || !value.StartsWith(prefix, StringComparison.Ordinal) ||
                value.IndexOf(' ') >= 0)
            {
                // Parametre adı verilmez: ileti platformdan bağımsız kalır (.NET ona " (Parameter …)" ekler).
                throw new ArgumentException($"{typeName} '{prefix}…' biçiminde olmalı: \"{value}\"");
            }

            return value;
        }
    }

    // Tipli kimlikler: ham string dolaşmaz. Hepsi sıralı (ordinal) karşılaştırılır.

    /// <summary>Eşya kimliği: <c>item_0001</c>.</summary>
    public readonly struct ItemId : IEquatable<ItemId>, IComparable<ItemId>
    {
        public const string Prefix = "item_";

        public ItemId(string value) => Value = IdRules.Check(value, Prefix, nameof(ItemId));

        public string Value { get; }

        public bool Equals(ItemId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is ItemId other && Equals(other);

        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);

        public int CompareTo(ItemId other) => string.CompareOrdinal(Value, other.Value);

        public override string ToString() => Value ?? string.Empty;

        public static bool operator ==(ItemId a, ItemId b) => a.Equals(b);

        public static bool operator !=(ItemId a, ItemId b) => !a.Equals(b);
    }

    /// <summary>Affix kimliği: <c>affix_0001</c>.</summary>
    public readonly struct AffixId : IEquatable<AffixId>, IComparable<AffixId>
    {
        public const string Prefix = "affix_";

        public AffixId(string value) => Value = IdRules.Check(value, Prefix, nameof(AffixId));

        public string Value { get; }

        public bool Equals(AffixId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is AffixId other && Equals(other);

        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);

        public int CompareTo(AffixId other) => string.CompareOrdinal(Value, other.Value);

        public override string ToString() => Value ?? string.Empty;

        public static bool operator ==(AffixId a, AffixId b) => a.Equals(b);

        public static bool operator !=(AffixId a, AffixId b) => !a.Equals(b);
    }

    /// <summary>Kat kimliği (sözlükte Kat = Layer): <c>kat_0001</c>.</summary>
    public readonly struct LayerId : IEquatable<LayerId>, IComparable<LayerId>
    {
        public const string Prefix = "kat_";

        public LayerId(string value) => Value = IdRules.Check(value, Prefix, nameof(LayerId));

        public string Value { get; }

        public bool Equals(LayerId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is LayerId other && Equals(other);

        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);

        public int CompareTo(LayerId other) => string.CompareOrdinal(Value, other.Value);

        public override string ToString() => Value ?? string.Empty;

        public static bool operator ==(LayerId a, LayerId b) => a.Equals(b);

        public static bool operator !=(LayerId a, LayerId b) => !a.Equals(b);
    }

    /// <summary>Boss kimliği: <c>boss_0001</c>.</summary>
    public readonly struct BossId : IEquatable<BossId>, IComparable<BossId>
    {
        public const string Prefix = "boss_";

        public BossId(string value) => Value = IdRules.Check(value, Prefix, nameof(BossId));

        public string Value { get; }

        public bool Equals(BossId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is BossId other && Equals(other);

        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);

        public int CompareTo(BossId other) => string.CompareOrdinal(Value, other.Value);

        public override string ToString() => Value ?? string.Empty;

        public static bool operator ==(BossId a, BossId b) => a.Equals(b);

        public static bool operator !=(BossId a, BossId b) => !a.Equals(b);
    }

    /// <summary>Kahraman kimliği: <c>hero_0001</c>.</summary>
    public readonly struct HeroId : IEquatable<HeroId>, IComparable<HeroId>
    {
        public const string Prefix = "hero_";

        public HeroId(string value) => Value = IdRules.Check(value, Prefix, nameof(HeroId));

        public string Value { get; }

        public bool Equals(HeroId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is HeroId other && Equals(other);

        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);

        public int CompareTo(HeroId other) => string.CompareOrdinal(Value, other.Value);

        public override string ToString() => Value ?? string.Empty;

        public static bool operator ==(HeroId a, HeroId b) => a.Equals(b);

        public static bool operator !=(HeroId a, HeroId b) => !a.Equals(b);
    }

    /// <summary>Replik kimliği: <c>rep_0001</c>; aynı zamanda çeviri anahtarı.</summary>
    public readonly struct BarkId : IEquatable<BarkId>, IComparable<BarkId>
    {
        public const string Prefix = "rep_";

        public BarkId(string value) => Value = IdRules.Check(value, Prefix, nameof(BarkId));

        public string Value { get; }

        public bool Equals(BarkId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is BarkId other && Equals(other);

        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);

        public int CompareTo(BarkId other) => string.CompareOrdinal(Value, other.Value);

        public override string ToString() => Value ?? string.Empty;

        public static bool operator ==(BarkId a, BarkId b) => a.Equals(b);

        public static bool operator !=(BarkId a, BarkId b) => !a.Equals(b);
    }

    /// <summary>Ata anısı kimliği: <c>ani_0001</c> (anilar.csv, F3-07).</summary>
    public readonly struct MemoryId : IEquatable<MemoryId>, IComparable<MemoryId>
    {
        public const string Prefix = "ani_";

        public MemoryId(string value) => Value = IdRules.Check(value, Prefix, nameof(MemoryId));

        public string Value { get; }

        public bool Equals(MemoryId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is MemoryId other && Equals(other);

        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);

        public int CompareTo(MemoryId other) => string.CompareOrdinal(Value, other.Value);

        public override string ToString() => Value ?? string.Empty;

        public static bool operator ==(MemoryId a, MemoryId b) => a.Equals(b);

        public static bool operator !=(MemoryId a, MemoryId b) => !a.Equals(b);
    }

    /// <summary>Kormos kimliği: <c>krm_0001</c> (kormoslar.csv, F3-08).</summary>
    public readonly struct KormosId : IEquatable<KormosId>, IComparable<KormosId>
    {
        public const string Prefix = "krm_";

        public KormosId(string value) => Value = IdRules.Check(value, Prefix, nameof(KormosId));

        public string Value { get; }

        public bool Equals(KormosId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is KormosId other && Equals(other);

        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);

        public int CompareTo(KormosId other) => string.CompareOrdinal(Value, other.Value);

        public override string ToString() => Value ?? string.Empty;

        public static bool operator ==(KormosId a, KormosId b) => a.Equals(b);

        public static bool operator !=(KormosId a, KormosId b) => !a.Equals(b);
    }

    /// <summary>Dalga kimliği: <c>dlg_0001</c> (dalgalar.csv, F3-08).</summary>
    public readonly struct WaveId : IEquatable<WaveId>, IComparable<WaveId>
    {
        public const string Prefix = "dlg_";

        public WaveId(string value) => Value = IdRules.Check(value, Prefix, nameof(WaveId));

        public string Value { get; }

        public bool Equals(WaveId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is WaveId other && Equals(other);

        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);

        public int CompareTo(WaveId other) => string.CompareOrdinal(Value, other.Value);

        public override string ToString() => Value ?? string.Empty;

        public static bool operator ==(WaveId a, WaveId b) => a.Equals(b);

        public static bool operator !=(WaveId a, WaveId b) => !a.Equals(b);
    }

    /// <summary>Boss hamlesi kimliği: <c>bhm_0001</c> (boss_hamleleri.csv, F3-08).</summary>
    public readonly struct BossMoveId : IEquatable<BossMoveId>, IComparable<BossMoveId>
    {
        public const string Prefix = "bhm_";

        public BossMoveId(string value) => Value = IdRules.Check(value, Prefix, nameof(BossMoveId));

        public string Value { get; }

        public bool Equals(BossMoveId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is BossMoveId other && Equals(other);

        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);

        public int CompareTo(BossMoveId other) => string.CompareOrdinal(Value, other.Value);

        public override string ToString() => Value ?? string.Empty;

        public static bool operator ==(BossMoveId a, BossMoveId b) => a.Equals(b);

        public static bool operator !=(BossMoveId a, BossMoveId b) => !a.Equals(b);
    }

    /// <summary>Yüzleşme satırı kimliği: <c>yzl_0001</c> (yuzlesmeler.csv, F3-08).</summary>
    public readonly struct ConfrontationLineId : IEquatable<ConfrontationLineId>, IComparable<ConfrontationLineId>
    {
        public const string Prefix = "yzl_";

        public ConfrontationLineId(string value) => Value = IdRules.Check(value, Prefix, nameof(ConfrontationLineId));

        public string Value { get; }

        public bool Equals(ConfrontationLineId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is ConfrontationLineId other && Equals(other);

        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);

        public int CompareTo(ConfrontationLineId other) => string.CompareOrdinal(Value, other.Value);

        public override string ToString() => Value ?? string.Empty;

        public static bool operator ==(ConfrontationLineId a, ConfrontationLineId b) => a.Equals(b);

        public static bool operator !=(ConfrontationLineId a, ConfrontationLineId b) => !a.Equals(b);
    }

    /// <summary>Sözlük kimliği: <c>soz_0001</c>.</summary>
    public readonly struct GlossaryId : IEquatable<GlossaryId>, IComparable<GlossaryId>
    {
        public const string Prefix = "soz_";

        public GlossaryId(string value) => Value = IdRules.Check(value, Prefix, nameof(GlossaryId));

        public string Value { get; }

        public bool Equals(GlossaryId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is GlossaryId other && Equals(other);

        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);

        public int CompareTo(GlossaryId other) => string.CompareOrdinal(Value, other.Value);

        public override string ToString() => Value ?? string.Empty;

        public static bool operator ==(GlossaryId a, GlossaryId b) => a.Equals(b);

        public static bool operator !=(GlossaryId a, GlossaryId b) => !a.Equals(b);
    }

    /// <summary>Ata seti kimliği: <c>set_0001</c>. Tablosu henüz yok; başvuru çözülmez.</summary>
    public readonly struct SetId : IEquatable<SetId>, IComparable<SetId>
    {
        public const string Prefix = "set_";

        public SetId(string value) => Value = IdRules.Check(value, Prefix, nameof(SetId));

        public string Value { get; }

        public bool Equals(SetId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is SetId other && Equals(other);

        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);

        public int CompareTo(SetId other) => string.CompareOrdinal(Value, other.Value);

        public override string ToString() => Value ?? string.Empty;

        public static bool operator ==(SetId a, SetId b) => a.Equals(b);

        public static bool operator !=(SetId a, SetId b) => !a.Equals(b);
    }

    /// <summary>Düşman havuzu kimliği: <c>dhv_0001</c>. Havuz, katın dalgalarıdır (dalgalar.csv, F3-08).</summary>
    public readonly struct EnemyPoolId : IEquatable<EnemyPoolId>, IComparable<EnemyPoolId>
    {
        public const string Prefix = "dhv_";

        public EnemyPoolId(string value) => Value = IdRules.Check(value, Prefix, nameof(EnemyPoolId));

        public string Value { get; }

        public bool Equals(EnemyPoolId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is EnemyPoolId other && Equals(other);

        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);

        public int CompareTo(EnemyPoolId other) => string.CompareOrdinal(Value, other.Value);

        public override string ToString() => Value ?? string.Empty;

        public static bool operator ==(EnemyPoolId a, EnemyPoolId b) => a.Equals(b);

        public static bool operator !=(EnemyPoolId a, EnemyPoolId b) => !a.Equals(b);
    }

    /// <summary>Ganimet havuzu kimliği: <c>ghv_0001</c>. Tablosu henüz yok; başvuru çözülmez.</summary>
    public readonly struct LootPoolId : IEquatable<LootPoolId>, IComparable<LootPoolId>
    {
        public const string Prefix = "ghv_";

        public LootPoolId(string value) => Value = IdRules.Check(value, Prefix, nameof(LootPoolId));

        public string Value { get; }

        public bool Equals(LootPoolId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is LootPoolId other && Equals(other);

        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);

        public int CompareTo(LootPoolId other) => string.CompareOrdinal(Value, other.Value);

        public override string ToString() => Value ?? string.Empty;

        public static bool operator ==(LootPoolId a, LootPoolId b) => a.Equals(b);

        public static bool operator !=(LootPoolId a, LootPoolId b) => !a.Equals(b);
    }
}
