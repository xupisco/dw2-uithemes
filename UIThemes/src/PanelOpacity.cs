using DistantWorlds.Types;
using DistantWorlds.UI;
using HarmonyLib;
using Stride.Core.Mathematics;
using Stride.Graphics;

namespace DW2UIThemes;

/// <summary>
/// "Panel opacity", 0 to 1: how far the panels go from the game's look (0) to solid (1). The same rule everywhere:
/// each see-through value becomes game + (solid - game) × setting, so at 0.99 a spot the game left fully
/// transparent is 99% opaque. What it moves:
/// - UserInterfaceController.PreviewWindowOpacity (game 0.8) and PreviewWindowHoverOpacity (0.9): the preview
///   windows that open beside a list, such as an empire's details from the diplomacy list.
/// - EmpireSectionList.SetSectionOpacity (private): the sections of the menu at the top left (Diplomacy and the
///   others). UI Rework - Light raised a 0.25 there to 1; calls at 0 (hidden) are left alone.
/// - The preview windows' opacity (above).
/// - Panels that settle below full opacity, such as a leader's details shown on hover (their target 0.85, raised).
/// - The alpha of the panel backgrounds (BackColorLightTransparent/Less/More, MainViewHeaderBackColor; game F0,
///   E0, F8, F0), applied after the theme's colors on every scheme change.
/// - Big gradient backgrounds that fade out (the empire panel) get a solid layer underneath.
/// - The dark bands behind the selected-object window's rows.
/// </summary>
internal static class PanelOpacity
{
    private const float MinPanelSide = 200f;
    private const byte MaxDarkChannel = 0x30;

    [ThreadStatic] private static int selectionDepth;
    [ThreadStatic] private static int selectionPanelDepth;

    /// <summary>
    /// Theme key for the background behind the selected-object window's rows: the game fills it in black at 0.97
    /// (#000000F8, PanelDrawProbe 2026-12-04), no color field. A palette gives it from "base".
    /// </summary>
    public const string RowsBackKey = "SelectionPanel.RowsBackColor";
    private static Color? rowsBack;

    /// <summary>Called whenever the theme changes.</summary>
    public static void Use(Theme theme) =>
        rowsBack = theme != null && theme.Colors.TryGetValue(RowsBackKey, out var hex) && Themes.TryParseColor(hex, 0xF8, out var c) ? c : null;
    private static bool gradientWarned;
    private static readonly HashSet<(Color, Color)> gradientsLogged = new();
    private const float GamePreview = 0.8f;
    private const float GamePreviewHover = 0.9f;

    public static readonly string[] BackgroundFields =
        { "BackColorLightTransparent", "BackColorLightTransparentLess", "BackColorLightTransparentMore", "MainViewHeaderBackColor",
          // The info box beside a hovered list item or map object (the HoverInfo control).
          "HoverInfoBackColor" };

    /// <summary>0 the game's look, 1 solid.</summary>
    public static float Value { get; private set; }

    private static float Strength => Value;

