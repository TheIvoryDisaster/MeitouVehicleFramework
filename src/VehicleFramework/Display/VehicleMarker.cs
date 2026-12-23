using System.Numerics;
using System.Reflection;
using HarmonyLib;
using Meitou.Game.Rendering.Overlays;
using Meitou.Modding;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Display;

/// <summary>
/// How the movement marker shows: the game's own, the game's own larger (an order to a vehicle), or the steering wheel (direct control).
/// </summary>
enum MarkerLook
{
    Stock,
    Order,
    Wheel,
}

/// <summary>
/// The game's movement marker where the selected characters drive vehicles (PATCHES.md "Vehicle marker"): sized to the vehicle, and a blue
/// steering wheel in its place while one is under direct control (<see cref="VehicleSnapshot.Steered"/>), so the player sees whether the held
/// button steers yet or the click was an order. The wheel faces the camera and is turned as far as the point lies off the vehicle's nose. Fails
/// safe: without the patches the game's marker stays as it is.
/// </summary>
static class VehicleMarker
{
    const string DrawMethod = "Draw", AppendMethod = "Append", MeshField = "_marker", MeshFile = "position.mesh";

    static readonly Vector3 Blue = new(0.2f, 0.6f, 1);
    /// <summary>
    /// The brightest of the red, green and blue of the marker's own colour where nothing hides it; behind something it is darker.
    /// </summary>
    const float OwnBrightness = 0.694f;
    /// <summary>
    /// The height of the game's marker as it draws it (units).
    /// </summary>
    const float OwnHeight = 12.5f;
    /// <summary>
    /// The marker's size (units) by the root of the vehicle's length: by the length itself a ship's was a building; and the least of its
    /// distance from the eye, so it is still seen from far.
    /// </summary>
    const float BySize = 2.4f, ByDistance = 0.03f;
    /// <summary>
    /// How far the wheel turns at most (radians, about 115 degrees).
    /// </summary>
    const float MostTurn = 2;
    /// <summary>
    /// The share of the wheel's brightness the sun gives, less than the marker's own half: at night its broad face was dark.
    /// </summary>
    const float WheelContrast = 0.25f;

    /// <summary>
    /// What this frame's marker is drawn for: the first of the driven vehicles, one that is steered before the others.
    /// </summary>
    sealed record Driven(bool Steered, Vector3 Position, Vector3 Forward, float Length);

    static ModContext? _log;
    static volatile bool _on, _fresh;
    static bool _ran;
    static AccessTools.FieldRef<MarkerRenderer, (int First, int Count)>? _mesh;
    /// <summary>
    /// The wheel's vertices in the renderer's buffer (none: it was made before the patch, and direct control shows by the colour alone).
    /// </summary>
    static (int First, int Count) _wheel;
    static volatile Driven? _driven;
    /// <summary>
    /// The marker's look and strength as last drawn, and the vehicle it was put down for.
    /// </summary>
    static MarkerLook _look;
    static float _strength;
    static Driven? _drawnFor;

    /// <summary>
    /// Patches the marker's making and its draw (from the display's registration, before the interface is made); refused, it is logged with its
    /// reason.
    /// </summary>
    internal static void Install(ModContext mod)
    {
        _log = mod;
        try
        {
            const BindingFlags Own = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            var draw = Single(DrawMethod, ("mesh", typeof((int, int))), ("relative", typeof(Vector3)), ("turn", typeof(Matrix4x4)), ("c", typeof(Vector4)),
                ("contrast", typeof(float)));
            var append = Single(AppendMethod, ("data", typeof(List<float>)), ("name", typeof(string)));
            if (draw is null || append is null || typeof(MarkerRenderer).GetField(MeshField, Own)?.FieldType != typeof((int, int)))
            {
                mod.LogError("the movement marker stays the game's own for vehicles: the engine's drawing of it is not what it was");
                return;
            }

            _mesh = AccessTools.FieldRefAccess<MarkerRenderer, (int First, int Count)>(MeshField);
            mod.Harmony.Patch(append, postfix: new HarmonyMethod(typeof(VehicleMarker), nameof(AfterAppend)));
            mod.Harmony.Patch(draw, prefix: new HarmonyMethod(typeof(VehicleMarker), nameof(BeforeDraw)));
            _on = true;

            static MethodInfo? Single(string name, params (string Name, Type Type)[] parameters) =>
                typeof(MarkerRenderer).GetMethods(Own).Where(m => m.Name == name).ToArray() is [var only]
                    && parameters.All(p => only.GetParameters().Any(q => q.Name == p.Name && q.ParameterType == p.Type)) ? only : null;
        }
        catch (Exception e)
        {
            mod.LogError($"the movement marker stays the game's own for vehicles: {e.GetType().Name}: {e.Message}");
        }
    }

    /// <summary>
    /// Each frame (host thread): the vehicles the selected characters drive.
    /// </summary>
    internal static void Update(IReadOnlyList<DrivenVehicle> driven)
    {
        VehicleSnapshot? shown = null;
        float length = 0;
        foreach (var (v, _) in driven)
        {
            if (shown is null || v.Steered && !shown.Steered) shown = v;
            length = MathF.Max(length, v.Definition.Size.Z);
        }

        _driven = shown is null ? null : new Driven(shown.Steered, shown.Position, Vector3.Transform(Vector3.UnitZ, shown.Rotation), length);
        _fresh = true;
    }

