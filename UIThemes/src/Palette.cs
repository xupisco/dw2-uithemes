using System.Globalization;
using System.Text.Json;
using Stride.Core.Mathematics;

namespace DW2UIThemes;

/// <summary>
/// A theme's "palette": nine colors and two switches from which every other color is derived, so a theme only
/// lists what it wants different in "colors". The rules are the theme editor's (tools\theme-editor.template.html,
/// RULES): keep both the same. Lightness steps are in HSL points, so a tinted panel keeps its hue (#140A26 + 3 =
/// #1C0E36). The accent shades (Mid, Dark, MidDark, VeryDark) and the border keys are not written here: the theme's
/// own derivation fills them from AccentColor and Borders, as for any theme.
/// </summary>
internal static class Palette
{
    public static readonly string[] Roles = { "base", "panel", "button", "accent", "highlight", "text", "icon", "toggle", "border" };

    private sealed record Switches(bool AccentStripes, bool HighlightHover);

    private sealed record Rule(string Field, string[] Needs, Func<IReadOnlyDictionary<string, Color4D>, Switches, Color4D> Make);

    /// <summary>A color as doubles, rounded only when written (as the editor does).</summary>
    private readonly record struct Color4D(double R, double G, double B, double A)
    {
        public static Color4D From(Color c) => new(c.R, c.G, c.B, c.A);
        public Color4D WithA(double a) => this with { A = a };
        public string Hex => $"#{B2(R)}{B2(G)}{B2(B)}{B2(A)}";
        private static string B2(double v) => ((int)Math.Round(Math.Clamp(v, 0, 255), MidpointRounding.AwayFromZero)).ToString("X2");
    }

    private static readonly Color4D White = new(255, 255, 255, 255);

    private static Rule R(string field, string needs, Func<IReadOnlyDictionary<string, Color4D>, Switches, Color4D> make) =>
        new(field, needs.Split(' '), make);

