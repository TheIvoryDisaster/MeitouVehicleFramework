using System.Numerics;
using Meitou.Data.World;

namespace VehicleFramework.Vehicles;

/// <summary>
/// The forces on a water vehicle's hull, one physics step at a time. Nine points of the body box's bottom (its corners,
/// edge middles and middle) each push up in proportion to how deep they lie below the water's surface there (the sea's waves at the step's time,
/// <see cref="HullSea.Water"/>), so the hull floats at its draft, rides the waves, pitches and rolls with them and rights itself, with a damper on
/// their motion against the water's (a light hull leaves a crest it is thrown off and falls back). The screw pushes and brakes by how deep the stern
/// is in the water (<see cref="Immersed"/>): out of it, nothing but the air holds a hull. Afloat, the drive pushes along the hull (the power over the speed), the water drags along it
/// (quadratic) and many times harder across it (its keel), the brake slows it (the screw against its way) and the steering turns it as it moves.
/// In the water the screw pushes either way at once: a throttle or a brake against the way it goes is the drive's push against it (on top of
/// the drag; astern <see cref="WaterHull.Astern"/> of it), so a hull stops under power and goes on the other way with no coasting first.
/// Aground, only the body's collision holds it.
/// </summary>
internal static class HullDynamics
{
    /// <summary>
    /// The speed below which the drive force no longer grows as power over speed (units per second; 0.5 m/s).
    /// </summary>
    const float LowSpeed = 5;
    /// <summary>
    /// Watts in the world's units (as <see cref="VehicleDynamics"/>).
    /// </summary>
    const float UnitsPerWatt = 100;
    /// <summary>
    /// The buoyancy's damping ratio, and how fast the turn rate follows the steering (per second).
    /// </summary>
    const float Damping = 0.6f, TurnResponse = 3;
    /// <summary>
    /// How far from its middle the hull's pivot point lies (a share of its length), the throttle from which the screw's wash turns it
    /// in full, and the share of that wash going astern (the screw then pulls the water off the rudder).
    /// </summary>
    const float PivotShare = 0.25f, WashThrottle = 0.04f, AsternWash = 0.35f;
    /// <summary>
    /// How many times the buoyancy's damping a filling hull meets.
    /// </summary>
    const float SinkDamping = 3;
    /// <summary>
    /// The speed (units per second) above which the hull's way is its motion's direction, not its throttle's.
    /// </summary>
    const float MovingSpeed = 1;
    /// <summary>
    /// How fast the keel kills the sideways speed on top of the drag (per second).
    /// </summary>
    const float SideHold = 0.5f;
    /// <summary>
    /// The least <see cref="WaterHull.TurnLengths"/> the turn rate is worked out with.
    /// </summary>
    const float MinTurnLengths = 0.1f;
    /// <summary>
    /// How deep the stern's bottom must be in the water for its screw to push fully, as a share of the draft, and the least (units).
    /// </summary>
    const float ScrewShare = 0.5f, MinScrew = 0.5f;
    /// <summary>
    /// The least draft reckoned with (units).
    /// </summary>
    const float MinDraft = 1;
    /// <summary>
    /// The bottom point under the stern's middle (<see cref="Bottom"/>), where the screw is.
    /// </summary>
    const int Stern = 1;
    /// <summary>
    /// The points of the bottom, in half sizes of the body (x, z).
    /// </summary>
    static readonly Vector2[] Bottom =
    [
        new(-1, -1), new(0, -1), new(1, -1), new(-1, 0), new(0, 0), new(1, 0), new(-1, 1), new(0, 1), new(1, 1),
    ];

    /// <summary>
    /// One step of <paramref name="dt"/> seconds in <paramref name="water"/>: buoyancy at each point (<paramref name="afloat"/> of it: a wreck's
    /// hull fills); then, with any point under the water, the drive and the brake by the screw's immersion (<see cref="Vehicle.Immersion"/>), the
    /// drag and the turn.
    /// </summary>
    public static void Step(Vehicle v, VehiclePhysics physics, DriveInput input, float watts, float dt, float afloat = 1, HullSea.Water water = default)
    {
        var d = v.Definition;
        var hull = d.Hull ?? new WaterHull();
        var body = physics.Simulation.Bodies[v.Body];
        var pose = body.Pose;
        var origin = pose.Position - Vector3.Transform(d.CentreOfMass, pose.Orientation);
        var (wet, stern) = Float(body, d, v.Mass, hull, origin, dt, afloat, water);
        v.Immersion = Immersed(stern, Draft(d, hull, v.Mass));
        if (wet == 0) return;

        var forward = Vector3.Transform(Vector3.UnitZ, pose.Orientation);
        var across = Vector3.Transform(Vector3.UnitX, pose.Orientation);
        var velocity = body.Velocity.Linear;
        float along = Vector3.Dot(velocity, forward);

        // The keel holds the hull at its pivot point, a quarter of its length toward the end it moves to, not at its middle: turning,
        // the other end swings out, as a ship's stern does.
        float way = MathF.Abs(along) > MovingSpeed ? MathF.Sign(along) : MathF.Sign(input.Throttle);
        var pivot = forward * (PivotShare * d.Size.Z * Math.Clamp(MathF.Abs(along) / LowSpeed, MathF.Abs(input.Throttle), 1) * way);
        float side = Vector3.Dot(velocity + Vector3.Cross(body.Velocity.Angular, pivot), across);
        float push = Drive(d, hull, input, along, watts, v.Mass) * v.Immersion - hull.Drag * along * MathF.Abs(along);

        // The driver's brake is the screw turned against the way it goes (with its engine stopped, the definition's braking), never past a stop.
        if (input.Brake > 0)
            push -= MathF.Sign(along) * MathF.Min(input.Brake * Against(d, hull, along, v.EngineRuns ? watts : 0, v.Mass) * v.Immersion, MathF.Abs(along) / dt * v.Mass);

        float hold = -hull.Drag * hull.SideDrag * side * MathF.Abs(side) - side * v.Mass * SideHold;
        body.ApplyImpulse((forward * push + across * hold) * dt, Vector3.Zero);
        Turn(body, d, hull, input, along, way, dt);
    }

