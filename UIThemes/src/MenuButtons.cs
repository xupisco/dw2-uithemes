using System.Reflection;
using DistantWorlds.UI;
using HarmonyLib;
using Stride.Core.Mathematics;

namespace DW2UIThemes;

/// <summary>
/// Settings Keeper (1.0.56, with its Extra color schemes on) recolors the main menu: the button panel gets
/// BackColorLightTransparentLess and the eight buttons a fill made from AccentColorDark at alpha 96 (hover:
/// AccentColor at 200), when MenuRenderer builds them and after every UserInterfaceController.ApplyColorChanges.
/// Under a UI theme that turns the menu buttons into tinted accent blocks (navy under Basalt, seen 2026-11-30).
/// While a theme is on, we put back the colors those controls had before the other mods' postfixes ran:
/// a snapshot first, a restore last. With the theme Off, the other mod's look stands.
/// </summary>
internal static class MenuButtons
{
    private static readonly string[] ButtonNames =
        { "StartNewGame", "ContinueGame", "LoadGame", "Settings", "GameMods", "ExtendedMusic", "Credits", "Exit" };

    private sealed record ButtonColors(DWButton Button, Color Fill, Color Hover, Color Fore, Color ForeHover);

    private sealed record Snapshot(DWPanel Panel, Color PanelBack, List<ButtonColors> Buttons);

    private static FieldInfo panelField;
    private static FieldInfo[] buttonFields = Array.Empty<FieldInfo>();
    private static WeakReference menu;
    private static Snapshot built;

    public static void Install(Harmony h)
    {
        var menuType = AccessTools.TypeByName("DistantWorlds2.MenuRenderer")
            ?? throw new TypeLoadException("DistantWorlds2.MenuRenderer");
        panelField = AccessTools.Field(menuType, "_ButtonPanel");
        buttonFields = ButtonNames.Select(n => AccessTools.Field(menuType, n)).Where(f => f != null).ToArray();
        var setup = AccessTools.Method(menuType, "SetupUserInterfaceControls", Type.EmptyTypes)
            ?? throw new MissingMethodException(menuType.FullName, "SetupUserInterfaceControls");
        h.Patch(setup, postfix: new HarmonyMethod(typeof(MenuButtons), nameof(BuiltFirst)) { priority = Priority.First });
        h.Patch(setup, postfix: new HarmonyMethod(typeof(MenuButtons), nameof(BuiltLast)) { priority = Priority.Last });
        h.Patch(AccessTools.Method(typeof(UserInterfaceController), "ApplyColorChanges", Type.EmptyTypes),
            prefix: new HarmonyMethod(typeof(MenuButtons), nameof(ColorsPrefix)) { priority = Priority.First },
            postfix: new HarmonyMethod(typeof(MenuButtons), nameof(ColorsPostfix)) { priority = Priority.Last });
    }

    private static void BuiltFirst(object __instance)
    {
        menu = new WeakReference(__instance);
        built = Take(__instance);
    }

    private static void BuiltLast() => Restore(built);

    private static void ColorsPrefix(out Snapshot __state) => __state = menu?.Target is { } m ? Take(m) : null;

    private static void ColorsPostfix(Snapshot __state) => Restore(__state);

    private static Snapshot Take(object m)
    {
        try
        {
            var panel = panelField?.GetValue(m) as DWPanel;
            var buttons = new List<ButtonColors>();
            foreach (var f in buttonFields)
            {
                if (f.GetValue(m) is DWButton b)
                {
                    buttons.Add(new ButtonColors(b, b.ButtonColor, b.ButtonColorHover, b.ForeColor, b.ForeColorHover));
                }
            }
            return new Snapshot(panel, panel?.BackColor ?? default, buttons);
        }
        catch (Exception e)
        {
            Log.Warn("Main menu colors: " + e.Message);
            return null;
        }
    }

    private static void Restore(Snapshot s)
    {
        if (s == null || !Themes.IsActive)
        {
            return;
        }
        if (s.Panel != null)
        {
            s.Panel.BackColor = s.PanelBack;
        }
        foreach (var b in s.Buttons)
        {
            b.Button.ButtonColor = b.Fill;
            b.Button.ButtonColorHover = b.Hover;
            b.Button.ForeColor = b.Fore;
            b.Button.ForeColorHover = b.ForeHover;
        }
    }
}
