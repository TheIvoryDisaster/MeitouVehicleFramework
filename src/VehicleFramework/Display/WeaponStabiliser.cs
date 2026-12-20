using System.Numerics;
using Meitou.Data.Gameplay.Combat;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Display;

/// <summary>
/// A gun drawn along the simulated line of fire on a station drawn off its simulated frame (a hull's deck tilted by the waves, a game's turret,
/// simulated upright, on a vehicle on a slope): the angles that point its drawn barrel where the simulated one points, as a gunner holding
/// his aim on a rolling deck does. Display only.
/// </summary>
static class WeaponStabiliser
{
    /// <summary>
    /// How far along the line of fire the point the drawn gun is aimed at lies (units): the drawn and the simulated pivots' parallax is
    /// negligible from there.
    /// </summary>
    const float Far = 100_000;
    /// <summary>
    /// How far from straight up (1 − its up's height) a drawn turret's frame may be and still count as upright.
    /// </summary>
    const float Upright = 1e-4f;
    /// <summary>
    /// The passes over a turret's parts (each turns toward the aim in its parent's new frame).
    /// </summary>
    const int Passes = 2;

    /// <summary>
    /// The turn and tilt a carriage drawn in <paramref name="drawn"/> (the station's frame as drawn) takes for what rides it to point the
    /// way it does at <paramref name="yaw"/> and <paramref name="pitch"/> in <paramref name="simulated"/>, within its limits.
    /// </summary>
    internal static (float Yaw, float Pitch) Carriage(CarriageDefinition carriage, float yaw, float pitch, in Matrix4x4 simulated, in Matrix4x4 drawn)
    {
        var riding = WeaponAiming.Riding(carriage, yaw, pitch) * simulated;
        var way = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitZ, riding));
        if (!Matrix4x4.Invert(drawn, out var back)) return (yaw, pitch);

        return WeaponAiming.Want(carriage, Vector3.Transform(riding.Translation + way * Far, back));
    }

    /// <summary>
    /// Whether a game's turret drawn in <paramref name="drawn"/> stands off upright (the simulation turns it about the world's up only).
    /// </summary>
    internal static bool Tilted(in Matrix4x4 drawn) => 1 - Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitY, drawn)).Y > Upright;

    /// <summary>
    /// The angles of a game's turret's <paramref name="parts"/> (at <paramref name="scale"/>) drawn in <paramref name="drawn"/> that point its
    /// barrel along <paramref name="forward"/> from <paramref name="muzzle"/> (the simulated barrel, world), written into <paramref name="into"/>
    /// from <paramref name="angles"/> (the simulated ones).
    /// </summary>
    internal static void Turret(IReadOnlyList<TurretPart> parts, float scale, float[] angles, Vector3 muzzle, Vector3 forward, in Matrix4x4 drawn,
        float[] into)
    {
        Array.Copy(angles, into, Math.Min(angles.Length, into.Length));
        if (parts.Count == 0 || into.Length < parts.Count || !Matrix4x4.Invert(drawn, out var back)) return;

        var aim = Vector3.Transform(muzzle + forward * Far, back);
        for (int pass = 0; pass < Passes; pass++) TurretRig.Turn(parts, into, Vector3.Zero, 0, scale, aim, MathF.PI);
    }
}