    /// <summary>
    /// Each bottom point's buoyancy and damping; the number of points under the water. The buoyancy floats the design mass at the draft
    /// (<see cref="VehicleDefinition.DesignMass"/>): a heavier load sits the hull deeper, a lighter one higher; its damping is the vehicle's
    /// <paramref name="mass"/> now. A hull that fills (<paramref name="afloat"/> under 1) keeps that share of its buoyancy and
    /// meets <see cref="SinkDamping"/> times the damping, the water's hold on a sinking body: it goes down at about 1 m/s, not as a stone falls.
    /// Each point is damped against the water's own rise there. Also how deep the stern's point is in the water (units; below 0 out of it).
    /// </summary>
    static (int Wet, float Stern) Float(BepuPhysics.BodyReference body, VehicleDefinition d, float mass, WaterHull hull, Vector3 origin, float dt, float afloat,
        HullSea.Water water)
    {
        var pose = body.Pose;
        float stiffness = d.DesignMass * VehiclePhysics.Gravity / (Bottom.Length * hull.Draft);
        float omega = MathF.Sqrt(stiffness * Bottom.Length / mass);
        float damping = 2 * Damping * omega * mass / Bottom.Length * (afloat < 1 ? SinkDamping : 1);
        int wet = 0;
        float stern = 0;
        for (int i = 0; i < Bottom.Length; i++)
        {
            var b = Bottom[i];
            var local = new Vector3(b.X * d.Size.X / 2, -d.Size.Y / 2, b.Y * d.Size.Z / 2);
            var point = origin + Vector3.Transform(local, pose.Orientation);
            var (surface, rate) = water.At(point.X, point.Z);
            float depth = MathF.Min(surface - point.Y, d.Size.Y);
            if (i == Stern) stern = depth;
            if (depth <= 0) continue;

            wet++;
            var offset = point - pose.Position;
            float rising = body.Velocity.Linear.Y + Vector3.Cross(body.Velocity.Angular, offset).Y - rate;
            float force = MathF.Max(0, stiffness * afloat * depth - damping * rising);
            body.ApplyImpulse(new Vector3(0, force * dt, 0), offset);
        }

        return (wet, stern);
    }

    /// <summary>
    /// The drive: the power over the speed, in the throttle's direction (astern <see cref="WaterHull.Astern"/> of it), whichever way the
    /// hull goes (against its way, as its brake: <see cref="Against"/>); none past the top speed that way (<see cref="TopSpeeds.Astern"/> astern).
    /// </summary>
    static float Drive(VehicleDefinition d, WaterHull hull, DriveInput input, float along, float watts, float mass)
    {
        if (input.Throttle == 0) return 0;
        if (along * input.Throttle < 0) return input.Throttle * Against(d, hull, along, watts, mass);
        bool astern = input.Throttle < 0;
        if (MathF.Abs(along) > (astern ? TopSpeeds.Astern(d) : d.TopSpeed)) return 0;

        return input.Throttle * Push(watts, along) * (astern ? hull.Astern : 1);
    }

    /// <summary>
    /// What the screw pushes with on <paramref name="watts"/> at <paramref name="along"/> (units per second), either way: the power over
    /// the speed, constant under <see cref="LowSpeed"/> (a force in world units).
    /// </summary>
    static float Push(float watts, float along) => watts * UnitsPerWatt / MathF.Max(MathF.Abs(along), LowSpeed);

    /// <summary>
    /// The screw's push on <paramref name="watts"/> turned against the way <paramref name="along"/> goes, in full (a force): astern
    /// (<see cref="WaterHull.Astern"/>) against way ahead, ahead against way astern; never less than the definition's
    /// <see cref="VehicleDefinition.Braking"/>.
    /// </summary>
    static float Against(VehicleDefinition d, WaterHull hull, float along, float watts, float mass) =>
        MathF.Max(d.Braking * mass, Push(watts, along) * (along > 0 ? hull.Astern : 1));

