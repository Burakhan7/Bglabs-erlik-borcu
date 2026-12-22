using System.Reflection;
using ErlikBorcu.Core.Random;

namespace ErlikBorcu.Core.Tests;

/// <summary>
/// ErlikBorcu.Core kurallarını derlenmiş derleme üzerinden denetler:
/// Unity'ye ya da başka bir projeye başvuru yok, imzalarda float/double/decimal/DateTime yok.
/// (Metot gövdelerindeki kullanım burada yakalanmaz; o kod incelemesine ve ileride bir analizöre kalır.)
/// </summary>
public class CoreDeterminismGuardTests
{
    private static readonly Assembly CoreAssembly = typeof(XorShift128Plus).Assembly;

    private static readonly Type[] BannedTypes = { typeof(float), typeof(double), typeof(decimal), typeof(DateTime), typeof(DateTimeOffset) };

    [Fact]
    public void Core_ReferencesOnlyTheBaseLibrary()
    {
        var references = CoreAssembly.GetReferencedAssemblies().Select(r => r.Name).ToArray();

        Assert.DoesNotContain(references, n => n != null && n.StartsWith("UnityEngine", StringComparison.Ordinal));
        Assert.DoesNotContain(references, n => n != null && n.StartsWith("ErlikBorcu.", StringComparison.Ordinal));
    }

    [Fact]
    public void Core_SignaturesDoNotUseFloatingPointOrClockTypes()
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var violations = new List<string>();

        foreach (var type in CoreAssembly.GetTypes())
        {
            foreach (var field in type.GetFields(all))
            {
                Check(field.FieldType, $"{type.FullName}.{field.Name}");
            }

            foreach (var method in type.GetMethods(all).Cast<MethodBase>().Concat(type.GetConstructors(all)))
            {
                if (method is MethodInfo mi)
                {
                    Check(mi.ReturnType, $"{type.FullName}.{method.Name} (dönüş)");
                }

                foreach (var p in method.GetParameters())
                {
                    Check(p.ParameterType, $"{type.FullName}.{method.Name}({p.Name})");
                }
            }
        }

        Assert.True(violations.Count == 0, "Core'da yasak türler: " + string.Join(", ", violations));

        void Check(Type t, string where)
        {
            var element = t.HasElementType ? t.GetElementType()! : t;
            element = Nullable.GetUnderlyingType(element) ?? element;
            if (BannedTypes.Contains(element))
            {
                violations.Add($"{where}: {element.Name}");
            }
        }
    }
}
