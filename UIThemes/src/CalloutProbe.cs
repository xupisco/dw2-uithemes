using System.Diagnostics;
using System.Reflection;
using DistantWorlds.Types;
using DistantWorlds.UI;
using DistantWorlds2;
using HarmonyLib;

namespace DW2UIThemes;

/// <summary>
/// Developer tool: callouts.flag in the log folder records for 20 seconds how the system summary at the bottom
/// (SystemSummary) draws its items and the line from a hovered item to the object on the map (DrawCallout):
/// the panel's projection fields, the screen sizes the game knows, the rectangles it lays the items out in,
/// and every DrawingHelper call made while the callout draws. Each distinct line is logged once.
/// The patches exist only while it records.
/// </summary>
internal static class CalloutProbe
{
    private const double Seconds = 20;
    private const int MaxLines = 400;

    private static readonly Stopwatch running = new();
    private static readonly HashSet<string> seen = new();
    private static Harmony harmony;
    private static bool active;
    [ThreadStatic] private static int inCallout;

    public static void Start()
    {
        if (active)
        {
            return;
        }
        try
        {
            harmony ??= new Harmony("dw2uithemes.callout-probe");
            harmony.UnpatchAll(harmony.Id);
            int n = 0;
            void Patch(MethodInfo m, string prefix, string finalizer = null)
            {
                if (m.IsGenericMethodDefinition || m.IsAbstract)
                {
                    return;
                }
                try
                {
                    harmony.Patch(m, prefix: new HarmonyMethod(typeof(CalloutProbe), prefix),
                        finalizer: finalizer == null ? null : new HarmonyMethod(typeof(CalloutProbe), finalizer));
                    n++;
                }
                catch (Exception e)
                {
                    Log.Warn($"Callout probe: skipped {m.DeclaringType?.Name}.{m.Name}: {e.Message}");
                }
            }
            foreach (var m in AccessTools.GetDeclaredMethods(typeof(SystemSummary)))
            {
                if (m.Name == "DrawCallout")
                {
                    Patch(m, nameof(CalloutPrefix), nameof(CalloutFinalizer));
                }
                else if (m.Name is "DrawCockpitModeItems" or "DrawCockpitModeItemStandard" or "DrawCockpitModeItemOrb"
                    or "DrawGalaxyView" or "DoLayout")
                {
                    Patch(m, nameof(ArgsPrefix));
                }
            }
            foreach (var m in AccessTools.GetDeclaredMethods(typeof(DrawingHelper)).Where(m => m.Name.StartsWith("Draw") || m.Name.StartsWith("Fill")))
            {
                Patch(m, nameof(DrawPrefix));
            }
            var drawSprite = AccessTools.Method(typeof(Stride.Graphics.SpriteBatch), "DrawSprite");
            if (drawSprite != null)
            {
                Patch(drawSprite, nameof(DrawPrefix));
            }
            seen.Clear();
            active = true;
            running.Restart();
            Log.Info($"Callout probe: recording for {Seconds} s ({n} methods). {Screens()}");
        }
        catch (Exception e)
        {
            Log.Warn("Callout probe failed to start: " + e.Message);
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
            Log.Warn("Callout probe: could not remove patches: " + e.Message);
        }
        Log.Info($"Callout probe: done ({seen.Count} lines). {Screens()}");
    }

    private static void CalloutPrefix(SystemSummary __instance, MethodBase __originalMethod, object[] __args)
    {
        inCallout++;
        if (!active)
        {
            return;
        }
        Write($"DrawCallout({Args(__originalMethod, __args)})");
        Write("  panel " + Panel(__instance));
        if (computeTimer.ElapsedMilliseconds >= 500 && __args.Length > 1)
        {
            computeTimer.Restart();
            Candidates(__instance, __args[1]);
        }
    }

    private static readonly Stopwatch computeTimer = Stopwatch.StartNew();

