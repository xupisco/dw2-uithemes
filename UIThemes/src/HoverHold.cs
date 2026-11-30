using System.Reflection;
using DistantWorlds.Types;
using DistantWorlds2;
using HarmonyLib;
using Stride.Core.Mathematics;

namespace DW2UIThemes;

/// <summary>
/// On the galaxy map the hovered star system opens a bigger panel over its name badge. The game still picks the
/// hovered system (ScaledRenderer.DetermineHoveredSystem) from the small name badges alone (CartoucheRegions):
/// moving the mouse inside the open panel either drops it (outside the small badge) or switches to another system
/// whose small badge lies under the panel. Seen with hover.flag (HoverProbe), 2026-11-29: the mouse inside
/// Horecani's open panel picked Rhamses Kallu, whose name badge overlaps it.
/// While the mouse is inside the open panel of the system already hovered, we keep that system. Anywhere else the
/// game's choice stands.
///
/// The open panel is the game's CartoucheRegionsHovered entry with the system's Id. With Refreshed Galaxy and
/// Overlays (DW2R-Galaxy-View) the panel on screen is the mod's own, measured from its content and taller than the
/// game's region (star type, resource tray): we note where that mod draws it (a postfix on its private
/// SystemBadgesFeature.DrawContent with hover = true) and count only that rectangle, while it is still being drawn.
/// If that mod is missing or changes, the game's region is used.
///
/// DetermineHoveredSystem runs on a worker thread while the map draws, so the lists are read defensively.
/// </summary>
internal static class HoverHold
{
    private sealed class Open
    {
        public int SystemId;
        public RectangleF Rect;
        public long Frame;
    }

    private static volatile Open refreshedOpen;
    private static bool followRefreshed;
    private static long frame;
    private static bool logged;

    public static void Install(Harmony h)
    {
        h.Patch(AccessTools.Method(typeof(ScaledRenderer), "DetermineHoveredSystem"),
            postfix: new HarmonyMethod(typeof(HoverHold), nameof(Postfix)));
        h.Patch(AccessTools.Method(typeof(DWGame), "Update"),
            postfix: new HarmonyMethod(typeof(HoverHold), nameof(UpdatePostfix)));
        HookRefreshed(h);
    }

    private static void HookRefreshed(Harmony h)
    {
        var type = AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetType("DW2R_Galaxy_View.Stars.SystemBadgesFeature", false))
            .FirstOrDefault(t => t != null);
        if (type == null)
        {
            Log.Info("Hold hovered system: Refreshed Galaxy and Overlays not loaded; using the game's panel regions.");
            return;
        }
        var draw = AccessTools.GetDeclaredMethods(type).FirstOrDefault(m => m.Name == "DrawContent"
            && m.GetParameters().Any(p => p.Name == "r" && p.ParameterType == typeof(RectangleF))
            && m.GetParameters().Any(p => p.Name == "hover" && p.ParameterType == typeof(bool)));
        if (draw == null)
        {
            Log.Info("Hold hovered system: Refreshed Galaxy and Overlays has no DrawContent(r, hover) any more; using the game's panel regions.");
            return;
        }
        h.Patch(draw, postfix: new HarmonyMethod(typeof(HoverHold), nameof(RefreshedDrawPostfix)));
        followRefreshed = true;
        Log.Info("Hold hovered system: following Refreshed Galaxy and Overlays' open panels.");
    }

    private static void UpdatePostfix() => frame++;

    /// <summary>Refreshed draws the open panel of the hovered system (hover = true) at r.</summary>
    private static void RefreshedDrawPostfix(RectangleF r, bool hover)
    {
        if (!hover)
        {
            return;
        }
        try
        {
            if ((Galaxy.Game as DWGame)?.Renderer is ScaledRenderer { HoveredSystem: { } s })
            {
                refreshedOpen = new Open { SystemId = s.SystemId, Rect = r, Frame = frame };
            }
        }
        catch
        {
            // Only a hint for the hover; never let it break the other mod's drawing.
        }
    }

    private static void Postfix(ScaledRenderer __instance, Point mousePoint, ref StarSystem __result)
    {
        try
        {
            var current = __instance.HoveredSystem;
            if (current == null || ReferenceEquals(current, __result))
            {
                return;
            }
            var mouse = new Vector2(mousePoint.X, mousePoint.Y);
            if (InsideOpenPanel(__instance, current, mouse))
            {
                if (!logged)
                {
                    logged = true;
                    Log.Info($"Hovered system held: mouse inside {current.Name}'s open panel, the game picked {(__result == null ? "nothing" : __result.Name)} (logged once).");
                }
                __result = current;
            }
        }
        catch (Exception e)
        {
            Log.Warn("Hovered system hold: " + e.Message);
        }
    }

    private static bool InsideOpenPanel(ScaledRenderer renderer, StarSystem system, Vector2 mouse)
    {
        // Drawn in the last few frames: older than that, the panel is gone or moved.
        if (refreshedOpen is { } o && o.SystemId == system.SystemId && frame - o.Frame <= 10 && o.Rect.Contains(mouse))
        {
            return true;
        }
        // With Refreshed, its panel is the one on screen. The game keeps an open region for whatever system is
        // hovered even when nothing is drawn there, and holding the system keeps that region alive, so counting it
        // would hold an invisible panel and send the click to that system.
        if (followRefreshed)
        {
            return false;
        }
        if (renderer.CartoucheRegionsHovered is not { } open)
        {
            return false;
        }
        for (int i = 0; i < open.Count; i++)
        {
            CartoucheRegion c;
            try
            {
                c = open[i];
            }
            catch (ArgumentOutOfRangeException)
            {
                break; // The map changed the list meanwhile.
            }
            if (c != null && c.Id == system.SystemId && c.Region.Contains(mouse))
            {
                return true;
            }
        }
        return false;
    }
}
