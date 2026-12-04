using System.Reflection;
using DistantWorlds.Types;
using DistantWorlds.UI;
using HarmonyLib;
using Stride.Core.Mathematics;

namespace DW2UIThemes;

/// <summary>
/// Buttons and other controls copy ColorHelper colors into their own fields when they are created,
/// so a theme switched in game does not reach controls that already exist. They read those copies
/// through "...Resolved" properties; a postfix on each one swaps a color that belonged to an earlier
/// state of the matching ColorHelper field(s) for that field's current value. Colors the game chose
/// on purpose for a single control never matched a ColorHelper value, so they are left alone.
/// </summary>
internal static class LiveRefresh
{
    /// <summary>Resolved property → ColorHelper fields its copy may come from, in priority order.</summary>
    private static readonly (Type Type, string Property, string[] Fields)[] Getters =
    {
        (typeof(DWButton), "ButtonColorResolved", new[] { "ButtonColor" }),
        (typeof(DWButton), "ButtonColorHoverResolved", new[] { "ButtonColorHover" }),
        (typeof(DWButton), "ButtonColorDisabledResolved", new[] { "ButtonColorDisabled" }),
        // The active section tab (top left) and the message buttons turned on are toggles colored from the accent,
        // not from ButtonColorToggle (Probe theme, 2026-12-04): they kept the old accent after a switch.
        (typeof(DWButton), "ButtonColorToggleResolved", new[] { "ButtonColorToggle", "AccentColor", "AccentColorMid", "AccentColorDark" }),
        (typeof(DWButton), "ButtonColorToggleHoverResolved", new[] { "ButtonColorToggleHover", "AccentColorLight", "AccentColor", "AccentColorMainViewBright" }),
        (typeof(DWButton), "ButtonColorGradientResolved", new[] { "AccentColorDark", "AccentColorMid", "AccentColorMidDark", "AccentColorVeryDark" }),
        (typeof(DWButton), "ForeColorHoverResolved", new[] { "ButtonColorTextHover", "ForeColorHovered" }),
        (typeof(DWButton), "DropDownSelectorArrowColorResolved", new[] { "ButtonColorDropDownSelector" }),
        (typeof(DWButton), "DropDownSelectorArrowColorHoverResolved", new[] { "ButtonColorDropDownSelectorHover" }),
        (typeof(DWButton), "ImageTintColorResolved", new[] { "ButtonImageTintColor", "ButtonImageTintColorToggled" }),
        (typeof(DWButton), "ImageTintColorHoverResolved", new[] { "ButtonImageTintColorHover", "ButtonImageTintColorToggledHover" }),
        (typeof(DWButton), "ImageTintColorDisabledResolved", new[] { "ButtonImageTintColorDisabled" }),
        (typeof(DWControl), "BackColorResolved", new[] { "BackColor", "BackColorLightTransparent", "BackColorLightTransparentLess", "BackColorLightTransparentMore", "DialogBackColor", "HeaderBackColor", "ButtonColor", "PopupListBackColor", "HoverInfoBackColor" }),
        (typeof(DWControl), "ForeColorResolved", new[] { "ForeColor", "ButtonColorText", "HeaderForeColor" }),
        (typeof(DWControl), "BorderColorResolved", new[] { "BorderColor", "FaintBorderColor", "PopupListBorderColor", "HoverInfoBorderColor" }),
        (typeof(DWControl), "DarkColorResolved", new[] { "DarkColor" }),
        (typeof(DWControl), "ShadowColorResolved", new[] { "ShadowColor" }),
        (typeof(DWControl), "ListSelectionColorResolved", new[] { "ButtonColorToggle", "AccentColor", "AccentColorMid", "AccentColorDark", "AccentColorMidDark", "SelectionColor" }),
        (typeof(ScrollableList), "ForeColorHoveredResolved", new[] { "ForeColorHovered", "ButtonColorTextHover" }),
    };

