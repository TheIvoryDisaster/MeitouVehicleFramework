using System.Numerics;

namespace VehicleFramework.Vehicles;

/// <summary>
/// What the ground modes share: how far a way is open and how rough it is on the vehicle's ground map (<see cref="Probe"/>), and getting unstuck
/// (<see cref="Watch"/>): a vehicle that pushes without getting anywhere backs out the other way and keeps off the heading it got stuck on for a
/// while. The AI's steer has no stuck handling of its own (<see cref="VehicleDriver.Tactical"/>).
/// </summary>
internal static class GroundFeel
{
    /// <summary>
    /// The speed asked under which a vehicle is not trying to go anywhere, and the speed under which it gets nowhere (units per second).
    /// </summary>
    const float TryingSpeed = 30, NowhereSpeed = 8;
    /// <summary>
    /// The seconds of getting nowhere before it backs out (less while its body touches something).
    /// </summary>
    const float StallSeconds = 1.5f, TouchStallSeconds = 1;
    /// <summary>
    /// How far it backs out (a share of its length, at least the least; units), how fast (units per second), the most seconds that takes, and
    /// how long the heading it got stuck on is avoided (seconds).
    /// </summary>
    const float UnstickShare = 0.6f, LeastUnstick = 50, UnstickSpeed = 35, UnstickSeconds = 3, BlockedSeconds = 6;
    /// <summary>
    /// How near the point it backs to counts as there (units).
    /// </summary>
    const float UnstickDone = 15;
    /// <summary>
    /// How far round the heading it got stuck on counts as that heading (radians, about 35 degrees).
    /// </summary>
    const float BlockedArc = 0.6f;
    /// <summary>
    /// What a cell costs that the map has not worked out yet and no budget is left to (as open ground of that many units), and the blocks a
    /// look may work out on the simulation's thread.
    /// </summary>
    const float UnknownCost = 2;
    public const int BlockBudget = 4;

    /// <summary>
    /// How far along <paramref name="dir"/> from the front of a body <paramref name="half"/> wide the ground is open, up to
    /// <paramref name="length"/> (units), its mean cost on the way and the roughest cell's along its middle within <see cref="RoughReach"/> (1: open flat ground).
    /// Unknown cells are worked out while <paramref name="budget"/> lasts (a block each), else taken as rough open ground.
    /// </summary>
    public static (float Free, float Cost, float Roughest) Probe(GroundMap? map, Vector2 from, Vector2 dir, float length, float half, ref int budget)
    {
        if (map is null) return (length, 1, 1);

        var side = new Vector2(dir.Y, -dir.X) * half;
        int lanes = Math.Max(1, (int)MathF.Ceiling(half / GroundMap.Cell));
        int steps = Math.Max(1, (int)MathF.Ceiling(length / GroundMap.Cell));
        float cost = 0, roughest = 1;
        int counted = 0;
        for (int i = 1; i <= steps; i++)
        {
            var p = from + dir * (i * length / steps);
            for (int s = -lanes; s <= lanes; s++)
            {
                var q = p + side * (s / (float)lanes);
                float c = CostAt(map, q, ref budget);
                if (c < 0) return (MathF.Max(0, (i - 1) * length / steps), counted > 0 ? cost / counted : 1, roughest);

                cost += c;
                counted++;
                // Along its middle only, as a planned route's driver reads its path's cells: the worst cell anywhere under its width held a
                // vehicle to a crawl beside every rough patch.
                if (s == 0 && i * length / steps <= RoughReach) roughest = MathF.Max(roughest, c);
            }
        }

        return (length, counted > 0 ? cost / counted : 1, roughest);
    }

    /// <summary>
    /// How far ahead the roughest ground sets the speed (units).
    /// </summary>
    const float RoughReach = 250;
    /// <summary>
    /// The share of its brakes a vehicle counts on to stop short of closed ground.
    /// </summary>
    internal const float BrakeShare = 0.4f;

    /// <summary>
    /// The fastest <paramref name="v"/> goes on a way open for <paramref name="free"/> (it stops short of what closes it) whose roughest ground
    /// costs <paramref name="roughest"/> (its top speed over that's root, as a planned route's driver takes it): driven blind at its top speed,
    /// it crashed into what the ground map had as rough. Pressed by hostiles at its side, it takes the risk of rough ground at
    /// <see cref="Pressed"/> at least, never that of closed ground.
    /// </summary>
    public static float Safe(Vehicle v, float free, float roughest, bool pressed = false)
    {
        if (v.Combat is { } state) (state.Free, state.Roughest) = (free, roughest);
        float rough = v.Definition.TopSpeed / MathF.Sqrt(MathF.Max(1, roughest / RoughFree));
        if (pressed) rough = MathF.Max(rough, MathF.Min(Pressed, v.Definition.TopSpeed));
        // Closed ground ahead (an edge, a wall) is never taken faster than it stops for: pressed past it, it drove off a 6 m ledge.
        return MathF.Max(Crawl, MathF.Min(rough, MathF.Sqrt(2 * v.Definition.Braking * BrakeShare * MathF.Max(free, 0))));
    }