    public static void Install(Harmony h)
    {
        var set = AccessTools.Method(typeof(EmpireSectionList), "SetSectionOpacity")
            ?? throw new MissingMethodException(nameof(EmpireSectionList), "SetSectionOpacity");
        h.Patch(set, prefix: new HarmonyMethod(typeof(PanelOpacity), nameof(SectionPrefix)));

        h.Patch(AccessTools.Method(typeof(DrawingHelper), nameof(DrawingHelper.FillRectangleGradient)),
            prefix: new HarmonyMethod(typeof(PanelOpacity), nameof(GradientPrefix)));
        foreach (var m in AccessTools.GetDeclaredMethods(typeof(DrawingHelper)).Where(m => m.Name == nameof(DrawingHelper.FillRectangle)))
        {
            // Named parameters, not __args: FillRectangle runs many times a frame, and __args is an array each call.
            bool whole = m.GetParameters().Any(p => p.Name == "rectangle" && p.ParameterType.GetElementType() == typeof(Rectangle));
            h.Patch(m, prefix: new HarmonyMethod(typeof(PanelOpacity), whole ? nameof(FillPrefixWhole) : nameof(FillPrefix)));
        }
        h.Patch(AccessTools.Method(typeof(DWControl), nameof(DWControl.SetTargetOpacity)),
            prefix: new HarmonyMethod(typeof(PanelOpacity), nameof(TargetPrefix)));
        h.Patch(AccessTools.Method(typeof(DWControl), nameof(DWControl.OnUpdate)),
            prefix: new HarmonyMethod(typeof(PanelOpacity), nameof(UpdatePrefix)));
        // The selected object window, and the message log list (its rows alternate dark see-through bands).
        foreach (var m in new[] { typeof(SelectionPanel), typeof(CollapsiblePanelList) }
            .SelectMany(AccessTools.GetDeclaredMethods).Where(m => m.Name == "Render"))
        {
            h.Patch(m, prefix: new HarmonyMethod(typeof(PanelOpacity), nameof(SelectionRenderPrefix)),
                finalizer: new HarmonyMethod(typeof(PanelOpacity), nameof(SelectionRenderFinalizer)));
        }
    }

    /// <summary>
    /// Big panel backgrounds (the empire panel beside the diplomacy list, PanelDrawProbe 2026-11-30) are a
    /// FillRectangleGradient whose 1x256 texture fades out toward the bottom, so the map shows through there although
    /// the panel's Opacity and BackColor are solid. Under such a gradient we lay its end color (color2), as solid as
    /// the setting asks. Its start color (color1) is the owner's, darkened by the game (#0B1416 for an empire,
    /// #131313 for pirates, #333333 for an independent colony): the gradient starts in <see cref="OwnerTint"/> of it.
    /// (0.8.2 painted everything in color2, taking the colony's gray for a defect, and every owner's color was
    /// lost.) Small gradients (bars, headers) are left alone.
    /// </summary>
    private static void GradientPrefix(SpriteBatch spriteBatch, object[] __args, Color color1, Color color2)
    {
        if (Strength <= 0f || __args.Length < 2 || __args[1] is not RectangleF r || r.Width < MinPanelSide || r.Height < MinPanelSide)
        {
            return;
        }
        var tint = OwnerTint(color1, color2);
        lastGradient = (r, color1, tint);
        try
        {
            if (gradientsLogged.Count < 20 && gradientsLogged.Add((color1, color2)))
            {
                Log.Info($"Panel opacity: gradient background {r.Width:0}x{r.Height:0}, color1 {color1}, color2 {color2}: solid, from {tint} at the top.");
            }
            // color1's ramp is solid at the top and fades down, over the solid color2. color1's own alpha is kept.
            // Through __args: with __args in the prefix, Harmony writes the arguments back from that array, so a
            // change made to a "ref color1" parameter is lost.
            if (__args.Length > 2 && __args[2] is Color)
            {
                __args[2] = new Color(tint.R, tint.G, tint.B, color1.A);
            }
            DrawingHelper.FillRectangle(spriteBatch, r, new Color(color2.R, color2.G, color2.B, (byte)Math.Round(255f * Strength)));
        }
        catch (Exception e)
        {
            if (!gradientWarned)
            {
                gradientWarned = true;
                Log.Warn("Panel opacity (gradient backgrounds): " + e.Message);
            }
        }
    }

    private const float NeutralLift = 10f;
    private const float TintLift = 44f;