    /// <summary>
    /// The marker's look in this frame: the wheel while a vehicle is <paramref name="steered"/>; one that fades (weaker than in the last frame)
    /// goes as it was; one put down is an order's with a vehicle <paramref name="driven"/>, else the game's own.
    /// </summary>
    internal static MarkerLook Next(MarkerLook look, bool driven, bool steered, float strength, float before) =>
        steered ? MarkerLook.Wheel : strength < before ? look : driven ? MarkerLook.Order : MarkerLook.Stock;

    /// <summary>
    /// The marker's size (units) for a vehicle of <paramref name="length"/>, <paramref name="distance"/> from the eye.
    /// </summary>
    internal static float Size(float length, float distance) => MathF.Max(BySize * MathF.Sqrt(length), ByDistance * distance);

    /// <summary>
    /// How far the wheel is turned (radians, to the left positive): as far as a point <paramref name="to"/> away lies off <paramref name="forward"/>.
    /// </summary>
    internal static float Turn(Vector3 forward, Vector3 to)
    {
        float left = forward.Z * to.X - forward.X * to.Z, ahead = forward.X * to.X + forward.Z * to.Z;
        return left == 0 && ahead == 0 ? 0 : Math.Clamp(MathF.Atan2(left, ahead), -MostTurn, MostTurn);
    }

    /// <summary>
    /// Where the wheel is drawn whose foot stands <paramref name="foot"/> from the eye, <paramref name="size"/> across and turned by
    /// <paramref name="turn"/>, facing the eye: its scale and turn, and its middle from the eye.
    /// </summary>
    internal static (Matrix4x4 Turn, Vector3 Middle) Stand(Vector3 foot, float size, float turn)
    {
        var facing = -Vector3.Normalize(foot);
        var across = Vector3.Cross(Vector3.UnitY, facing);
        across = across.LengthSquared() > 1e-6f ? Vector3.Normalize(across) : Vector3.UnitX;
        var up = Vector3.Cross(facing, across);
        var basis = new Matrix4x4(across.X, across.Y, across.Z, 0, up.X, up.Y, up.Z, 0, facing.X, facing.Y, facing.Z, 0, 0, 0, 0, 1);

        // A little toward the eye, so looked at from above it does not lie in the ground.
        return (Matrix4x4.CreateScale(size) * Matrix4x4.CreateRotationZ(turn) * basis, foot + up * (size / 2) + facing * (size * 0.1f));
    }

    /// <summary>
    /// The blue for a pass of the marker drawn in <paramref name="own"/>: as bright and as opaque as that.
    /// </summary>
    internal static Vector4 Tint(Vector4 own) =>
        new(Blue * MathF.Min(1, MathF.Max(own.X, MathF.Max(own.Y, own.Z)) / OwnBrightness), own.W);

    /// <summary>
    /// The postfix (as the renderer is made): the wheel goes into its vertices after the marker's own.
    /// </summary>
    static void AfterAppend(List<float> data, string name)
    {
        if (name != MeshFile) return;

        var wheel = SteeringWheel.Make();
        _wheel = (data.Count / 6, wheel.Length / 6);
        data.AddRange(wheel);
    }

    /// <summary>
    /// The prefix (rendering), for the marker's own mesh only: the other things drawn so stay. An attack move's keeps its red and its form.
    /// </summary>
    static void BeforeDraw(MarkerRenderer __instance, ref (int First, int Count) mesh, ref Vector3 relative, ref Matrix4x4 turn, ref Vector4 c,
        ref float contrast)
    {
        if (!_on) return;

        try
        {
            if (mesh != _mesh!(__instance)) return;

            if (!_ran)
            {
                _ran = true;
                _log?.Log("the vehicle marker patch runs.");
            }

            // Once a frame, for both its passes.
            if (_fresh)
            {
                _fresh = false;
                var driven = _driven;
                float strength = __instance.Strength;
                _look = Next(_look, driven is not null, driven is { Steered: true }, strength, _strength);
                _strength = strength;
                _drawnFor = driven ?? _drawnFor;
            }

            if (_look == MarkerLook.Stock || _drawnFor is not { } v) return;

            float size = Size(v.Length, relative.Length());
            if (_look == MarkerLook.Wheel && !__instance.Attack)
            {
                c = Tint(c);
                if (_wheel.Count > 0)
                {
                    (mesh, contrast) = (_wheel, WheelContrast);
                    (turn, relative) = Stand(relative, size, Turn(v.Forward, __instance.At - v.Position));
                    return;
                }
            }

            turn = Matrix4x4.CreateScale(size / OwnHeight) * turn;
        }
        catch (Exception e)
        {
            _on = false;
            _log?.LogError($"the vehicle marker patch failed and is off: {e.GetType().Name}: {e.Message}");
        }
    }
}
