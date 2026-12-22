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
/// zoom still selected and the camera still near, back. Near is by height only: less than half of the way back up,
/// in proportion, and never less than NearFactor times the height the zoom left it at, so adjusting the zoom or
/// panning after arriving does not count, nor does a ship that flew away. Near but with another object selected, the
/// game zooms to that one and the first view is still the one kept. Otherwise the view is kept and the game zooms.
/// </summary>
internal static class ZoomReturn
{
    /// <summary>From the settings ("ZoomToSelectedReturns").</summary>
    public static bool Enabled;

    internal const float NearFactor = 4f;

    internal enum Act { Zoom, KeepAndZoom, Back }

    private sealed class View
    {
        public WeakReference<Galaxy> Galaxy;
        public SceneRenderType Scene;
        public SceneViewMode Mode;
        public int X, Y;
        public float Height;
        public Vector3 Forward, Up;
        public StellarObject Locked;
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
            }
            var item = DWRendererBase.SelectionPanel?.ItemAsStellarObject;
            bool same = item != null && target != null && target.TryGetTarget(out var t) && ReferenceEquals(t, item);
            switch (Decide(kept?.Height, arrived, HeightOf(r), item != null, same))
            {
                case Act.Back:
                    Back(r, item);
                    return false;
                case Act.KeepAndZoom:
                    kept = Read(r, galaxy);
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

    internal static Act Decide(float? keptHeight, float arrived, float now, bool selected, bool sameTarget)
    {
        if (keptHeight is not float from)
        {
            return selected ? Act.KeepAndZoom : Act.Zoom;
        }
        if (!selected)
        {
            return Act.Back;
        }
        bool near = now <= Math.Max((float)Math.Sqrt((double)from * arrived), arrived * NearFactor);
        return !near ? Act.KeepAndZoom : sameTarget ? Act.Back : Act.Zoom;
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
        kept = null;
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
