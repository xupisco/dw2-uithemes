using DistantWorlds.Types;
using DistantWorlds2;
using Stride.Input;

namespace DW2UIThemes;

/// <summary>
/// Mouse buttons 4 and 5 (back and forward on most mice) work the selected object window's &lt; and &gt;
/// buttons: they call the same ScaledRenderer.SelectionBack_Click / SelectionForward_Click, only when that
/// direction is enabled (there is history to go to). Same arguments as the game's own click: the
/// SelectionPanel as sender and an empty DWEventArgs (seen with clicks.flag).
/// </summary>
internal static class SelectionHistory
{
    public static void MouseButtons(DWGame game, InputManager input)
    {
        bool back = input.IsMouseButtonPressed(MouseButton.Extended1);
        bool forward = input.IsMouseButtonPressed(MouseButton.Extended2);
        if (!back && !forward)
        {
            return;
        }
        if (game.Renderer is not ScaledRenderer renderer || DWRendererBase.SelectionPanel is not { } panel)
        {
            return;
        }
        if (back && panel.SelectionBackEnabled)
        {
            renderer.SelectionBack_Click(panel, new DWEventArgs(null));
        }
        else if (forward && panel.SelectionForwardEnabled)
        {
            renderer.SelectionForward_Click(panel, new DWEventArgs(null));
        }
    }
}
