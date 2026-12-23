using DistantWorlds.Types;
using DistantWorlds2;
using HarmonyLib;
using Stride.Core.Mathematics;

namespace DW2UIThemes;

/// <summary>
/// The key of "Zoom to Selected" (UI_ZoomItem, Backspace by default) goes back to where the camera was when pressed
/// again. The game's own way there is a jump (InputSystem.HandleKeyPress calls ScaledRenderer.ZoomToItem, which calls
/// SetView), and so is the way back: ScaledRenderer.SetZoomView, what the game's "Zoom to System level" and the others
/// use; it takes a point of the galaxy, a scene and a height, and works out the scene's origin. Read from the
/// method bodies, 2026-12-22.
///
/// What a press does (Decide): with nothing selected, back, if there is a view kept. With the object of the last
/// zoom still selected, back; if it flew off the screen, to it again, and the kept view stays. With another object,
/// the view is kept and the game zooms, so the next press returns to the first one. The views kept that way form a
/// chain down to the wide one (View.Before), and going back takes one step of it.
/// All that while the camera is near. Near is by height only: less than half of the way up to the wide view, in
/// proportion, and never less than NearFactor times the height the zoom left it at, so adjusting the zoom does not
/// count. Farther than that the player chose a new wide view, and the chain starts over from it.
///
/// A view kept around an object follows it (View.Anchor): a ship that moved meanwhile is where the camera returns.
/// </summary>
internal static class ZoomReturn
{
    /// <summary>From the settings ("ZoomToSelectedReturns").</summary>
    public static bool Enabled;

    internal const float NearFactor = 4f;

    internal enum Act { Zoom, KeepAndZoom, StepAndZoom, Back }

    private sealed class View
    {
        public WeakReference<Galaxy> Galaxy;
        public SceneRenderType Scene;
        public SceneViewMode Mode;
        public int X, Y;
        public float Height;
        public Vector3 Forward, Up;
        public StellarObject Locked;
        public WeakReference<StellarObject> Anchor; // the object the view was on, X and Y from it, and Arrived for it
        public int FromAnchorX, FromAnchorY;
        public float Arrived;
        public View Before;
        public float WideHeight => Before?.WideHeight ?? Height;
    }

    private static readonly AccessTools.FieldRef<ScaledRenderer, SceneViewMode> ModeRef =
        AccessTools.FieldRefAccess<ScaledRenderer, SceneViewMode>("_ViewMode");

    private static View kept;
    private static WeakReference<StellarObject> target;
    private static float arrived; // the height the last zoom left the camera at

    public static void Install(Harmony h) => h.Patch(
        AccessTools.Method(typeof(InputSystem), nameof(InputSystem.HandleKeyPress)),
        prefix: new HarmonyMethod(typeof(ZoomReturn), nameof(KeyPrefix)),
        postfix: new HarmonyMethod(typeof(ZoomReturn), nameof(KeyPostfix)));

    private static bool KeyPrefix(Galaxy galaxy, KeyMapping keyMapping, out ScaledRenderer __state)
    {
        __state = null;
        if (!Enabled || keyMapping == null || keyMapping.TaskType != GameTaskType.UI_ZoomItem)
        {
            return true;
        }
        try
        {
            // The views that ride along with a ship have a camera of their own.
            if ((Galaxy.Game as DWGame)?.Renderer is not ScaledRenderer r || r.CockpitModeEnabled
                || ModeRef(r) is SceneViewMode.Trailing or SceneViewMode.Cockpit || r.SceneRenderType > SceneRenderType.Galaxy)
            {
                return true;
            }
            if (kept != null && (!kept.Galaxy.TryGetTarget(out var g) || !ReferenceEquals(g, galaxy)))
            {
                kept = null; // another game was loaded
                target = null;
            }
            var item = DWRendererBase.SelectionPanel?.ItemAsStellarObject;
            StellarObject last = null;
            target?.TryGetTarget(out last);
            bool lastOnScreen = last != null && OnScreen(r, last);
            switch (Decide(kept?.WideHeight, arrived, HeightOf(r), item != null, last != null && ReferenceEquals(last, item), lastOnScreen))
            {
                case Act.Back:
                    Back(r, item);
                    return false;
                case Act.KeepAndZoom:
                    kept = Read(r, galaxy);
                    break;
                case Act.StepAndZoom:
                    var step = Read(r, galaxy);
                    step.Before = kept;
                    if (lastOnScreen)
                    {
                        step.Anchor = target;
                        step.FromAnchorX = step.X - last.GalaxyX;
                        step.FromAnchorY = step.Y - last.GalaxyY;
                        step.Arrived = arrived;
                    }
                    kept = step;
                    break;
            }
            if (item != null)
            {
                target = new WeakReference<StellarObject>(item);
                __state = r;
            }
        }
        catch (Exception e)
        {
            kept = null;
            Log.Warn("Zoom to Selected goes back: " + e.Message);
        }
        return true;
    }

