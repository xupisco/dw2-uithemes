using System.Reflection;
using System.Reflection.Emit;
using System.Text.Json;
using DistantWorlds.Types;
using DistantWorlds.UI;
using DistantWorlds2;
using HarmonyLib;
using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Input;

namespace DW2UIThemes;

/// <summary>
/// Moves and resizes the chat window of Refreshed Comms (DW2R-Comms, Workshop 3860066890), read from its 0.6.2 DLL
/// (2026-12-21). Its window has no position of its own: CommsPanel.Anchor (private) measures the game's
/// ActionButtons row and the SelectionPanel above it, and CommsPanel.Build (private) puts the comms button above
/// that and the window (CommsHud, drawn by hand from one rectangle) growing up from the button's row, as wide as the
/// anchor and CommsPanel.Height (public, x the UI scale) tall, capped at MaxHeightShare of the room above. Tick
/// rebuilds both whenever the anchor changes. It hides both while a list of the empire menu at the top left is open
/// (EmpireListExpanded, private), because by default the window sits under it.
///
/// Here: a postfix on Anchor shifts it by the player's offset and gives it the player's width; the height goes in
/// CommsPanel.Height. Dragging the comms button moves both (the button's own click, open/close, is undone after a
/// drag); dragging the window's top or right edge, or the top right corner, resizes it; a right click on the button
/// puts it back. Once moved or resized, an open list only hides the window if they overlap.
///
/// The window and its button go behind the game's other windows too: Comms puts them at layers 28990 and 29000, over
/// nearly everything (a dialog opened on top showed the chat through it, 2026-12-21).
///
/// The text size (option CommsTextSize, works on its own): CommsHud reads UserInterfaceHelper.FontSmall and
/// FontSmallBold in Draw and DoScrollWheel, and measures its rows and wrapping from them; those reads go through
/// SmallFont / SmallBoldFont, which give the game's font of the chosen size. The game's own fields are never
/// changed: other threads measure text with them.
///
/// The borders (with a theme on): CommsHud draws the window's frame, the line over its tabs and the outline of its
/// tips in a fixed #46505C (FrameEdge); each read of it goes through FrameColor / TipColor, which give the theme's
/// border colors, read live, so they follow a theme switch. With the theme Off they give Comms' own back.
///
/// Nothing is patched unless one of the two options or a theme is on and DW2R-Comms is loaded. All of Comms is reached by name: if a
/// version renames something, this logs it once and leaves Comms as it is.
/// </summary>
internal static class CommsWindow
{
    /// <summary>From the settings ("MovableCommsWindow").</summary>
    public static bool Enabled;

    /// <summary>From the settings ("CommsTextSize"): how many times the game's small text; 1 is as Comms draws it.</summary>
    public static float TextScale { get; private set; } = 1f;

    /// <summary>Game, Medium, Large or Extra large; null when it is none of them.</summary>
    public static float? ParseTextSize(string name) => (name ?? "Game").Trim().ToLowerInvariant() switch
    {
        "" or "game" => 1f,
        "medium" => 1.15f,
        "large" => 1.3f,
        "extra large" => 1.5f,
        _ => null,
    };

    public static void SetTextScale(float scale)
    {
        TextScale = scale;
        textRegular.Source = textBold.Source = null;
    }

    private const string AssemblyName = "DW2R-Comms";
    private const int DragPixels = 5;
    private const float Edge = 5f; // grip strips inside the window's top and right edges, at UI scale 1
    private const float MinWidth = 360f, MinHeight = 120f; // at UI scale 1

    private static Assembly comms;
    private static bool patched, failed;

    // Comms members, by name.
    private static Type panelType, hudType;
    private static FieldInfo fHeight, fMaxShare, fBuiltAnchor, fOpen, fToggle, fHud, fK, fGap, fLayout, fFrame;
    private static MethodInfo mPlace;
    private static float defaultHeight = 300f, defaultMaxShare = 0.5f;