    /// <summary>
    /// Copies a control reads straight from its fields, with no "...Resolved" property to patch: a list's selected
    /// and hovered item (the selected one is AccentColorDark, the hovered one the accent; Probe theme, 2026-12-04),
    /// and the background of panels such as the economy panel's ScrollablePanel, which drew the game's #080808
    /// even with a theme from the start: panels made after the theme applied still get the game's colors, and their
    /// Render reads BackColor itself (BackColorResolved was already remapped; control probe, 2026-12-04). These
    /// fields are remapped as each control is drawn, so controls made or set up later are covered too.
    /// </summary>
    private static readonly string[] BackFields = { "BackColor", "BackColorLightTransparent", "BackColorLightTransparentLess", "BackColorLightTransparentMore", "DialogBackColor", "HeaderBackColor", "ButtonColor", "PopupListBackColor", "HoverInfoBackColor" };
    private static readonly string[] SelectedItemFields = { "AccentColorDark", "AccentColorMid", "ButtonColorToggle", "AccentColor", "AccentColorMidDark" };
    private static readonly string[] HoveredItemFields = { "AccentColor", "AccentColorMid", "ButtonColorBright", "ButtonColorHover", "AccentColorDark" };

    private static readonly AccessTools.FieldRef<DWControl, Color> BackRef = AccessTools.FieldRefAccess<DWControl, Color>(nameof(DWControl.BackColor));
    private static readonly AccessTools.FieldRef<ScrollableList, Color> SelectedItemRef = AccessTools.FieldRefAccess<ScrollableList, Color>(nameof(ScrollableList.SelectedItemColor));
    private static readonly AccessTools.FieldRef<ScrollableList, Color> HoveredItemRef = AccessTools.FieldRefAccess<ScrollableList, Color>(nameof(ScrollableList.HoveredItemColor));

    private static Dictionary<uint, Color> backMap = new(), selectedItemMap = new(), hoveredItemMap = new();
    private static readonly List<WeakReference<DWControl>> controls = new();
    private static readonly object controlsLock = new();

