using System;
using System.Linq;
using System.Reflection;
using System.Text;

namespace SaS1Explorer.Utility;

/// <summary>
/// Produces colored C# signatures. Uses the game's inline color markup
/// characters (U+02EF yellow, U+02F2 blue, U+02F6 green, U+02F4 gray)
/// which Text.DrawText resolves, and also exposes the raw colors for the
/// UI toolkit which draws its own color markup.
/// </summary>
public static class SignatureHighlighter
{
    // Salt and Sanctuary has no inline color markup in its glyph renderer.
    // GameUI parses these tags and draws each run with its own color.
    public const string YELLOW = "<color=#fff266>";
    public const string BLUE = "<color=#73b3ff>";
    public const string GREEN = "<color=#80e680>";
    public const string RED = "<color=#ff5950>";
    public const string GRAY = "<color=#a6a6a6>";
    public const string CLOSE_COLOR = "</color>";

    public const string keywordBlueHex = "#4EC9B0";
    public const string CONST = "CONST";
    public const string LOCAL_ARG = "LOCAL_ARG";
    public const string METHOD_INSTANCE = "METHOD_INSTANCE";
    public const string FIELD_INSTANCE = "FIELD_INSTANCE";
    public const string PROP_INSTANCE = "PROP_INSTANCE";
    public const string CLASS_INSTANCE = "CLASS_INSTANCE";

    public static readonly Microsoft.Xna.Framework.Color KeywordBlue = new(0.306f, 0.788f, 0.690f, 1f);
    public static readonly Microsoft.Xna.Framework.Color StringOrange = new(1f, 0.588f, 0.294f, 1f);
    public static readonly Microsoft.Xna.Framework.Color EnumGreen = new(0.522f, 0.855f, 0.522f, 1f);

    public static string Parse(Type type, bool highlighted = true)
        => Parse(type, highlighted, null);

    public static string Parse(Type type, bool highlighted, MemberInfo associatedMember)
    {
        if (type == null) return "null";

        var sb = new StringBuilder();
        AppendType(sb, type, highlighted);

        // For fields/properties, show "Type memberName" so rows are
        // distinguishable (e.g. "float hp" instead of just "float").
        if (associatedMember is FieldInfo fi)
        {
            sb.Append(' ');
            if (highlighted) sb.Append(YELLOW);
            sb.Append(fi.Name);
            if (highlighted) sb.Append(CLOSE_COLOR);
        }
        else if (associatedMember is PropertyInfo pi)
        {
            sb.Append(' ');
            if (highlighted) sb.Append(YELLOW);
            sb.Append(pi.Name);
            if (highlighted) sb.Append(CLOSE_COLOR);
        }

        return sb.ToString();
    }

    private static void AppendType(StringBuilder sb, Type type, bool highlighted)
    {
        if (highlighted) sb.Append(GREEN);
        sb.Append(GetTypeName(type));
        if (highlighted) sb.Append(CLOSE_COLOR);
    }

    public static string GetTypeName(Type type)
    {
        if (type == null) return "null";

        if (type.IsGenericType)
        {
            var name = type.Name;
            var tick = name.IndexOf('`');
            if (tick > 0) name = name.Substring(0, tick);

            var args = type.GetGenericArguments().Select(GetTypeName).ToArray();
            return $"{name}<{string.Join(", ", args)}>";
        }

        if (type.IsArray)
            return GetTypeName(type.GetElementType()) + "[]";

        if (type == typeof(void)) return "void";
        if (type == typeof(string)) return "string";
        if (type == typeof(int)) return "int";
        if (type == typeof(float)) return "float";
        if (type == typeof(double)) return "double";
        if (type == typeof(bool)) return "bool";
        if (type == typeof(byte)) return "byte";
        if (type == typeof(short)) return "short";
        if (type == typeof(long)) return "long";
        if (type == typeof(uint)) return "uint";
        if (type == typeof(ulong)) return "ulong";
        if (type == typeof(ushort)) return "ushort";
        if (type == typeof(sbyte)) return "sbyte";
        if (type == typeof(char)) return "char";
        if (type == typeof(object)) return "object";
        if (type == typeof(decimal)) return "decimal";

        return type.Name;
    }

    public static string ParseMethod(MethodInfo method)
    {
        if (method == null) return "null";

        var sb = new StringBuilder();
        AppendType(sb, method.ReturnType, true);
        sb.Append(' ');
        sb.Append(method.Name);
        sb.Append('(');
        var pars = method.GetParameters();
        for (var i = 0; i < pars.Length; i++)
        {
            if (i > 0) sb.Append(", ");
            AppendType(sb, pars[i].ParameterType, true);
        }
        sb.Append(')');
        return sb.ToString();
    }

    public static string ParseConstructor(ConstructorInfo ctor)
    {
        if (ctor == null) return "null";

        var sb = new StringBuilder();
        sb.Append(ctor.DeclaringType?.Name ?? "ctor");
        sb.Append('(');
        var pars = ctor.GetParameters();
        for (var i = 0; i < pars.Length; i++)
        {
            if (i > 0) sb.Append(", ");
            AppendType(sb, pars[i].ParameterType, true);
        }
        sb.Append(')');
        return sb.ToString();
    }

    /// <summary>
    /// Strips the color markup tags and legacy markup chars while keeping real angle brackets,
    /// so generic types such as List&lt;int&gt; stay intact for filters and hook names.
    /// </summary>
    public static string RemoveHighlighting(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;

        var sb = new StringBuilder(input.Length);
        int i = 0;
        while (i < input.Length)
        {
            if (input[i] == '<')
            {
                int close = input.IndexOf('>', i + 1);
                if (close > i)
                {
                    string tag = input.Substring(i, close - i + 1);
                    if (tag.StartsWith("<color=", StringComparison.OrdinalIgnoreCase) ||
                        tag.Equals("</color>", StringComparison.OrdinalIgnoreCase))
                    {
                        i = close + 1;
                        continue;
                    }
                }
            }

            char c = input[i];
            // Legacy markup chars are U+02EA..U+02FB (and U+02AC..U+02AD)
            if (c >= '\u02ea' && c <= '\u02fb')
            {
                i++;
                continue;
            }
            if (c == '\u02ac' || c == '\u02ad')
            {
                i++;
                continue;
            }

            sb.Append(c);
            i++;
        }
        return sb.ToString();
    }
}