    /// <summary>
    /// The least speed asked (units per second): enough to count as trying, so a vehicle whose every way looks closed pushes, gets nowhere and
    /// backs out (<see cref="Watch"/>). Asked for nothing, it stood boxed in while a crowd broke it.
    /// </summary>
    const float Crawl = TryingSpeed;
    public const float Least = Crawl;
    /// <summary>
    /// The least speed asked with hostiles at its side (<paramref name="pressed"/>; units per second): over rough ground too, faster than a
    /// running man. Held to the rough ground's crawl, it was walked beside and struck all the way.
    /// </summary>
    const float Pressed = 100;
    /// <summary>
    /// The roughness (a cell's cost over open flat ground's) taken at the top speed in a fight: held to a planned route's caution, the AI
    /// asked 7-9 m/s of a 12.5 m/s vehicle and made 4.5 on average, as fast as the guards run.
    /// </summary>
    const float RoughFree = 2;

    /// <summary>
    /// A cell's cost in open flat ground's units (-1: closed).
    /// </summary>
    internal static float CostAt(GroundMap map, Vector2 q, ref int budget)
    {
        byte cost;
        if (!map.TryAt(q.X, q.Y, out cost))
        {
            if (budget <= 0) return UnknownCost;

            budget--;
            cost = map.CellAt(GroundMap.CellOf(q.X), GroundMap.CellOf(q.Y)).Cost;
        }

        return cost == GroundMap.Closed ? -1 : cost / GroundMap.Unit;
    }

    /// <summary>
    /// Whether <paramref name="heading"/> (radians, atan2 of x over z) is the one it got stuck on, still avoided.
    /// </summary>
    public static bool Blocked(World world, CombatState state, float heading) =>
        world.Tick < state.BlockedUntil && MathF.Abs(Angle(heading - state.BlockedHeading)) < BlockedArc;

    /// <summary>
    /// The plan this tick when the vehicle has to get unstuck (null: the mode's own): it backs out (or drives out, stuck backing) once it
    /// pushed for <see cref="StallSeconds"/> without getting anywhere, for <see cref="UnstickSeconds"/> at most or until there.
    /// </summary>
    public static CombatPlan? Watch(World world, Vehicle v, CombatState state, CombatPlan plan, GroundMap? map, float dt)
    {
        var at = new Vector2(v.Position.X, v.Position.Z);
        if (world.Tick < state.UnstickUntil)
        {
            if (Vector2.Distance(at, state.UnstickTo) > UnstickDone)
                return new CombatPlan(state.UnstickTo, UnstickSpeed, Backing(v, state.UnstickTo), CombatIntent.Unstick);

            state.UnstickUntil = long.MinValue;
        }

        bool trying = plan.Speed >= TryingSpeed && !v.Held;
        state.Stalled = trying && MathF.Abs(v.Speed) < NowhereSpeed ? state.Stalled + dt : MathF.Max(0, state.Stalled - dt);
        if (state.Stalled < (v.Touching ? TouchStallSeconds : StallSeconds)) return null;

        state.Stalled = 0;
        var forward = Vector2.Normalize(new Vector2(v.Forward.X, v.Forward.Z) + new Vector2(0, 1e-6f));
        var going = plan.Reverse ? -forward : forward;
        float distance = MathF.Max(LeastUnstick, UnstickShare * v.Definition.Size.Z);
        state.UnstickTo = at - going * distance;
        state.UnstickUntil = world.Tick + (long)(UnstickSeconds / dt);
        state.BlockedHeading = MathF.Atan2(plan.Point.X - at.X, plan.Point.Y - at.Y);
        state.BlockedUntil = world.Tick + (long)(BlockedSeconds / dt);
        state.Intent = CombatIntent.Unstick;
        if (CombatTrace.On) CombatTrace.State(world, v, "ai-unstick", null);
        return new CombatPlan(state.UnstickTo, UnstickSpeed, !plan.Reverse, CombatIntent.Unstick);
    }

    /// <summary>
    /// Whether <paramref name="point"/> lies behind the vehicle's middle.
    /// </summary>
    static bool Backing(Vehicle v, Vector2 point) =>
        Vector2.Dot(point - new Vector2(v.Position.X, v.Position.Z), new Vector2(v.Forward.X, v.Forward.Z)) < 0;

    /// <summary>
    /// An angle brought into -pi..pi.
    /// </summary>
    public static float Angle(float a)
    {
        while (a > MathF.PI) a -= 2 * MathF.PI;
        while (a < -MathF.PI) a += 2 * MathF.PI;
        return a;
    }
}
