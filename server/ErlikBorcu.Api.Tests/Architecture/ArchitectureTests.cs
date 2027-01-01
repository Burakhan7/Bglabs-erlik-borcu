using System.Reflection;
using System.Runtime.CompilerServices;
using ErlikBorcu.Application.Auth;
using ErlikBorcu.Domain.Accounts;
using ErlikBorcu.Domain.Game;
using ErlikBorcu.Infrastructure.Persistence;

namespace ErlikBorcu.Api.Tests.Architecture;

/// <summary>
/// Katman ve kanon kuralları, derlenmiş kod üzerinde. Karalık gizliliği (F2-07) ve satın almanın yasak alanları (F8-03)
/// bu testlerin üstüne kurulacak.
/// </summary>
public class ArchitectureTests
{
    private const string RulesNamespace = "ErlikBorcu.Domain.Game.Rules";

    private static readonly Assembly Api = typeof(Program).Assembly;
    private static readonly Assembly Application = typeof(AuthService).Assembly;
    private static readonly Assembly Domain = typeof(Account).Assembly;
    private static readonly Assembly Infrastructure = typeof(ErlikDbContext).Assembly;
    private static readonly Assembly[] Server = { Api, Application, Domain, Infrastructure };

    private static readonly Type[] KaralikTypes = { typeof(Karalik), typeof(KaralikLogEntry) };

    // ---- Karalık gizliliği ----

    /// <summary>Api'nin hiçbir metodu karalik ve karalik_log satır tiplerine ya da onların üyelerine dokunmaz.</summary>
    [Fact]
    public void Api_NeverReferencesKaralikTables()
    {
        var offenders = Usages(Api, t => KaralikTypes.Contains(t)).ToList();

        Assert.Empty(offenders);
    }

