using System.Collections;
using System.Reflection;
using DistantWorlds.Types;
using HarmonyLib;
using Stride.Graphics;
using Stride.Graphics.Font;

namespace DW2UIThemes;

/// <summary>
/// The interface font from a TTF file (option Font: a font shipped in the mod's fonts folder, or a custom file). The game draws all its text with one family of
/// pre-built bitmap fonts (DistantWorlds.Types.FontManager keeps a list of regular and one of bold sizes; the
/// UserInterfaceHelper.Font* fields and each DWControl's FontNormal/Bold, FontLarge/Bold hold copies). We put a
/// Stride dynamic font of the same size in place of each, rasterized from the chosen file.
///
/// Stride's dynamic fonts read "fonts/&lt;name&gt;[ Bold].ttf" from the game's content database, not from disk; a
/// prefix on its private Stride.Graphics.Font.FontManager.LoadFontInMemory hands it the file's bytes for our names.
///
/// Options: Font ("Game", a bundled font, or "Custom file"); with Custom file, FontRegular and FontBold, a .ttf path
/// or a file name in the Windows Fonts folder (bold falls back to regular). Applied when the game builds its fonts,
/// so a change needs a restart. Also logs the game's fonts (size, type) once.
/// </summary>
internal static class FontSwap
{
    private const string Prefix = "UIThemes-";
    private const string RegularName = Prefix + "Regular";
    private const string BoldName = Prefix + "Bold";

    private static readonly Dictionary<string, string> files = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<SpriteFont, SpriteFont> swapped = new(ReferenceEqualityComparer.Instance);
    private static FieldInfo facesField, libraryField;
    private static MethodInfo newMemoryFace;
    private static bool probed;

    public static string Regular { get; private set; }
    public static string Bold { get; private set; }
    public static bool Enabled => Regular != null;

    public static void Install(Harmony h)
    {
        var strideManager = AccessTools.TypeByName("Stride.Graphics.Font.FontManager")
            ?? throw new TypeLoadException("Stride.Graphics.Font.FontManager");
        facesField = AccessTools.Field(strideManager, "cachedFontFaces");
        libraryField = AccessTools.Field(strideManager, "freetypeLibrary");
        h.Patch(AccessTools.Method(strideManager, "LoadFontInMemory"),
            prefix: new HarmonyMethod(typeof(FontSwap), nameof(LoadPrefix)));
        h.Patch(AccessTools.Method(typeof(DistantWorlds.Types.FontManager), nameof(DistantWorlds.Types.FontManager.Initialize)),
            postfix: new HarmonyMethod(typeof(FontSwap), nameof(InitializePostfix)));
        try
        {
            InstallGlyphLock(h);
        }
        catch (Exception e)
        {
            Log.Error("Font swap: glyphs could not be locked between threads: " + e);
        }
    }

    /// <summary>
    /// One glyph at a time. The game builds some text off the drawing thread (a selection made by dragging sets up
    /// its action buttons and their tooltips on the thread pool, measuring text there), while the drawing thread
    /// draws text. The game's own fonts are read-only bitmaps; a Stride dynamic font is not: each glyph looks up and
    /// fills a per-font dictionary and moves its entry to the front of the shared cache list
    /// (FontCacheManager.cachedCharacters, a LinkedList). Two threads doing it at once corrupt the list and the game
    /// closes ("The LinkedList node does not belong to current LinkedList"). Stride's FontManager already locks its
    /// own queue and FreeType, and calls nothing back here, so one lock around these two methods is enough.
    /// </summary>
    private static readonly object glyphLock = new();

    private static void InstallGlyphLock(Harmony h)
    {
        // By name among the declared methods: AccessTools.Method("PreGenerateGlyphs") throws AmbiguousMatchException
        // (0.8.2's first build), and that took the whole Font install down with it.
        var runtimeFont = AccessTools.TypeByName("Stride.Graphics.Font.RuntimeRasterizedSpriteFont");
        var methods = runtimeFont == null ? new List<MethodInfo>()
            : AccessTools.GetDeclaredMethods(runtimeFont).Where(m => m.Name is "GetGlyph" or "PreGenerateGlyphs" && !m.IsAbstract).ToList();
        if (!methods.Any(m => m.Name == "GetGlyph") || !methods.Any(m => m.Name == "PreGenerateGlyphs"))
        {
            Log.Warn("Font swap: Stride's dynamic font is not as expected; glyphs are not locked between threads.");
            return;
        }
        foreach (var m in methods)
        {
            h.Patch(m, prefix: new HarmonyMethod(typeof(FontSwap), nameof(GlyphEnter)),
                finalizer: new HarmonyMethod(typeof(FontSwap), nameof(GlyphExit)));
        }
        Log.Info($"Font swap: glyphs locked between threads ({string.Join(", ", methods.Select(m => m.Name + "(" + m.GetParameters().Length + ")"))}).");
    }