    private static readonly Rule[] Rules =
    {
        R("BackColor", "base", (P, S) => P["base"].WithA(255)),
        // The panel's alpha is how see-through the panels are: F0 is the game's (E0 and F8 for the variants), FF solid.
        R("BackColorLightTransparent", "panel", (P, S) => P["panel"]),
        R("BackColorLightTransparentLess", "panel", (P, S) => P["panel"].WithA(SeeThrough(P["panel"].A, 2))),
        R("BackColorLightTransparentMore", "panel", (P, S) => P["panel"].WithA(SeeThrough(P["panel"].A, .5))),
        R("DialogBackColor", "panel", (P, S) => P["panel"].WithA(255)),
        R("MainViewHeaderBackColor", "panel", (P, S) => P["panel"]),
        R("SectionHeaderBackgroundColor", "panel", (P, S) => Step(P["panel"], 7).WithA(255)),
        R("DarkColor", "panel", (P, S) => Step(P["panel"], 2.4).WithA(255)),
        R("BackColorDarkHalfTransparent", "base", (P, S) => P["base"].WithA(0x80)),
        R("HeaderBackColor", "panel", (P, S) => Step(P["panel"], 3).WithA(255)),
        R("HeaderForeColor", "text", (P, S) => Mix(P["text"], White, .23)),
        R("HeaderDecorationColor", "panel accent", (P, S) => S.AccentStripes ? P["accent"].WithA(255) : Step(P["panel"], 10.5).WithA(255)),
        R("AccentColor", "accent", (P, S) => P["accent"]),
        R("AccentColorLight", "accent", (P, S) => Step(P["accent"], 17, .7).WithA(255)),
        R("AccentColorMainView", "accent", (P, S) => Step(P["accent"], -9, .85).WithA(255)),
        R("AccentColorMainViewBright", "accent", (P, S) => Step(P["accent"], 9, 1.3).WithA(255)),
        R("ButtonColor", "button", (P, S) => P["button"]),
        R("ButtonColorHover", "button highlight", (P, S) => S.HighlightHover ? Mix(P["button"], P["highlight"], .15) : Step(P["button"], 3)),
        R("ButtonColorBright", "button highlight", (P, S) => S.HighlightHover ? Mix(P["button"], P["highlight"], .3) : Step(P["button"], 1.2)),
        R("ButtonColorDisabled", "button", (P, S) => Step(P["button"], -6)),
        R("ButtonColorToggle", "toggle", (P, S) => P["toggle"]),
        R("ButtonColorToggleHover", "toggle", (P, S) => Step(P["toggle"], 11).WithA(255)),
        R("ButtonColorText", "text", (P, S) => P["text"]),
        R("ButtonColorTextHover", "text highlight", (P, S) => S.HighlightHover ? P["highlight"] : Mix(P["text"], White, .83)),
        R("ButtonColorTextDisabled", "text panel", (P, S) => Mix(P["text"], P["panel"].WithA(255), .61)),
        R("ButtonColorDropDownSelector", "text panel", (P, S) => Mix(P["text"], P["panel"].WithA(255), .095)),
        R("ButtonColorDropDownSelectorHover", "highlight", (P, S) => P["highlight"]),
        R("ButtonImageTintColor", "icon", (P, S) => P["icon"]),
        R("ButtonImageTintColorHover", "icon highlight", (P, S) => S.HighlightHover ? P["highlight"] : Mix(P["icon"].WithA(255), White, .9)),
        R("ButtonImageTintColorToggled", "icon", (P, S) => Mix(P["icon"].WithA(255), White, .9)),
        R("ButtonImageTintColorToggledHover", "icon highlight", (P, S) => S.HighlightHover ? P["highlight"] : Mix(P["icon"].WithA(255), White, .9)),
        R("ForeColor", "text", (P, S) => P["text"]),
        R("ForeColorHovered", "text highlight", (P, S) => S.HighlightHover ? P["highlight"] : Mix(P["text"], White, .58)),
        R("ForeColorDark", "text panel", (P, S) => Mix(P["text"], P["panel"].WithA(255), .233)),
        R("BadgeTextColorHovered", "highlight", (P, S) => P["highlight"]),
        R("PopupListBackColor", "panel", (P, S) => Step(P["panel"], 4).WithA(0xFA)),
        R("PopupListCurrentItemColor", "toggle panel", (P, S) => Step(Over(P["toggle"], Step(P["panel"], 4).WithA(255)), 1.2)),
        R("PopupListCurrentItemTextColor", "text highlight", (P, S) => S.HighlightHover ? P["highlight"] : White),
        R("PopupListHighlightColor", "panel", (P, S) => Step(P["panel"], 10).WithA(255)),
        R("UserInterfaceController.HoverTipBackColorDefault", "panel", (P, S) => Step(P["panel"], .8).WithA(255)),
        R("UserInterfaceController.HoverTipTitleColorDefault", "text", (P, S) => Mix(P["text"], White, .1)),
        R("UserInterfaceController.HoverTipTextColorDefault", "text", (P, S) => Mix(P["text"], White, .1)),
        R("HoverInfoBackColor", "panel", (P, S) => Step(P["panel"], 1.5).WithA(0xF2)),
        R("SelectionPanel.HotspotBackColor", "panel", (P, S) => Step(P["panel"], .8).WithA(255)),
        R("SelectionPanel.SectionBackColor", "panel", (P, S) => Step(P["panel"], 2.4).WithA(0x80)),
        R(PanelOpacity.RowsBackKey, "base", (P, S) => P["base"].WithA(0xF8)),
        R("TextBackgroundLegibilityColor", "base", (P, S) => P["base"].WithA(0xE0)),
        R(Themes.BordersKey, "border", (P, S) => P["border"]),
        R("BorderColor", "border", (P, S) => Step(P["border"], -2.7)),
        R("FaintBorderColor", "border", (P, S) => Step(P["border"], -6).WithA(0x80)),
    };

