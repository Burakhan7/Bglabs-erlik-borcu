using ErlikBorcu.Application.Auth;
using ErlikBorcu.Application.Sync;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace ErlikBorcu.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Kullanım senaryoları. <see cref="AuthOptions"/> bağlaması ve doğrulaması burada: anahtar eksik ya da kısaysa
    /// uygulama açılmaz (ValidateOnStart). Saat <see cref="TimeProvider.System"/>; testler sahte saatle değiştirir.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IValidateOptions<AuthOptions>, AuthOptionsValidator>();
        services.AddOptions<AuthOptions>().BindConfiguration(AuthOptions.Section).ValidateOnStart();
        services.AddScoped<AuthService>();
        services.AddScoped<SyncService>();
        services.AddScoped<GameActionRunner>();
        services.AddScoped<ExpeditionService>();
        services.AddScoped<InventoryService>();
        services.AddScoped<BossService>();
        services.AddScoped<DoorService>();
        services.AddScoped<IntroService>();
        services.AddOptions<IntroOptions>().BindConfiguration(IntroOptions.Section);
        services.AddScoped<Cleanup.CleanupJobs>();
        return services;
    }
}
