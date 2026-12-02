using DistantWorlds.Types;
using DistantWorlds2;
using HarmonyLib;
using Stride.Core.Mathematics;

namespace DW2UIThemes;

/// <summary>
/// Panning unlocks a view locked on an item ("Lock View on Selected", "Camera view locked on X"): dragging the map
/// with the left button, or the keys that move the view (UI_MoveViewLeft/Right/Forward/Backward, WASD by default,
/// whatever they are bound to). The game only unlocks on a change of view. Orbiting (the middle button) and
/// zooming keep the lock. The keys come through InputSystem.HandleKeyPress(keyMapping), whose TaskType names the
/// action; the drag is a left press on the map (ScaledRenderer.DoMouseDown) followed by a move of a few pixels
/// while held (DoMouseHeldDown), as MapPan tells a pan from a click. 2026-12-02.
/// </summary>
internal static class ViewUnlock
{
    /// <summary>From the settings ("UnlockViewOnPan").</summary>
    public static bool Enabled = true;

    private const int DragPixels = 6;

    private static bool pressed;
    private static Point downPoint;

    public static void Install(Harmony h)
    {
        var r = typeof(ScaledRenderer);
        h.Patch(AccessTools.Method(typeof(InputSystem), nameof(InputSystem.HandleKeyPress)),
            prefix: new HarmonyMethod(typeof(ViewUnlock), nameof(KeyPrefix)));
        h.Patch(AccessTools.Method(r, nameof(ScaledRenderer.DoMouseDown),
                new[] { typeof(Point), typeof(bool), typeof(Empire), typeof(bool), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(ViewUnlock), nameof(DownPrefix)));
        h.Patch(AccessTools.Method(r, nameof(ScaledRenderer.DoMouseHeldDown)),
            prefix: new HarmonyMethod(typeof(ViewUnlock), nameof(HeldPrefix)));
    }

    private static void KeyPrefix(KeyMapping keyMapping)
    {
        if (Enabled && keyMapping != null && keyMapping.TaskType is GameTaskType.UI_MoveViewLeft or GameTaskType.UI_MoveViewRight
            or GameTaskType.UI_MoveViewForward or GameTaskType.UI_MoveViewBackward)
        {
            Unlock("keys");
        }
    }

    private static void DownPrefix(Point mousePoint, bool isLeftButtonClicked)
    {
        pressed = Enabled && isLeftButtonClicked;
        downPoint = mousePoint;
    }

    private static void HeldPrefix(ScaledRenderer __instance, Point mousePoint, bool isLeftButtonDown)
    {
        if (!pressed)
        {
            return;
        }
        if (!isLeftButtonDown)
        {
            pressed = false;
            return;
        }
        if (Math.Abs(mousePoint.X - downPoint.X) > DragPixels || Math.Abs(mousePoint.Y - downPoint.Y) > DragPixels)
        {
            pressed = false; // once per drag
            Unlock("drag", __instance);
        }
    }

    private static void Unlock(string how, ScaledRenderer renderer = null)
    {
        try
        {
            renderer ??= (Galaxy.Game as DWGame)?.Renderer as ScaledRenderer;
            if (renderer?.LockedOnItem != null)
            {
                renderer.SetLockViewOnSelected(null);
                Log.Info($"View unlocked by the {how}");
            }
        }
        catch (Exception e)
        {
            Log.Warn("View unlock: " + e.Message);
        }
    }
}
