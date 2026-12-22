using System.Reflection;
using HarmonyLib;

namespace DW2UIThemes;

/// <summary>
/// A fixed size for the badges and panels Refreshed Galaxy and Overlays (DW2R-Galaxy-View, Workshop 3840104109) draws
/// over the map. Read from its 1.0.27 DLL: they all take their size from UiScale.K. Since 1.0.26, on screens up to
/// 1200 pixels high that is max(0.67, UI scale) * option / 1.25 (option: Smaller 1, Normal 1.25, Larger 1.5); from
/// 1440 up it is still max(1, UI scale) * option, as it was everywhere before. UI scale is the game's
/// GetScalingSizeFactor / 1.2.
/// We answer K ourselves. Symbols, rings and pings use UiScale.MarkerScale and keep following that mod's own option.
///
/// Nothing is patched at 0 or without that mod; if K is gone, the mod keeps its own size.
/// </summary>
internal static class OverlayPanelSize
{
    private const string AssemblyName = "DW2R-Galaxy-View";
    private const float Smallest = 0.5f, Biggest = 2f;

    private static Assembly galaxyView;
    private static bool done;

    /// <summary>0: the other mod's own size.</summary>
    public static float Value { get; private set; }

    public static void Set(float value) =>
        Value = float.IsFinite(value) && value > 0f ? Math.Clamp(value, Smallest, Biggest) : 0f;

    public static void Install(Harmony h)
    {
        AppDomain.CurrentDomain.AssemblyLoad += (_, e) =>
        {
            if (e.LoadedAssembly.GetName().Name == AssemblyName)
            {
                galaxyView ??= e.LoadedAssembly;
            }
        };
        galaxyView ??= AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == AssemblyName);
    }

    /// <summary>Every frame, from DWGame.Update: patches once, whichever mod loaded first.</summary>
    public static void Tick()
    {
        if (done || Value <= 0f || galaxyView == null)
        {
            return;
        }
        done = true;
        try
        {
            var k = AccessTools.PropertyGetter(galaxyView.GetType("DW2R_Galaxy_View.Stars.UiScale", true), "K");
            if (k == null || !k.IsStatic || k.ReturnType != typeof(float))
            {
                throw new MissingMethodException("UiScale", "get_K");
            }
            new Harmony("dw2uithemes.overlay-panel-size").Patch(k,
                prefix: new HarmonyMethod(typeof(OverlayPanelSize), nameof(ScalePrefix)));
            Log.Info($"Overlay panel size: Refreshed Galaxy and Overlays {galaxyView.GetName().Version} patched, x{Value:0.##}.");
        }
        catch (Exception e)
        {
            Log.Warn("Overlay panel size: Refreshed Galaxy and Overlays changed, left as it is: " + e.Message);
        }
    }

    private static bool ScalePrefix(ref float __result)
    {
        if (Value <= 0f)
        {
            return true;
        }
        __result = Value;
        return false;
    }
}
