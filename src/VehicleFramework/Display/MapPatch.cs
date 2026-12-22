using System.Reflection;
using HarmonyLib;
using Meitou.Data.Ui;
using Meitou.Game.Ui;
using Meitou.Modding;

namespace VehicleFramework.Display;

/// <summary>
/// The patch of the Meitou style's world map (PATCHES.md "Routes on the Meitou map"): its Map tab draws no screen controls of a mod, so the
/// routes' lines are put among the controls it is about to draw. Fails safe: without it that map shows the goals' markers only.
/// </summary>
static class MapPatch
{
    const string MapType = "Meitou.Game.Ui.WorldMap", MarkersMethod = "BuildNativeMarkers";

    static ModContext? _mod;
    static Action<List<UiControl>, UiRect, UiRect>? _draw;

    /// <summary>
    /// Installs the patch (from <see cref="VehicleDisplay.Register"/>); refused, it is logged with its reason. <paramref name="draw"/> gets the
    /// map's controls (the image first), the viewport and the image's rectangle on the screen, each frame the map is drawn (host thread).
    /// </summary>
    internal static void Install(ModContext mod, Action<List<UiControl>, UiRect, UiRect> draw)
    {
        _mod = mod;
        try
        {
            if (Target() is not { } markers)
            {
                mod.LogError("the vehicles' routes are not drawn on the Meitou map: the engine's map is not what it was");
                return;
            }

            _draw = draw;
            mod.Harmony.Patch(markers, postfix: new HarmonyMethod(typeof(MapPatch), nameof(AfterMarkers)));
        }
        catch (Exception e)
        {
            _draw = null;
            mod.LogError($"the vehicles' routes are not drawn on the Meitou map: {e.GetType().Name}: {e.Message}");
        }
    }

    /// <summary>
    /// The engine's method that makes the Meitou map's controls (viewport in, image rectangle out), or null when it is not of that shape.
    /// </summary>
    internal static MethodInfo? Target()
    {
        const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var made = typeof(UiWorldMapView).Assembly.GetType(MapType)?.GetMethods(Own).Where(m => m.Name == MarkersMethod).ToArray() ?? [];
        if (made.Length != 1 || made[0].ReturnType != typeof(List<UiControl>)) return null;

        return made[0].GetParameters() is [{ Name: "viewport" } viewport, { Name: "imageBounds", IsOut: true } image]
            && viewport.ParameterType == typeof(UiRect) && image.ParameterType == typeof(UiRect).MakeByRefType() ? made[0] : null;
    }

    static void AfterMarkers(UiRect viewport, UiRect imageBounds, List<UiControl>? __result)
    {
        if (_draw is not { } draw || __result is null || viewport.Width <= 0 || viewport.Height <= 0) return;

        try
        {
            draw(__result, viewport, imageBounds);
        }
        catch (Exception e)
        {
            _draw = null;
            _mod?.LogError($"the routes on the Meitou map failed and are off: {e}");
        }
    }
}