    /// <summary>
    /// Api, Infrastructure'dan yalnızca açılış kaydını (AddInfrastructure, MigrateDatabaseAsync) kullanır; DbContext'e,
    /// depolara ve eşlemelere dokunmaz. Böylece karalik tablosuna Api'den giden dolaylı bir yol da yoktur.
    /// </summary>
    [Fact]
    public void Api_UsesInfrastructureOnlyForStartupRegistration()
    {
        var offenders = Usages(Api, t => t.Assembly == Infrastructure && t != typeof(ErlikBorcu.Infrastructure.DependencyInjection)).ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void Application_DoesNotReferenceInfrastructure()
    {
        Assert.DoesNotContain(Application.GetReferencedAssemblies(), a => a.Name == Infrastructure.GetName().Name);
        Assert.Empty(Usages(Application, t => t.Assembly == Infrastructure));
    }

    /// <summary>Karalık sayıları internal; Domain'in internal'larını yalnızca Infrastructure ve onun testleri görür.</summary>
    [Fact]
    public void KaralikNumbers_AreNotPublic()
    {
        var numbers = new[]
        {
            typeof(Karalik).GetProperty("Value", BindingFlags.Instance | BindingFlags.NonPublic),
            typeof(KaralikLogEntry).GetProperty("Delta", BindingFlags.Instance | BindingFlags.NonPublic),
            typeof(KaralikLogEntry).GetProperty("Before", BindingFlags.Instance | BindingFlags.NonPublic),
            typeof(KaralikLogEntry).GetProperty("After", BindingFlags.Instance | BindingFlags.NonPublic),
            typeof(Generation).GetProperty("StartingBlackening", BindingFlags.Instance | BindingFlags.NonPublic),
        };

        Assert.All(numbers, p => Assert.True(p is { GetMethod.IsAssembly: true }, $"{p?.Name} internal olmalı"));
        var publicInts = KaralikTypes.SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Where(p => p.PropertyType == typeof(int) && p.Name != nameof(KaralikLogEntry.Sequence));
        Assert.Empty(publicInts);
        Assert.Equal(
            new[] { "ErlikBorcu.Infrastructure", "ErlikBorcu.Infrastructure.Tests" },
            Domain.GetCustomAttributes<InternalsVisibleToAttribute>().Select(a => a.AssemblyName).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// Redis yalnızca sağlık denetiminde (bağlantı ve PING) kullanılır: sunucu ona oyun verisi yazmaz, istemciye
    /// Redis'ten bir şey dönmez (F2-07). Redis'e veri yazan bir kullanım eklenirse burası kırılır ve karalık taraması oraya
    /// genişletilir.
    /// </summary>
    [Fact]
    public void Redis_IsUsedOnlyByTheHealthCheck()
    {
        var redis = typeof(StackExchange.Redis.IConnectionMultiplexer).Assembly;
        var offenders = Server.SelectMany(a => Usages(a, t => t.Assembly == redis))
            .Where(u => !u.StartsWith("ErlikBorcu.Infrastructure.Health.RedisHealthCheck", StringComparison.Ordinal) &&
                        !u.StartsWith("ErlikBorcu.Infrastructure.DependencyInjection", StringComparison.Ordinal))
            .ToList();

        Assert.Empty(offenders);
    }

    // ---- Korunan alanların tek yazma yolu ----

    /// <summary>[RuleProtected] özelliklerin setter'ı private; işaretli sınıfların public kurucusu ve public setter'ı yok.</summary>
    [Fact]
    public void SyncResponse_CarriesNoDomainTypesSeedsOrNumbers()
    {
        // Yanıt ağacı yalnızca Application.Sync kayıtları ve basit değerlerden oluşur; Domain varlığı, Core tipi ya da
        // seed/karalık sayısı adı taşıyan alan yoktur.
        var seen = new HashSet<Type>();
        var queue = new Queue<Type>(new[] { typeof(ErlikBorcu.Application.Sync.SyncResponse), typeof(ErlikBorcu.Application.Sync.ActionError) });
        var simple = new[] { typeof(string), typeof(bool), typeof(int), typeof(long), typeof(Guid), typeof(DateTimeOffset) };
        while (queue.TryDequeue(out var type))
        {
            type = Nullable.GetUnderlyingType(type) ?? type;
            if (simple.Contains(type) || !seen.Add(type))
            {
                continue;
            }

            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
            {
                queue.Enqueue(type.GetGenericArguments()[0]);
                continue;
            }

            Assert.Equal("ErlikBorcu.Application.Sync", type.Namespace);
            foreach (var property in type.GetProperties())
            {
                // Tek istisna (F2-06): açık boss oturumunun kendi boss_seed yaprağı istemciye bilerek gider.
                // İkinci istisna (F3-03): kuşağın günlük replik yaprağı bark_seed.
                if ((type == typeof(ErlikBorcu.Application.Sync.BossSessionView) && property.Name == nameof(ErlikBorcu.Application.Sync.BossSessionView.BossSeed)) ||
                    (type == typeof(ErlikBorcu.Application.Sync.SyncResponse) && property.Name == nameof(ErlikBorcu.Application.Sync.SyncResponse.BarkSeed)))
                {
                    Assert.Equal(typeof(string), property.PropertyType);
                    continue;
                }

                Assert.DoesNotMatch("(?i)seed|kol|leaf|yaprak|kara|black|dark|instance", property.Name);
                queue.Enqueue(property.PropertyType);
            }
        }

        Assert.Contains(typeof(ErlikBorcu.Application.Sync.BossSessionView), seen);

        // Karalıktan yalnızca hitap ve ayna, ikisi de kademe adı (string); kademe sırası bile sayı olarak gitmez (F2-07).
        var response = typeof(ErlikBorcu.Application.Sync.SyncResponse);
        Assert.Equal(typeof(string), response.GetProperty(nameof(ErlikBorcu.Application.Sync.SyncResponse.CrowAddress))!.PropertyType);
        Assert.Equal(typeof(string), response.GetProperty(nameof(ErlikBorcu.Application.Sync.SyncResponse.MirrorFace))!.PropertyType);
    }

    [Fact]
    public void ProtectedFields_HaveNoPublicWriters()
    {
        var problems = new List<string>();
        foreach (var type in Domain.GetTypes())
        {
            var protectedType = type.IsDefined(typeof(RuleProtectedAttribute));
            if (protectedType && type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).Length > 0)
            {
                problems.Add($"{type.Name}: public kurucu");
            }

            foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if ((protectedType || p.IsDefined(typeof(RuleProtectedAttribute))) && p.SetMethod is { IsPrivate: false })
                {
                    problems.Add($"{type.Name}.{p.Name}: setter private değil");
                }
            }

            foreach (var m in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                         .Cast<MethodBase>().Concat(type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)))
            {
                if (m.IsDefined(typeof(RuleProtectedAttribute)) && !m.IsAssembly)
                {
                    problems.Add($"{type.Name}.{m.Name}: [RuleProtected] internal olmalı");
                }
            }
        }

        Assert.Empty(problems);
    }

