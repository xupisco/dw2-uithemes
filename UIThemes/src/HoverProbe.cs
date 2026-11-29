using System.Diagnostics;
using System.Reflection;
using DistantWorlds.Types;
using DistantWorlds2;
using HarmonyLib;
using Stride.Core.Mathematics;

namespace DW2UIThemes;

/// <summary>
/// Developer tool: hover.flag in the log folder records for 20 seconds how the map picks the hovered star system
/// (ScaledRenderer.DetermineHoveredSystem): the mouse point, the system it returns, and every system badge region
/// (CartoucheRegions, CartoucheRegionsOther, CartoucheRegionsHovered) under the mouse. A line is logged when the
/// result or the regions under the mouse change, not on every mouse move. The patches exist only while it records.
/// </summary>
internal static class HoverProbe
{
    private const double Seconds = 20;
    private const int MaxLines = 300;

    private static readonly Stopwatch running = new();
    private static Harmony harmony;
    private static bool active;
    private static readonly Dictionary<string, string> lastKeys = new();
    private static int lines;
    private static bool callerLogged;

    public static void Start()
    {
        if (active)
        {
            return;
        }
        try
        {
            harmony ??= new Harmony("dw2uithemes.hover-probe");
            harmony.UnpatchAll(harmony.Id);
            int n = 0;
            foreach (var m in AccessTools.GetDeclaredMethods(typeof(ScaledRenderer))
                .Where(m => m.Name is "DetermineHoveredSystem" or "RefreshHoveredWithDefaultMission"))
            {
                try
                {
                    harmony.Patch(m, postfix: new HarmonyMethod(typeof(HoverProbe),
                        m.ReturnType == typeof(void) ? nameof(VoidPostfix) : nameof(Postfix)));
                    n++;
                }
                catch (Exception e)
                {
                    Log.Warn($"Hover probe: skipped {m.Name}: {e.Message}");
                }
            }
            lastKeys.Clear();
            lines = 0;
            callerLogged = false;
            active = true;
            running.Restart();
            Log.Info($"Hover probe: recording for {Seconds} s ({n} methods).");
        }
        catch (Exception e)
        {
            Log.Warn("Hover probe failed to start: " + e.Message);
        }
    }

    /// <summary>Called once a second with the other flags.</summary>
    public static void Check()
    {
        if (!active || running.Elapsed.TotalSeconds < Seconds)
        {
            return;
        }
        active = false;
        try
        {
            harmony.UnpatchAll(harmony.Id);
        }
        catch (Exception e)
        {
            Log.Warn("Hover probe: could not remove patches: " + e.Message);
        }
        Log.Info($"Hover probe: done ({lines} lines).");
    }

    private static void VoidPostfix(ScaledRenderer __instance, MethodBase __originalMethod, object[] __args) =>
        Postfix(__instance, __originalMethod, __args, null);

    private static void Postfix(ScaledRenderer __instance, MethodBase __originalMethod, object[] __args, object __result)
    {
        if (!active || lines >= MaxLines)
        {
            return;
        }
        try
        {
            var mouse = __args.Length > 0 && __args[0] is Point p ? p : default;
            string result = __originalMethod.Name == "DetermineHoveredSystem"
                ? Name(__result as StarSystem)
                : $"hoveredSystem {Name(__instance.HoveredSystem)}, object {Name(__instance.HoveredObject)}";
            var under = new List<string>();
            foreach (var (label, list) in new[] { ("main", __instance.CartoucheRegions), ("other", __instance.CartoucheRegionsOther), ("hovered", __instance.CartoucheRegionsHovered) })
            {
                if (list == null)
                {
                    continue;
                }
                foreach (CartoucheRegion c in list)
                {
                    if (c != null && c.Region.Contains(new Vector2(mouse.X, mouse.Y)))
                    {
                        under.Add($"{label}#{c.Id} {Name(c.ExtraData)} {Rect(c.Region)}" + (c.SimpleBadge != null ? $" simple {Rect(c.SimpleBadgeRegionTotal)}" : ""));
                    }
                }
            }
            string key = $"{__originalMethod.Name}|{result}|{string.Join(";", under)}";
            if (lastKeys.TryGetValue(__originalMethod.Name, out var last) && last == key)
            {
                return;
            }
            lastKeys[__originalMethod.Name] = key;
            lines++;
            int counts = (__instance.CartoucheRegions?.Count ?? 0) + (__instance.CartoucheRegionsOther?.Count ?? 0) + (__instance.CartoucheRegionsHovered?.Count ?? 0);
            Log.Info($"Hover probe: {__originalMethod.Name} mouse ({mouse.X},{mouse.Y}) → {result}; regions under mouse ({counts} in all): {(under.Count == 0 ? "none" : string.Join(" | ", under))}");
            if (!callerLogged)
            {
                callerLogged = true;
                var frames = new StackTrace(1, false).GetFrames() ?? Array.Empty<StackFrame>();
                Log.Info("Hover probe: called from " + string.Join(" < ", frames.Select(f => f.GetMethod())
                    .Where(m => m?.DeclaringType != null && !m.DeclaringType.FullName.StartsWith("HarmonyLib") && !m.DeclaringType.FullName.StartsWith("DW2UIThemes"))
                    .Take(5).Select(m => $"{m.DeclaringType.Name}.{m.Name}")));
            }
        }
        catch (Exception e)
        {
            Log.Warn("Hover probe: " + e.Message);
        }
    }

    private static string Rect(RectangleF r) => $"[{r.X:0},{r.Y:0} {r.Width:0}x{r.Height:0}]";

    private static string Name(object o) => o switch
    {
        null => "null",
        StarSystem s => $"system {s.Name} ({s.SystemId})",
        _ => $"{o.GetType().Name} {o.GetType().GetProperty("Name", BindingFlags.Public | BindingFlags.Instance)?.GetValue(o) ?? (o.GetType().GetField("Name") is { } f ? f.GetValue(o) : "")}",
    };
}
