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
    private static bool everywhere;
    [ThreadStatic] private static int inside;

    /// <summary>
    /// drawall.flag: anywhere on screen, draws at least this big (the map's hover box over a base, same day).
    /// The flag file may hold "minWidth minHeight" to change the size without a rebuild.
    /// </summary>
    private static float allMinWidth = 150f;
    private static float allMinHeight = 20f;

    /// <summary>
    /// "opaque" in paneldraw.flag: solid draws too, each with its place in the drawing order (#n, counted from the
    /// panel's first draw), to find what paints a panel under or over the see-through layers.
    /// </summary>
    public static bool Opaque { get; set; }
    private static int order;

    public static void SetSize(string text)
    {
        var parts = (text ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 2 && float.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float w)
            && float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float h))
        {
            allMinWidth = w;
            allMinHeight = h;
        }
    }
    [ThreadStatic] private static string panel;

    public static void Start(bool all)
    {
        if (active)
        {
            return;
        }
        try
        {
            harmony ??= new Harmony("dw2uithemes.paneldraw-probe");
            everywhere = all;
            int n = 0;
            // EmpireRelationPanel has no Render of its own: patch the ones each target declares or inherits, and
            // check the instance.
            var patched = new HashSet<MethodBase>();
            foreach (var target in all ? Array.Empty<Type>() : Targets.ToArray())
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
            // The game's own fills too: methods compiled before the probe can have SpriteBatch.Draw inlined, so a
            // patch on Draw misses them (the message log rows and the hover box, 2026-11-30). The game's methods
            // are never inlined.
            foreach (var m in AccessTools.GetDeclaredMethods(typeof(SpriteBatch)).Where(m => m.Name == "Draw")
                .Concat(AccessTools.GetDeclaredMethods(typeof(DistantWorlds.Types.DrawingHelper)).Where(m => m.Name.StartsWith("Fill"))))
            {
                try
                {
                    harmony.Patch(m, prefix: new HarmonyMethod(typeof(PanelDrawProbe), nameof(DrawPrefix)));
                    n++;
                }
                catch (Exception e)
                {
                    Log.Info($"Panel draw probe: skipped {m.DeclaringType?.Name}.{m.Name}({string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name))}): {e.Message}");
                }
            }
            seen.Clear();
            active = true;
            running.Restart();
            Log.Info($"Panel draw probe: recording for {Seconds} s ({n} methods){(all ? $", anywhere, at least {allMinWidth}x{allMinHeight}" : "")}.");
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
            if (inside == 0)
            {
                order = 0;
            }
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
        if (!active || (!everywhere && inside <= 0))
        {
            return;
        }
        try
        {
            float alpha = 1f;
            string color = "?", where = "?";
            Texture texture = null;
            Vector2? size = null, scale = null;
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
                    case Color c when ps[i].Name is "color" or "color1":
                        alpha = c.A / 255f;
                        color = $"#{c.R:X2}{c.G:X2}{c.B:X2}{c.A:X2}";
                        break;
                    case Color c2 when ps[i].Name == "color2":
                        color += $" to #{c2.R:X2}{c2.G:X2}{c2.B:X2}{c2.A:X2}";
                        break;
                    case Rectangle ri when ps[i].Name == "rectangle":
                        where = $"{ri.X},{ri.Y} {ri.Width}x{ri.Height}";
                        size = new Vector2(ri.Width, ri.Height);
                        break;
                    case RectangleF r when ps[i].Name is "destinationRectangle" or "rectangle":
                        where = $"{r.X:0},{r.Y:0} {r.Width:0}x{r.Height:0}";
                        size = new Vector2(r.Width, r.Height);
                        break;
                    case Vector2 v when ps[i].Name == "position":
                        where = $"at {v.X:0},{v.Y:0}";
                        break;
                    case Vector2 s when ps[i].Name == "scale":
                        scale = s;
                        break;
                    case float f when ps[i].Name == "scale":
                        scale = new Vector2(f, f);
                        break;
                }
            }
            if (size == null && texture != null)
            {
                var s = scale ?? Vector2.One;
                size = new Vector2(texture.Width * s.X, texture.Height * s.Y);
                where += $" ~{size.Value.X:0}x{size.Value.Y:0}";
            }
            float minW = everywhere ? allMinWidth : MinWidth, minH = everywhere ? allMinHeight : MinHeight;
            int n = ++order;
            if ((alpha >= 0.999f && !(Opaque && !everywhere)) || (size is { } z && (z.X < minW || z.Y < minH)) || (everywhere && size == null))
            {
                return;
            }
            string tex = texture == null ? "no texture" : $"{texture.Name ?? "texture"} {texture.Width}x{texture.Height}";
            string caller = Caller();
            string label = everywhere ? "screen" : panel;
            if (seen.Add($"{label}|{tex}|{color}|{caller}"))
            {
                Log.Info($"Panel draw probe: [{label}]{(Opaque ? $" #{n}" : "")} {tex}, color {color}, {where} | from {caller}");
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
