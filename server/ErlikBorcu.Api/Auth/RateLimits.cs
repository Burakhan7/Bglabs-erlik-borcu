using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace ErlikBorcu.Api.Auth;

/// <summary>Bir uç noktanın IP başına sabit pencereli sınırı.</summary>
public sealed class RateLimitRule
{
    public int PermitLimit { get; set; }

    public int WindowSeconds { get; set; }
}

/// <summary>
/// <c>RateLimits</c> bölümü. Değerler yer tutucudur. Sınır IP başınadır; staging Caddy'nin arkasında olduğu için gerçek
/// istemci IP'si <c>ReverseProxy:Enabled</c> ile X-Forwarded-For'dan okunur.
/// </summary>
public sealed class RateLimitOptions
{
    public const string Section = "RateLimits";

    public RateLimitRule Guest { get; set; } = new() { PermitLimit = 10, WindowSeconds = 600 };

    public RateLimitRule Login { get; set; } = new() { PermitLimit = 30, WindowSeconds = 600 };
}

public static class RateLimits
{
    public const string GuestPolicy = "auth-guest";
    public const string LoginPolicy = "auth-login";

    public static IServiceCollection AddAuthRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(RateLimitOptions.Section).Get<RateLimitOptions>() ?? new RateLimitOptions();
        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.AddPolicy(GuestPolicy, context => PerIp(context, GuestPolicy, options.Guest));
            limiter.AddPolicy(LoginPolicy, context => PerIp(context, LoginPolicy, options.Login));
        });
        return services;
    }

    /// <summary>IP başına sabit pencere; pencere sunucunun saatinden (TimeProvider) işler, testler sahte saati ilerletir.</summary>
    private static RateLimitPartition<string> PerIp(HttpContext context, string policy, RateLimitRule rule)
    {
        var time = context.RequestServices.GetRequiredService<TimeProvider>();
        return RateLimitPartition.Get(policy + ":" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
            _ => new ClockWindowLimiter(time, rule.PermitLimit, TimeSpan.FromSeconds(rule.WindowSeconds)));
    }
}
