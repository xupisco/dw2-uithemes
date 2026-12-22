using System.Reflection;
using System.Runtime.CompilerServices;
using DistantWorlds.Types;
using DistantWorlds2;
using HarmonyLib;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;

namespace DW2UIThemes;

/// <summary>
/// A smaller mouse area for ships and bases (both are Ship). The game finds the object under the mouse with
/// GraphicsNodeList.GetItemAtScreenPoint: a ray against the box around each whole 3D model, so the empty space
/// around a long or spiky model counts too. When it answers a ship and the mouse is outside the middle part of that
/// ship's box, we look again by the same rules (smaller objects first, then the nearest), with every ship's box
/// shrunk: that gives what is behind, or nothing.
///
/// Each side of the box keeps at least MinHalfPx on screen, so small or distant ships stay as easy to hit.
/// Refreshed Galaxy and Overlays corrects the same answer (battle debris can't be picked, ships go before debris);
/// we run after it and keep both rules, read from its own switches.
///
/// It runs on a worker thread while the map draws: nothing of the game's is written, and if the list changes under
/// us the game's answer stands.
/// </summary>
internal static class HoverArea
{
    /// <summary>Half of the smallest area, in pixels of a 1080-line screen.</summary>
    private const float MinHalfPx = 14f;

    private static MethodInfo boundsMatch;
    private static FieldInfo unpickableDebris, preferShips;
    private static bool refreshedLooked;
    private static bool failed;
    private static bool logged;

    /// <summary>Share of the box that counts; 1 is the game's own.</summary>
    public static float Value { get; private set; } = 1f;

    public static void Set(float value) => Value = value is > 0f and < 1f ? value : 1f;

    /// <summary>"Game" or a percentage ("50%"); null when it is neither.</summary>
    public static float? Parse(string text)
    {
        text = text?.Trim() ?? "";
        if (text.Equals("Game", StringComparison.OrdinalIgnoreCase))
        {
            return 1f;
        }
        return int.TryParse(text.TrimEnd('%'), out int percent) && percent is >= 10 and <= 100 ? percent / 100f : null;
    }

    public static void Install(Harmony h)
    {
        boundsMatch = AccessTools.Method(typeof(GraphicsNodeList), "CheckNodeBoundsMatchesScale");
        h.Patch(AccessTools.Method(typeof(GraphicsNodeList), "GetItemAtScreenPoint"),
            postfix: new HarmonyMethod(typeof(HoverArea), nameof(Postfix)) { priority = Priority.Last - 1000 });
    }

    private static void Postfix(GraphicsNodeList __instance, ref GraphicsNode __result, int screenX, int screenY,
        int screenWidth, int screenHeight, CameraInfo camera, bool allowMinorItems)
    {
        if (Value >= 1f || failed || camera == null || __result?.Item is not Ship)
        {
            return;
        }
        try
        {
            var ray = RayAt(screenX, screenY, screenWidth, screenHeight, camera);
            // Half the screen's height over the tangent of half the view angle: size / distance * this = pixels.
            float focus = camera.Projection.M22 * screenHeight * 0.5f;
            // Only when the whole box is under the mouse and its middle is not. Anything else (no model yet, a box
            // that lags behind the ship) was picked some other way.
            if (!Box(__instance, __result, out var box) || !Hits(ray, box, out _)
                || Hits(ray, Shrink(box, ray.Position, focus, screenHeight), out _))
            {
                return;
            }
            var other = Pick(__instance, ray, focus, screenHeight, allowMinorItems);
            if (!logged)
            {
                logged = true;
                Log.Info($"Ship hover area: outside the middle of a {__result.Item.GetType().Name}, picked {other?.Item?.GetType().Name ?? "nothing"} (logged once).");
            }
            __result = other;
        }
        catch (ArgumentOutOfRangeException)
        {
            // The list changed meanwhile: the game's answer stands.
        }
        catch (Exception e)
        {
            failed = true;
            Log.Warn("Ship hover area turned off for this session: " + e);
        }
    }

