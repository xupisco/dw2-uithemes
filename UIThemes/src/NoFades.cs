using DistantWorlds.UI;
using HarmonyLib;

namespace DW2UIThemes;

/// <summary>
/// Option "Disable fade animations": panels, windows and tooltips appear and go at once instead of fading in and
/// out. Every control of the game steps its Opacity toward its TargetOpacity on each update through the static
/// DWControl.CalculateUpdatedOpacity(current, target, speed, timePassed, out newOpacity); with the option on, the
/// speed becomes so large that the game's own step reaches the target in one update (so its return value and what
/// it does at 0, such as hiding a control set to go invisible, stay the game's), and the result is the target
/// exactly. Only how fast the opacity gets there changes: delays before a hover panel opens are not touched, and
/// targets below 1 (a preview window at 80%) stay where the game or Panel opacity puts them.
/// </summary>
internal static class NoFades
{
    private const float Instant = 1e6f;

    public static bool Enabled { get; set; }

    public static void Install(Harmony h)
    {
        var step = AccessTools.Method(typeof(DWControl), nameof(DWControl.CalculateUpdatedOpacity))
            ?? throw new MissingMethodException(nameof(DWControl), nameof(DWControl.CalculateUpdatedOpacity));
        h.Patch(step, prefix: new HarmonyMethod(typeof(NoFades), nameof(StepPrefix)),
            postfix: new HarmonyMethod(typeof(NoFades), nameof(StepPostfix)));
    }

    private static void StepPrefix(ref float transitionSpeed)
    {
        if (Enabled)
        {
            transitionSpeed = Instant;
        }
    }

    private static void StepPostfix(float targetOpacity, ref float newOpacity)
    {
        if (Enabled)
        {
            newOpacity = targetOpacity;
        }
    }
}
