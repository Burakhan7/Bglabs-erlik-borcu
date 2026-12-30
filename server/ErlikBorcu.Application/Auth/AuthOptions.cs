using Microsoft.Extensions.Options;

namespace ErlikBorcu.Application.Auth;

/// <summary>
/// Kimlik ayarları, <c>Auth</c> bölümü. İmza anahtarı yalnızca yapılandırmadan gelir: yerelde ops/.env, staging'de
/// ops/.env.staging, CI'da GitHub Secrets (ortam değişkeni <c>Auth__SigningKey</c>). Depoda anahtar yoktur.
/// </summary>
public sealed class AuthOptions
{
    public const string Section = "Auth";

    /// <summary>Plan: erişim jetonu 15 dakika. Yapılandırılamaz.</summary>
    public static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(15);

    /// <summary>HS256 anahtarı, base64. Çözülmüş hali en az 32 bayt.</summary>
    public string SigningKey { get; set; } = "";

    /// <summary>Yenileme jetonunun ömrü, gün. Yer tutucu: 30.</summary>
    public int RefreshTokenDays { get; set; } = 30;

    public TimeSpan RefreshTokenLifetime => TimeSpan.FromDays(RefreshTokenDays);

    public const int MinSigningKeyBytes = 32;

    /// <summary>Çözülmüş anahtar. Geçersizse <see cref="AuthOptionsValidator"/> uygulamayı açtırmaz.</summary>
    public byte[] SigningKeyBytes() => Convert.FromBase64String(SigningKey);
}

/// <summary>Anahtar yoksa, base64 değilse ya da 32 bayttan kısaysa uygulama açılmaz.</summary>
public sealed class AuthOptionsValidator : IValidateOptions<AuthOptions>
{
    public ValidateOptionsResult Validate(string? name, AuthOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.SigningKey))
        {
            return ValidateOptionsResult.Fail(
                "Auth:SigningKey ayarı eksik (ortam değişkeni Auth__SigningKey). Üret: openssl rand -base64 48");
        }

        var buffer = new byte[options.SigningKey.Length];
        if (!Convert.TryFromBase64String(options.SigningKey, buffer, out var length))
        {
            return ValidateOptionsResult.Fail("Auth:SigningKey base64 olmalı. Üret: openssl rand -base64 48");
        }

        if (length < AuthOptions.MinSigningKeyBytes)
        {
            return ValidateOptionsResult.Fail(
                $"Auth:SigningKey en az {AuthOptions.MinSigningKeyBytes} bayt olmalı (şu an {length}). Üret: openssl rand -base64 48");
        }

        if (options.RefreshTokenDays < 1)
        {
            return ValidateOptionsResult.Fail("Auth:RefreshTokenDays en az 1 olmalı.");
        }

        return ValidateOptionsResult.Success;
    }
}
