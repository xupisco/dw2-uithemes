using DistantWorlds.UI;
using HarmonyLib;
using Stride.Core.Mathematics;

namespace DW2UIThemes;

/// <summary>
/// Hovering a group in the system summary at the bottom of the map ("15" ships) opens rows of icons above it
/// (SystemSummary.ActiveItem.ItemRegions). The game lays the rows out across the panel's width, but where the
/// panel was at that moment: the panel is centred on screen and changes width with its content, and the rows are
/// not laid out again, so at times they stick out to one side (icons at x 703..1093 with the panel at 765..1155,
/// 2026-11-29). Before the panel updates and draws, the mod moves rows that stick out back to the panel's centre;
/// the mouse uses the same regions, so hovering an icon follows. Nothing changes while the rows are inside.
/// </summary>
internal static class SummaryIcons
{
    private const int MaxLogs = 10;
    private static int logs;

    public static void Install(Harmony h)
    {
        var prefix = new HarmonyMethod(typeof(SummaryIcons), nameof(Prefix));
        foreach (var m in AccessTools.GetDeclaredMethods(typeof(SystemSummary)).Where(m => m.Name is "Render" or "Update"))
        {
            h.Patch(m, prefix: prefix);
        }
    }

    private static void Prefix(SystemSummary __instance)
    {
        try
        {
            var s = __instance;
            var regions = s.ActiveItem?.ItemRegions;
            if (regions == null || regions.Length == 0)
            {
                return;
            }
            float min = float.MaxValue, max = float.MinValue;
            foreach (var r in regions)
            {
                min = Math.Min(min, r.X);
                max = Math.Max(max, r.X + r.Width);
            }
            float left = s.Position.X + s.Padding;
            float right = s.Position.X + s.Size.X - s.Padding;
            // Only when the rows stick out; then centred in the panel, as the game lays them out when it gets the
            // position right (2026-12-02: icons 610..1000 in a panel 688..1233 went to the left edge at first).
            if (min >= left - 0.5f && max <= right + 0.5f)
            {
                return;
            }
            float shift = (left + right) / 2f - (min + max) / 2f;
            if (Math.Abs(shift) < 0.5f)
            {
                return;
            }
            for (int i = 0; i < regions.Length; i++)
            {
                regions[i] = new RectangleF(regions[i].X + shift, regions[i].Y, regions[i].Width, regions[i].Height);
            }
            if (logs < MaxLogs)
            {
                logs++;
                Log.Info($"System summary icons: {regions.Length} icons at x {min:0}..{max:0}, panel {left:0}..{right:0}{(s.Parent != null ? " (has a parent)" : "")}; moved {shift:+0;-0} px.");
            }
        }
        catch (Exception e)
        {
            Log.Warn("System summary icons: " + e.Message);
        }
    }
}
