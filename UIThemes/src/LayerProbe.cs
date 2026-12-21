using System.Globalization;
using DistantWorlds.Types;
using DistantWorlds.UI;
using DistantWorlds2;

namespace DW2UIThemes;

/// <summary>
/// Developer tool: layers.flag in the log folder writes, once, the Layer of every visible top-level control (the
/// game's custom controls and the DWControl fields of the interface controller and the map renderer), highest first.
/// A number inside the file is first tried as the Comms window's layer (CommsWindow.Layer) for the session.
/// </summary>
internal static class LayerProbe
{
    public static void Check()
    {
        string path = Path.Combine(Core.OutDir, "layers.flag");
        if (!File.Exists(path))
        {
            return;
        }
        try
        {
            string text = File.ReadAllText(path).Trim();
            File.Delete(path);
            if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float layer))
            {
                CommsWindow.Layer = layer;
                Log.Info($"Layer probe: Comms window at layer {layer}.");
            }
            var roots = new List<(string Where, DWControl Control)>();
            foreach (var (name, control) in UserInterfaceController.CustomControls.ToArray())
            {
                roots.Add(($"CustomControls[{name}]", control));
            }
            OpacityProbe.AddFields(roots, typeof(UserInterfaceController), null);
            if ((Galaxy.Game as DWGame)?.Renderer is ScaledRenderer renderer)
            {
                OpacityProbe.AddFields(roots, renderer.GetType(), renderer);
            }
            var seen = new HashSet<DWControl>(ReferenceEqualityComparer.Instance);
            foreach (var (where, c) in roots.Where(r => r.Control != null && r.Control.Visible && seen.Add(r.Control)).OrderByDescending(r => r.Control.GetAbsoluteLayer()))
            {
                Log.Info($"  layer {c.GetAbsoluteLayer():0.##} (own {c.Layer:0.##}, post scene {c.PostScene}) {c.GetType().Name} \"{c.Name}\" at {where}, opacity {c.Opacity:0.##}, {c.Position.X:0},{c.Position.Y:0} {c.Size.X:0}x{c.Size.Y:0}, parent {c.Parent?.Name ?? "none"}");
            }
            Log.Info("Layer probe: done.");
        }
        catch (Exception e)
        {
            Log.Warn("Layer probe: " + e);
        }
    }
}
