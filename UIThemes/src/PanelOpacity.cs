using DistantWorlds.Types;
using DistantWorlds.UI;
using HarmonyLib;
using Stride.Core.Mathematics;
using Stride.Graphics;

namespace DW2UIThemes;

/// <summary>
/// "Panel opacity": how much of the map shows through the panels. 0.8 is the game's look, 1 is solid.
/// Three things make the panels see-through, and each moves from the game's value at 0.8 to solid at 1:
/// - UserInterfaceController.PreviewWindowOpacity (game 0.8) and PreviewWindowHoverOpacity (0.9): the preview
///   windows that open beside a list, such as an empire's details from the diplomacy list.
/// - EmpireSectionList.SetSectionOpacity (private): the sections of the menu at the top left (Diplomacy and the
///   others). UI Rework - Light raised a 0.25 there to 1; calls at 0 (hidden) are left alone.
/// - The alpha of the panel backgrounds (BackColorLightTransparent/Less/More, MainViewHeaderBackColor; game F0,
///   E0, F8, F0), applied after the theme's colors on every scheme change.
/// - Big gradient backgrounds that fade out (the empire panel) get a solid layer underneath.
/// - The dark bands behind the selected-object window's rows.
/// </summary>
internal static class PanelOpacity
{
    public const float GameValue = 0.8f;
    private const float MinPanelSide = 200f;
    private const byte MaxDarkChannel = 0x30;

    [ThreadStatic] private static int selectionDepth;
    private static bool gradientWarned;
    private const float GamePreview = 0.8f;
    private const float GamePreviewHover = 0.9f;

    public static readonly string[] BackgroundFields =
        { "BackColorLightTransparent", "BackColorLightTransparentLess", "BackColorLightTransparentMore", "MainViewHeaderBackColor" };

    /// <summary>0 at the game's look, 1 solid.</summary>
    private static float Strength => (Value - GameValue) / (1f - GameValue);

    public static float Value { get; private set; } = GameValue;

    public static void Install(Harmony h)
    {
        var set = AccessTools.Method(typeof(EmpireSectionList), "SetSectionOpacity")
            ?? throw new MissingMethodException(nameof(EmpireSectionList), "SetSectionOpacity");
        h.Patch(set, prefix: new HarmonyMethod(typeof(PanelOpacity), nameof(SectionPrefix)));

        h.Patch(AccessTools.Method(typeof(DrawingHelper), nameof(DrawingHelper.FillRectangleGradient)),
            prefix: new HarmonyMethod(typeof(PanelOpacity), nameof(GradientPrefix)));
        foreach (var m in AccessTools.GetDeclaredMethods(typeof(DrawingHelper)).Where(m => m.Name == nameof(DrawingHelper.FillRectangle)))
        {
            h.Patch(m, prefix: new HarmonyMethod(typeof(PanelOpacity), nameof(FillPrefix)));
        }
        foreach (var m in AccessTools.GetDeclaredMethods(typeof(SelectionPanel)).Where(m => m.Name == "Render"))
        {
            h.Patch(m, prefix: new HarmonyMethod(typeof(PanelOpacity), nameof(SelectionRenderPrefix)),
                finalizer: new HarmonyMethod(typeof(PanelOpacity), nameof(SelectionRenderFinalizer)));
        }
    }

    /// <summary>
    /// Big panel backgrounds (the empire panel beside the diplomacy list, PanelDrawProbe 2026-11-30) are a
    /// FillRectangleGradient whose 1x256 texture fades out toward the bottom, so the map shows through there although
    /// the panel's Opacity and BackColor are solid. Under such a gradient we lay the start color, as solid as the
    /// setting asks. Small gradients (bars, headers) are left alone.
    /// </summary>
    private static void GradientPrefix(SpriteBatch spriteBatch, object[] __args, Color color1)
    {
        if (Strength <= 0f || __args.Length < 2 || __args[1] is not RectangleF r || r.Width < MinPanelSide || r.Height < MinPanelSide)
        {
            return;
        }
        try
        {
            DrawingHelper.FillRectangle(spriteBatch, r, new Color(color1.R, color1.G, color1.B, (byte)Math.Round(255f * Strength)));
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

    /// <summary>
    /// The selected-object window draws its rows over the object's picture: dark see-through bands (black at 0.88
    /// behind the type and quality lines, gray at 0.5 on alternate rows). Those dark fills move toward solid; lighter
    /// ones (button backgrounds) keep theirs.
    /// </summary>
    private static void FillPrefix(ref Color color)
    {
        if (selectionDepth <= 0 || Strength <= 0f || color.A == 0 || color.A == 255
            || Math.Max(color.R, Math.Max(color.G, color.B)) > MaxDarkChannel)
        {
            return;
        }
        color = new Color(color.R, color.G, color.B, (byte)Math.Round(Lerp(color.A, 255f, Strength)));
    }

    private static void SelectionRenderPrefix() => selectionDepth++;

    private static Exception SelectionRenderFinalizer(Exception __exception)
    {
        selectionDepth--;
        return __exception;
    }

    /// <summary>From the options; the colors follow on the scheme re-apply that comes with the options.</summary>
    public static void Set(float value)
    {
        Value = Math.Clamp(float.IsFinite(value) ? value : GameValue, GameValue, 1f);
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
        if (opacity > 0f && opacity < Value && Strength > 0f)
        {
            opacity = Value;
        }
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
