using System;
using System.Collections.Generic;
using System.Reflection;
using SaS1Explorer.UI;
using Color = Microsoft.Xna.Framework.Color;

namespace SaS1Explorer.Runtime;

/// <summary>
/// Replaces UniverseLib.Runtime and the Unity RuntimeHelper. Provides the
/// blacklist and small helpers the ported code needs.
/// </summary>
public static class RuntimeHelper
{
    // Members that crash the game when reflected on. FNA engine internals are not safe to invoke
    // from the inspector or Harmony hooks, so keep them out like SaS2Explorer does. Game types that
    // contain FNA values are still inspectable; only members declared in the engine namespaces are
    // blocked.
    private static readonly HashSet<string> Blacklist = new HashSet<string>
    {
        "Microsoft.Xna.Framework",
        "Microsoft.Xna.Framework.Graphics"
    };

    public static bool IsBlacklisted(MemberInfo member)
    {
        if (member == null || member.DeclaringType == null) return false;

        var ns = member.DeclaringType.Namespace ?? "";
        foreach (var prefix in Blacklist)
        {
            if (ns.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    public static bool IsBlacklisted(Type type)
    {
        if (type == null) return false;
        var ns = type.Namespace ?? "";
        foreach (var prefix in Blacklist)
        {
            if (ns.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    public static void SetColorBlock(ButtonRef button, Color normal, Color highlighted)
    {
        if (button?.Button == null) return;
        button.Button.normalColor = normal;
        button.Button.highlightColor = highlighted;
    }
}

/// <summary>Port of UnityExplorer.Runtime.UERuntimeHelper, minimal Mono port.</summary>
public static class UERuntimeHelper
{
    public static bool IsBlacklisted(MemberInfo member)
        => RuntimeHelper.IsBlacklisted(member);

    public static bool IsBlacklisted(Type type)
        => RuntimeHelper.IsBlacklisted(type);
}
