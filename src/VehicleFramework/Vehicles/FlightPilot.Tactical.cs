using System.Numerics;
using Meitou.Data.World;

namespace VehicleFramework.Vehicles;

internal static partial class FlightPilot
{
    /// <summary>
    /// The speed (units per second) from which its nose turns to its way when flown for the combat AI.
    /// </summary>
    const float TacticNose = 15;

    /// <summary>
    /// Flown for the combat AI (<see cref="VehicleRoute.Tactic"/>, its height in <see cref="FlightState.Tactic"/>): straight toward its point
    /// at the speed asked (no faster than it stops there), its nose along its way, at the height over the ground asked. What stands as high
    /// as it flies (a wall, a tower) is climbed over by its clearance, not gone round nor flown over by a leg's margin: it fights near them.
    /// The ground, the trees, the scene's sight, the other air vehicles and its wander are as on a leg; no arrival.
    /// </summary>
    static void Tactical(World world, VehicleSystem system, VehiclePhysics physics, Vehicle v, FlightState f, TacticalSteer steer, FlightTactic tactic,
        float dt)
    {
        var d = v.Definition;
        var flight = d.Flight!;
        var to = Flat(v.Route.Goal!.Value - v.Position);
        float far = to.Length();
        var way = far > 1 ? to / far : Heading(v);
        // The AI asks for shares of the figure; asked for the figure itself, it flies all it makes now.
        float speed = MathF.Min(steer.Speed >= d.TopSpeed ? v.Makes : MathF.Min(steer.Speed, v.Makes), StopSpeed(v, far));

        if (speed > TacticNose) f.Yaw = MathF.Atan2(way.X, way.Y);
        float facing = MathF.Cos(f.Yaw - v.Yaw);
        speed *= Math.Clamp((facing - FaceFrom) / FaceSpan, FaceLeast, 1);

        float climb = ClimbRate(v);
        var (floor, limit, around) = Level(world, system, physics, v, way, climb, tactic.Height);
        if (f.TallFloor > float.MinValue) floor = MathF.Max(floor, f.TallFloor - TallOver + flight.Clearance);

        f.LimitCap = limit < f.LimitCap ? limit : MathF.Min(limit, MathF.Max(f.LimitCap, v.GroundSpeed) + LimitEase * dt);
        speed = MathF.Min(MathF.Min(speed, f.LimitCap), v.SpeedCap);

        float terrain = MathF.Max(world.Walkability.TerrainHeight(v.Position.X, v.Position.Z), WorldWater.Height);
        bool over = f.Tall >= SightTall && v.Position.Y + FlightSpots.Bottom(d) - terrain >= f.Tall + TallOver - TallNear;
        if (!over)
        {
            float sight = Sight(world, system, physics, v, way);
            f.SightCap = sight < f.SightCap ? sight : MathF.Min(sight, MathF.Max(f.SightCap, v.GroundSpeed) + SightEase * dt);
            speed = MathF.Min(speed, f.SightCap);
        }
        else f.SightCap = float.MaxValue;

        f.Tall = MathF.Max(0, f.Tall - HoldFall * v.GroundSpeed * dt);
        (f.AskedChange, f.AskedSpeed) = (f.AskedChange + MathF.Abs(speed - f.AskedSpeed), speed);
        var (off, rate) = Wander(world, v, f, dt);
        f.Velocity = way * speed + (flight.Gas is null ? Flat(rate) : Vector2.Zero) + around;
        f.Rise = Rise(v, floor + off.Y);
        if (flight.Gas is not null && f.Velocity.Length() > NoseSpeed) f.Yaw = MathF.Atan2(f.Velocity.X, f.Velocity.Y);
    }
}
