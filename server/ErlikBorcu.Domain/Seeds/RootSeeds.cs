using System.Buffers.Binary;
using System.Security.Cryptography;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Domain.Seeds;

/// <summary>
/// Kök seed'lerin (kol_seed, season_seed) tek üreticisi. Yalnızca sunucuda bulunur: Core'daki kökler
/// <c>internal</c> kurucuya sahiptir ve yalnızca bu derleme onları oluşturup değerini okuyabilir.
/// Kök değerler istemciye asla gönderilmez.
/// </summary>
public static class RootSeeds
{
    /// <summary>Hesap açılırken yeni kol_seed üretir (CSPRNG).</summary>
    public static KolSeed NewKol() => new(NextCryptoUInt64());

    /// <summary>Veritabanında saklanan değerden kol_seed'i geri kurar.</summary>
    public static KolSeed KolFromStored(ulong value) => new(value);

    /// <summary>Saklamak için kol_seed'in ham değeri.</summary>
    public static ulong ToStored(KolSeed seed)
    {
        ArgumentNullException.ThrowIfNull(seed);
        return seed.Value;
    }

    /// <summary>Sezon açılırken yeni season_seed üretir (CSPRNG).</summary>
    public static SeasonSeed NewSeason() => new(NextCryptoUInt64());

    /// <summary>Saklanan değerden season_seed'i geri kurar.</summary>
    public static SeasonSeed SeasonFromStored(ulong value) => new(value);

    /// <summary>Saklamak için season_seed'in ham değeri.</summary>
    public static ulong ToStored(SeasonSeed seed)
    {
        ArgumentNullException.ThrowIfNull(seed);
        return seed.Value;
    }

    private static ulong NextCryptoUInt64()
    {
        Span<byte> bytes = stackalloc byte[8];
        RandomNumberGenerator.Fill(bytes);
        return BinaryPrimitives.ReadUInt64LittleEndian(bytes);
    }
}
