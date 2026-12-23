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
/// With Comms' position set to Right (0.6.3) it measures RightAnchor instead: the game's button rows at the lower
/// right, the comms button above their right end and the window growing left and up from it. Every frame ShareColumn
/// then sizes the window to leave room for the game's message banners above it, and caps those at the window's top.
/// So there the right edge is what the offset moves, the left edge is the grip, the place is saved apart, and
/// ShareColumn only runs while the window is in the banners' column at its own height (SharePrefix).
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
    private static FieldInfo fOnRight, fWidth, fMaxBottom, fScale; // position Right, Comms 0.6.3 and later
    private static MethodInfo mMeasure, mListOpen;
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

    // One place for each of Comms' positions: an offset from one means nothing from the other.
    private static State savedLeft = new(), savedRight = new();
    private static State saved
    {
        get => OnRight ? savedRight : savedLeft;
        set
        {
            if (OnRight)
            {
                savedRight = value;
            }
            else
            {
                savedLeft = value;
            }
        }
    }

    private static bool OnRight => fOnRight != null && (bool)fOnRight.GetValue(null);
    private static bool Customized => saved.X != 0f || saved.Y != 0f || saved.Width > 0f || saved.Height > 0f;

    // Last anchor as Comms measured it, and as we gave it back.
    private static RectangleF original, given;
    private static float givenWidth; // the window's, which at the right is not the anchor's

    // Dragging.
    private enum Drag { None, Pending, Move, Resize }
    private static Drag drag;
    private static Vector2 downAt;
    private static State atDown;
    private static bool openAtDown;
    private static int resizeEdges; // 1 top, 2 the side away from the button
    private static int restoreFrames;
    private static State live;

    private static string LeftPath => Path.Combine(Core.OutDir, "comms-window.json");
    private static string RightPath => Path.Combine(Core.OutDir, "comms-window-right.json");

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
            // Comms' position Right; not there before 0.6.3.
            var onRight = AccessTools.Field(panelType, "OnRight");
            if (onRight != null)
            {
                fWidth = Field(panelType, "Width");
                var column = comms.GetTypes().First(t => t.Name == "MessageColumn");
                fMaxBottom = Field(column, "MaxBottom");
                fScale = Field(column, "Scale");
                mMeasure = Method(column, "Measure");
                mListOpen = listOpen;
                h.Patch(Method(panelType, "RightAnchor"), postfix: new HarmonyMethod(typeof(CommsWindow), nameof(RightAnchorPostfix)));
                h.Patch(Method(panelType, "ShareColumn"), prefix: new HarmonyMethod(typeof(CommsWindow), nameof(SharePrefix)));
                h.Patch(Method(panelType, "Tick"), postfix: new HarmonyMethod(typeof(CommsWindow), nameof(PanelTickPostfix)));
                fOnRight = onRight;
            }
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
            Log.Info($"Comms window: Refreshed Comms {comms.GetName().Version} patched, position {(OnRight ? "Right" : "Left")}; saved X {saved.X:0} Y {saved.Y:0} W {saved.Width:0} H {saved.Height:0}.");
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
        givenWidth = width;
        // Only a new UI scale (the game's buttons another size) is left to Comms' own rebuild, which measures it.
        if (!ScaleChanged())
        {
            LivePlace(__result, s, k);
        }
    }

    private static void RightAnchorPostfix(DWGame g, ref RectangleF __result)
    {
        original = given = __result;
        if (!Enabled)
        {
            return;
        }
        var s = Current;
        Vector2 screen = Screen(g);
        float k = (float)fK.GetValue(null);
        float button = 36f * k + (float)fGap.GetValue(null);
        float width = s.Width > 0f ? Math.Max(s.Width, MinWidth * k)
            : Math.Min((float)Math.Round((float)fWidth.GetValue(null) * k), __result.Right - 20f);
        width = Math.Min(width, screen.X);
        float right = Math.Clamp(__result.Right + s.X, width, Math.Max(width, screen.X));
        float top = Math.Clamp(__result.Top + s.Y, button + MinHeight * k, screen.Y + button - 36f * k);
        __result = new RectangleF(right - __result.Width, top, __result.Width, __result.Height);
        given = __result;
        givenWidth = width;
        if (!ScaleChanged())
        {
            LivePlaceRight(right, width, s, k);
        }
    }

    /// <summary>LivePlace for the position Right, as Build places it there.</summary>
    private static void LivePlaceRight(float right, float width, State s, float k)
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
            var pos = new Vector2(right - bw, given.Top - gap - bh);
            float bottom = pos.Y + bh;
            var now = (RectangleF)fLayout.GetValue(hud);
            float h;
            if (s.Height > 0f)
            {
                h = Math.Min((float)Math.Round(Math.Max(s.Height, MinHeight * k)), (float)Math.Round(bottom));
            }
            else if (InColumn(right - width, right, bottom, k))
            {
                h = now.Height; // Comms' ShareColumn sets it
            }
            else
            {
                h = Math.Min((float)Math.Round(defaultHeight * k), (float)Math.Round(bottom * defaultMaxShare));
            }
            var rect = new RectangleF(right - width, bottom - h, width, h);
            if (rect != now)
            {
                mPlace.Invoke(hud, new object[] { rect, new RectangleF(rect.Left, pos.Y, pos.X - gap - rect.Left, bh), k });
            }
            if (toggle.Position != pos)
            {
                toggle.SetSizeAndPosition(toggle.Size, pos);
            }
            fBuiltAnchor.SetValue(null, given);
        }
        catch (Exception e)
        {
            Log.Warn("Comms window: live placement: " + e.Message);
        }
    }

    /// <summary>Whether a window there is under the game's message banners, with room for both.</summary>
    private static bool InColumn(float left, float right, float bottom, float k)
    {
        var list = UserInterfaceController.FindControlByName("MessageListView");
        if (list == null)
        {
            return true; // as Comms, which always takes it for granted
        }
        return left < list.Position.X + list.Size.X && right > list.Position.X
            && bottom - list.Position.Y > (MinHeight + BannerRow) * k;
    }

    private const float BannerRow = 62f; // a message banner at UI scale 1, as Comms counts it

    /// <summary>
    /// Comms' ShareColumn, only while its own height holds and the window is in the banners' column. Otherwise the
    /// window keeps the player's size, and the banners stop above it only if it is under them.
    /// </summary>
    private static bool SharePrefix()
    {
        if (!Enabled || (live == null && !Customized))
        {
            return true;
        }
        try
        {
            float k = (float)fK.GetValue(null);
            var button = (DWControl)fToggle.GetValue(null);
            var window = (RectangleF)fLayout.GetValue(fHud.GetValue(null));
            bool inColumn = InColumn(window.Left, window.Right, window.Bottom, k);
            if (Current.Height <= 0f && inColumn)
            {
                return true;
            }
            bool open = (bool)fOpen.GetValue(null);
            float top = open ? window.Top : button.Position.Y;
            var list = UserInterfaceController.FindControlByName("MessageListView");
            bool under = open ? inColumn : InColumn(button.Position.X, button.Position.X + button.Size.X, window.Bottom, k);
            under = under && list != null && top - list.Position.Y >= BannerRow * k;
            fMaxBottom.SetValue(null, under ? top - (float)fGap.GetValue(null) : float.MaxValue);
            fScale.SetValue(null, k);
            mMeasure.Invoke(null, null);
            return false;
        }
        catch (Exception e)
        {
            Log.Warn("Comms window: message column: " + e.Message);
            return true;
        }
    }

    /// <summary>At the right Comms never hides for the lists of the empire menu; moved over one, it does here too.</summary>
    private static void PanelTickPostfix()
    {
        if (!Enabled || !OnRight || !Customized || fToggle.GetValue(null) is not DWControl { Visible: true } toggle)
        {
            return;
        }
        if ((bool)mListOpen.Invoke(null, null)) // with ListOpenPostfix: open, and under the window
        {
            toggle.Visible = false;
            if (fHud.GetValue(null) is DWControl hud)
            {
                hud.Visible = false;
            }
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
                live.Width = OnRight
                    ? Math.Clamp(startRect.Width - d.X, MinWidth * k, Math.Max(MinWidth * k, startRect.Right))
                    : Math.Max(MinWidth * k, startRect.Width + d.X);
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
                s.Width = givenWidth;
            }
        }
        saved = s;
        live = null;
        ApplyHeight(saved);
        Save();
    }

    /// <summary>A press on the window's top or side edge starts a resize instead of reaching Comms.</summary>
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
        float side = OnRight ? p.X - r.Left : r.Right - p.X;
        if (side <= e)
        {
            edges |= 2;
        }
        // The corner a little bigger, so it is easy to catch.
        if (p.Y <= r.Top + e * 2.5f && side <= e * 2.5f)
        {
            edges = 3;
        }
        return edges;
    }

    private static readonly Color Amber = new(226, 160, 90);

    /// <summary>The grips, drawn while the frame shows: faint, and amber under the mouse or while resizing.</summary>
    private static FieldInfo fHudK;

    /// <summary>
    /// CommsHud.DrawTip draws a row's ship tip (name, shields, armor, hull) at x = layout.Right + S(10), or to the left
    /// of the window with its position set to Right (0.6.3): off screen when the window was moved to the other edge. Its width is a local computed just before (Math.Max(S(300), ...),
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
            width.MoveLabelsFrom(code[store]), // Comms 0.6.3 picks a side, and one of its ways jumps to the store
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

    /// <summary>The tip's x: to the right of the window as Comms puts it, or on its other side if it would leave the screen.</summary>
    private static float TipLeft(float x, float width, object hud)
    {
        try
        {
            if (!Enabled)
            {
                return x;
            }
            float screen = Screen(Galaxy.Game as DWGame).X;
            var r = (RectangleF)fLayout.GetValue(hud);
            return TipSide(x, width, r.Left, r.Right, 10f * (float)fHudK.GetValue(hud), screen);
        }
        catch
        {
            return x;
        }
    }

    internal static float TipSide(float x, float width, float left, float right, float gap, float screen)
    {
        if (x >= 0f && x + width <= screen)
        {
            return x;
        }
        float other = x < left ? right + gap : left - gap - width;
        return other >= 0f && other + width <= screen ? other : Math.Clamp(x, 0f, Math.Max(0f, screen - width));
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
            bool left = OnRight;
            var c1 = new RectangleF(left ? r.Left : r.Right - len, r.Top, len, t);
            var c2 = new RectangleF(left ? r.Left : r.Right - t, r.Top, t, len);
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
                var side = new RectangleF(left ? r.Left : r.Right - t, r.Top, t, r.Height);
                DrawingHelper.FillRectangle(sb, in side, lit);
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
        savedLeft = Read(LeftPath);
        savedRight = Read(RightPath);
    }

    private static State Read(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                return JsonSerializer.Deserialize<State>(File.ReadAllText(path)) ?? new State();
            }
        }
        catch (Exception e)
        {
            Log.Warn("Comms window: saved place could not be read: " + e.Message);
        }
        return new State();
    }

    private static void Save()
    {
        try
        {
            File.WriteAllText(OnRight ? RightPath : LeftPath, JsonSerializer.Serialize(saved));
        }
        catch (Exception e)
        {
            Log.Warn("Comms window: place could not be saved: " + e.Message);
        }
    }
}
