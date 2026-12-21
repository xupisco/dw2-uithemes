using System.Reflection;
using DistantWorlds.Types;
using DistantWorlds.UI;
using DistantWorlds2;
using Stride.Core.Mathematics;

namespace DW2UIThemes;

/// <summary>
/// Developer tool: opacity.flag in the log folder writes, once, every visible interface control that draws
/// see-through (Opacity or TargetOpacity under 1, or a background with alpha under 255): its type, name, the
/// field that holds it, opacity and background, and its parent chain. Finds which control and value make a panel
/// show the map through it (the empire panel beside the diplomacy list, 2026-11-30). Roots: the game's custom
/// controls, the hovered control and every DWControl field of the map renderer and the interface controller.
/// </summary>
internal static class OpacityProbe
{
    private const int MaxLines = 300;

    public static void Run()
    {
        try
        {
            var roots = new List<(string Where, DWControl Control)>();
            if (UserInterfaceController.CustomControls is { } custom)
            {
                foreach (var (name, control) in custom.ToArray())
                {
                    roots.Add(($"CustomControls[{name}]", control));
                }
            }
            if (UserInterfaceController.HoveredControl is DWControl hovered)
            {
                roots.Add(("HoveredControl", hovered));
            }
            if (UserInterfaceController.PreviewWindow is { } preview)
            {
                roots.Add(("PreviewWindow", preview));
            }
            AddFields(roots, typeof(UserInterfaceController), null);
            if ((Galaxy.Game as DWGame)?.Renderer is ScaledRenderer renderer)
            {
                AddFields(roots, renderer.GetType(), renderer);
            }

            Log.Info($"Opacity probe: {roots.Count} roots; PreviewWindowOpacity {UserInterfaceController.PreviewWindowOpacity}, hover {UserInterfaceController.PreviewWindowHoverOpacity}, panel opacity setting {PanelOpacity.Value}.");
            if (UserInterfaceController.HoveredControl is DWControl h)
            {
                Log.Info("  hovered chain: " + Chain(h));
            }
            var seen = new HashSet<DWControl>(ReferenceEqualityComparer.Instance);
            int lines = 0;
            foreach (var (where, control) in roots)
            {
                Walk(control, where, 0, seen, ref lines);
            }
            Log.Info($"Opacity probe: {lines} see-through controls listed.");
        }
        catch (Exception e)
        {
            Log.Warn("Opacity probe: " + e);
        }
    }

    internal static void AddFields(List<(string, DWControl)> roots, Type type, object instance)
    {
        var flags = BindingFlags.Public | BindingFlags.NonPublic | (instance == null ? BindingFlags.Static : BindingFlags.Instance);
        foreach (var f in type.GetFields(flags))
        {
            if (!typeof(DWControl).IsAssignableFrom(f.FieldType))
            {
                continue;
            }
            try
            {
                if (f.GetValue(instance) is DWControl c)
                {
                    roots.Add(($"{type.Name}.{f.Name}", c));
                }
            }
            catch
            {
                // Skip a field that cannot be read.
            }
        }
    }

    private static void Walk(DWControl c, string where, int depth, HashSet<DWControl> seen, ref int lines)
    {
        if (c == null || depth > 8 || lines >= MaxLines || !seen.Add(c) || !c.Visible)
        {
            return;
        }
        float opacity = c.Opacity;
        bool seeThrough = opacity < 0.999f || (c.TargetOpacity > 0f && c.TargetOpacity < 0.999f)
            || (c.BackColor.A > 0 && c.BackColor.A < 255);
        if (seeThrough)
        {
            lines++;
            Log.Info($"  {new string(' ', depth * 2)}{c.GetType().Name} \"{c.Name}\" at {where}: opacity {opacity:0.###} (target {c.TargetOpacity:0.###}), back {Hex(c.BackColor)}; parents {Chain(c.Parent)}");
        }
        if (c.Controls is { } children)
        {
            foreach (var child in children.ToArray())
            {
                Walk(child, $"{where}/{child?.GetType().Name}", depth + 1, seen, ref lines);
            }
        }
    }

    private static string Chain(DWControl c)
    {
        var parts = new List<string>();
        for (int i = 0; c != null && i < 8; i++, c = c.Parent)
        {
            parts.Add($"{c.GetType().Name} \"{c.Name}\" ({c.Opacity:0.##}, {Hex(c.BackColor)})");
        }
        return parts.Count == 0 ? "none" : string.Join(" < ", parts);
    }

    private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}{c.A:X2}";
}
