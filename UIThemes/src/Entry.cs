using System.Text.Json;
using DistantWorlds.Types;
using DistantWorlds2;
using HarmonyLib;

namespace DW2UIThemes;

/// <summary>Entry point for the game's own mod loader (mod.json mainClass). Options come from options.json.</summary>
public class Mod
{
    public Mod(DWGame game)
    {
        Core.Init("game mod loader");
        string path = Path.Combine(Core.ModDir, "options.json");
        Core.ApplyOptions(File.Exists(path) ? File.ReadAllText(path) : null, "options.json");
    }
}

/// <summary>Entry point for the DW2 Mod Launcher, which passes the settings.schema.json values.</summary>
public static class Entry
{
    public static void InitWithOptions(string json)
    {
        Core.Init("mod launcher");
        Core.ApplyOptions(json, "launcher settings");
    }

    public static void Init() => Core.Init("mod launcher");
}

internal static class Core
{
    private static bool initialized;

    public static string GameDir { get; private set; }

    public static string ModDir { get; private set; }

    public static string OutDir { get; private set; }

    public static bool DumpColors { get; private set; }

    /// <summary>Harmony runs higher priorities first and takes any int; other mods' "last" is 0.</summary>
    private const int AfterLast = Priority.Last - 1000;

    public static void Init(string via)
    {
        if (initialized)
        {
            return;
        }
        initialized = true;

        GameDir = Path.GetDirectoryName(typeof(DWGame).Assembly.Location) ?? AppContext.BaseDirectory;
        string location = typeof(Core).Assembly.Location;
        ModDir = string.IsNullOrEmpty(location) ? Path.Combine(GameDir, "mods", "DW2UIThemes") : Path.GetDirectoryName(location);
        OutDir = Path.Combine(GameDir, "data", "Logs", "DW2UIThemes");
        Directory.CreateDirectory(OutDir);
        Log.Start(Path.Combine(OutDir, "DW2UIThemes.log"));
        Log.Info($"DW2 UI Themes {typeof(Core).Assembly.GetName().Version} starting (via {via}).");
        Log.Info($"Mod folder: {ModDir}");
        Themes.Folder = Path.Combine(ModDir, "themes");
        Themes.UserFolder = Path.Combine(GameDir, "data", "Themes", "DW2UIThemes");
        try
        {
            // Made up front, so players find where their own themes go.
            Directory.CreateDirectory(Themes.UserFolder);
        }
        catch (Exception e)
        {
            Log.Warn($"Could not create {Themes.UserFolder}: {e.Message}");
        }
        Log.Info($"Your themes folder: {Themes.UserFolder}");

        // Below Priority.Last, so the theme goes on top of what other mods do after a scheme change. Settings
        // Keeper adds schemes through its own SetColorScheme postfixes; one of them (1.0.56, Royal) uses priority 0
        // too and recolors buttons, borders and the overlay tint in every scheme. At equal priority the load order
        // decides, and with it after us the theme lost buttons and borders (seen 2026-11-25 and 2026-11-30).
        Install("Color scheme", h => h.Patch(
            AccessTools.Method(typeof(ColorHelper), nameof(ColorHelper.SetColorScheme)),
            postfix: new HarmonyMethod(typeof(Core), nameof(SetColorSchemePostfix)) { priority = AfterLast }));

        Install("Tooltip backgrounds", h => h.Patch(
            AccessTools.Method(typeof(DistantWorlds.UI.DWControl), "DrawHoverTip"),
            prefix: new HarmonyMethod(typeof(Themes), nameof(Themes.DrawHoverTipPrefix)),
            postfix: new HarmonyMethod(typeof(Themes), nameof(Themes.DrawHoverTipPostfix))));

        Install("Live refresh", LiveRefresh.Install);

        Install("Control overrides", Overrides.Install);

        Install("Sub-tab outline", Outlines.Install);

        Install("Border survey", BorderSurvey.Install);

        // From Window Fit (merged in 0.6.0): the window itself.
        Install("Layout after resize", Fit.Install);
        Install("Window title bar", WindowTitle.Install);
        // Installed even when off, so a mute left by a crash in an earlier session still gets undone.
        Install("Mute when unfocused", MuteOnBlur.Install);
        Install("Keep selection on pan", MapPan.Install);
        Install("Smooth wheel zoom", SmoothZoom.Install);
        Install("Unlock view on pan", ViewUnlock.Install);
        Install("Zoom to Selected goes back", ZoomReturn.Install);
        Install("Text shadow", TextShadow.Install);
        Install("System summary line", CalloutFix.Install);
        Install("Hold hovered system", HoverHold.Install);
        Install("System summary icons", SummaryIcons.Install);
        Install("Main menu buttons", MenuButtons.Install);
        Install("Panel opacity", PanelOpacity.Install);
        Install("Disable fade animations", NoFades.Install);
        Install("Font", FontSwap.Install);
        Install("Movable Comms window", CommsWindow.Install);
        Install("Overlay panel size", OverlayPanelSize.Install);
        Install("Ship hover area", HoverArea.Install);

        Install("Hotkeys", h => h.Patch(
            AccessTools.Method(typeof(DWGame), "Update"),
            postfix: new HarmonyMethod(typeof(Core), nameof(UpdatePostfix))));
    }

