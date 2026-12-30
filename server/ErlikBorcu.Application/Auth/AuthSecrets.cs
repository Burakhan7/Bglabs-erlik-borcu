using System.Security.Cryptography;

namespace ErlikBorcu.Application.Auth;

/// <summary>
/// Kurulum sırrı ve yenileme jetonu. İkisi de yüksek entropili rastgele baytlardır (en az 256 bit), bu yüzden yavaş
/// parola karması yerine SHA-256 yeter; veritabanı sızsa da karmadan sır geri bulunamaz.
/// </summary>
public static class AuthSecrets
{
    public const int MinInstallSecretBytes = 32;
    public const int MaxInstallSecretBytes = 256;
    public const int RefreshTokenBytes = 32;

    /// <summary>Kurulum sırrı: base64url (ya da base64), çözülmüş hali 32-256 bayt. Geçersizse null.</summary>
    public static byte[]? ParseInstallSecret(string? text) => Decode(text, MinInstallSecretBytes, MaxInstallSecretBytes);

    /// <summary>Yenileme jetonu: tam 32 baytlık base64url. Geçersizse null.</summary>
    public static byte[]? ParseRefreshToken(string? text) => Decode(text, RefreshTokenBytes, RefreshTokenBytes);

    public static byte[] Hash(byte[] secret) => SHA256.HashData(secret);

    /// <summary>Yeni opak yenileme jetonu ve karması.</summary>
    public static (string Token, byte[] Hash) NewRefreshToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(RefreshTokenBytes);
        return (Base64Url(bytes), Hash(bytes));
    }

    /// <summary>Zamanlamaya dayanıklı karşılaştırma.</summary>
    public static bool HashEquals(byte[] a, byte[] b) => CryptographicOperations.FixedTimeEquals(a, b);

    public static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[]? Decode(string? text, int min, int max)
    {
        if (string.IsNullOrEmpty(text) || text.Length > (max + 2) / 3 * 4)
        {
            return null;
        }

        var normalized = text.Replace('-', '+').Replace('_', '/');
        normalized = normalized.PadRight(normalized.Length + (4 - normalized.Length % 4) % 4, '=');
        var buffer = new byte[normalized.Length];
        if (!Convert.TryFromBase64String(normalized, buffer, out var length) || length < min || length > max)
        {
            return null;
        }

        return buffer[..length];
    }
}
