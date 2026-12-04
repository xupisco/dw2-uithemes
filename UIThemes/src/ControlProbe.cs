using System.Reflection;
using DistantWorlds.UI;
using Stride.Core.Mathematics;

namespace DW2UIThemes;

/// <summary>
/// Developer tool: controls.flag holding type names ("ScrollablePanel DWPanel") lists every live control of those
/// types (tracked by LiveRefresh from DWControl's constructor) with its name, visibility, opacity, BackColorResolved
/// and every Color field it has, its base classes' included. Made to find where the economy panel's #080808
/// background comes from (2026-12-04).
/// </summary>
internal static class ControlProbe
{
    private const int MaxControls = 40;

    public static void Run(string text)
    {
        var names = (text ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        if (names.Count == 0)
        {
            Log.Warn("Control probe: controls.flag needs one or more type names.");
            return;
        }
        try
        {
            var found = LiveRefresh.Controls().Where(c => names.Contains(c.GetType().Name)).ToList();
            Log.Info($"Control probe: {found.Count} live control(s) of {string.Join(", ", names)}; listing {Math.Min(found.Count, MaxControls)}, visible first.");
            foreach (var c in found.OrderByDescending(c => c.Visible).Take(MaxControls))
            {
                var fields = new List<string>();
                for (var t = c.GetType(); t != null && t != typeof(object); t = t.BaseType)
                {
                    foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        if (f.FieldType == typeof(Color))
                        {
                            fields.Add($"{f.Name} {Hex((Color)f.GetValue(c))}");
                        }
                    }
                }
                Log.Info($"  {c.GetType().Name} \"{c.Name}\" visible {c.Visible}, opacity {c.Opacity:0.###}, BackColorResolved {Hex(c.BackColorResolved)}; {string.Join(", ", fields)}");
            }
        }
        catch (Exception e)
        {
            Log.Warn("Control probe: " + e.Message);
        }
    }

    private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}{c.A:X2}";
}
