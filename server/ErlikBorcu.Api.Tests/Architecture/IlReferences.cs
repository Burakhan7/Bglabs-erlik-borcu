using System.Reflection;
using System.Reflection.Emit;

namespace ErlikBorcu.Api.Tests.Architecture;

/// <summary>Bir derlemedeki metot gövdelerinin IL'de başvurduğu üyeler ve tipler (call, newobj, ldfld, ldtoken…).</summary>
public static class IlReferences
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static readonly OpCode[] OneByte = new OpCode[0x100];
    private static readonly OpCode[] TwoByte = new OpCode[0x100];

    static IlReferences()
    {
        foreach (var field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            var op = (OpCode)field.GetValue(null)!;
            var value = (ushort)op.Value;
            if (value < 0x100)
            {
                OneByte[value] = op;
            }
            else if ((value & 0xff00) == 0xfe00)
            {
                TwoByte[value & 0xff] = op;
            }
        }
    }

    /// <summary>Derlemedeki bütün metot ve kurucular (iç içe ve derleyicinin ürettiği tipler dahil).</summary>
    public static IEnumerable<MethodBase> Methods(Assembly assembly) =>
        assembly.GetTypes().SelectMany(t => t.GetMethods(All).Cast<MethodBase>().Concat(t.GetConstructors(All)));

    /// <summary>Metot gövdesinin başvurduğu üyeler; çözülemeyen belirteçler atlanır.</summary>
    public static IEnumerable<MemberInfo> Of(MethodBase method)
    {
        var il = method.GetMethodBody()?.GetILAsByteArray();
        if (il == null)
        {
            yield break;
        }

        var typeArgs = method.DeclaringType is { IsGenericType: true } t ? t.GetGenericArguments() : null;
        var methodArgs = method is MethodInfo { IsGenericMethod: true } m ? m.GetGenericArguments() : null;
        var i = 0;
        while (i < il.Length)
        {
            var op = il[i] == 0xfe ? TwoByte[il[++i]] : OneByte[il[i]];
            i++;
            switch (op.OperandType)
            {
                case OperandType.InlineMethod:
                case OperandType.InlineField:
                case OperandType.InlineType:
                case OperandType.InlineTok:
                    var token = BitConverter.ToInt32(il, i);
                    i += 4;
                    MemberInfo? member;
                    try
                    {
                        member = method.Module.ResolveMember(token, typeArgs, methodArgs);
                    }
                    catch (Exception e) when (e is ArgumentException or BadImageFormatException or TypeLoadException)
                    {
                        member = null;
                    }

                    if (member != null)
                    {
                        yield return member;
                    }

                    break;
                case OperandType.InlineNone:
                    break;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar:
                    i += 1;
                    break;
                case OperandType.InlineVar:
                    i += 2;
                    break;
                case OperandType.InlineI8:
                case OperandType.InlineR:
                    i += 8;
                    break;
                case OperandType.InlineSwitch:
                    i += 4 + (4 * BitConverter.ToInt32(il, i));
                    break;
                default:
                    i += 4;
                    break;
            }
        }
    }

    /// <summary>Üyenin dokunduğu tipler: bildiren tip, alan/özellik/dönüş/parametre tipleri ve genel argümanlar.</summary>
    public static IEnumerable<Type> TypesOf(MemberInfo member)
    {
        var types = new List<Type>();
        switch (member)
        {
            case Type t:
                types.Add(t);
                break;
            case FieldInfo f:
                types.Add(f.FieldType);
                break;
            case MethodInfo m:
                types.Add(m.ReturnType);
                types.AddRange(m.GetParameters().Select(p => p.ParameterType));
                if (m.IsGenericMethod)
                {
                    types.AddRange(m.GetGenericArguments());
                }

                break;
            case ConstructorInfo c:
                types.AddRange(c.GetParameters().Select(p => p.ParameterType));
                break;
        }

        if (member.DeclaringType != null)
        {
            types.Add(member.DeclaringType);
        }

        return types.SelectMany(Expand).Distinct();
    }

    /// <summary>Tipin kendisi, eleman tipi ve genel argümanları, özyinelemeli.</summary>
    public static IEnumerable<Type> Expand(Type type)
    {
        yield return type;
        if (type.HasElementType)
        {
            foreach (var t in Expand(type.GetElementType()!))
            {
                yield return t;
            }
        }

        if (type.IsGenericType)
        {
            foreach (var t in type.GetGenericArguments().SelectMany(Expand))
            {
                yield return t;
            }
        }
    }

    /// <summary>Derleyicinin ürettiği iç tiplerden (lambda, async) kaynak koddaki dış tipe çıkar.</summary>
    public static Type Outermost(Type type)
    {
        while (type.DeclaringType != null)
        {
            type = type.DeclaringType;
        }

        return type;
    }
}
