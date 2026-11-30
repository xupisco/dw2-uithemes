using System.Diagnostics;
using System.Reflection;
using DistantWorlds.UI;
using HarmonyLib;
using Stride.Core.Mathematics;
using Stride.Graphics;

namespace DW2UIThemes;

/// <summary>
/// Developer tool: paneldraw.flag in the log folder records for 3 seconds the SpriteBatch.Draw calls made while an
/// EmpireRelationPanel or the SelectionPanel draws itself that are see-through (alpha under 1) and at least
/// 100 x 8 px: the panel, texture
/// size, color, where, and the game methods that asked for it. The empire panel beside the diplomacy list shows
/// the map through it although its Opacity is 1 and its BackColor solid (OpacityProbe, 2026-11-30); this finds
/// what paints that veil. The patches exist only while it records; each distinct call is logged once.
/// </summary>
internal static class PanelDrawProbe
{
    private const double Seconds = 3;
    private const float MinWidth = 100f;
    private const float MinHeight = 8f;

    /// <summary>The empire panel, and the selected-object window (its rows over the picture, same day).</summary>
    private static readonly HashSet<Type> Targets = new() { typeof(EmpireRelationPanel), typeof(SelectionPanel) };

    private static readonly Stopwatch running = new();
    private static readonly HashSet<string> seen = new();
    private static Harmony harmony;
    private static bool active;
    [ThreadStatic] private static int inside;
    [ThreadStatic] private static string panel;

    public static void Start()
    {
        if (active)
        {
            return;
        }
        try
        {
            harmony ??= new Harmony("dw2uithemes.paneldraw-probe");
            int n = 0;
            // EmpireRelationPanel has no Render of its own: patch the ones each target declares or inherits, and
            // check the instance.
            var patched = new HashSet<MethodBase>();
            foreach (var target in Targets)
            {
                for (var t = target; t != null && t != typeof(object); t = t.BaseType)
                {
                    foreach (var m in AccessTools.GetDeclaredMethods(t).Where(m => m.Name == "Render" && !m.IsAbstract))
                    {
                        if (patched.Add(m))
                        {
                            harmony.Patch(m, prefix: new HarmonyMethod(typeof(PanelDrawProbe), nameof(RenderPrefix)),
                                finalizer: new HarmonyMethod(typeof(PanelDrawProbe), nameof(RenderFinalizer)));
                            n++;
                        }
                    }
                }
            }
            foreach (var m in AccessTools.GetDeclaredMethods(typeof(SpriteBatch)).Where(m => m.Name == "Draw"))
            {
                harmony.Patch(m, prefix: new HarmonyMethod(typeof(PanelDrawProbe), nameof(DrawPrefix)));
                n++;
            }
            seen.Clear();
            active = true;
            running.Restart();
            Log.Info($"Panel draw probe: recording for {Seconds} s ({n} methods).");
        }
        catch (Exception e)
        {
            Log.Warn("Panel draw probe failed to start: " + e.Message);
        }
    }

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
            Log.Warn("Panel draw probe: could not remove patches: " + e.Message);
        }
        Log.Info($"Panel draw probe: done, {seen.Count} distinct calls.");
    }

    private static void RenderPrefix(object __instance, out string __state)
    {
        __state = Targets.Contains(__instance?.GetType()) ? __instance.GetType().Name : null;
        if (__state != null)
        {
            inside++;
            panel = __state;
        }
    }

    private static Exception RenderFinalizer(Exception __exception, string __state)
    {
        if (__state != null)
        {
            inside--;
        }
        return __exception;
    }

    private static void DrawPrefix(MethodBase __originalMethod, object[] __args)
    {
        if (!active || inside <= 0)
        {
            return;
        }
        try
        {
            float alpha = 1f;
            string color = "?", where = "?";
            Texture texture = null;
            var ps = __originalMethod.GetParameters();
            for (int i = 0; i < ps.Length && i < __args.Length; i++)
            {
                switch (__args[i])
                {
                    case Texture tx when texture == null:
                        texture = tx;
                        break;
                    case Color4 c4 when ps[i].Name == "color":
                        alpha = c4.A;
                        color = $"({c4.R:0.##},{c4.G:0.##},{c4.B:0.##},{c4.A:0.##})";
                        break;
                    case Color c when ps[i].Name == "color":
                        alpha = c.A / 255f;
                        color = $"#{c.R:X2}{c.G:X2}{c.B:X2}{c.A:X2}";
                        break;
                    case RectangleF r when ps[i].Name == "destinationRectangle":
                        where = $"{r.X:0},{r.Y:0} {r.Width:0}x{r.Height:0}";
                        if (r.Width < MinWidth || r.Height < MinHeight)
                        {
                            return;
                        }
                        break;
                    case Vector2 v when ps[i].Name == "position":
                        where = $"at {v.X:0},{v.Y:0}";
                        break;
                }
            }
            if (alpha >= 0.999f)
            {
                return;
            }
            string tex = texture == null ? "no texture" : $"{texture.Name ?? "texture"} {texture.Width}x{texture.Height}";
            string caller = Caller();
            if (seen.Add($"{panel}|{tex}|{color}|{caller}"))
            {
                Log.Info($"Panel draw probe: [{panel}] {tex}, color {color}, {where} | from {caller}");
            }
        }
        catch (Exception e)
        {
            Log.Warn("Panel draw probe: " + e.Message);
        }
    }

    private static string Caller() => string.Join(" <- ", new StackTrace(2, false).GetFrames()
        .Select(f => f.GetMethod())
        .Where(m => m?.DeclaringType != null
            && !m.DeclaringType.FullName.StartsWith("HarmonyLib")
            && !m.DeclaringType.FullName.StartsWith("DW2UIThemes")
            && !m.DeclaringType.FullName.StartsWith("Stride"))
        .Take(6)
        .Select(m => $"{m.DeclaringType.Name}.{m.Name}"));
}
