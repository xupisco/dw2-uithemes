using DistantWorlds2;
using HarmonyLib;
using Stride.Core.Mathematics;

namespace DW2UIThemes;

/// <summary>
/// Panning the map with the left button no longer drops the selection. On a left press on the map the game
/// queues SelectItemAtScreenPoint(x, y) on a worker thread (ScaledRenderer.DoMouseDown), which selects what is
/// under the cursor, or nothing on empty space, right away: so starting a pan on empty space deselected.
/// The mod holds that one call until the button is released, and lets it run only if the mouse barely moved
/// (a click); after a drag (a pan) it is dropped. Everything else DoMouseDown does is left alone.
/// With Shift or Ctrl held the game's behavior is kept (adding to the selection, drag selection).
/// Mapped with clicks.flag (ClickProbe), 2026-11-29.
/// </summary>
internal static class MapPan
{
    /// <summary>From the settings ("KeepSelectionOnPan").</summary>
    public static bool Enabled = true;

    // Farther than this from the press point, in screen pixels, is a drag.
    private const int DragPixels = 6;

    private static readonly object gate = new();
    private static bool pressed;            // left button down on the map, no modifiers
    private static bool released;
    private static Point downPoint;
    private static bool dragged;
    private static (int x, int y, bool add)? held; // the selection call we are holding
    [ThreadStatic] private static bool replaying;

    public static void Install(Harmony h)
    {
        var r = typeof(ScaledRenderer);
        h.Patch(AccessTools.Method(r, nameof(ScaledRenderer.DoMouseDown),
                new[] { typeof(Point), typeof(bool), typeof(DistantWorlds.Types.Empire), typeof(bool), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(MapPan), nameof(DownPrefix)));
        h.Patch(AccessTools.Method(r, nameof(ScaledRenderer.DoMouseHeldDown)),
            prefix: new HarmonyMethod(typeof(MapPan), nameof(HeldPrefix)));
        h.Patch(AccessTools.Method(r, nameof(ScaledRenderer.DoMouseUp),
                new[] { typeof(Point), typeof(bool), typeof(DistantWorlds.Types.Empire), typeof(float) }),
            prefix: new HarmonyMethod(typeof(MapPan), nameof(UpPrefix)));
        h.Patch(AccessTools.Method(r, nameof(ScaledRenderer.SelectItemAtScreenPoint)),
            prefix: new HarmonyMethod(typeof(MapPan), nameof(SelectPrefix)));
    }

    private static void DownPrefix(Point mousePoint, bool isLeftButtonClicked, bool shiftDown, bool ctrlDown)
    {
        lock (gate)
        {
            pressed = Enabled && isLeftButtonClicked && !shiftDown && !ctrlDown;
            released = false;
            dragged = false;
            downPoint = mousePoint;
            held = null;
        }
    }

    private static void HeldPrefix(Point mousePoint, bool isLeftButtonDown)
    {
        lock (gate)
        {
            if (pressed && isLeftButtonDown && !dragged && Far(mousePoint))
            {
                dragged = true;
            }
        }
    }

    private static void UpPrefix(ScaledRenderer __instance, Point mousePoint, bool isLeftButtonReleased)
    {
        (int x, int y, bool add)? run = null;
        lock (gate)
        {
            if (!pressed || !isLeftButtonReleased)
            {
                return;
            }
            if (Far(mousePoint))
            {
                dragged = true;
            }
            released = true;
            if (held is { } call)
            {
                pressed = false; // This press is settled; otherwise the worker hasn't run yet and decides itself.
                if (!dragged)
                {
                    run = call;
                }
            }
            held = null;
        }
        if (run is { } c)
        {
            // The game runs it on a worker thread too.
            ThreadPool.QueueUserWorkItem(_ => Replay(__instance, c.x, c.y, c.add));
        }
    }

    /// <summary>Holds the call DoMouseDown queued for this press; any other caller goes through.</summary>
    private static bool SelectPrefix(int screenX, int screenY, bool addToCurrentShipList)
    {
        if (replaying)
        {
            return true;
        }
        lock (gate)
        {
            if (!pressed || screenX != downPoint.X || screenY != downPoint.Y)
            {
                return true;
            }
            if (released)
            {
                // The worker ran after the release (a very quick click): decide now.
                pressed = false;
                return !dragged;
            }
            held = (screenX, screenY, addToCurrentShipList);
            return false;
        }
    }

    private static void Replay(ScaledRenderer renderer, int x, int y, bool add)
    {
        replaying = true;
        try
        {
            renderer.SelectItemAtScreenPoint(x, y, add);
        }
        catch (Exception e)
        {
            Log.Error("Map click selection failed: " + e);
        }
        finally
        {
            replaying = false;
        }
    }

    private static bool Far(Point p) =>
        Math.Abs(p.X - downPoint.X) > DragPixels || Math.Abs(p.Y - downPoint.Y) > DragPixels;
}
