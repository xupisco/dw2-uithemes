using System.Diagnostics;
using System.Runtime.InteropServices;
using DistantWorlds.Types;
using DistantWorlds2;
using HarmonyLib;
using Stride.Core.Mathematics;

namespace DW2UIThemes;

/// <summary>
/// Windowed mode: the game never asks Windows for a dark title bar, so it stays white even with the dark
/// Windows theme on. The "WindowTitle" setting picks what the mod asks for:
/// - Off: nothing, Windows decides;
/// - Dark: DWMWA_USE_IMMERSIVE_DARK_MODE, the dark bar of dark-themed apps;
/// - Theme: dark mode plus the current HeaderBackColor as the bar and border color and HeaderForeColor as
///   the title color (DWMWA_CAPTION_COLOR, BORDER_COLOR, TEXT_COLOR); with the UI theme Off it is Dark.
///   Windows 10 doesn't have those colors, so there it stays Dark.
/// Applied again when the window handle changes (switching between fullscreen and windowed may create a new
/// one) and, in Theme mode, when the colors change (theme switch).
///
/// Came from Window Fit, the author's personal mod, merged into UI Themes in 0.6.0.
/// </summary>
internal static class WindowTitle
{
    public enum Mode { Off, Dark, Theme }

    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;
    private const uint SwpFlags = 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020; // NOSIZE NOMOVE NOZORDER NOACTIVATE FRAMECHANGED

    /// <summary>From the settings; read every frame, so the last loader's options win.</summary>
    public static Mode Current = Mode.Theme;

    private static (IntPtr hwnd, Mode mode, Color caption, Color text) applied;
    private static bool colorsUnsupported;
    private static bool failed;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    public static Mode Parse(string value) =>
        Enum.TryParse(value, ignoreCase: true, out Mode m) ? m : Mode.Theme;

    public static void Install(Harmony h) =>
        h.Patch(AccessTools.Method(typeof(DWGame), "Update"),
            postfix: new HarmonyMethod(typeof(WindowTitle), nameof(UpdatePostfix)));

    private static void UpdatePostfix(DWGame __instance)
    {
        if (failed)
        {
            return;
        }
        try
        {
            IntPtr hwnd = WindowHandle(__instance);
            if (hwnd == IntPtr.Zero)
            {
                return;
            }
            var mode = Current;
            if (mode == Mode.Theme && !Themes.IsActive)
            {
                mode = Mode.Dark; // UI theme Off: the game's own header colors (#080808, orange text) don't suit a title bar.
            }
            bool colored = mode == Mode.Theme && !colorsUnsupported;
            Color caption = colored ? ColorHelper.HeaderBackColor : default;
            Color text = colored ? ColorHelper.HeaderForeColor : default;
            if (applied == (hwnd, mode, caption, text))
            {
                return;
            }
            bool sameWindow = applied.hwnd == hwnd;
            var before = applied.mode;
            applied = (hwnd, mode, caption, text);
            if (mode == Mode.Off && (!sameWindow || before == Mode.Off))
            {
                return; // Never touched this window: leave it to Windows.
            }
            Apply(hwnd, mode, caption, text);
        }
        catch (Exception e)
        {
            failed = true;
            Log.Error("Window title bar failed: " + e);
        }
    }

    private static void Apply(IntPtr hwnd, Mode mode, Color caption, Color text)
    {
        int dark = mode == Mode.Off ? 0 : 1;
        int hr = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));
        string what = mode == Mode.Off ? "light" : "dark";
        if (!colorsUnsupported)
        {
            // DWMWA_COLOR_DEFAULT puts back the system colors when leaving Theme mode.
            const int colorDefault = unchecked((int)0xFFFFFFFF);
            int c = mode == Mode.Theme ? ColorRef(caption) : colorDefault;
            int t = mode == Mode.Theme ? ColorRef(text) : colorDefault;
            int hrCaption = DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref c, sizeof(int));
            DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref c, sizeof(int));
            DwmSetWindowAttribute(hwnd, DwmwaTextColor, ref t, sizeof(int));
            if (hrCaption < 0)
            {
                colorsUnsupported = true; // Windows 10: no custom title colors; dark is what we get.
                Log.Info($"Title bar colors not supported by this Windows (hr 0x{hrCaption:X8}); using the dark bar.");
            }
            else if (mode == Mode.Theme)
            {
                what = $"#{caption.R:X2}{caption.G:X2}{caption.B:X2}, text #{text.R:X2}{text.G:X2}{text.B:X2}";
            }
        }
        // Redraws the frame now; without it the bar only changes on the next activation.
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SwpFlags);
        Log.Info($"Title bar {mode}: {what} on window 0x{hwnd.ToInt64():X} (hr 0x{hr:X8}).");
    }

    /// <summary>COLORREF is 0x00BBGGRR; alpha has no meaning there.</summary>
    private static int ColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);

    private static IntPtr WindowHandle(DWGame game)
    {
        object native = game.Window?.NativeWindow;
        if (native != null && AccessTools.Property(native.GetType(), "Handle")?.GetValue(native) is IntPtr handle
            && handle != IntPtr.Zero)
        {
            return handle;
        }
        return Process.GetCurrentProcess().MainWindowHandle;
    }
}