    /// <summary>
    /// Where the item lands on screen with the panel's own values and with each of the renderer's cameras and
    /// origins, so the one that matches the map (and the one that matches the drawn line) can be found.
    /// </summary>
    private static void Candidates(SystemSummary s, object item)
    {
        try
        {
            var obj = item switch
            {
                StellarObject so => so,
                ShipVisibility sv => sv.Ship,
                _ => null,
            };
            if (obj == null)
            {
                Write($"  candidates: item {item?.GetType().Name} has no position");
                return;
            }
            int gx = obj.GalaxyX, gy = obj.GalaxyY;
            Log.Info($"Callout probe:   item {Describe(obj)} at galaxy ({gx},{gy})");
            var vp = s.Viewport;
            Log.Info($"Callout probe:   panel matrices view={M(s.CameraView)} proj={M(s.CameraProjection)}");
            foreach (float sign in new[] { 1f, -1f })
            {
                var w = World(gx, gy, s.OriginOffsetX, s.OriginOffsetY, s.CoordinateDivisor, sign);
                Log.Info($"Callout probe:   panel values, z sign {sign}: world {w} → screen {Project(vp, w, s.CameraView, s.CameraProjection)}");
            }
            var renderer = (Galaxy.Game as DWGame)?.Renderer as ScaledRenderer;
            if (renderer == null)
            {
                return;
            }
            var tr = Traverse.Create(renderer);
            Log.Info($"Callout probe:   renderer scene {tr.Field("_SceneRenderType").GetValue()} divisors L={tr.Field("CoordinateDivisorLocation").GetValue()} S={tr.Field("CoordinateDivisorSystem").GetValue()} G={tr.Field("CoordinateDivisorGalaxy").GetValue()} C={tr.Field("CoordinateDivisorCustom").GetValue()}");
            foreach (var name in new[] { "Location", "System", "Galaxy", "Custom" })
            {
                var cam = tr.Field("_Camera" + name).GetValue() as CameraInfo;
                var nodes = tr.Field("_GraphicsNodes" + name).GetValue() as GraphicsNodeList;
                if (cam == null || nodes == null)
                {
                    Log.Info($"Callout probe:   {name}: camera {cam != null}, nodes {nodes != null}");
                    continue;
                }
                Log.Info($"Callout probe:   {name}: nodes origin ({nodes.OriginX},{nodes.OriginZ}) divisor {nodes.CoordinateDivisor}; camera pos {cam.ViewPosition} centered {cam.UsingCameraCenteredOrigin} view={M(cam.View)} nonCentered={M(cam.ViewNonCenteredOrigin)} proj={M(cam.Projection)}");
                if (nodes.CoordinateDivisor <= 0)
                {
                    continue;
                }
                foreach (float sign in new[] { 1f, -1f })
                {
                    var w = World(gx, gy, nodes.OriginX, nodes.OriginZ, nodes.CoordinateDivisor, sign);
                    var wc = w - cam.ViewPosition;
                    Log.Info($"Callout probe:     z sign {sign}: world {w}; view → {Project(vp, w, cam.View, cam.Projection)}, nonCentered → {Project(vp, w, cam.ViewNonCenteredOrigin, cam.Projection)}, view(world-camera) → {Project(vp, wc, cam.View, cam.Projection)}, panel matrices → {Project(vp, w, s.CameraView, s.CameraProjection)}");
                }
            }
        }
        catch (Exception e)
        {
            Log.Warn("Callout probe: candidates failed: " + e);
        }
    }

    private static Stride.Core.Mathematics.Vector3 World(int gx, int gy, int ox, int oy, float divisor, float zSign) =>
        new((gx - ox) / divisor, 0, zSign * (gy - oy) / divisor);

    private static string Project(Stride.Graphics.Viewport vp, Stride.Core.Mathematics.Vector3 w, Stride.Core.Mathematics.Matrix view, Stride.Core.Mathematics.Matrix proj)
    {
        var v = Stride.Core.Mathematics.Vector3.TransformCoordinate(w, view * proj);
        float x = (1 + v.X) * 0.5f * vp.Width + vp.X;
        float y = (1 - v.Y) * 0.5f * vp.Height + vp.Y;
        return $"({x:0},{y:0} z{v.Z:0.###})";
    }

