using System.Diagnostics;
using System.Reflection;
using DistantWorlds.UI;
using HarmonyLib;
using Stride.Core.Mathematics;
using Stride.Graphics;

namespace DW2UIThemes;

/// <summary>
/// Developer tool: region.flag ("x y w h", screen pixels) records one frame of the interface
/// (UserInterfaceController.DrawPostScene): every SpriteBatch.Begin with its blend state and effect, every render
/// target change, and every draw that touches the region, solid ones included, in the order they are made. Made to
/// find why see-through panels show darker than their color (the selected object window's rows and the population
/// policy dialog come out about 9 points darker, solid buttons exact; 2026-12-04).
/// </summary>
internal static class RegionProbe
{
    private const int MaxLines = 600;

    private static Harmony harmony;
    private static RectangleF region;
    private static bool armed, recording;
    private static int order, lines;

    public static void Start(string text)
    {
        var p = (text ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f) ? f : float.NaN)
            .ToArray();
        if (p.Length < 4 || p.Take(4).Any(float.IsNaN))
        {
            Log.Warn("Region probe: region.flag needs \"x y w h\".");
            return;
        }
        if (armed || recording)
        {
            return;
        }
        region = new RectangleF(p[0], p[1], p[2], p[3]);
        try
        {
            harmony ??= new Harmony("dw2uithemes.region-probe");
            int n = 0;
            var frame = AccessTools.Method(typeof(UserInterfaceController), nameof(UserInterfaceController.DrawPostScene));
            harmony.Patch(frame, prefix: new HarmonyMethod(typeof(RegionProbe), nameof(FramePrefix)),
                finalizer: new HarmonyMethod(typeof(RegionProbe), nameof(FrameFinalizer)));
            foreach (var m in AccessTools.GetDeclaredMethods(typeof(SpriteBatch)).Where(m => m.Name == "Begin"))
            {
                n += TryPatch(m, nameof(BeginPrefix));
            }
            foreach (var m in AccessTools.GetDeclaredMethods(typeof(CommandList)).Where(m => m.Name.StartsWith("SetRenderTarget")))
            {
                n += TryPatch(m, nameof(TargetPrefix));
            }
            // DrawingHelper's fills too: they may have SpriteBatch.Draw inlined (see PanelDrawProbe).
            foreach (var m in AccessTools.GetDeclaredMethods(typeof(SpriteBatch)).Where(m => m.Name == "Draw")
                .Concat(AccessTools.GetDeclaredMethods(typeof(DistantWorlds.Types.DrawingHelper)).Where(m => m.Name.StartsWith("Fill"))))
            {
                n += TryPatch(m, nameof(DrawPrefix));
            }
            order = 0;
            unplaced.Clear();
            lines = 0;
            armed = true;
            Log.Info($"Region probe: next frame, region {region.X:0},{region.Y:0} {region.Width:0}x{region.Height:0} ({n} methods).");
        }
        catch (Exception e)
        {
            Log.Warn("Region probe failed to start: " + e.Message);
            Stop();
        }
    }

    private static int TryPatch(MethodBase m, string prefix)
    {
        try
        {
            // First: Harmony writes __args back into the arguments after the prefix, so a probe running after the
            // mod's own prefixes (Panel opacity, rows background) undid their changes with its earlier copy
            // (2026-12-04). It logs the color the game asks for; the SpriteBatch.Draw inside shows what is drawn.
            harmony.Patch(m, prefix: new HarmonyMethod(typeof(RegionProbe), prefix) { priority = Priority.First });
            return 1;
        }
        catch (Exception e)
        {
            Log.Info($"Region probe: skipped {m.DeclaringType?.Name}.{m.Name}: {e.Message}");
            return 0;
        }
    }

    /// <summary>
    /// A whole frame: from one DrawPostScene to the next, so what is drawn after the interface (or before it, in
    /// the next frame) shows too.
    /// </summary>
    private static void FramePrefix()
    {
        if (armed)
        {
            armed = false;
            recording = true;
            Write($"#{++order} DrawPostScene starts");
        }
        else if (recording)
        {
            recording = false;
            Log.Info($"Region probe: done, {order} calls seen, {lines} logged.");
            // Leave the unpatching to the next check, outside the patched calls.
            stopPending = true;
        }
    }

    private static Exception FrameFinalizer(Exception __exception)
    {
        if (recording)
        {
            Write($"#{++order} DrawPostScene ends");
        }
        return __exception;
    }

    /// <summary>Draws whose place the probe cannot work out, logged once each so none goes unseen.</summary>
    private static readonly HashSet<string> unplaced = new();

    private static bool stopPending;

    /// <summary>Called once a second from Diagnostics.</summary>
    public static void Check()
    {
        if (stopPending)
        {
            stopPending = false;
            Stop();
        }
    }

    private static void Stop()
    {
        armed = recording = false;
        try
        {
            harmony?.UnpatchAll(harmony.Id);
        }
        catch (Exception e)
        {
            Log.Warn("Region probe: could not remove patches: " + e.Message);
        }
    }

    private static void Write(string text)
    {
        if (lines++ < MaxLines)
        {
            Log.Info("Region probe: " + text);
        }
    }

    private static void BeginPrefix(object __instance, object[] __args, MethodBase __originalMethod)
    {
        if (!recording)
        {
            return;
        }
        try
        {
            string blend = "default (AlphaBlend)", effect = "none", sort = "?";
            var ps = __originalMethod.GetParameters();
            for (int i = 0; i < ps.Length && i < __args.Length; i++)
            {
                switch (__args[i])
                {
                    case BlendStateDescription b:
                        blend = Describe(b);
                        break;
                    case SpriteSortMode s:
                        sort = s.ToString();
                        break;
                    case object o when o.GetType().Name == "EffectInstance":
                        // Stride.Rendering is not referenced: read its Effect's name by reflection.
                        var fx = o.GetType().GetProperty("Effect")?.GetValue(o);
                        effect = fx?.GetType().GetProperty("Name")?.GetValue(fx) as string ?? fx?.ToString() ?? o.ToString();
                        break;
                }
            }
            Write($"#{++order} Begin batch {__instance.GetHashCode():X}, sort {sort}, blend {blend}, effect {effect}");
        }
        catch (Exception e)
        {
            Log.Warn("Region probe: " + e.Message);
        }
    }

    private static string Describe(BlendStateDescription b)
    {
        if (b.Equals(BlendStates.AlphaBlend)) return "AlphaBlend (premultiplied: One, InvSrcAlpha)";
        if (b.Equals(BlendStates.NonPremultiplied)) return "NonPremultiplied (SrcAlpha, InvSrcAlpha)";
        if (b.Equals(BlendStates.Additive)) return "Additive";
        if (b.Equals(BlendStates.Opaque)) return "Opaque";
        var t = b.RenderTarget0;
        return $"custom: enable {t.BlendEnable}, color {t.ColorSourceBlend} {t.ColorBlendFunction} {t.ColorDestinationBlend}, alpha {t.AlphaSourceBlend} {t.AlphaBlendFunction} {t.AlphaDestinationBlend}, write {t.ColorWriteChannels}";
    }

    private static void TargetPrefix(object[] __args)
    {
        if (!recording)
        {
            return;
        }
        var names = __args.SelectMany(a => a switch
        {
            Texture t => new[] { t },
            Texture[] ts => ts,
            _ => Array.Empty<Texture>(),
        }).Where(t => t != null).Select(t => $"{t.Name ?? "texture"} {t.Width}x{t.Height} {t.GetType().GetProperty("Format")?.GetValue(t)}");
        Write($"#{++order} Render target: {string.Join(", ", names)}");
    }

    private static void DrawPrefix(MethodBase __originalMethod, object[] __args)
    {
        if (!recording)
        {
            return;
        }
        try
        {
            string color = "?";
            Texture texture = null;
            RectangleF? dest = null;
            Vector2? position = null, scale = null;
            var ps = __originalMethod.GetParameters();
            for (int i = 0; i < ps.Length && i < __args.Length; i++)
            {
                switch (__args[i])
                {
                    case Texture tx when texture == null:
                        texture = tx;
                        break;
                    case Color4 c4 when ps[i].Name == "color":
                        color = $"({c4.R:0.###},{c4.G:0.###},{c4.B:0.###},{c4.A:0.###})";
                        break;
                    case Color c when ps[i].Name is "color" or "color1":
                        color = $"#{c.R:X2}{c.G:X2}{c.B:X2}{c.A:X2}";
                        break;
                    case Color c2 when ps[i].Name == "color2":
                        color += $" to #{c2.R:X2}{c2.G:X2}{c2.B:X2}{c2.A:X2}";
                        break;
                    case Rectangle ri when ps[i].Name == "rectangle":
                        dest = new RectangleF(ri.X, ri.Y, ri.Width, ri.Height);
                        break;
                    case RectangleF r when ps[i].Name is "destinationRectangle" or "rectangle":
                        dest = r;
                        break;
                    case Vector2 v when ps[i].Name == "position":
                        position = v;
                        break;
                    case Vector2 s when ps[i].Name == "scale":
                        scale = s;
                        break;
                    case float f when ps[i].Name == "scale":
                        scale = new Vector2(f, f);
                        break;
                }
            }
            if (dest == null && position is { } pos && texture != null)
            {
                var s = scale ?? Vector2.One;
                dest = new RectangleF(pos.X, pos.Y, texture.Width * s.X, texture.Height * s.Y);
            }
            int n = ++order;
            string tex = texture == null ? "no texture" : $"{texture.Name ?? "texture"} {texture.Width}x{texture.Height}";
            string From() => string.Join(" <- ", new StackTrace(3, false).GetFrames()
                .Select(f => f.GetMethod()).Where(m => m != null && m.DeclaringType?.Namespace?.StartsWith("DW2UIThemes") != true)
                .Where(m => m.DeclaringType?.Name is not ("DrawingHelper" or "SpriteBatch")).Take(10).Select(m => $"{m.DeclaringType?.Name}.{m.Name}"));
            if (dest is not { } d)
            {
                string from = From();
                string sig = $"{__originalMethod.Name}({string.Join(", ", ps.Select(p => p.Name))})";
                if (unplaced.Add($"{sig}|{from}"))
                {
                    Write($"#{n} {__originalMethod.DeclaringType?.Name}.{sig} {tex}, color {color}, place unknown | {from}");
                }
                return;
            }
            if (!d.Intersects(region))
            {
                return;
            }
            Write($"#{n} {__originalMethod.DeclaringType?.Name}.{__originalMethod.Name} {tex}, color {color}, {d.X:0},{d.Y:0} {d.Width:0}x{d.Height:0} | {From()}");
        }
        catch (Exception e)
        {
            Log.Warn("Region probe: " + e.Message);
        }
    }
}
