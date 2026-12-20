using System.Numerics;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Display;

/// <summary>
/// How a vehicle is drawn off its simulated pose (a hull on the waves, <see cref="HullSwell"/>): turned by <see cref="Turn"/> (world) about
/// <see cref="Pivot"/>, then moved by <see cref="Offset"/>, as the engine draws those it carries (<c>ModContext.SetCarrierMotion</c>).
/// </summary>
internal readonly record struct HullMotion(Vector3 Pivot, Vector3 Offset, Quaternion Turn)
{
    internal static readonly HullMotion None = new(Vector3.Zero, Vector3.Zero, Quaternion.Identity);

    internal bool Moves => Offset != Vector3.Zero || !Turn.IsIdentity;

    /// <summary>
    /// Where a point of the simulated world on the vehicle is drawn.
    /// </summary>
    internal Vector3 Moved(Vector3 at) => Moves ? Pivot + Vector3.Transform(at - Pivot, Turn) + Offset : at;

    /// <summary>
    /// Where a drawn point on the vehicle is in the simulated world (<see cref="Moved"/> undone).
    /// </summary>
    internal Vector3 Back(Vector3 at) => Moves ? Pivot + Vector3.Transform(at - Offset - Pivot, Quaternion.Conjugate(Turn)) : at;

    /// <summary>
    /// A simulated rotation as drawn.
    /// </summary>
    internal Quaternion Turned(Quaternion rotation) => Moves ? Turn * rotation : rotation;
}

/// <summary>
/// A vehicle as drawn this frame: its pose, its motion off the simulated pose and how deep the drawn stern is in the drawn water
/// (<see cref="Screw"/>: 1 in the water, 0 out of it).
/// </summary>
internal readonly record struct DrawnPose(Vector3 Position, Quaternion Rotation, HullMotion Motion, float Screw);

/// <summary>
/// The vehicles as last drawn (<see cref="VehicleDrawing"/>), and their weapons' muzzles, for what is shown, heard and picked at the drawn
/// vehicle rather than at the simulated one. Display only, host thread.
/// </summary>
sealed class DrawnPoses
{
    readonly Dictionary<VehicleId, DrawnPose> _poses = [];
    readonly Dictionary<(VehicleId, int, int), Vector3> _muzzles = [];

    internal void Set(VehicleId id, DrawnPose pose) => _poses[id] = pose;

    internal DrawnPose? Of(VehicleId id) => _poses.TryGetValue(id, out var pose) ? pose : null;

    internal HullMotion Motion(VehicleId id) => _poses.TryGetValue(id, out var pose) ? pose.Motion : HullMotion.None;

    /// <summary>
    /// Where a simulated point on vehicle <paramref name="id"/> is drawn (the point itself for a vehicle drawn where it is).
    /// </summary>
    internal Vector3 Moved(VehicleId id, Vector3 at) => Motion(id).Moved(at);

    /// <summary>
    /// How much of a hull's screw is in the drawn water (1 for any other vehicle).
    /// </summary>
    internal float Screw(VehicleId id) => _poses.TryGetValue(id, out var pose) ? pose.Screw : 1;

    /// <summary>
    /// Forgets the last frame's muzzles: the weapons are drawn again.
    /// </summary>
    internal void NewFrame() => _muzzles.Clear();

    internal void SetMuzzle(VehicleId id, int station, int weapon, Vector3 at) => _muzzles[(id, station, weapon)] = at;

    /// <summary>
    /// Where weapon <paramref name="weapon"/> of station <paramref name="station"/> had its muzzle as drawn this frame; null for one not drawn.
    /// </summary>
    internal Vector3? Muzzle(VehicleId id, int station, int weapon) => _muzzles.TryGetValue((id, station, weapon), out var at) ? at : null;

    internal void Forget(IReadOnlyList<VehicleSnapshot> now)
    {
        foreach (var id in _poses.Keys.Where(id => !now.Any(v => v.Id == id)).ToArray()) _poses.Remove(id);
    }
}
