using System.Diagnostics;
using System.Reflection;
using DistantWorlds.Types;
using DistantWorlds2;
using HarmonyLib;
using Stride.Core.Mathematics;

namespace DW2UIThemes;

/// <summary>
/// Developer tool: elevation.flag in the log folder records for 30 seconds how the map camera is tilted:
/// DWRendererBase.ElevateCamera (static; takes limitElevation and minimumElevationRadians from its caller) and
/// ScaledRenderer.RotateCameraWithElevation (takes a minimumElevation), with their arguments, the view mode and the
/// camera's pitch before and after. Maps where the tilt is clamped in each view mode (Free Form stops short of
/// looking straight down or from below). Only a prefix and a postfix, no finalizer; the patches exist only while
/// it records. 2026-12-02.
/// </summary>
internal static class ElevationProbe
{
    private const double Seconds = 30;

    private static readonly Stopwatch running = new();
    private static Harmony harmony;
    private static bool active;
    private static readonly Dictionary<string, int> calls = new();
    private static FieldInfo viewModeField;

    public static void Start()
    {
        if (active)
        {
            return;
        }
        try
        {
            harmony ??= new Harmony("dw2uithemes.elevation-probe");
            var prefix = new HarmonyMethod(typeof(ElevationProbe), nameof(Prefix));
            var postfix = new HarmonyMethod(typeof(ElevationProbe), nameof(Postfix));
            var targets = new List<MethodBase>();
            var baseType = AccessTools.TypeByName("DistantWorlds2.DWRendererBase");
            if (baseType != null)
            {
                targets.AddRange(AccessTools.GetDeclaredMethods(baseType).Where(m => m.Name == "ElevateCamera"));
            }
            targets.AddRange(AccessTools.GetDeclaredMethods(typeof(ScaledRenderer)).Where(m => m.Name == "RotateCameraWithElevation"));
            foreach (var m in targets)
            {
                harmony.Patch(m, prefix: prefix, postfix: postfix);
            }
            viewModeField ??= AccessTools.Field(typeof(ScaledRenderer), "_ViewMode");
            lock (calls)
            {
                calls.Clear();
            }
            active = true;
            running.Restart();
            Log.Info($"Elevation probe: recording for {Seconds} s ({targets.Count} methods{(baseType == null ? ", DWRendererBase not found" : "")}). View mode {ViewMode()}, camera {Pitch(CurrentCamera())}");
        }
        catch (Exception e)
        {
            Log.Warn("Elevation probe failed to start: " + e.Message);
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
            Log.Warn("Elevation probe: could not remove patches: " + e.Message);
        }
        lock (calls)
        {
            Log.Info("Elevation probe: done. Calls: " + string.Join(", ", calls.Select(kv => $"{kv.Key} {kv.Value}")));
        }
    }

    /// <summary>The first 40 calls of a method, then one in 20 (it runs every frame while the mouse drags).</summary>
    private static bool Logged(string name)
    {
        lock (calls)
        {
            int n = calls.TryGetValue(name, out int c) ? c + 1 : 1;
            calls[name] = n;
            return n <= 40 || n % 20 == 0;
        }
    }

    private static void Prefix(MethodBase __originalMethod, object[] __args, out bool __state)
    {
        __state = false;
        if (!active)
        {
            return;
        }
        try
        {
            var ps = __originalMethod.GetParameters();
            string name = $"{__originalMethod.Name}({string.Join(",", ps.Select(p => p.ParameterType.Name))})";
            if (!Logged(name))
            {
                return;
            }
            __state = true;
            string args = string.Join(", ", ps.Select((p, i) => $"{p.Name}={Describe(p.Name, i < __args.Length ? __args[i] : null)}"));
            Log.Info($"Elevation probe: {__originalMethod.Name}({args}) | mode {ViewMode()} | before {Pitch(CameraArg(__args))} | t {running.Elapsed.TotalMilliseconds:0} ms");
        }
        catch (Exception e)
        {
            Log.Warn("Elevation probe: " + e.Message);
        }
    }

    private static void Postfix(MethodBase __originalMethod, object[] __args, bool __state)
    {
        if (!__state)
        {
            return;
        }
        try
        {
            Log.Info($"Elevation probe:   after {__originalMethod.Name}: {Pitch(CameraArg(__args))}");
        }
        catch (Exception e)
        {
            Log.Warn("Elevation probe: " + e.Message);
        }
    }

    private static CameraInfo CameraArg(object[] args) => args.OfType<CameraInfo>().FirstOrDefault() ?? CurrentCamera();

    private static CameraInfo CurrentCamera() => ((Galaxy.Game as DWGame)?.Renderer as ScaledRenderer)?.CurrentCamera;

    private static string ViewMode()
    {
        try
        {
            var r = (Galaxy.Game as DWGame)?.Renderer as ScaledRenderer;
            return r == null || viewModeField == null ? "?" : viewModeField.GetValue(r)?.ToString() ?? "null";
        }
        catch (Exception e)
        {
            return "? " + e.Message;
        }
    }

    /// <summary>The camera's pitch: the angle of its forward vector below the horizontal plane (Y up), in degrees.</summary>
    private static string Pitch(CameraInfo c)
    {
        if (c == null)
        {
            return "no camera";
        }
        var f = c.Forward;
        var u = c.Up;
        double len = Math.Sqrt(f.X * f.X + f.Y * f.Y + f.Z * f.Z);
        double pitch = len > 0 ? Math.Asin(Math.Clamp(-f.Y / len, -1, 1)) * 180 / Math.PI : double.NaN;
        return $"pitch {pitch:0.0}° (forward {f.X:0.###},{f.Y:0.###},{f.Z:0.###}; up {u.X:0.###},{u.Y:0.###},{u.Z:0.###})";
    }

    private static string Describe(string name, object o) => o switch
    {
        null => "null",
        float f when name != null && name.Contains("Elevation", StringComparison.OrdinalIgnoreCase) => $"{f:0.####} ({f * 180 / Math.PI:0.#}° if radians)",
        float f => f.ToString("0.####"),
        bool or int => o.ToString(),
        Vector2 v => $"({v.X:0.##},{v.Y:0.##})",
        _ => o.GetType().Name,
    };
}