    private static void GlyphEnter(out bool __state)
    {
        __state = false;
        Monitor.Enter(glyphLock, ref __state);
    }

    private static Exception GlyphExit(Exception __exception, bool __state)
    {
        if (__state)
        {
            Monitor.Exit(glyphLock);
        }
        return __exception;
    }

    /// <summary>The fonts shipped in the mod's fonts folder (SIL Open Font License): option name, folder, file prefix.</summary>
    private static readonly (string Name, string Folder, string Prefix)[] Bundled =
    {
        ("Barlow", "Barlow", "Barlow"),
        ("Fira Sans", "FiraSans", "FiraSans"),
        ("Lato", "Lato", "Lato"),
        ("Rajdhani", "Rajdhani", "Rajdhani"),
        ("Titillium Web", "TitilliumWeb", "TitilliumWeb"),
    };

    /// <summary>
    /// From the options: "Game", one of the bundled fonts, or "Custom file" with the two file options. Takes effect
    /// when the game builds its fonts.
    /// </summary>
    public static void Configure(string font, string customRegular, string customBold)
    {
        string regular = null, bold = null;
        font = string.IsNullOrWhiteSpace(font) ? "Game" : font.Trim();
        if (Bundled.FirstOrDefault(b => b.Name.Equals(font, StringComparison.OrdinalIgnoreCase)) is { Name: not null } b)
        {
            regular = Path.Combine(Core.ModDir, "fonts", b.Folder, $"{b.Prefix}-Regular.ttf");
            bold = Path.Combine(Core.ModDir, "fonts", b.Folder, $"{b.Prefix}-Bold.ttf");
        }
        else if (font.Equals("Custom file", StringComparison.OrdinalIgnoreCase))
        {
            regular = customRegular;
            bold = customBold;
        }
        else if (!font.Equals("Game", StringComparison.OrdinalIgnoreCase))
        {
            Log.Warn($"Font \"{font}\" is not one the mod knows; using the game's fonts.");
        }
        Regular = Resolve(regular);
        Bold = Resolve(bold) ?? Regular;
        files.Clear();
        if (Regular != null)
        {
            files[$"fonts/{RegularName}.ttf"] = Regular;
            files[$"fonts/{BoldName}.ttf"] = Bold;
            Log.Info($"Font {font}: {Regular}, bold {Bold}.");
        }
        else if (!string.IsNullOrWhiteSpace(regular))
        {
            Log.Warn($"Font file \"{regular}\" not found; using the game's fonts.");
        }
        // Options can arrive after the game built its fonts (the game's loader): swap the lists already there.
        if (Enabled && ListsField("_FontsNormal") is { Count: > 0 } normal && ListsField("_FontsBold") is { } boldList)
        {
            Swap(normal, boldList);
        }
    }