    /// <summary>
    /// The top color of an owner's panel: the owner's hue at a set brightness above the panel's own color, so a
    /// near-black empire color still shows and a bright one stays a dark background. The less color the owner has,
    /// the closer to the panel's own color, slightly lighter: gray owners (pirates, independents) stay in the
    /// theme's tone.
    /// </summary>
    internal static Color OwnerTint(Color owner, Color panel)
    {
        float max = Math.Max(owner.R, Math.Max(owner.G, owner.B));
        float min = Math.Min(owner.R, Math.Min(owner.G, owner.B));
        // How much color there is; a nearly black owner's hue is rounding noise, so it counts for less.
        float hue = max <= 0f ? 0f : Math.Min(1f, (max - min) / max * 1.5f) * Math.Min(1f, max / 12f);
        float scale = max <= 0f ? 0f : (Math.Max(panel.R, Math.Max(panel.G, panel.B)) + TintLift) / max;
        byte Mix(byte o, byte p) => (byte)Math.Clamp(MathF.Round(Lerp(p + NeutralLift, o * scale, hue)), 0f, 255f);
        return new Color(Mix(owner.R, panel.R), Mix(owner.G, panel.G), Mix(owner.B, panel.B), (byte)255);
    }

    /// <summary>
    /// The selected-object window draws its rows over the object's picture: dark see-through bands (black at 0.88
    /// behind the type and quality lines, gray at 0.5 on alternate rows); the message log list (CollapsiblePanelList)
    /// alternates dark see-through rows too. Those dark fills move toward solid; lighter ones (button backgrounds)
    /// keep theirs.
    /// </summary>
    /// <remarks>
    /// Also the strip the same panels fill just above their gradient (22 px, the title's row) in the gradient's start
    /// color: it takes the same tint as the gradient's top.
    /// </remarks>
    private static void FillPrefix(in RectangleF rectangle, ref Color color) => Fill(rectangle, ref color);

    private static void FillPrefixWhole(in Rectangle rectangle, ref Color color) =>
        Fill(new RectangleF(rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height), ref color);

    private static void Fill(RectangleF s, ref Color color)
    {
        // The rows background of the selected-object window: black, nearly solid (the type and quality boxes are
        // black at E0 and come from TextBackgroundLegibilityColor, a color field).
        if (selectionPanelDepth > 0 && rowsBack is { } rb && color.R == 0 && color.G == 0 && color.B == 0 && color.A >= 0xF0 && color.A < 0xFF)
        {
            color = rb;
        }
        if (Strength <= 0f)
        {
            return;
        }
        var (g, c1, tint) = lastGradient;
        if (g.Width > 0 && color.R == c1.R && color.G == c1.G && color.B == c1.B
            && Math.Abs(s.X - g.X) <= 10f && s.Width >= g.Width - 10f && Math.Abs(s.Bottom - g.Y) <= 4f && s.Height <= 40f)
        {
            color = new Color(tint.R, tint.G, tint.B, color.A);
            return;
        }
        if (selectionDepth <= 0 || color.A == 0 || color.A == 255
            || Math.Max(color.R, Math.Max(color.G, color.B)) > MaxDarkChannel)
        {
            return;
        }
        color = new Color(color.R, color.G, color.B, (byte)Math.Round(Lerp(color.A, 255f, Strength)));
    }

    /// <summary>The last big gradient background drawn (its place, the game's start color and ours), for the strip above it.</summary>
    private static (RectangleF Rect, Color Color1, Color Tint) lastGradient;

    /// <summary>
    /// A panel shown as a preview settles below full opacity: the leader's details while a character in the list is
    /// hovered sit at 0.85 (TargetOpacity 0.85) and go to 1 on a click (OpacityProbe, 2026-11-30). Its target is
    /// moved toward solid when it is set, and the game's own fade gets there. (0.7.0-0.7.3 raised what the Opacity
    /// getter returned instead; the game reads that getter to step the fade toward the target, saw the panel above
    /// it, stepped down, and the panel pulsed fast while hovered: Leandro's video, 2026-11-30.) A panel fading out
    /// (target 0) or headed for 1 is left alone.
    /// Two ways in: SetTargetOpacity (section headers, the design warning), and the TargetOpacity field written
    /// directly (the leader's details: 0.7.4 caught only the first, and that panel stayed at 0.85 on hover), read
    /// back on each update before the game steps its fade.
    /// </summary>
    private static void TargetPrefix(DWControl __instance, ref float targetOpacity)
    {
        if (Raise(__instance, targetOpacity) is float raised)
        {
            targetOpacity = raised;
        }
    }

