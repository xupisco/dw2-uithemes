using DistantWorlds.Types;
using HarmonyLib;
using Stride.Core.Mathematics;

namespace DW2UIThemes;

/// <summary>
/// Test (2026-12-02): the interface text without its drop shadow. The game draws most text with
/// DrawingHelper.DrawStringDropShadow and its relatives, which draw the text once in the shadow color, offset, then
/// in its color on top; the shadow shows over light backgrounds (a text box's selection). Ctrl+Alt+H makes the
/// shadow transparent for the session (off at start). The overloads without a shadow color are expected to call the
/// ones with it; any that does not keeps its shadow.
/// </summary>
internal static class TextShadow
{
    public static bool Hidden;

    public static void Install(Harmony h)
    {
        var prefix = new HarmonyMethod(typeof(TextShadow), nameof(Prefix));
        int n = 0;
        foreach (var m in AccessTools.GetDeclaredMethods(typeof(DrawingHelper))
            .Where(m => m.IsStatic && m.GetParameters().Any(p => p.Name == "shadowColor" && p.ParameterType == typeof(Color))))
        {
            h.Patch(m, prefix: prefix);
            n++;
        }
        Log.Info($"Text shadow: {n} methods");
    }

    public static bool Toggle() => Hidden = !Hidden;

    private static void Prefix(ref Color shadowColor)
    {
        if (Hidden)
        {
            shadowColor = Color.Transparent;
        }
    }
}
