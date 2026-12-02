using System.Diagnostics;
using System.Reflection;
using DistantWorlds2;
using HarmonyLib;

namespace DW2UIThemes;

/// <summary>
/// Developer tool: zoom.flag in the log folder records for 20 seconds the map's zoom calls (ScaledRenderer:
/// the mouse wheel's DoScrollWheel, ZoomIn/ZoomOut of Page Up/Down, Zoom...), with their arguments, the
/// camera's position after each, and the game methods that called them. Maps how the wheel zooms in steps and
/// the keys smoothly, to spread the wheel's step over frames. The patches exist only while it records.
/// </summary>
internal static class ZoomProbe
{
    private const double Seconds = 20;

    private static readonly Stopwatch running = new();
    private static Harmony harmony;
    private static bool active;
    [ThreadStatic] private static int depth;
    private static readonly Dictionary<string, int> calls = new();

    private static readonly string[] Methods =
    {
        "DoScrollWheel", "ZoomIn", "ZoomOut", "Zoom", "ProcessTargetViewZoomIn", "SetZoomView",
    };

    public static void Start()
    {
        if (active)
        {
            return;
        }
        try
        {
            harmony ??= new Harmony("dw2uithemes.zoom-probe");
            var prefix = new HarmonyMethod(typeof(ZoomProbe), nameof(Prefix));
            var finalizer = new HarmonyMethod(typeof(ZoomProbe), nameof(Finalizer));
            int n = 0;
            foreach (var m in AccessTools.GetDeclaredMethods(typeof(ScaledRenderer)).Where(m => Methods.Contains(m.Name)))
            {
                harmony.Patch(m, prefix: prefix, finalizer: finalizer);
                n++;
            }
            lock (calls)
            {
                calls.Clear();
            }
            active = true;
            running.Restart();
            Log.Info($"Zoom probe: recording for {Seconds} s ({n} methods). Camera now: {Camera()}; settings ZoomSpeed {Setting("ZoomSpeed")}, ScrollSpeed {Setting("ScrollSpeed")}");
        }
        catch (Exception e)
        {
            Log.Warn("Zoom probe failed to start: " + e.Message);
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
            Log.Warn("Zoom probe: could not remove patches: " + e.Message);
        }
        lock (calls)
        {
            Log.Info("Zoom probe: done. Calls: " + string.Join(", ", calls.Select(kv => $"{kv.Key} {kv.Value}")));
        }
    }

    /// <summary>The first 40 calls of a method, then one in 20 (Zoom runs every frame while a key is held).</summary>
    private static bool Logged(string name)
    {
        lock (calls)
        {
            int n = calls.TryGetValue(name, out int c) ? c + 1 : 1;
            calls[name] = n;
            return n <= 40 || n % 20 == 0;
        }
    }

    // __state: 0 = the prefix did not run (another mod's prefix returned false before it, as SmoothZoom does on the
    // wheel's Zoom: the finalizer still runs, seen 2026-12-02), 1 = entered, 2 = entered and logged. The depth only
    // counts entered calls, and nothing here may throw: a throwing finalizer froze the game.
    private static void Prefix(MethodBase __originalMethod, object[] __args, out int __state)
    {
        depth++;
        __state = 1;
        if (!active)
        {
            return;
        }
        try
        {
            var ps = __originalMethod.GetParameters();
            string sig = string.Join(",", ps.Select(p => p.ParameterType.Name));
            string name = $"{__originalMethod.Name}({sig})";
            if (!Logged(name))
            {
                return;
            }
            __state = 2;
            string args = string.Join(", ", ps.Select((p, i) => $"{p.Name}={Describe(i < __args.Length ? __args[i] : null)}"));
            Log.Info($"Zoom probe: {Indent(depth - 1)}{__originalMethod.Name}({args}) | t {running.Elapsed.TotalMilliseconds:0} ms, thread {Environment.CurrentManagedThreadId} | camera {Camera()} | from {Caller()}");
        }
        catch (Exception e)
        {
            Log.Warn("Zoom probe: " + e.Message);
        }
    }

    private static Exception Finalizer(MethodBase __originalMethod, Exception __exception, int __state)
    {
        try
        {
            if (__state > 0)
            {
                depth = Math.Max(0, depth - 1);
            }
            if (active && __state == 2)
            {
                Log.Info($"Zoom probe: {Indent(depth)}  after {__originalMethod.Name}: camera {Camera()}");
            }
        }
        catch (Exception e)
        {
            Log.Warn("Zoom probe: " + e.Message);
        }
        return __exception;
    }

    private static string Indent(int level) => new(' ', Math.Max(0, Math.Min(level, 20)) * 2);

    private static ScaledRenderer Renderer() => (DistantWorlds.Types.Galaxy.Game as DWGame)?.Renderer as ScaledRenderer;

    private static string Camera()
    {
        try
        {
            var r = Renderer();
            var c = r?.CurrentCamera;
            if (c == null)
            {
                return "none";
            }
            var p = c.ViewPosition;
            string which = ReferenceEquals(c, r.CameraGalaxy) ? "galaxy" : ReferenceEquals(c, r.CameraSystem) ? "system"
                : ReferenceEquals(c, r.CameraLocation) ? "location" : ReferenceEquals(c, r.CameraCustom) ? "custom" : "other";
            var t = r.TargetViewPosition;
            return $"{which} ({p.X:0.#}, {p.Y:0.#}, {p.Z:0.#}), target ({t.X:0.#}, {t.Y:0.#}, {t.Z:0.#}), moveSpeed {r.TargetViewMoveSpeed:0.###}, zoomSpeed {r.TargetViewZoomSpeed:0.###}, zoomIn {r.TargetViewIsZoomIn}, locked {NameOf(r.LockedOnItem)}, selected {NameOf(r.SelectedObject)}";
        }
        catch (Exception e)
        {
            return "? " + e.Message;
        }
    }

    private static string NameOf(object o)
    {
        if (o == null)
        {
            return "-";
        }
        try
        {
            return o.GetType().GetProperty("Name", BindingFlags.Public | BindingFlags.Instance)?.GetValue(o)?.ToString() ?? o.GetType().Name;
        }
        catch
        {
            return o.GetType().Name;
        }
    }

    private static string Setting(string name)
    {
        try
        {
            var settings = (DistantWorlds.Types.Galaxy.Game as DWGame)?.Settings;
            return settings?.GetType().GetField(name)?.GetValue(settings)?.ToString() ?? "?";
        }
        catch
        {
            return "?";
        }
    }

    private static string Describe(object o) => o switch
    {
        null => "null",
        float f => f.ToString("0.####"),
        double d => d.ToString("0.####"),
        bool or int or long => o.ToString(),
        Stride.Core.Mathematics.Point p => $"({p.X},{p.Y})",
        _ => o.GetType().Name,
    };

    private static string Caller()
    {
        var frames = new StackTrace(2, false).GetFrames() ?? Array.Empty<StackFrame>();
        return string.Join(" < ", frames
            .Select(f => f.GetMethod())
            .Where(m => m?.DeclaringType != null && !m.DeclaringType.FullName.StartsWith("HarmonyLib")
                && !m.DeclaringType.FullName.StartsWith("DW2UIThemes"))
            .Take(4)
            .Select(m => $"{m.DeclaringType.Name}.{m.Name}".Replace("_Patch", "~")));
    }
}