    private static void UpdatePrefix(DWControl __instance)
    {
        if (Raise(__instance, __instance.TargetOpacity) is float raised)
        {
            __instance.TargetOpacity = raised;
        }
    }

    /// <summary>The target moved toward solid, or null to leave it (not a panel, 0, ~1, or already ours).</summary>
    private static float? Raise(DWControl control, float target)
    {
        if (Strength <= 0f || target <= 0f || target >= 0.999f || control is not DWPanel)
        {
            return null;
        }
        // A target we set ourselves is not raised again (0.85 -> 0.9985 -> 0.99999...).
        if (raisedTo.TryGetValue(control, out var ours) && ours.Value == target)
        {
            return null;
        }
        float raised = Lerp(target, 1f, Strength);
        raisedTo.AddOrUpdate(control, new System.Runtime.CompilerServices.StrongBox<float>(raised));
        if (targetLogged.Add(control.GetType().Name + "/" + control.Name) && targetLogged.Count < 50)
        {
            Log.Info($"Panel opacity: {control.GetType().Name} '{control.Name}' target {target:0.##} -> {raised:0.##}");
        }
        return raised;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DWControl, System.Runtime.CompilerServices.StrongBox<float>> raisedTo = new();
    private static readonly HashSet<string> targetLogged = new();   // each panel once

    /// <summary>
    /// Only the selected-object window and the message log. Other CollapsiblePanelLists, such as the sections of
    /// the Game Settings window, draw their labels first and then a dark see-through panel (#08080880) over the
    /// whole section, so a solid fill there hid the labels (0.7.1, 2026-11-30).
    /// </summary>
    private static void SelectionRenderPrefix(DWControl __instance, out byte __state)
    {
        __state = __instance is SelectionPanel ? (byte)2 : __instance is CollapsiblePanelList && __instance.Name == MessageLogName ? (byte)1 : (byte)0;
        if (__state > 0)
        {
            selectionDepth++;
        }
        if (__state == 2)
        {
            selectionPanelDepth++;
        }
    }

    private static Exception SelectionRenderFinalizer(Exception __exception, byte __state)
    {
        if (__state > 0)
        {
            selectionDepth--;
        }
        if (__state == 2)
        {
            selectionPanelDepth--;
        }
        return __exception;
    }

    private const string MessageLogName = "MessageLog";

    /// <summary>From the options; the colors follow on the scheme re-apply that comes with the options.</summary>
    public static void Set(float value)
    {
        Value = Math.Clamp(float.IsFinite(value) ? value : 0f, 0f, 1f);
        try
        {
            UserInterfaceController.PreviewWindowOpacity = Lerp(GamePreview, 1f, Strength);
            UserInterfaceController.PreviewWindowHoverOpacity = Lerp(GamePreviewHover, 1f, Strength);
        }
        catch (Exception e)
        {
            Log.Warn("Panel opacity (preview windows): " + e.Message);
        }
    }

    /// <summary>The background with its alpha moved toward solid; null when nothing changes.</summary>
    public static Color? Background(Color c)
    {
        if (Strength <= 0f || c.A == 255)
        {
            return null;
        }
        return new Color(c.R, c.G, c.B, (byte)Math.Round(Lerp(c.A, 255f, Strength)));
    }

    private static void SectionPrefix(ref float opacity)
    {
        if (opacity > 0f && opacity < 1f && Strength > 0f)
        {
            opacity = Lerp(opacity, 1f, Strength);
        }
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
