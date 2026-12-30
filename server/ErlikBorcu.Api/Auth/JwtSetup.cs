using ErlikBorcu.Application.Auth;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ErlikBorcu.Api.Auth;

public static class JwtSetup
{
    public static SymmetricSecurityKey SigningKey(AuthOptions options) => new(options.SigningKeyBytes());

    /// <summary>
    /// JWT doğrulaması. Süre sunucu saatinden (<see cref="TimeProvider"/>) denetlenir, saat kayması payı yoktur;
    /// testler sahte saatle süre dolumunu sınar. Yalnızca HS256 kabul edilir.
    /// </summary>
    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services)
    {
        services.AddSingleton<IAccessTokenIssuer, JwtAccessTokenIssuer>();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<AuthOptions>, TimeProvider>((o, auth, time) =>
            {
                o.MapInboundClaims = false;
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    IssuerSigningKey = SigningKey(auth.Value),
                    ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },
                    ValidateIssuerSigningKey = true,
                    ValidateIssuer = false,
                    ValidateAudience = false,
                    RequireExpirationTime = true,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.Zero,
                    NameClaimType = JwtRegisteredClaimNames.Sub,
                    LifetimeValidator = (notBefore, expires, _, _) =>
                    {
                        var now = time.GetUtcNow().UtcDateTime;
                        return expires.HasValue && now < expires.Value && (!notBefore.HasValue || notBefore.Value <= now);
                    },
                };
            });
        services.AddAuthorization();
        return services;
    }
}
