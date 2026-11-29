using System.Diagnostics;
using DistantWorlds.UI;
using DistantWorlds2;
using HarmonyLib;

namespace DW2UIThemes;

/// <summary>
/// When the window changes size, the game resizes the 3D view and updates the UI's screen size
/// (DWGame.OnWindowClientSizeChanged → ScaledRenderer.ResetScreenSize), but never lays the panels
/// out again. Applying the options does: GameSettingsDialogOk → ScaledRenderer.SetScaling →
/// UserInterfaceController.UpdateLayout. So after a resize we call SetScaling with the current UI size,
/// once the window has stopped changing (a drag sends many resize events).
///
/// Came from Window Fit, the author's personal mod, merged into UI Themes in 0.6.0.
///
/// Only resizes made by the player count: the game resizes the window itself while starting and while
/// applying the options (SetDisplay), and lays the UI out on its own afterwards. Calling SetScaling
/// during startup, before the UI is ready, crashed the game (ShipStatusPanel.Render), so we also wait
/// for the renderer to be initialized and a game to be loaded.
/// </summary>
internal static class Fit
{
    private const double SettleSeconds = 0.3;

    private static readonly Stopwatch sinceResize = new();
    private static bool pending;
    private static bool inSetDisplay;
    private static (int w, int h) laidOutFor;

    public static void Install(Harmony h)
    {
        h.Patch(AccessTools.Method(typeof(DWGame), "OnWindowClientSizeChanged"),
            postfix: new HarmonyMethod(typeof(Fit), nameof(SizeChangedPostfix)));
        h.Patch(AccessTools.Method(typeof(DWGame), nameof(DWGame.SetDisplay)),
            prefix: new HarmonyMethod(typeof(Fit), nameof(SetDisplayPrefix)),
            finalizer: new HarmonyMethod(typeof(Fit), nameof(SetDisplayFinalizer)));
        foreach (var m in AccessTools.GetDeclaredMethods(typeof(ScaledRenderer)).Where(m => m.Name == nameof(ScaledRenderer.SetScaling)))
        {
            h.Patch(m, postfix: new HarmonyMethod(typeof(Fit), nameof(SetScalingPostfix)));
        }
        h.Patch(AccessTools.Method(typeof(DWGame), "Update"),
            postfix: new HarmonyMethod(typeof(Fit), nameof(UpdatePostfix)));
    }

    private static void SetDisplayPrefix() => inSetDisplay = true;

    private static Exception SetDisplayFinalizer(Exception __exception)
    {
        inSetDisplay = false;
        return __exception;
    }

    /// <summary>Whoever called it, the UI is now laid out for the current size.</summary>
    private static void SetScalingPostfix() =>
        laidOutFor = (UserInterfaceController.ScreenWidth, UserInterfaceController.ScreenHeight);

    private static void SizeChangedPostfix(DWGame __instance)
    {
        if (inSetDisplay || __instance.Galaxy == null)
        {
            return;
        }
        pending = true;
        sinceResize.Restart();
    }

    private static void UpdatePostfix(DWGame __instance)
    {
        if (!pending || sinceResize.Elapsed.TotalSeconds < SettleSeconds)
        {
            return;
        }
        pending = false;
        try
        {
            var size = (UserInterfaceController.ScreenWidth, UserInterfaceController.ScreenHeight);
            if (size == laidOutFor || size.ScreenWidth <= 0 || size.ScreenHeight <= 0)
            {
                return;
            }
            if (__instance.Renderer is not ScaledRenderer { IsInitialized: true } renderer
                || __instance.DWSettings == null || __instance.Galaxy == null)
            {
                Log.Info("Window resized while no game is running; layout left to the game.");
                return;
            }
            var uiSize = __instance.DWSettings.UserInterfaceSize;
            Log.Info($"Window settled at {size.ScreenWidth}x{size.ScreenHeight}: laying the UI out again (SetScaling {uiSize}).");
            renderer.SetScaling(uiSize);
            // SetScaling moves the bottom-right cockpit panel but leaves its buttons without icons. The
            // options' OK rebuilds them with SetCockpitUserInterface (74 buttons, 144 icons) and places the
            // message controls with SetMessageControlPositions; we do the same.
            Step("SetCockpitUserInterface", renderer.SetCockpitUserInterface);
            Step("SetMessageControlPositions", renderer.SetMessageControlPositions);
        }
        catch (Exception e)
        {
            Log.Error("Layout after resize failed: " + e);
        }
    }

    private static void Step(string name, Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Log.Error($"{name} after resize failed: {e}");
        }
    }
}