    private static string Resolve(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }
        value = Environment.ExpandEnvironmentVariables(value.Trim().Trim('"'));
        if (File.Exists(value))
        {
            return Path.GetFullPath(value);
        }
        foreach (var dir in new[] { Path.Combine(Core.ModDir, "fonts"), Environment.GetFolderPath(Environment.SpecialFolder.Fonts),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts") })
        {
            string path = Path.Combine(dir, value);
            if (File.Exists(path))
            {
                return path;
            }
        }
        return null;
    }

    private static List<SpriteFont> ListsField(string name) =>
        AccessTools.Field(typeof(DistantWorlds.Types.FontManager), name)?.GetValue(null) as List<SpriteFont>;

    private static void InitializePostfix(List<SpriteFont> fontsNormal, List<SpriteFont> fontsBold)
    {
        try
        {
            Probe(fontsNormal, fontsBold);
            if (Enabled)
            {
                Swap(fontsNormal, fontsBold);
            }
        }
        catch (Exception e)
        {
            Log.Error("Font swap: " + e);
        }
    }

    private static void Probe(List<SpriteFont> normal, List<SpriteFont> bold)
    {
        if (probed)
        {
            return;
        }
        probed = true;
        Log.Info("Game fonts, regular: " + Describe(normal));
        Log.Info("Game fonts, bold: " + Describe(bold));
    }

    private static string Describe(List<SpriteFont> fonts) => fonts == null ? "none"
        : string.Join(", ", fonts.Select(f => f == null ? "null" : $"{f.Size:0.#} {f.FontType} (\"Ag\" {f.MeasureString("Ag").X:0.#}x{f.MeasureString("Ag").Y:0.#})"));

    private static void Swap(List<SpriteFont> normal, List<SpriteFont> bold)
    {
        // Galaxy.Game is still null when the game builds its fonts; every loaded SpriteFont knows its FontSystem.
        var factory = (Galaxy.Game as Stride.Engine.Game)?.Font
            ?? normal?.Concat(bold ?? new List<SpriteFont>()).Where(f => f != null)
                .Select(f => AccessTools.Property(typeof(SpriteFont), "FontSystem")?.GetValue(f) as IFontFactory)
                .FirstOrDefault(s => s != null);
        if (factory == null)
        {
            Log.Warn("Font swap: no font system found.");
            return;
        }
        int n = SwapList(factory, normal, RegularName) + SwapList(factory, bold, BoldName);
        n += SwapStatics();
        Log.Info($"Font swap: {n} fonts replaced (sizes {string.Join(", ", normal.Select(f => f?.Size.ToString("0.#") ?? "null"))}).");
    }

    private static int SwapList(IFontFactory factory, List<SpriteFont> fonts, string name)
    {
        int n = 0;
        for (int i = 0; fonts != null && i < fonts.Count; i++)
        {
            var original = fonts[i];
            if (original == null || swapped.ContainsValue(original))
            {
                continue;
            }
            if (!swapped.TryGetValue(original, out var dynamic))
            {
                dynamic = factory.NewDynamic(original.Size, name, FontStyle.Regular, FontAntiAliasMode.Grayscale);
                swapped[original] = dynamic;
            }
            fonts[i] = dynamic;
            n++;
        }
        return n;
    }

    /// <summary>UserInterfaceHelper.Font* and any other static SpriteFont field of the game's UI classes.</summary>
    public static int SwapStatics()
    {
        if (swapped.Count == 0)
        {
            return 0;
        }
        int n = 0;
        foreach (var type in new[] { typeof(UserInterfaceHelper), typeof(DistantWorlds.UI.UserInterfaceController) })
        {
            foreach (var f in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                .Where(f => f.FieldType == typeof(SpriteFont)))
            {
                if (f.GetValue(null) is SpriteFont font && swapped.TryGetValue(font, out var dynamic))
                {
                    f.SetValue(null, dynamic);
                    n++;
                }
            }
        }
        return n;
    }

    /// <summary>A copy made by a control before the swap.</summary>
    public static SpriteFont Map(SpriteFont font) => font != null && swapped.TryGetValue(font, out var d) ? d : font;

    /// <summary>Stride asks for "fonts/UIThemes-Regular.ttf": load the chosen file into its face cache.</summary>
    private static bool LoadPrefix(object __instance, string fontPath)
    {
        if (fontPath == null || !files.TryGetValue(fontPath, out var file))
        {
            return true;
        }
        try
        {
            var faces = (IDictionary)facesField.GetValue(__instance);
            if (faces.Contains(fontPath))
            {
                return false;
            }
            var library = libraryField.GetValue(__instance);
            newMemoryFace ??= library.GetType().GetMethod("NewMemoryFace", new[] { typeof(byte[]), typeof(int) });
            byte[] bytes = File.ReadAllBytes(file);
            lock (library)
            {
                faces[fontPath] = newMemoryFace.Invoke(library, new object[] { bytes, 0 });
            }
            Log.Info($"Font file loaded for {fontPath}: {file} ({bytes.Length / 1024} KB).");
            return false;
        }
        catch (Exception e)
        {
            Log.Error($"Font file {file}: {e}");
            return true;
        }
    }
}
