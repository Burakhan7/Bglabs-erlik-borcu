using System.Security.Claims;
using ErlikBorcu.Application.Auth;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ErlikBorcu.Api.Auth;

/// <summary>
/// Erişim jetonu: JWT, HS256, 15 dakika. İçerik yalnızca <c>sub</c> (hesap kimliği), <c>jti</c>, <c>iat</c>, <c>nbf</c>,
/// <c>exp</c>; oyun durumu yok. Doğrulama <see cref="JwtSetup"/>'ta aynı anahtarla.
/// </summary>
public sealed class JwtAccessTokenIssuer : IAccessTokenIssuer
{
    private readonly JsonWebTokenHandler _handler = new() { SetDefaultTimesOnTokenCreation = false };
    private readonly SigningCredentials _credentials;

    public JwtAccessTokenIssuer(IOptions<AuthOptions> options) =>
        _credentials = new SigningCredentials(JwtSetup.SigningKey(options.Value), SecurityAlgorithms.HmacSha256);

    public IssuedAccessToken Issue(Guid accountId, DateTimeOffset now)
    {
        var expires = now + AuthOptions.AccessTokenLifetime;
        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(new[]
            {
                new Claim(JwtRegisteredClaimNames.Sub, accountId.ToString()),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            }),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            SigningCredentials = _credentials,
        });
        return new IssuedAccessToken(token, expires);
    }
}