    /// <summary>
    /// Korunan alanlara yazan metotları ve korunan satırların kurucularını yalnızca Domain.Game.Rules çağırır. Domain'in
    /// internal'larını gören Infrastructure de çağıramaz (EF Core satırları yansıma ile kurar, IL'de çağrı yoktur).
    /// </summary>
    [Fact]
    public void ProtectedWriters_AreCalledOnlyFromRules()
    {
        var offenders = new List<string>();
        foreach (var assembly in Server)
        {
            foreach (var caller in IlReferences.Methods(assembly))
            {
                var callerType = IlReferences.Outermost(caller.DeclaringType!);
                foreach (var target in IlReferences.Of(caller).OfType<MethodBase>())
                {
                    if (!IsProtectedWriter(target) || callerType.Namespace == RulesNamespace || callerType == target.DeclaringType)
                    {
                        continue;
                    }

                    offenders.Add($"{callerType.FullName}.{caller.Name} → {target.DeclaringType!.Name}.{target.Name}");
                }
            }
        }

        Assert.Empty(offenders);
    }

    /// <summary>Kontrolün kendisi: Rules gerçekten korunan yazıcıları çağırıyor (test boşa geçmesin).</summary>
    [Fact]
    public void ProtectedWriters_AreReachedFromRules()
    {
        var called = IlReferences.Methods(Domain)
            .Where(m => IlReferences.Outermost(m.DeclaringType!).Namespace == RulesNamespace)
            .SelectMany(IlReferences.Of).OfType<MethodBase>().Where(IsProtectedWriter)
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}").ToHashSet();

        Assert.Contains("Karalik..ctor", called);
        Assert.Contains("Karalik.Set", called);
        Assert.Contains("KaralikLogEntry..ctor", called);
        Assert.Contains("Generation.SetEmbers", called);
        Assert.Contains("Generation.SetSoulEssence", called);
        Assert.Contains("Generation.SetYsolde", called);
        Assert.Contains("Hero.SetTrust", called);
        Assert.Contains("Hero.SetStatus", called);
        Assert.Contains("GraveyardEntry..ctor", called);
        Assert.Contains("GraveyardEntry.Dedicate", called);
        Assert.Contains("StoryChoice..ctor", called);
    }

    /// <summary>Kor kaynakları arasında satın alma ya da reklam yok (kanon: hiçbir ürün doğrudan kor vermez).</summary>
    [Fact]
    public void ProtectedSources_HaveNoPurchaseOrAd()
    {
        var names = new[] { typeof(ErlikBorcu.Domain.Game.Rules.EmberSource), typeof(ErlikBorcu.Domain.Game.Rules.SoulEssenceSource) }
            .SelectMany(Enum.GetNames);

        Assert.DoesNotContain(names, n => n.Contains("Purchase", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Ad", StringComparison.Ordinal) || n.Contains("Reward", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsProtectedWriter(MethodBase method)
    {
        var type = method.DeclaringType;
        if (type == null || type.Assembly != Domain)
        {
            return false;
        }

        if (method.IsDefined(typeof(RuleProtectedAttribute)))
        {
            return true;
        }

        // İşaretli sınıfların internal kurucuları ve internal mutasyon metotları.
        if (type.IsDefined(typeof(RuleProtectedAttribute)) && method.IsAssembly && !method.IsSpecialName)
        {
            return true;
        }

        return type.IsDefined(typeof(RuleProtectedAttribute)) && method is ConstructorInfo { IsAssembly: true };
    }

    /// <summary>Derlemenin IL'inde ve imzalarında koşula uyan tiplere dokunan yerler.</summary>
    private static IEnumerable<string> Usages(Assembly assembly, Func<Type, bool> forbidden)
    {
        foreach (var method in IlReferences.Methods(assembly))
        {
            var where = $"{method.DeclaringType!.FullName}.{method.Name}";
            var signature = method is MethodInfo mi
                ? mi.GetParameters().Select(p => p.ParameterType).Append(mi.ReturnType)
                : method.GetParameters().Select(p => p.ParameterType);
            foreach (var t in signature.SelectMany(IlReferences.Expand).Where(forbidden))
            {
                yield return $"{where} imzası: {t.Name}";
            }

            foreach (var member in IlReferences.Of(method))
            {
                foreach (var t in IlReferences.TypesOf(member).Where(forbidden))
                {
                    yield return $"{where} → {member.DeclaringType?.Name}.{member.Name} ({t.Name})";
                }
            }
        }

        foreach (var type in assembly.GetTypes())
        {
            foreach (var f in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                foreach (var t in IlReferences.Expand(f.FieldType).Where(forbidden))
                {
                    yield return $"{type.FullName}.{f.Name} alanı: {t.Name}";
                }
            }
        }
    }
}
