using System.Diagnostics;
using System.Reflection;
using DistantWorlds.UI;
using DistantWorlds2;
using HarmonyLib;

namespace DW2UIThemes;

/// <summary>
/// Developer tool: clicks.flag in the log folder records for 20 seconds the mouse and selection calls of the
/// map (ScaledRenderer) and of the selected object window (SelectionPanel): arguments, the selected object
/// before the call, and the game methods that called it. Maps what selects and deselects on a click, so the
/// map can pan without losing the selection. The patches exist only while it records.
/// </summary>
internal static class ClickProbe
{
    private const double Seconds = 20;

    private static readonly Stopwatch running = new();
    private static Harmony harmony;
    private static bool active;
    [ThreadStatic] private static int depth;
    private static int heldLogged;

    private static readonly string[] RendererMethods =
    {
        "DoMouseDown", "DoMouseUp", "DoMouseHeldDown", "SelectItemAtScreenPoint", "SetSelectedObject",
        "SetSelectedObjectFleet", "SelectScreenItem_ItemSelected", "SelectionBack_Click", "SelectionForward_Click",
        "SelectionPanel_ObjectSelected", "SetLockViewOnSelected", "ClearMapForMessage",
    };

    private static readonly string[] PanelMethods =
    {
        "SetSelectedObject", "GoBack", "GoForward", "ClearHistory", "DoMouseDown", "DoMouseUp",
    };

    public static void Start()
    {
        if (active)
        {
            return;
        }
        try
        {
            harmony ??= new Harmony("dw2uithemes.click-probe");
            var prefix = new HarmonyMethod(typeof(ClickProbe), nameof(Prefix));
            var finalizer = new HarmonyMethod(typeof(ClickProbe), nameof(Finalizer));
            int n = 0;
            foreach (var (type, names) in new[] { (typeof(ScaledRenderer), RendererMethods), (typeof(SelectionPanel), PanelMethods) })
            {
                foreach (var m in AccessTools.GetDeclaredMethods(type).Where(m => names.Contains(m.Name)))
                {
                    harmony.Patch(m, prefix: prefix, finalizer: finalizer);
                    n++;
                }
            }
            heldLogged = 0;
            active = true;
            running.Restart();
            Log.Info($"Click probe: recording for {Seconds} s ({n} methods). Selected now: {Describe(Selected())}");
        }
        catch (Exception e)
        {
            Log.Warn("Click probe failed to start: " + e.Message);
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
            Log.Warn("Click probe: could not remove patches: " + e.Message);
        }
        Log.Info($"Click probe: done. Selected now: {Describe(Selected())}");
    }

    private static void Prefix(MethodBase __originalMethod, object[] __args)
    {
        depth++;
        if (!active)
        {
            return;
        }
        try
        {
            string name = $"{__originalMethod.DeclaringType?.Name}.{__originalMethod.Name}";
            if (__originalMethod.Name == "DoMouseHeldDown")
            {
                if (heldLogged++ > 0)
                {
                    return; // Every frame while held: the first one is enough.
                }
            }
            else if (__originalMethod.Name == "DoMouseDown" || __originalMethod.Name == "DoMouseUp")
            {
                heldLogged = 0;
            }
            var ps = __originalMethod.GetParameters();
            string args = string.Join(", ", ps.Select((p, i) => $"{p.Name}={Describe(i < __args.Length ? __args[i] : null)}"));
            Log.Info($"Click probe: {new string(' ', (depth - 1) * 2)}{name}({args}) | selected {Describe(Selected())} | from {Caller()}");
        }
        catch (Exception e)
        {
            Log.Warn("Click probe: " + e.Message);
        }
    }

    private static Exception Finalizer(Exception __exception)
    {
        depth--;
        return __exception;
    }

    private static object Selected()
    {
        try
        {
            return ((DistantWorlds.Types.Galaxy.Game as DWGame)?.Renderer as ScaledRenderer)?.SelectedObject;
        }
        catch
        {
            return "?";
        }
    }

    private static string Describe(object o) => o switch
    {
        null => "null",
        string s => $"\"{s}\"",
        bool or int or float or double => o.ToString(),
        DistantWorlds.Types.DWEventArgs a => $"DWEventArgs(extra={Describe(a.ExtraData)}, value={a.Value})",
        DWControl c => $"{c.GetType().Name}:{c.Name ?? "-"}",
        Stride.Core.Mathematics.Point p => $"({p.X},{p.Y})",
        _ => $"{o.GetType().Name}:{Name(o)}",
    };

    private static string Name(object o)
    {
        var p = o.GetType().GetProperty("Name", BindingFlags.Public | BindingFlags.Instance);
        try
        {
            return p?.GetValue(o)?.ToString() ?? o.ToString();
        }
        catch
        {
            return o.ToString();
        }
    }

    private static string Caller()
    {
        var frames = new StackTrace(2, false).GetFrames() ?? Array.Empty<StackFrame>();
        return string.Join(" < ", frames
            .Select(f => f.GetMethod())
            .Where(m => m?.DeclaringType != null && !m.DeclaringType.FullName.StartsWith("HarmonyLib")
                && !m.DeclaringType.FullName.StartsWith("DW2UIThemes"))
            .Take(4)
            .Select(m => $"{m.DeclaringType.Name}.{m.Name}".Replace("_Patch", "~")));
    }
}