    /// <summary>After the game's zoom: how high it left the camera.</summary>
    private static void KeyPostfix(ScaledRenderer __state)
    {
        if (__state == null)
        {
            return;
        }
        try
        {
            SmoothZoom.Stop(); // what was left of a notch would go on from the new place
            arrived = HeightOf(__state);
            Log.Info($"Zoom to Selected: from {kept?.Scene} at height {kept?.Height:0} to height {arrived:0}.");
        }
        catch (Exception e)
        {
            kept = null;
            Log.Warn("Zoom to Selected goes back: " + e.Message);
        }
    }

    internal static Act Decide(float? wideHeight, float arrived, float now, bool selected, bool sameTarget, bool onScreen)
    {
        if (wideHeight is not float wide)
        {
            return selected ? Act.KeepAndZoom : Act.Zoom;
        }
        if (!selected)
        {
            return Act.Back;
        }
        if (now > Math.Max((float)Math.Sqrt((double)wide * arrived), arrived * NearFactor))
        {
            return Act.KeepAndZoom;
        }
        return !sameTarget ? Act.StepAndZoom : onScreen ? Act.Back : Act.Zoom;
    }

    /// <summary>Whether the object's place in the galaxy, on its plane, is inside the picture.</summary>
    internal static bool OnScreen(ScaledRenderer r, StellarObject item)
    {
        var nodes = r.CurrentGraphicsNodes;
        var camera = r.CurrentCamera;
        // The scenes' axes run against the galaxy's (DetermineViewGalaxyCoordinates).
        var place = new Vector3((nodes.OriginX - item.GalaxyX) / nodes.CoordinateDivisor, 0f,
            (nodes.OriginZ - item.GalaxyY) / nodes.CoordinateDivisor);
        // From the camera, and only turned: the view matrix may or may not carry the camera's place.
        var seen = Vector3.TransformNormal(place - camera.ViewPosition, camera.View);
        float depth = -seen.Z;
        return depth > 0f && Math.Abs(seen.X * camera.Projection.M11) <= depth && Math.Abs(seen.Y * camera.Projection.M22) <= depth;
    }

    /// <summary>The camera's height over the galaxy's plane, in the same unit in every scene.</summary>
    private static float HeightOf(ScaledRenderer r) => r.CurrentCamera.ViewPosition.Y * r.CurrentGraphicsNodes.CoordinateDivisor;

    private static View Read(ScaledRenderer r, Galaxy galaxy)
    {
        r.GetViewData(out var scene, out _, out var forward, out var up, out int x, out int y, out _);
        return new View
        {
            Galaxy = new WeakReference<Galaxy>(galaxy), Scene = scene, Mode = ModeRef(r), X = x, Y = y,
            Height = HeightOf(r), Forward = forward, Up = up, Locked = r.LockedOnItem,
        };
    }

    private static void Back(ScaledRenderer r, StellarObject selected)
    {
        var v = kept;
        kept = v.Before;
        target = v.Anchor;
        arrived = v.Arrived;
        if (v.Anchor != null && v.Anchor.TryGetTarget(out var anchor) && !anchor.IsDestroyed)
        {
            v.X = anchor.GalaxyX + v.FromAnchorX;
            v.Y = anchor.GalaxyY + v.FromAnchorY;
        }
        SmoothZoom.Stop();
        // The lock only holds on the selected object.
        r.SetLockViewOnSelected(v.Locked != null && ReferenceEquals(v.Locked, selected) ? v.Locked : null);
        var camera = r.CurrentCamera;
        if (v.Mode == ModeRef(r))
        {
            camera.SetDirection(v.Forward, v.Up); // SetZoomView keeps the camera's direction
        }
        r.SetZoomView(v.X, v.Y, camera, v.Scene, v.Height);
        // As the game's own zoom keys do after theirs.
        r.TargetViewPosition = Vector3.Zero;
        r.AllowScreenPanningZooming = true;
        r.TriggerRefreshSystemSummary();
        Log.Info($"Zoom to Selected: back to {v.Scene} at height {v.Height:0} (now {r.SceneRenderType}, {HeightOf(r):0}).");
    }
}
