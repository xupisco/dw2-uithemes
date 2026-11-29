using DistantWorlds.Types;
using DistantWorlds.UI;
using DistantWorlds2;
using HarmonyLib;

namespace DW2UIThemes;

/// <summary>
/// Hovering an item in the system summary at the bottom of the map (the selected system's planets, ships and
/// bases) draws a line from the item to the object on the map (SystemSummary.DrawCallout). In the galaxy view
/// the line pointed far off, often off screen: the panel turns galaxy coordinates into map positions with the
/// system scale (the star as origin, divisor 25), but projects them with the galaxy camera, whose map uses
/// origin 600,000,000 and divisor 20000. While the map shows the galaxy, the mod hands DrawCallout the galaxy
/// scene's origin and divisor and puts the panel's values back afterwards.
/// Mapped with callouts.flag (CalloutProbe), 2026-11-29: the game's endpoint is reproduced exactly with the
/// panel's values, and lands on the object with the galaxy scene's.
/// </summary>
internal static class CalloutFix
{
    private static readonly AccessTools.FieldRef<ScaledRenderer, SceneRenderType> sceneType =
        AccessTools.FieldRefAccess<ScaledRenderer, SceneRenderType>("_SceneRenderType");

    private static readonly AccessTools.FieldRef<ScaledRenderer, GraphicsNodeList> galaxyNodes =
        AccessTools.FieldRefAccess<ScaledRenderer, GraphicsNodeList>("_GraphicsNodesGalaxy");

    private static bool logged;

    public static void Install(Harmony h)
    {
        foreach (var m in AccessTools.GetDeclaredMethods(typeof(SystemSummary)).Where(m => m.Name == "DrawCallout"))
        {
            h.Patch(m, prefix: new HarmonyMethod(typeof(CalloutFix), nameof(Prefix)) { priority = Priority.First },
                finalizer: new HarmonyMethod(typeof(CalloutFix), nameof(Finalizer)));
        }
    }

    private static void Prefix(SystemSummary __instance, bool useLocationData, out (int x, int y, float divisor)? __state)
    {
        __state = null;
        if (useLocationData)
        {
            return; // Inside a location the panel uses its own *Location fields.
        }
        try
        {
            if ((Galaxy.Game as DWGame)?.Renderer is not ScaledRenderer renderer
                || sceneType(renderer) != SceneRenderType.Galaxy
                || galaxyNodes(renderer) is not { CoordinateDivisor: > 0 } nodes)
            {
                return;
            }
            var s = __instance;
            if (s.OriginOffsetX == nodes.OriginX && s.OriginOffsetY == nodes.OriginZ && s.CoordinateDivisor == nodes.CoordinateDivisor)
            {
                return;
            }
            if (!logged)
            {
                logged = true;
                Log.Info($"System summary line: galaxy view, panel origin ({s.OriginOffsetX},{s.OriginOffsetY}) / {s.CoordinateDivisor} replaced by the galaxy's ({nodes.OriginX},{nodes.OriginZ}) / {nodes.CoordinateDivisor} while the line draws.");
            }
            __state = (s.OriginOffsetX, s.OriginOffsetY, s.CoordinateDivisor);
            s.OriginOffsetX = nodes.OriginX;
            s.OriginOffsetY = nodes.OriginZ;
            s.CoordinateDivisor = nodes.CoordinateDivisor;
        }
        catch (Exception e)
        {
            __state = null;
            Log.Warn("System summary line: " + e.Message);
        }
    }

    private static Exception Finalizer(SystemSummary __instance, (int x, int y, float divisor)? __state, Exception __exception)
    {
        if (__state is { } old)
        {
            __instance.OriginOffsetX = old.x;
            __instance.OriginOffsetY = old.y;
            __instance.CoordinateDivisor = old.divisor;
        }
        return __exception;
    }
}