    // Saved state, in screen pixels.
    private sealed class State
    {
        public float X { get; set; }
        public float Y { get; set; }
        public float Width { get; set; }
        public float Height { get; set; }
    }

    private static State saved = new();
    private static bool Customized => saved.X != 0f || saved.Y != 0f || saved.Width > 0f || saved.Height > 0f;

    // Last anchor as Comms measured it, and as we gave it back.
    private static RectangleF original, given;

    // Dragging.
    private enum Drag { None, Pending, Move, Resize }
    private static Drag drag;
    private static Vector2 downAt;
    private static State atDown;
    private static bool openAtDown;
    private static int resizeEdges; // 1 top, 2 right
    private static int restoreFrames;
    private static State live;

    private static string StatePath => Path.Combine(Core.OutDir, "comms-window.json");

    public static void Install(Harmony h)
    {
        AppDomain.CurrentDomain.AssemblyLoad += (_, e) =>
        {
            if (comms == null && e.LoadedAssembly.GetName().Name == AssemblyName)
            {
                comms = e.LoadedAssembly;
            }
        };
        comms ??= AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == AssemblyName);
        Load();
    }

    /// <summary>Every frame, from DWGame.Update: patches Comms once it is there, then the mouse.</summary>
    public static void Tick(DWGame game, InputManager input)
    {
        if ((!Enabled && TextScale == 1f && !Themes.IsActive) || failed || comms == null)
        {
            return;
        }
        if (!patched)
        {
            Patch();
            if (!patched)
            {
                return;
            }
        }
        if (!Enabled)
        {
            return;
        }
        try
        {
            SetLayers();
            Mouse(game, input);
        }
        catch (Exception e)
        {
            failed = true;
            Log.Error("Comms window: mouse handling failed, turned off for the session: " + e);
        }
    }

    private static void Patch()
    {
        try
        {
            panelType = comms.GetType("DW2R_Comms.UI.CommsPanel", true);
            hudType = comms.GetType("DW2R_Comms.UI.CommsHud", true);
            fHeight = Field(panelType, "Height");
            fMaxShare = Field(panelType, "MaxHeightShare");
            fBuiltAnchor = Field(panelType, "builtAnchor");
            fOpen = Field(panelType, "open");
            fToggle = Field(panelType, "toggle");
            fHud = Field(panelType, "hud");
            fK = Field(panelType, "k");
            fGap = Field(panelType, "gap");
            fLayout = Field(hudType, "layout");
            fFrame = Field(hudType, "frame");
            var anchor = Method(panelType, "Anchor");
            var listOpen = Method(panelType, "EmpireListExpanded");
            var down = Method(hudType, "DoMouseDown");
            var up = Method(hudType, "DoMouseUp");
            mPlace = Method(hudType, "Place");
            var draw = AccessTools.Method(hudType, "Draw", new[] { typeof(SpriteBatch), typeof(Point) })
                ?? throw new MissingMethodException(hudType.Name, "Draw");

            defaultHeight = (float)fHeight.GetValue(null);
            defaultMaxShare = (float)fMaxShare.GetValue(null);

            var h = new Harmony("dw2uithemes.comms-window");
            h.Patch(anchor, postfix: new HarmonyMethod(typeof(CommsWindow), nameof(AnchorPostfix)));
            h.Patch(listOpen, postfix: new HarmonyMethod(typeof(CommsWindow), nameof(ListOpenPostfix)));
            h.Patch(down, prefix: new HarmonyMethod(typeof(CommsWindow), nameof(HudDownPrefix)));
            h.Patch(up, prefix: new HarmonyMethod(typeof(CommsWindow), nameof(HudUpPrefix)));
            h.Patch(draw, postfix: new HarmonyMethod(typeof(CommsWindow), nameof(HudDrawPostfix)));
            // The row's hover tip; optional, Comms keeps its own placement if this one fails.
            try
            {
                fHudK = Field(hudType, "K");
                h.Patch(Method(hudType, "DrawTip"), transpiler: new HarmonyMethod(typeof(CommsWindow), nameof(TipTranspiler)));
            }
            catch (Exception e)
            {
                Log.Warn("Comms window: the row tip keeps Comms' placement: " + e.Message);
            }
            // The text size; optional too.
            try
            {
                mForget = Method(hudType, "ForgetLayout");
                var fonts = new HarmonyMethod(typeof(CommsWindow), nameof(FontTranspiler));
                h.Patch(draw, transpiler: fonts);
                h.Patch(Method(hudType, "DoScrollWheel"), transpiler: fonts);
            }
            catch (Exception e)
            {
                Log.Warn("Comms window: the text keeps Comms' size: " + e.Message);
            }
            // The borders; optional too.
            try
            {
                fFrameEdge = Field(hudType, "FrameEdge");
                var edges = new HarmonyMethod(typeof(CommsWindow), nameof(EdgeTranspiler));
                h.Patch(draw, transpiler: edges);
                h.Patch(Method(hudType, "DrawTip"), transpiler: edges);
                h.Patch(Method(hudType, "DrawModeSwitch"), transpiler: edges);
            }
            catch (Exception e)
            {
                Log.Warn("Comms window: the borders keep Comms' color: " + e.Message);
            }
            patched = true;
            ApplyHeight(saved);
            Log.Info($"Comms window: Refreshed Comms {comms.GetName().Version} patched; saved X {saved.X:0} Y {saved.Y:0} W {saved.Width:0} H {saved.Height:0}.");
        }
        catch (Exception e)
        {
            failed = true;
            Log.Warn("Comms window: Refreshed Comms changed, left as it is: " + e.Message);
        }
    }

    private static FieldInfo Field(Type t, string name) =>
        AccessTools.Field(t, name) ?? throw new MissingFieldException(t.Name, name);

    private static MethodInfo Method(Type t, string name) =>
        AccessTools.Method(t, name) ?? throw new MissingMethodException(t.Name, name);

    // ---- placement

    private static State Current => live ?? saved;

    private static void AnchorPostfix(DWGame g, ref RectangleF __result)
    {
        original = __result;
        if (!Enabled)
        {
            given = __result;
            return;
        }
        var s = Current;
        Vector2 screen = Screen(g);
        float k = fK != null ? (float)fK.GetValue(null) : 1f;
        float button = 36f * k + (fGap != null ? (float)fGap.GetValue(null) : 6f);
        float width = s.Width > 0f ? Math.Max(s.Width, MinWidth * k) : __result.Width;
        width = Math.Min(width, screen.X);
        float left = Math.Clamp(__result.Left + s.X, 0f, Math.Max(0f, screen.X - width));
        // Top is where the button's row ends: keep the button on screen, and room for a short window above it.
        float top = Math.Clamp(__result.Top + s.Y, button + MinHeight * k, screen.Y + button - 36f * k);
        __result = new RectangleF(left, top, width, __result.Height);
        given = __result;
        // Only a new UI scale (the game's buttons another size) is left to Comms' own rebuild, which measures it.
        if (!ScaleChanged())
        {
            LivePlace(__result, s, k);
        }
    }

    private static bool ScaleChanged()
    {
        var model = UserInterfaceController.FindControlByName("GameSettingsButton");
        return model != null && model.Size.Y > 0f && fToggle.GetValue(null) is DWControl toggle
            && Math.Abs(model.Size.Y - toggle.Size.Y) > 0.5f;
    }

    /// <summary>
    /// Moves the window and button Comms already has, the way its Build places them, and tells Comms the anchor is
    /// built, so it never rebuilds because of us. A rebuild loses the button's picture: removing the old button seems
    /// to dispose the texture Comms keeps cached for it (2026-12-21, the icon was gone after our first rebuild), and
    /// every frame of a drag it would also start the window's frame fade over.
    /// </summary>
    private static void LivePlace(RectangleF a, State s, float k)
    {
        try
        {
            var hud = fHud.GetValue(null);
            if (hud == null || fToggle.GetValue(null) is not DWControl toggle)
            {
                return;
            }
            float gap = (float)fGap.GetValue(null);
            float bw = toggle.Size.X, bh = toggle.Size.Y;
            var pos = new Vector2(a.Left, a.Top - gap - bh);
            bool custom = s.Height > 0f;
            float height = custom ? Math.Max(s.Height, MinHeight * k) : defaultHeight * k;
            float h = Math.Min((float)Math.Round(height), (float)Math.Round((pos.Y + bh) * (custom ? 1f : defaultMaxShare)));
            var rect = new RectangleF(a.Left, pos.Y + bh - h, a.Width, h);
            var tabRow = new RectangleF(pos.X + bw + gap, pos.Y, rect.Right - (pos.X + bw + gap), bh);
            if (rect != (RectangleF)fLayout.GetValue(hud))
            {
                mPlace.Invoke(hud, new object[] { rect, tabRow, k });
            }
            if (toggle.Position != pos)
            {
                toggle.SetSizeAndPosition(toggle.Size, pos);
            }
            fBuiltAnchor.SetValue(null, a);
        }
        catch (Exception e)
        {
            Log.Warn("Comms window: live placement: " + e.Message);
        }
    }

    private static void ApplyHeight(State s)
    {
        if (fHeight == null)
        {
            return;
        }
        bool custom = Enabled && s.Height > 0f;
        float k = (float)fK.GetValue(null);
        fHeight.SetValue(null, custom ? Math.Max(s.Height, MinHeight * k) / Math.Max(k, 0.01f) : defaultHeight);
        fMaxShare.SetValue(null, custom ? 1f : defaultMaxShare);
    }

    private static bool ListOpenPostfix(bool __result)
    {
        if (!__result || !Enabled || !Customized)
        {
            return __result;
        }
        try
        {
            var list = UserInterfaceController.EmpireSectionList?.ActiveSection?.ActiveSubSection;
            if (list == null)
            {
                return __result;
            }
            var listRect = new RectangleF(list.Position.X, list.Position.Y, list.Size.X, list.Size.Y);
            return listRect.Intersects(WindowRect());
        }
        catch
        {
            return __result;
        }
    }

    /// <summary>The window with its button, where Comms last built them.</summary>
    private static RectangleF WindowRect()
    {
        var hud = fHud.GetValue(null);
        var rect = hud != null ? (RectangleF)fLayout.GetValue(hud) : given;
        if (fToggle.GetValue(null) is DWControl toggle)
        {
            rect = RectangleF.Union(rect, new RectangleF(toggle.Position.X, toggle.Position.Y, toggle.Size.X, toggle.Size.Y));
        }
        return rect;
    }

    // ---- mouse

    private static void Mouse(DWGame game, InputManager input)
    {
        if (input == null || !input.HasMouse)
        {
            return;
        }
        Vector2 screen = Screen(game);
        var mouse = new Vector2(input.MousePosition.X * screen.X, input.MousePosition.Y * screen.Y);
        double now = game.UpdateTime.Total.TotalSeconds;

        if (restoreFrames > 0)
        {
            restoreFrames--;
            fOpen.SetValue(null, openAtDown);
        }

        var toggle = fToggle.GetValue(null) as DWControl;
        CheckButton(game, toggle);
        bool onToggle = toggle != null && toggle.Visible && Inside(toggle, mouse);

        if (drag == Drag.None && onToggle && input.IsMouseButtonPressed(MouseButton.Right) && Customized)
        {
            saved = new State();
            Save();
            ApplyHeight(saved);
            Core.ShowBrief("Comms window: back in place");
            return;
        }

        if (drag == Drag.None && onToggle && input.IsMouseButtonPressed(MouseButton.Left))
        {
            Begin(Drag.Pending, mouse);
        }
        if (drag == Drag.None)
        {
            return;
        }

        if (!input.IsMouseButtonDown(MouseButton.Left))
        {
            End(now);
            return;
        }

        Vector2 d = mouse - downAt;
        if (drag == Drag.Pending)
        {
            if (Math.Abs(d.X) <= DragPixels && Math.Abs(d.Y) <= DragPixels)
            {
                return;
            }
            drag = Drag.Move;
        }

        if (drag == Drag.Move)
        {
            fOpen.SetValue(null, openAtDown);
            live = new State { X = atDown.X + d.X, Y = atDown.Y + d.Y, Width = atDown.Width, Height = atDown.Height };
        }
        else
        {
            float k = (float)fK.GetValue(null);
            live = new State { X = atDown.X, Y = atDown.Y, Width = atDown.Width, Height = atDown.Height };
            if ((resizeEdges & 2) != 0)
            {
                live.Width = Math.Max(MinWidth * k, startRect.Width + d.X);
            }
            if ((resizeEdges & 1) != 0)
            {
                live.Height = Math.Max(MinHeight * k, startRect.Height - d.Y);
            }
        }
    }

    private static RectangleF startRect;

    private static void Begin(Drag kind, Vector2 at)
    {
        drag = kind;
        downAt = at;
        atDown = new State { X = saved.X, Y = saved.Y, Width = saved.Width, Height = saved.Height };
        openAtDown = (bool)fOpen.GetValue(null);
        var hud = fHud.GetValue(null);
        startRect = hud != null ? (RectangleF)fLayout.GetValue(hud) : given;
    }

    private static void End(double now)
    {
        var was = drag;
        drag = Drag.None;
        if (was == Drag.Pending || live == null)
        {
            live = null;
            return; // a plain click on the button: Comms opens or closes as always
        }
        if (was == Drag.Move)
        {
            // Undo the button's own click, whether the game fires it on press or on release.
            fOpen.SetValue(null, openAtDown);
            restoreFrames = 3;
        }
        // Keep what the clamp allowed, so the next drag starts from where the window really is.
        var s = live;
        if (original.Width > 0f && given.Width > 0f)
        {
            s.X = given.Left - original.Left;
            s.Y = given.Top - original.Top;
            if (s.Width > 0f)
            {
                s.Width = given.Width;
            }
        }
        saved = s;
        live = null;
        ApplyHeight(saved);
        Save();
    }

    /// <summary>A press on the window's top or right edge starts a resize instead of reaching Comms.</summary>
    private static bool HudDownPrefix(object __instance, Point clickPoint, bool isLeftClick, ref bool __result)
    {
        if (!Enabled || !isLeftClick || drag != Drag.None)
        {
            return true;
        }
        int edges = EdgesAt(__instance, clickPoint);
        if (edges == 0)
        {
            return true;
        }
        // The drag is followed with Stride's mouse (Tick), so it starts from there too.
        var game = Galaxy.Game as DWGame;
        var screen = Screen(game);
        var input = game?.Input;
        Begin(Drag.Resize, input != null && input.HasMouse
            ? new Vector2(input.MousePosition.X * screen.X, input.MousePosition.Y * screen.Y)
            : new Vector2(clickPoint.X, clickPoint.Y));
        resizeEdges = edges;
        // Sizes in the state start from the window as it is.
        if ((edges & 2) != 0 && atDown.Width <= 0f)
        {
            atDown.Width = startRect.Width;
        }
        if ((edges & 1) != 0 && atDown.Height <= 0f)
        {
            atDown.Height = startRect.Height;
        }
        live = new State { X = atDown.X, Y = atDown.Y, Width = atDown.Width, Height = atDown.Height };
        __result = true;
        return false;
    }

    private static bool HudUpPrefix(ref bool __result)
    {
        if (drag == Drag.Resize || restoreFrames > 0)
        {
            __result = true;
            return false;
        }
        return true;
    }

    /// <summary>The edge strips, only while Comms shows the window's frame (the mouse over it).</summary>
    private static int EdgesAt(object hud, Point p)
    {
        if ((float)fFrame.GetValue(hud) <= 0.5f)
        {
            return 0;
        }
        var r = (RectangleF)fLayout.GetValue(hud);
        float k = (float)fK.GetValue(null);
        float e = Math.Max(3f, Edge * k);
        if (p.X < r.Left || p.X > r.Right || p.Y < r.Top || p.Y > r.Bottom)
        {
            return 0;
        }
        int edges = 0;
        if (p.Y <= r.Top + e)
        {
            edges |= 1;
        }
        if (p.X >= r.Right - e)
        {
            edges |= 2;
        }
        // The corner a little bigger, so it is easy to catch.
        if (p.Y <= r.Top + e * 2.5f && p.X >= r.Right - e * 2.5f)
        {
            edges = 3;
        }
        return edges;
    }

    private static readonly Color Amber = new(226, 160, 90);

    /// <summary>The grips, drawn while the frame shows: faint, and amber under the mouse or while resizing.</summary>
    private static FieldInfo fHudK;

    /// <summary>
    /// CommsHud.DrawTip draws a row's ship tip (name, shields, armor, hull) at x = layout.Right + S(10), off screen
    /// when the window sits at the right edge. Its width is a local computed just before (Math.Max(S(300), ...),
    /// stored right before the "Average of its ships" string). Before the x is stored, it goes through TipLeft with
    /// that width. If the code doesn't match, nothing changes.
    /// </summary>
    private static IEnumerable<CodeInstruction> TipTranspiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var max = AccessTools.Method(typeof(Math), nameof(Math.Max), new[] { typeof(float), typeof(float) });
        var right = AccessTools.PropertyGetter(typeof(RectangleF), nameof(RectangleF.Right));
        int average = code.FindIndex(c => c.opcode == OpCodes.Ldstr && c.operand as string == "Average of its ships");
        int maxAt = average < 0 ? -1 : code.FindLastIndex(average, c => c.Calls(max));
        if (maxAt < 0 || !code[maxAt + 1].IsStloc())
        {
            Log.Warn("Comms window: row tip width not found; the tip keeps Comms' placement.");
            return code;
        }
        var width = LoadOf(code[maxAt + 1]);
        int rightAt = -1;
        for (int i = maxAt + 1; i < code.Count; i++)
        {
            if (code[i].Calls(right) && code[i - 1].opcode == OpCodes.Ldflda && (code[i - 1].operand as FieldInfo)?.Name == "layout")
            {
                rightAt = i;
                break;
            }
        }
        int store = rightAt < 0 ? -1 : code.FindIndex(rightAt, c => c.IsStloc());
        if (store < 0)
        {
            Log.Warn("Comms window: row tip position not found; the tip keeps Comms' placement.");
            return code;
        }
        code.InsertRange(store, new[]
        {
            width,
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(CommsWindow), nameof(TipLeft))),
        });
        Log.Info("Comms window: row tip follows the window's side.");
        return code;
    }

    /// <summary>The load for the local a stloc stores to.</summary>
    private static CodeInstruction LoadOf(CodeInstruction st)
    {
        var op = st.opcode;
        if (op == OpCodes.Stloc_0) return new CodeInstruction(OpCodes.Ldloc_0);
        if (op == OpCodes.Stloc_1) return new CodeInstruction(OpCodes.Ldloc_1);
        if (op == OpCodes.Stloc_2) return new CodeInstruction(OpCodes.Ldloc_2);
        if (op == OpCodes.Stloc_3) return new CodeInstruction(OpCodes.Ldloc_3);
        return new CodeInstruction(op == OpCodes.Stloc_S ? OpCodes.Ldloc_S : OpCodes.Ldloc, st.operand);
    }

    /// <summary>The tip's x: to the right of the window as Comms puts it, or to its left if it would leave the screen.</summary>
    private static float TipLeft(float x, float width, object hud)
    {
        try
        {
            if (!Enabled)
            {
                return x;
            }
            float screen = Screen(Galaxy.Game as DWGame).X;
            if (x + width <= screen)
            {
                return x;
            }
            var r = (RectangleF)fLayout.GetValue(hud);
            float gap = 10f * (float)fHudK.GetValue(hud);
            float left = r.Left - gap - width;
            return left >= 0f ? left : Math.Max(0f, screen - width);
        }
        catch
        {
            return x;
        }
    }

    private static void HudDrawPostfix(object __instance, SpriteBatch sb, Point mouse)
    {
        if (!Enabled)
        {
            return;
        }
        try
        {
            float frame = (float)fFrame.GetValue(__instance);
            if (frame <= 0f)
            {
                return;
            }
            var r = (RectangleF)fLayout.GetValue(__instance);
            float k = (float)fK.GetValue(null);
            float t = Math.Max(1f, (float)Math.Round(2f * k));
            float len = Math.Max(8f, 14f * k);
            int hot = drag == Drag.Resize ? resizeEdges : EdgesAt(__instance, mouse);
            var faint = new Color(110, 122, 136) * frame;
            var lit = Amber * frame;

            // Corner mark; with a theme, whose borders may not show at all, only under the mouse.
            var c1 = new RectangleF(r.Right - len, r.Top, len, t);
            var c2 = new RectangleF(r.Right - t, r.Top, t, len);
            Color corner = hot == 3 ? lit : faint;
            if (hot == 3 || !Themes.IsActive)
            {
                DrawingHelper.FillRectangle(sb, in c1, corner);
                DrawingHelper.FillRectangle(sb, in c2, corner);
            }
            if ((hot & 1) != 0)
            {
                var top = new RectangleF(r.Left, r.Top, r.Width, t);
                DrawingHelper.FillRectangle(sb, in top, lit);
            }
            if ((hot & 2) != 0)
            {
                var right = new RectangleF(r.Right - t, r.Top, t, r.Height);
                DrawingHelper.FillRectangle(sb, in right, lit);
            }
        }
        catch
        {
        }
    }

    // ---- text size

    /// <summary>A game font and the one shown for it, looked up again when the game's changes (UI scale, font).</summary>
    private sealed class SizedFont
    {
        public SpriteFont Source, Shown;
    }

    private static readonly SizedFont textRegular = new(), textBold = new();
    private static MethodInfo mForget;

    private static IEnumerable<CodeInstruction> FontTranspiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
    {
        var regular = AccessTools.Field(typeof(UserInterfaceHelper), nameof(UserInterfaceHelper.FontSmall));
        var bold = AccessTools.Field(typeof(UserInterfaceHelper), nameof(UserInterfaceHelper.FontSmallBold));
        int found = 0;
        foreach (var c in instructions)
        {
            bool isBold = c.LoadsField(bold);
            if (isBold || c.LoadsField(regular))
            {
                c.opcode = OpCodes.Call;
                c.operand = AccessTools.Method(typeof(CommsWindow), isBold ? nameof(SmallBoldFont) : nameof(SmallFont));
                found++;
            }
            yield return c;
        }
        if (found == 0)
        {
            Log.Warn($"Comms window: {original.Name} no longer reads the game's small font; its text keeps Comms' size.");
        }
    }

    private static SpriteFont SmallFont() => Sized(textRegular, UserInterfaceHelper.FontSmall, false);
    private static SpriteFont SmallBoldFont() => Sized(textBold, UserInterfaceHelper.FontSmallBold, true);

    private static SpriteFont Sized(SizedFont cache, SpriteFont font, bool bold)
    {
        if (font == null || TextScale == 1f)
        {
            return font;
        }
        if (ReferenceEquals(cache.Source, font))
        {
            return cache.Shown;
        }
        cache.Source = font;
        cache.Shown = font;
        try
        {
            cache.Shown = DistantWorlds.Types.FontManager.SelectFont(font.Size * TextScale, bold) ?? font;
            // Comms keeps each message's wrapped lines; they were measured with the old font.
            if (fHud?.GetValue(null) is { } hud)
            {
                mForget?.Invoke(hud, null);
            }
            Log.Info($"Comms window: {(bold ? "bold " : "")}text size {font.Size:0.#} -> {cache.Shown.Size:0.#}.");
        }
        catch (Exception e)
        {
            Log.Warn("Comms window: text size: " + e.Message);
        }
        return cache.Shown;
    }

    // ---- the borders

    private static FieldInfo fFrameEdge;

    private static IEnumerable<CodeInstruction> EdgeTranspiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
    {
        string color = original.Name == "Draw" ? nameof(FrameColor) : nameof(TipColor);
        int found = 0;
        foreach (var c in instructions)
        {
            yield return c;
            if (c.LoadsField(fFrameEdge))
            {
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(CommsWindow), color));
                found++;
            }
        }
        if (found == 0)
        {
            Log.Warn($"Comms window: {original.Name} no longer draws its border in FrameEdge; it keeps Comms' color.");
        }
    }

    /// <summary>The window's frame and the line over its tabs: as the game's panels.</summary>
    private static Color FrameColor(Color comms) => Themes.IsActive ? ColorHelper.BorderColor : comms;

    /// <summary>The tips: as the game's info box beside a hovered object.</summary>
    private static Color TipColor(Color comms) => Themes.IsActive ? ColorHelper.HoverInfoBorderColor : comms;

    // ---- behind the other windows

    /// <summary>
    /// Measured with layers.flag (2026-12-21): the game's message dialog is at 20000, the selection panel at 5, the
    /// troop report at 4; what is always on screen (message list, map buttons, empire lists) at 0, and the buttons of
    /// Refreshed Galaxy at 0.1. Between those two groups; the comms button goes just above the window. LayerProbe can
    /// change it for the session.
    /// </summary>
    internal static float Layer = 0.2f;
    private const float ButtonAbove = 0.1f;

    private static void SetLayers()
    {
        if (fHud.GetValue(null) is DWControl hud && hud.Layer != Layer)
        {
            hud.Layer = Layer;
        }
        if (fToggle.GetValue(null) is DWControl toggle && toggle.Layer != Layer + ButtonAbove)
        {
            toggle.Layer = Layer + ButtonAbove;
        }
    }

    // ---- the button's picture

    private static object seenButton;

    /// <summary>
    /// The comms button sometimes shows without its picture. Not this patch: the game registers each Steam mod's
    /// file system twice at start (DwModSupport.CreateVfsSteamModAsync, "A Virtual File Provider with the root path
    /// /steam/<id>/ already exists" in SessionLog.txt and a crash dump per mod), and for some mods, different ones
    /// each session, it then skips their content bundle (2026-12-21: Comms and five Refreshed Ship Textures). Comms'
    /// picture is in its bundle. One line in the log says so when it happens.
    /// </summary>
    private static void CheckButton(DWGame game, DWControl toggle)
    {
        if (toggle is not DWButton b || ReferenceEquals(b, seenButton) || !b.Visible)
        {
            return;
        }
        seenButton = b;
        if (b.Image == null)
        {
            Log.Warn("Comms window: the comms button has no picture: the game did not load Refreshed Comms' bundle this session (see SessionLog.txt, 'already exists'). Not caused by this mod; a restart usually brings it back.");
        }
    }

    // ---- helpers

    private static bool Inside(DWControl c, Vector2 p) =>
        p.X >= c.Position.X && p.X <= c.Position.X + c.Size.X && p.Y >= c.Position.Y && p.Y <= c.Position.Y + c.Size.Y;

    private static Vector2 Screen(DWGame g)
    {
        var bb = g?.GraphicsDevice?.Presenter?.BackBuffer;
        return bb != null ? new Vector2(bb.Width, bb.Height) : new Vector2(1920f, 1080f);
    }

    private static void Load()
    {
        try
        {
            if (File.Exists(StatePath))
            {
                saved = JsonSerializer.Deserialize<State>(File.ReadAllText(StatePath)) ?? new State();
            }
        }
        catch (Exception e)
        {
            Log.Warn("Comms window: saved place could not be read: " + e.Message);
            saved = new State();
        }
    }

    private static void Save()
    {
        try
        {
            File.WriteAllText(StatePath, JsonSerializer.Serialize(saved));
        }
        catch (Exception e)
        {
            Log.Warn("Comms window: place could not be saved: " + e.Message);
        }
    }
}