    /// <summary>Safe to call more than once (both loaders may run); the last call wins.</summary>
    public static void ApplyOptions(string json, string source)
    {
        // Same defaults as settings.schema.json.
        string theme = "Basalt", customTheme = null;
        string title = "Theme";
        bool mute = false;
        bool keepSelection = true;
        bool smoothZoom = true;
        bool unlockOnPan = true;
        bool zoomReturns = false;
        float panelOpacity = 0f;
        bool noFades = false;
        bool commsWindow = false;
        float commsText = 1f;
        float overlayPanels = 0f;
        float hoverArea = 1f;
        string font = "Game", fontRegular = null, fontBold = null;
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
            var root = doc.RootElement;
            if (root.TryGetProperty("Theme", out var t) && t.ValueKind == JsonValueKind.String)
            {
                theme = t.GetString();
            }
            if (root.TryGetProperty("CustomTheme", out var ct) && ct.ValueKind == JsonValueKind.String)
            {
                customTheme = ct.GetString();
            }
            DumpColors = root.TryGetProperty("DumpColors", out var d) && d.ValueKind == JsonValueKind.True;
            if (root.TryGetProperty("PanelOpacity", out var o))
            {
                if (o.ValueKind == JsonValueKind.Number && o.TryGetSingle(out float of))
                {
                    panelOpacity = of;
                }
                else if (o.ValueKind == JsonValueKind.String && float.TryParse(o.GetString(), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float os))
                {
                    panelOpacity = os;
                }
            }
            if (root.TryGetProperty("OverlayPanelSize", out var op))
            {
                if (op.ValueKind == JsonValueKind.Number && op.TryGetSingle(out float opf))
                {
                    overlayPanels = opf;
                }
                else if (op.ValueKind == JsonValueKind.String && float.TryParse(op.GetString(), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float ops))
                {
                    overlayPanels = ops;
                }
            }
            if (root.TryGetProperty("Font", out var fn) && fn.ValueKind == JsonValueKind.String)
            {
                font = fn.GetString();
            }
            if (root.TryGetProperty("FontRegular", out var fr) && fr.ValueKind == JsonValueKind.String)
            {
                fontRegular = fr.GetString();
            }
            if (root.TryGetProperty("FontBold", out var fb) && fb.ValueKind == JsonValueKind.String)
            {
                fontBold = fb.GetString();
            }
            if (root.TryGetProperty("WindowTitle", out var w) && w.ValueKind == JsonValueKind.String)
            {
                title = w.GetString();
            }
            if (root.TryGetProperty("KeepSelectionOnPan", out var k) && k.ValueKind == JsonValueKind.False)
            {
                keepSelection = false;
            }
            if (root.TryGetProperty("SmoothWheelZoom", out var sz) && (sz.ValueKind == JsonValueKind.False
                || (sz.ValueKind == JsonValueKind.String && bool.TryParse(sz.GetString(), out bool szb) && !szb)))
            {
                smoothZoom = false;
            }
            if (root.TryGetProperty("UnlockViewOnPan", out var up) && (up.ValueKind == JsonValueKind.False
                || (up.ValueKind == JsonValueKind.String && bool.TryParse(up.GetString(), out bool upb) && !upb)))
            {
                unlockOnPan = false;
            }
            zoomReturns = root.TryGetProperty("ZoomToSelectedReturns", out var zr)
                && (zr.ValueKind == JsonValueKind.True || (zr.ValueKind == JsonValueKind.String && bool.TryParse(zr.GetString(), out bool zrb) && zrb));
            noFades = root.TryGetProperty("DisableFades", out var nf)
                && (nf.ValueKind == JsonValueKind.True || (nf.ValueKind == JsonValueKind.String && bool.TryParse(nf.GetString(), out bool nfb) && nfb));
            commsWindow = root.TryGetProperty("MovableCommsWindow", out var cw)
                && (cw.ValueKind == JsonValueKind.True || (cw.ValueKind == JsonValueKind.String && bool.TryParse(cw.GetString(), out bool cwb) && cwb));
            if (root.TryGetProperty("ShipHoverArea", out var sha) && sha.ValueKind == JsonValueKind.String)
            {
                if (HoverArea.Parse(sha.GetString()) is float share)
                {
                    hoverArea = share;
                }
                else
                {
                    Log.Warn($"Ship hover area \"{sha.GetString()}\" is not one the mod knows; using the game's.");
                }
            }
            if (root.TryGetProperty("CommsTextSize", out var cts) && cts.ValueKind == JsonValueKind.String)
            {
                if (CommsWindow.ParseTextSize(cts.GetString()) is float scale)
                {
                    commsText = scale;
                }
                else
                {
                    Log.Warn($"Comms text size \"{cts.GetString()}\" is not one the mod knows; using the game's.");
                }
            }
            mute = root.TryGetProperty("MuteWhenUnfocused", out var m)
                && (m.ValueKind == JsonValueKind.True || (m.ValueKind == JsonValueKind.String && bool.TryParse(m.GetString(), out bool b) && b));
        }
        catch (JsonException e)
        {
            Log.Warn($"Options from {source} could not be read, using defaults: {e.Message}");
        }
        // Before the theme, whose re-apply also sets the backgrounds' alpha.
        PanelOpacity.Set(panelOpacity);
        Log.Info($"Panel opacity: {PanelOpacity.Value:0.00}{(PanelOpacity.Value <= 0f ? " (the game's)" : "")} ({source}).");
        NoFades.Enabled = noFades;
        Log.Info($"Fade animations: {(noFades ? "off" : "the game's")} ({source}).");
        // "Custom": the theme named in CustomTheme, usually one of the player's own.
        if (string.Equals(theme, "Custom", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(customTheme))
            {
                Log.Warn($"UI theme Custom with no custom theme name ({source}); using Off.");
                theme = "Off";
            }
            else
            {
                theme = customTheme;
            }
        }
        Themes.Select(theme, source);
        try
        {
            FontSwap.Configure(font, fontRegular, fontBold);
        }
        catch (Exception e)
        {
            Log.Error("Font options: " + e);
        }
        WindowTitle.Current = WindowTitle.Parse(title);
        MuteOnBlur.Enabled = mute;
        MapPan.Enabled = keepSelection;
        SmoothZoom.Enabled = smoothZoom;
        ViewUnlock.Enabled = unlockOnPan;
        ZoomReturn.Enabled = zoomReturns;
        Log.Info($"Zoom to Selected goes back: {(zoomReturns ? "on" : "off")} ({source}).");
        CommsWindow.Enabled = commsWindow;
        CommsWindow.SetTextScale(commsText);
        OverlayPanelSize.Set(overlayPanels);
        HoverArea.Set(hoverArea);
        Log.Info($"Ship hover area: {(HoverArea.Value >= 1f ? "the game's" : $"{HoverArea.Value * 100f:0}%")} ({source}).");
        Log.Info($"Overlay panel size: {(OverlayPanelSize.Value <= 0f ? "Refreshed Galaxy and Overlays' own" : $"x{OverlayPanelSize.Value:0.##}")} ({source}).");
        Log.Info($"Window title bar: {WindowTitle.Current}; mute when unfocused: {(mute ? "on" : "off")}; keep selection on pan: {(keepSelection ? "on" : "off")}; smooth wheel zoom: {(smoothZoom ? "on" : "off")}; movable Comms window: {(commsWindow ? "on" : "off")}; Comms text x{commsText:0.##} ({source}).");
    }

    /// <summary>The game's brief on-screen message (theme name, toggles).</summary>
    public static void ShowBrief(string text)
    {
        try
        {
            if ((Galaxy.Game as DWGame)?.Renderer is ScaledRenderer renderer)
            {
                renderer.SetBriefMessage(text, 2.5f);
            }
        }
        catch (Exception e)
        {
            Log.Warn("Could not show a message on screen: " + e.Message);
        }
    }

    /// <summary>Ctrl+Alt+S: mute when unfocused on/off for the session.</summary>
    private static void MuteHotkey(Stride.Input.InputManager input)
    {
        bool ctrl = input.IsKeyDown(Stride.Input.Keys.LeftCtrl) || input.IsKeyDown(Stride.Input.Keys.RightCtrl);
        bool alt = input.IsKeyDown(Stride.Input.Keys.LeftAlt) || input.IsKeyDown(Stride.Input.Keys.RightAlt);
        if (ctrl && alt && input.IsKeyPressed(Stride.Input.Keys.S))
        {
            ShowBrief($"Mute when unfocused: {(MuteOnBlur.Toggle() ? "on" : "off")}");
        }
        if (ctrl && alt && input.IsKeyPressed(Stride.Input.Keys.W))
        {
            ShowBrief($"Smooth wheel zoom: {(SmoothZoom.Toggle() ? "on" : "off")}");
        }
        if (ctrl && alt && input.IsKeyPressed(Stride.Input.Keys.H))
        {
            ShowBrief($"Text shadow: {(TextShadow.Toggle() ? "off" : "on")}");
        }
    }

    private static void SetColorSchemePostfix(int schemeSelection)
    {
        try
        {
            Diagnostics.OnScheme(schemeSelection);
            Themes.SetColorSchemePostfix(schemeSelection);
            Diagnostics.AfterTheme();
        }
        catch (Exception e)
        {
            Log.Error("SetColorScheme postfix: " + e);
        }
    }

    private static void UpdatePostfix(DWGame __instance)
    {
        try
        {
            var input = __instance.Input;
            if (input != null && input.HasKeyboard)
            {
                Themes.Hotkeys(input);
                MuteHotkey(input);
            }
            if (input != null && input.HasMouse)
            {
                SelectionHistory.MouseButtons(__instance, input);
            }
            SmoothZoom.Tick();
            CommsWindow.Tick(__instance, input);
            OverlayPanelSize.Tick();
            Diagnostics.CheckFlags();
        }
        catch (Exception e)
        {
            Log.Error("Update postfix: " + e);
        }
    }

    private static void Install(string feature, Action<Harmony> patch)
    {
        try
        {
            patch(new Harmony("dw2uithemes." + feature.Replace(' ', '-').ToLowerInvariant()));
            Log.Info("Installed: " + feature);
        }
        catch (Exception e)
        {
            Log.Error($"{feature} failed to install: {e}");
        }
    }
}