    private static string M(Stride.Core.Mathematics.Matrix m) =>
        $"[{m.M11:0.###} {m.M12:0.###} {m.M13:0.###} {m.M14:0.###}; {m.M21:0.###} {m.M22:0.###} {m.M23:0.###} {m.M24:0.###}; {m.M31:0.###} {m.M32:0.###} {m.M33:0.###} {m.M34:0.###}; {m.M41:0.###} {m.M42:0.###} {m.M43:0.###} {m.M44:0.###}]";

    private static Exception CalloutFinalizer(Exception __exception)
    {
        inCallout--;
        return __exception;
    }

    private static void ArgsPrefix(SystemSummary __instance, MethodBase __originalMethod, object[] __args)
    {
        if (!active)
        {
            return;
        }
        Write($"{__originalMethod.Name}({Args(__originalMethod, __args)})");
        if (__originalMethod.Name is "DrawCockpitModeItems" or "DoLayout")
        {
            Write("  panel " + Panel(__instance));
        }
    }

    private static void DrawPrefix(MethodBase __originalMethod, object[] __args)
    {
        if (!active || inCallout <= 0)
        {
            return;
        }
        Write($"  {__originalMethod.DeclaringType?.Name}.{__originalMethod.Name}({Args(__originalMethod, __args)})");
    }

    private static void Write(string line)
    {
        try
        {
            if (seen.Count >= MaxLines || !seen.Add(line))
            {
                return;
            }
            Log.Info("Callout probe: " + line);
        }
        catch (Exception e)
        {
            Log.Warn("Callout probe: " + e.Message);
        }
    }

    private static string Args(MethodBase m, object[] args)
    {
        var ps = m.GetParameters();
        return string.Join(", ", ps.Select((p, i) => (p, i))
            .Where(t => t.p.ParameterType.Name is not ("SpriteBatch" or "RenderDrawContext" or "HoverTipList&") && t.p.Name != "mousePoint")
            .Select(t => $"{t.p.Name}={Describe(t.i < args.Length ? args[t.i] : null)}"));
    }

    private static string Panel(SystemSummary s)
    {
        try
        {
            var fields = typeof(SystemSummary).GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(f => f.FieldType.IsValueType)
                .Select(f => $"{f.Name}={Describe(f.GetValue(s))}");
            return $"Position={s.Position} Size={s.Size} " + string.Join(" ", fields);
        }
        catch (Exception e)
        {
            return "? " + e.Message;
        }
    }

    private static string Screens()
    {
        try
        {
            var game = Galaxy.Game as DWGame;
            var window = game?.Window?.ClientBounds.ToString() ?? "?";
            var backBuffer = game?.GraphicsDevice?.Presenter?.BackBuffer is { } bb ? $"{bb.Width}x{bb.Height}" : "?";
            return $"UI screen {UserInterfaceController.ScreenWidth}x{UserInterfaceController.ScreenHeight}, window client {window}, back buffer {backBuffer}";
        }
        catch (Exception e)
        {
            return "screens ? " + e.Message;
        }
    }

    private static string Describe(object o) => o switch
    {
        null => "null",
        string s => $"\"{s}\"",
        float f => f.ToString("0.###"),
        bool or int or double or byte or short => o.ToString(),
        DWControl c => $"{c.GetType().Name}:{c.Name ?? "-"}",
        Stride.Graphics.Texture t => $"Texture:{t.Name ?? "?"} {t.Width}x{t.Height}",
        Stride.Core.Mathematics.Matrix => "(matrix)",
        Array a => $"{o.GetType().GetElementType()?.Name}[{a.Length}]",
        _ when o.GetType().IsValueType => o.ToString(),
        _ => $"{o.GetType().Name}:{Name(o)}",
    };

    private static string Name(object o)
    {
        try
        {
            var p = o.GetType().GetProperty("Name", BindingFlags.Public | BindingFlags.Instance);
            return p?.GetValue(o)?.ToString() ?? o.ToString();
        }
        catch
        {
            return "?";
        }
    }
}