    /// <summary>The controls alive now (for ControlProbe).</summary>
    public static List<DWControl> Controls()
    {
        lock (controlsLock)
        {
            return controls.Select(w => w.TryGetTarget(out var c) ? c : null).Where(c => c != null).ToList();
        }
    }
    private static readonly Dictionary<string, FieldInfo> HelperFields = typeof(ColorHelper)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.FieldType == typeof(Color))
        .ToDictionary(f => f.Name, StringComparer.Ordinal);

    /// <summary>Every value each ColorHelper field has had (game scheme and each theme applied).</summary>
    private static readonly Dictionary<string, HashSet<uint>> history = new(StringComparer.Ordinal);

    /// <summary>Getter → (old packed color → current color). Rebuilt after every theme application.</summary>
    private static Dictionary<MethodBase, Dictionary<uint, Color>> maps = new();

    private static volatile bool active;

    public static void Install(Harmony harmony)
    {
        var postfix = new HarmonyMethod(typeof(LiveRefresh), nameof(ResolvedPostfix));
        int patched = 0;
        foreach (var (type, property, _) in Getters)
        {
            var getter = AccessTools.PropertyGetter(type, property);
            if (getter == null)
            {
                Log.Warn($"Live refresh: {type.Name}.{property} not found.");
                continue;
            }
            harmony.Patch(getter, postfix: postfix);
            patched++;
        }
        int ctors = 0;
        // Every control runs one of DWControl's constructors.
        foreach (var ctor in AccessTools.GetDeclaredConstructors(typeof(DWControl)).Where(c => !c.IsStatic))
        {
            harmony.Patch(ctor, postfix: new HarmonyMethod(typeof(LiveRefresh), nameof(TrackControl)));
            ctors++;
        }
        foreach (var m in AccessTools.GetDeclaredMethods(typeof(DWControl)).Where(m => m.Name == "OnRender"))
        {
            harmony.Patch(m, prefix: new HarmonyMethod(typeof(LiveRefresh), nameof(RenderPrefix)));
        }
        Log.Info($"Live refresh: {patched} color properties patched, controls tracked from {ctors} constructor(s).");
    }

    private static void TrackControl(DWControl __instance)
    {
        lock (controlsLock)
        {
            controls.Add(new WeakReference<DWControl>(__instance));
        }
    }

    /// <summary>Called after the game's colors and again after the theme's, on every scheme application.</summary>
    public static void Record()
    {
        foreach (var (name, field) in HelperFields)
        {
            if (!history.TryGetValue(name, out var values))
            {
                history[name] = values = new HashSet<uint>();
            }
            values.Add(Pack((Color)field.GetValue(null)));
        }
    }

    /// <summary>Rebuilds the remap tables from the history and the current ColorHelper values.</summary>
    public static void Rebuild()
    {
        var next = new Dictionary<MethodBase, Dictionary<uint, Color>>();
        int entries = 0;
        foreach (var (type, property, fields) in Getters)
        {
            var getter = AccessTools.PropertyGetter(type, property);
            if (getter == null)
            {
                continue;
            }
            var map = BuildMap(fields);
            if (map.Count > 0)
            {
                next[getter] = map;
                entries += map.Count;
            }
        }
        maps = next;
        backMap = BuildMap(BackFields);
        selectedItemMap = BuildMap(SelectedItemFields);
        hoveredItemMap = BuildMap(HoveredItemFields);
        active = next.Count > 0;
        int changed = RefreshControls();
        Log.Info($"Live refresh: {entries} old colors mapped to the current ones; {changed} control colors updated.");
    }

    /// <summary>Old packed value → current color, over the given ColorHelper fields (the first field wins a tie).</summary>
    private static Dictionary<uint, Color> BuildMap(string[] fields)
    {
        var map = new Dictionary<uint, Color>();
        foreach (var name in fields)
        {
            if (!HelperFields.TryGetValue(name, out var field) || !history.TryGetValue(name, out var values))
            {
                continue;
            }
            var now = (Color)field.GetValue(null);
            uint nowPacked = Pack(now);
            foreach (uint old in values)
            {
                if (old != nowPacked && !map.ContainsKey(old))
                {
                    map[old] = now;
                }
            }
        }
        return map;
    }

    /// <summary>Writes the current colors into the copied fields of every control alive now; drops the dead ones.</summary>
    private static int RefreshControls()
    {
        int changed = 0;
        lock (controlsLock)
        {
            controls.RemoveAll(w => !w.TryGetTarget(out _));
            foreach (var weak in controls)
            {
                if (weak.TryGetTarget(out var control))
                {
                    changed += Remap(control);
                }
            }
        }
        return changed;
    }

    /// <summary>Before a control draws itself: its copies again, for controls made or set up after the theme.</summary>
    private static void RenderPrefix(DWControl __instance)
    {
        if (active && __instance != null)
        {
            Remap(__instance);
        }
    }

    private static int Remap(DWControl control)
    {
        int changed = Remap(ref BackRef(control), backMap);
        if (control is ScrollableList list)
        {
            changed += Remap(ref SelectedItemRef(list), selectedItemMap);
            changed += Remap(ref HoveredItemRef(list), hoveredItemMap);
        }
        return changed;
    }

    private static int Remap(ref Color color, Dictionary<uint, Color> map)
    {
        if (map.Count > 0 && map.TryGetValue(Pack(color), out var current))
        {
            color = current;
            return 1;
        }
        return 0;
    }
    private static void ResolvedPostfix(ref Color __result, MethodBase __originalMethod)
    {
        if (!active)
        {
            return;
        }
        if (maps.TryGetValue(__originalMethod, out var map) && map.TryGetValue(Pack(__result), out var current))
        {
            __result = current;
        }
    }

    private static uint Pack(Color c) => ((uint)c.R << 24) | ((uint)c.G << 16) | ((uint)c.B << 8) | c.A;
}