    /// <summary>
    /// The least deceleration (units per second squared) a hull of <paramref name="mass"/> kilograms on <paramref name="watts"/> stops
    /// from any speed up to its top speed going <paramref name="way"/> (1 ahead, -1 astern) with its brake full on: its screw against
    /// that way and the water's drag, no less than its <see cref="VehicleDefinition.Braking"/>. What the drivers plan its stops by.
    /// </summary>
    public static float Stopping(VehicleDefinition d, float mass, float watts, float way)
    {
        var hull = d.Hull ?? new WaterHull();
        if (!(watts > 0 && mass > 0)) return d.Braking;

        // The screw's power over the speed falls as the drag grows: the sum is least where the drag's rise meets the push's fall.
        float push = watts * UnitsPerWatt * (way > 0 ? hull.Astern : 1);
        float top = way > 0 ? d.TopSpeed : TopSpeeds.Astern(d);
        float speed = Math.Clamp(MathF.Cbrt(push / (2 * hull.Drag)), LowSpeed, MathF.Max(top, LowSpeed));
        return MathF.Max(d.Braking, (push / speed + hull.Drag * speed * speed) / mass);
    }

    /// <summary>
    /// How much of a screw under a stern <paramref name="depth"/> units deep in the water pushes, for a hull of <paramref name="draft"/>: all of it
    /// from <see cref="ScrewShare"/> of the draft down, none out of the water, in a straight line between.
    /// </summary>
    internal static float Immersed(float depth, float draft) => Math.Clamp(depth / MathF.Max(MinScrew, ScrewShare * draft), 0, 1);

    /// <summary>
    /// How deep a hull of <paramref name="d"/> weighing <paramref name="mass"/> kilograms floats (units).
    /// </summary>
    internal static float Draft(VehicleDefinition d, WaterHull hull, float mass) => MathF.Max(hull.Draft * mass / MathF.Max(d.DesignMass, 1), MinDraft);

    /// <summary>
    /// The screw's share of the drive <paramref name="v"/> asks for now, signed by the way it pushes the hull (1: full ahead, -1: full
    /// astern): the throttle, else a brake against its way while the engine runs. What its engine's work and sound go by.
    /// </summary>
    public static float Screw(Vehicle v)
    {
        var input = v.Input;
        if (input.Throttle != 0) return input.Throttle;

        return input.Brake > 0 && v.EngineRuns && MathF.Abs(v.Speed) > MovingSpeed ? -MathF.Sign(v.Speed) * input.Brake : 0;
    }

    /// <summary>
    /// The rudder turns the hull by the water that passes it: the hull's own way through the water (the turn
    /// rate that keeps its arc's radius at <see cref="WaterHull.TurnLengths"/> body lengths, no more than its turn rate), or the screw's
    /// wash on it while the engine pushes (<see cref="WaterHull.Wash"/> of its turn rate from <see cref="WashThrottle"/> on, a third of
    /// that astern), whichever is more: a ship turns short with a kick of the engine, slowly, and not at all lying still with it idle.
    /// Positive steering swings the nose toward the hull's +x going ahead and the other way going astern. The spin about the other
    /// axes is kept.
    /// </summary>
    static void Turn(BepuPhysics.BodyReference body, VehicleDefinition d, WaterHull hull, DriveInput input, float along, float way, float dt)
    {
        var up = Vector3.Transform(Vector3.UnitY, body.Pose.Orientation);
        var spin = body.Velocity.Angular;
        float now = Vector3.Dot(spin, up);
        float flow = MathF.Min(hull.TurnRate, MathF.Abs(along) / (MathF.Max(hull.TurnLengths, MinTurnLengths) * d.Size.Z));
        float wash = hull.TurnRate * hull.Wash * MathF.Min(1, MathF.Abs(input.Throttle) / WashThrottle) * (input.Throttle < 0 ? AsternWash : 1);
        float wanted = Math.Clamp(input.Steer, -1, 1) * way * MathF.Max(flow, wash);
        float next = now + (wanted - now) * MathF.Min(1, TurnResponse * dt);
        body.Velocity.Angular = spin + up * (next - now);
    }

    /// <summary>
    /// The speed the hull makes at full throttle on <paramref name="watts"/> (units per second): where its drive meets the water's
    /// drag (<see cref="TopSpeeds.Hull"/>), no more than its top speed. An engine's top speed is that very speed on its full power;
    /// a paddled hull's is the pace given it, which its paddlers may not reach.
    /// </summary>
    public static float Attainable(VehicleDefinition d, float watts) =>
        MathF.Min(TopSpeeds.Hull((d.Hull ?? new WaterHull()).Drag, watts), d.TopSpeed);
}
