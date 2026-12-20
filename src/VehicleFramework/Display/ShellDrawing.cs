using System.Globalization;
using System.Numerics;
using Meitou.Modding;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Display;

/// <summary>
/// The shells in flight (<see cref="VehicleSnapshots"/>' <c>Shells</c>), drawn: each its parts (<see cref="ShellDefinition.Parts"/>) where it is
/// between the last two snapshots, +z along its flight, and its trail's effect kept on it while it flies (<see cref="ShellDefinition.Trail"/>,
/// on a tracked anchor of its own that the effect follows). A shell launched from a vehicle drawn off its simulated pose (a hull on the waves)
/// leaves from where its launch point is drawn and joins its simulated flight over <see cref="LaunchBlend"/> units. Display only, by the frame.
/// </summary>
sealed class ShellDrawing(ModContext mod, DrawnPoses poses)
{
    /// <summary>
    /// How far (units) a shell takes to close the gap between its drawn launch point and its simulated flight, and how far round a vehicle's
    /// body box (units, and seconds of the shell's flight) a new shell counts as launched from it.
    /// </summary>
    const float LaunchBlend = 150, LaunchReach = 30, LaunchSeconds = 0.1f;

    /// <summary>
    /// Each shell's gap from its drawn launch point and its first simulated point, by id (kept only for shells launched from a moved vehicle).
    /// </summary>
    readonly Dictionary<int, (Vector3 Gap, Vector3 From)> _launches = [];
    readonly HashSet<int> _seen = [];

    /// <summary>
    /// The seconds a trail is kept up for at each renewal: it lapses by itself soon after its shell is gone.
    /// </summary>
    const float TrailHold = 0.2f;

    readonly List<ModMesh> _meshes = [];
    readonly Dictionary<int, ShellView> _before = [];

    internal void Draw(ModFrame frame)
    {
        _before.Clear();
        foreach (var s in frame.PreviousSnapshot.Shells) _before[s.Id] = s;

        _meshes.Clear();
        foreach (var shell in frame.Snapshot.Shells)
        {
            var then = _before.GetValueOrDefault(shell.Id);
            var at = then is null ? shell.Position : Vector3.Lerp(then.Position, shell.Position, frame.Alpha);
            // Seen first as it leaves (not in the snapshot before: a shell already in flight after a load has no launch to draw).
            if (_seen.Add(shell.Id) && then is null && Launcher(frame.Snapshot.Vehicles, shell) is { } motion)
                _launches[shell.Id] = (motion.Moved(shell.Position) - shell.Position, shell.Position);
            if (_launches.TryGetValue(shell.Id, out var launch)) at += Joined(launch.Gap, Vector3.Distance(at, launch.From));
            var velocity = then is null ? shell.Velocity : Vector3.Lerp(then.Velocity, shell.Velocity, frame.Alpha);
            var pose = Along(velocity) * Matrix4x4.CreateTranslation(at);
            foreach (var part in shell.Definition.Parts)
                _meshes.Add(new ModMesh(part.Mesh, Matrix4x4.CreateScale(part.Scale) * Matrix4x4.CreateFromQuaternion(part.Rotation)
                    * Matrix4x4.CreateTranslation(part.Offset) * pose));

            if (shell.Definition.Trail is { } trail)
                mod.KeepEffect(trail, EffectAnchor.Tracked("shell " + shell.Id.ToString(CultureInfo.InvariantCulture), Vector3.Transform(shell.Definition.TrailFrom, pose)), TrailHold);
        }

        if (_meshes.Count > 0) mod.Meshes.Draw("shells", _meshes);
        if (_seen.Count > frame.Snapshot.Shells.Count) _seen.RemoveWhere(id => !frame.Snapshot.Shells.Any(s => s.Id == id));
        if (_launches.Count > 0)
            foreach (int id in _launches.Keys.Where(id => !frame.Snapshot.Shells.Any(s => s.Id == id)).ToArray()) _launches.Remove(id);
    }

    /// <summary>
    /// What is left of a launch's <paramref name="gap"/> once its shell has flown <paramref name="flown"/> units: closed in a straight line over
    /// <see cref="LaunchBlend"/>.
    /// </summary>
    internal static Vector3 Joined(Vector3 gap, float flown) => gap * MathF.Max(0, 1 - flown / LaunchBlend);

    /// <summary>
    /// The drawn motion of the vehicle a new <paramref name="shell"/> was launched from: one drawn off its simulated pose whose body box, grown
    /// by <see cref="LaunchReach"/> and the shell's flight in <see cref="LaunchSeconds"/>, holds it; null for none.
    /// </summary>
    HullMotion? Launcher(IReadOnlyList<VehicleSnapshot> vehicles, ShellView shell)
    {
        float reach = LaunchReach + shell.Velocity.Length() * LaunchSeconds;
        foreach (var v in vehicles)
        {
            var motion = poses.Motion(v.Id);
            if (!motion.Moves) continue;

            var local = Vector3.Transform(shell.Position - v.Position, Quaternion.Conjugate(v.Rotation));
            var half = v.Definition.Size / 2 + new Vector3(reach);
            if (MathF.Abs(local.X) <= half.X && MathF.Abs(local.Y) <= half.Y && MathF.Abs(local.Z) <= half.Z) return motion;
        }

        return null;
    }

    /// <summary>
    /// The turn that lays +z along <paramref name="velocity"/> (no turn for none).
    /// </summary>
    static Matrix4x4 Along(Vector3 velocity)
    {
        if (velocity.LengthSquared() < 1e-6f) return Matrix4x4.Identity;

        var forward = Vector3.Normalize(velocity);
        var up = MathF.Abs(forward.Y) > 0.99f ? Vector3.UnitX : Vector3.UnitY;
        var right = Vector3.Normalize(Vector3.Cross(up, forward));
        up = Vector3.Cross(forward, right);
        return new Matrix4x4(right.X, right.Y, right.Z, 0, up.X, up.Y, up.Z, 0, forward.X, forward.Y, forward.Z, 0, 0, 0, 0, 1);
    }
}