    /// <summary>
    /// Adds to <paramref name="colors"/> every color the palette gives that the theme does not set itself.
    /// Returns how many were added; problems go to <paramref name="warn"/>.
    /// </summary>
    public static int Expand(JsonElement palette, string file, IDictionary<string, string> colors, Action<string> warn)
    {
        var roles = new Dictionary<string, Color4D>(StringComparer.Ordinal);
        bool accentStripes = false, highlightHover = false;
        foreach (var prop in palette.EnumerateObject())
        {
            string value = prop.Value.ValueKind == JsonValueKind.String ? prop.Value.GetString() : null;
            switch (prop.Name)
            {
                case "stripes":
                    accentStripes = Is(value, "accent", "quiet", prop.Name);
                    break;
                case "hover":
                    highlightHover = Is(value, "highlight", "text", prop.Name);
                    break;
                default:
                    if (!Roles.Contains(prop.Name))
                    {
                        warn($"{file}: unknown palette entry \"{prop.Name}\" ignored.");
                    }
                    else if (Themes.TryParseColor(value, 255, out var c))
                    {
                        roles[prop.Name] = Color4D.From(c);
                    }
                    else
                    {
                        warn($"{file}: palette \"{prop.Name}\" has an invalid color \"{value}\" (use #RRGGBB or #RRGGBBAA).");
                    }
                    break;
            }
        }
        var switches = new Switches(accentStripes, highlightHover);
        int added = 0;
        var lacking = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var rule in Rules)
        {
            if (colors.ContainsKey(rule.Field))
            {
                continue;
            }
            // A rule that needs a role the palette lacks is skipped (the game's color stays). The "or highlight"
            // rules only need it when the switch picks it.
            var needed = rule.Needs.Where(n => n != "highlight" || NeedsHighlight(rule.Field, switches)).ToArray();
            var missing = needed.Where(n => !roles.ContainsKey(n)).ToArray();
            if (missing.Length > 0)
            {
                lacking.UnionWith(missing);
                continue;
            }
            colors[rule.Field] = rule.Make(roles, switches).Hex;
            added++;
        }
        if (lacking.Count > 0)
        {
            warn($"{file}: the palette has no {string.Join(", ", lacking)}; the colors made from them keep the game's.");
        }
        return added;

        bool Is(string value, string yes, string no, string name)
        {
            if (value != yes && value != no)
            {
                warn($"{file}: palette \"{name}\" is \"{value}\"; use \"{yes}\" or \"{no}\" (taking \"{no}\").");
            }
            return value == yes;
        }
    }

    /// <summary>Rules that read the highlight always, or only when Hover = highlight.</summary>
    private static bool NeedsHighlight(string field, Switches s) =>
        field is "ButtonColorDropDownSelectorHover" or "BadgeTextColorHovered" || s.HighlightHover;

    /// <summary>Alpha with its see-through part (short of 256) times k: F0 gives E0 for 2 and F8 for 0.5; FF stays.</summary>
    private static double SeeThrough(double a, double k) => a >= 255 ? 255 : Math.Clamp(256 - (256 - a) * k, 0, 255);

    private static Color4D Mix(Color4D a, Color4D b, double t) =>
        new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t, a.A);

    private static Color4D Over(Color4D top, Color4D under)
    {
        double t = top.A / 255;
        return new(top.R * t + under.R * (1 - t), top.G * t + under.G * (1 - t), top.B * t + under.B * (1 - t), 255);
    }

    /// <summary>Lightness step in HSL points (0-100), saturation times <paramref name="sat"/>; alpha kept.</summary>
    private static Color4D Step(Color4D c, double d, double sat = 1)
    {
        var (h, s, l) = ToHsl(c);
        l = Math.Clamp(l + d, 0, 100);
        s = Math.Min(100, s * sat);
        return FromHsl(h, s, l, c.A);
    }

    private static (double H, double S, double L) ToHsl(Color4D c)
    {
        double r = c.R / 255, g = c.G / 255, b = c.B / 255;
        double mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b)), l = (mx + mn) / 2;
        if (mx == mn)
        {
            return (0, 0, l * 100);
        }
        double d = mx - mn, s = l > .5 ? d / (2 - mx - mn) : d / (mx + mn);
        double h = mx == r ? (g - b) / d + (g < b ? 6 : 0) : mx == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return (h * 60, s * 100, l * 100);
    }

    private static Color4D FromHsl(double h, double s, double l, double a)
    {
        s /= 100;
        l /= 100;
        double q = s * Math.Min(l, 1 - l);
        double F(double n)
        {
            double k = (n + h / 30) % 12;
            return l - q * Math.Max(-1, Math.Min(k - 3, Math.Min(9 - k, 1)));
        }
        return new(F(0) * 255, F(8) * 255, F(4) * 255, a);
    }
}
