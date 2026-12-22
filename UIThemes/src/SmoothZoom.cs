using System.Diagnostics;
using DistantWorlds.Types;
using DistantWorlds2;
using HarmonyLib;
using Stride.Input;

namespace DW2UIThemes;

/// <summary>
/// The mouse wheel zooms the map smoothly, as Page Up and Page Down do, instead of a jump per notch.
/// Mapped with zoom.flag (ZoomProbe), 2026-12-02: a notch comes as ScaledRenderer.DoScrollWheel(±240, mouse point),
/// which calls Zoom(±720, timePassed, timeInSeconds, mouse x, y) once (about 17% of the camera's height); the keys
/// call ZoomIn/ZoomOut every frame, each a small Zoom toward the screen's center. The mod lets DoScrollWheel run
/// (it keeps its own checks) but holds the Zoom it calls, and gives that amount back over the next frames, a share
/// of what is left each frame, toward the same point. Another notch adds to what is left; one the other way
/// starts over in that direction.
///
/// With Shift held a notch is worth ShiftFactor of them, with the smooth zoom on or off (the game ignores Shift in
/// the map's wheel, and caps what a notch gives, so the Zoom it calls is what gets multiplied).
/// </summary>
internal static class SmoothZoom
{
    /// <summary>From the settings ("SmoothWheelZoom"); Ctrl+Alt+W switches it for the session.</summary>
    public static bool Enabled = true;

    /// <summary>Seconds for about two thirds of a notch: most of it is done in three times this.</summary>
    private const double Tau = 0.07;

    private const float ShiftFactor = 2f;

    private static ScaledRenderer renderer;
    private static float pending;
    private static int x, y;
    private static float timePassed, timeInSeconds;
    private static readonly Stopwatch clock = new();
    [ThreadStatic] private static bool inWheel;
    [ThreadStatic] private static bool replaying;
    private static int logged;

    public static void Install(Harmony h)
    {
        var r = typeof(ScaledRenderer);
        h.Patch(AccessTools.Method(r, nameof(ScaledRenderer.DoScrollWheel)),
            prefix: new HarmonyMethod(typeof(SmoothZoom), nameof(WheelPrefix)),
            finalizer: new HarmonyMethod(typeof(SmoothZoom), nameof(WheelFinalizer)));
        h.Patch(AccessTools.Method(r, nameof(ScaledRenderer.Zoom), new[] { typeof(float), typeof(double), typeof(float), typeof(int), typeof(int) }),
            prefix: new HarmonyMethod(typeof(SmoothZoom), nameof(ZoomPrefix)));
    }

    public static bool Toggle()
    {
        Enabled = !Enabled;
        if (!Enabled)
        {
            pending = 0f;
        }
        return Enabled;
    }

    /// <summary>Drops what is left of a notch.</summary>
    public static void Stop() => pending = 0f;

    private static void WheelPrefix() => inWheel = true;

    private static Exception WheelFinalizer(Exception __exception)
    {
        inWheel = false;
        return __exception;
    }

    private static bool ShiftHeld() => (Galaxy.Game as DWGame)?.Input is { HasKeyboard: true } input
        && (input.IsKeyDown(Keys.LeftShift) || input.IsKeyDown(Keys.RightShift));

    /// <summary>The wheel's Zoom: kept for the frames to come instead of done at once.</summary>
    private static bool ZoomPrefix(ScaledRenderer __instance, ref float zoomAmount, double timePassed, float timeInSeconds, int x, int y)
    {
        if (!inWheel || replaying)
        {
            return true;
        }
        if (ShiftHeld())
        {
            zoomAmount *= ShiftFactor;
        }
        if (!Enabled)
        {
            return true;
        }
        renderer = __instance;
        if (pending != 0f && Math.Sign(pending) != Math.Sign(zoomAmount))
        {
            pending = 0f; // the other way: start over
        }
        pending += zoomAmount;
        SmoothZoom.x = x;
        SmoothZoom.y = y;
        SmoothZoom.timePassed = (float)timePassed;
        SmoothZoom.timeInSeconds = timeInSeconds;
        if (!clock.IsRunning)
        {
            clock.Restart();
        }
        if (logged++ < 5)
        {
            Log.Info($"Smooth zoom: notch of {zoomAmount} at ({x},{y}), {pending} to go");
        }
        return false;
    }

    /// <summary>Every frame (DWGame.Update): a share of what is left, by the time since the last frame.</summary>
    public static void Tick()
    {
        if (pending == 0f || renderer == null)
        {
            clock.Reset();
            return;
        }
        double dt = clock.Elapsed.TotalSeconds;
        clock.Restart();
        float step = (float)(pending * (1 - Math.Exp(-Math.Min(dt, 0.1) / Tau)));
        if (Math.Abs(pending - step) < Math.Abs(pending) * 0.01f + 1f)
        {
            step = pending; // the last bit
        }
        pending -= step;
        if (step == 0f)
        {
            return;
        }
        try
        {
            if (!renderer.CanPanZoomView())
            {
                pending = 0f;
                return;
            }
            replaying = true;
            renderer.Zoom(step, timePassed, timeInSeconds, x, y);
        }
        catch (Exception e)
        {
            pending = 0f;
            Log.Warn("Smooth zoom: " + e.Message);
        }
        finally
        {
            replaying = false;
        }
    }
}