    /// <summary>What the game would pick, with the ships' boxes shrunk.</summary>
    private static GraphicsNode Pick(GraphicsNodeList nodes, Ray ray, float focus, int screenHeight, bool allowMinor)
    {
        LookForRefreshed();
        bool skipDebris = unpickableDebris?.GetValue(null) is true;
        GraphicsNode best = null, bestShip = null;
        float nearest = float.MaxValue, nearestShip = float.MaxValue;
        for (int i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            if (node?.Item == null || (skipDebris && IsBattleDebris(node.Item)))
            {
                continue;
            }
            float distance;
            if (node.NativeNodeMain != null)
            {
                if (!Box(nodes, node, out var box) || (!allowMinor && node.Item is WeaponBlast)
                    || !Hits(ray, node.Item is Ship ? Shrink(box, ray.Position, focus, screenHeight) : box, out distance))
                {
                    continue;
                }
            }
            else if (node.Item is Orb orb)
            {
                var sphere = new BoundingSphere(node.DrawPosition, orb.CollisionSphereRadius);
                if (!ray.Intersects(ref sphere, out distance))
                {
                    continue;
                }
            }
            else
            {
                continue;
            }
            Prefer(node, distance, ref best, ref nearest);
            if (node.Item is Ship)
            {
                Prefer(node, distance, ref bestShip, ref nearestShip);
            }
        }
        return best?.Item is SpaceItem && bestShip != null && preferShips?.GetValue(null) is true ? bestShip : best;
    }

    /// <summary>The game's rule to the letter, order of the list included: a smaller object replaces the best so far
    /// without its distance counting; any other has to be nearer.</summary>
    private static void Prefer(GraphicsNode node, float distance, ref GraphicsNode best, ref float nearest)
    {
        if (best != null && best.Item.CollisionSphereRadius > node.Item.CollisionSphereRadius)
        {
            best = node;
        }
        else if (distance < nearest)
        {
            best = node;
            nearest = distance;
        }
    }

    private static bool Box(GraphicsNodeList nodes, GraphicsNode node, out BoundingBox box)
    {
        var entity = node.NativeNodeMain;
        var model = entity?.Get<ModelComponent>();
        box = model?.BoundingBox ?? default;
        return model != null && (node.Item is not Ship || boundsMatch == null
            || (bool)boundsMatch.Invoke(nodes, new object[] { entity }));
    }

    private static bool Hits(Ray ray, BoundingBox box, out float distance) => box.Intersects(ref ray, out distance);

    internal static BoundingBox Shrink(BoundingBox box, Vector3 eye, float focus, int screenHeight)
    {
        var center = (box.Minimum + box.Maximum) * 0.5f;
        var half = (box.Maximum - box.Minimum) * 0.5f;
        float least = MinHalfPx * Math.Max(1f, screenHeight / 1080f) * (center - eye).Length() / Math.Max(focus, 0.001f);
        half = new Vector3(Side(half.X, least), Side(half.Y, least), Side(half.Z, least));
        return new BoundingBox(center - half, center + half);
    }

    private static float Side(float half, float least) => Math.Min(half, Math.Max(half * Value, least));

    private static Ray RayAt(int x, int y, int width, int height, CameraInfo camera)
    {
        var far = new Viewport(0, 0, width, height).Unproject(new Vector3(x, y, 1f), camera.Projection, camera.View, Matrix.Identity);
        var eye = Matrix.Invert(camera.View).TranslationVector;
        var direction = far - eye;
        direction.Normalize();
        return new Ray(eye, direction);
    }

    private static bool IsBattleDebris(StellarObject item) =>
        item is SpaceItem { Definition: { } definition } && definition.Type == SpaceItemType.ShipDebris;

    private static void LookForRefreshed()
    {
        if (refreshedLooked)
        {
            return;
        }
        refreshedLooked = true;
        var type = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(a => a.GetName().Name == "DW2R-Galaxy-View")?.GetType("DW2R_Galaxy_View.Stars.ShipsOverDebrisFeature", false);
        unpickableDebris = Switch(type, "Unpickable");
        preferShips = Switch(type, "PreferShips");
    }

    private static FieldInfo Switch(Type type, string name) =>
        type?.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) is { } f && f.FieldType == typeof(bool) ? f : null;
}
