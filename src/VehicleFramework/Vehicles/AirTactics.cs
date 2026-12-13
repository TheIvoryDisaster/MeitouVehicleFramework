using System.Numerics;
using Meitou.Simulation.Combat;

namespace VehicleFramework.Vehicles;

/// <summary>
/// What the combat AI asks of a pilot besides its point and speed (<see cref="VehicleRoute.Tactic"/>): the height its skids keep over the
/// ground (units). Set with the steer every tick while the AI flies it (<see cref="FlightPilot"/>'s tactical flight); not saved, as the steer.
/// </summary>
internal readonly record struct FlightTactic(float Height);

/// <summary>
/// The air vehicle's combat mode (<see cref="CombatChoice"/>): one that can attack assaults while armoured and over
/// <see cref="CombatChoice.AssaultHealth"/> of its health (held to <see cref="CombatChoice.AssaultHold"/>), keeps its range under that, and
/// leaves (<see cref="CombatMode.AirEvade"/>) once its health comes within <see cref="LeaveMargin"/> of its break: broken in the air it loses
/// power and comes down among its enemies, which loses the crew, so it stops fighting before that. One that cannot attack evades.
/// </summary>
internal static class AirChoice
{
    /// <summary>
    /// How far over the share of health it breaks under (<see cref="VehicleDefinition.BrokenAt"/>) it leaves the fight (a share of its health).
    /// </summary>
    public const float LeaveMargin = 0.05f;

    public static (CombatMode Mode, string Why) Choose(Vehicle v, CombatMode current)
    {
        if (!CombatChoice.CanAttack(v)) return (CombatMode.AirEvade, "no turret worked");

        float health = CombatChoice.Health(v), breaks = 1 - v.Definition.BrokenAt;
        if (health <= breaks + LeaveMargin) return (CombatMode.AirEvade, "health near its break");

        bool armoured = v.Definition.Armoured;
        float line = current == CombatMode.AirAssault ? CombatChoice.AssaultHold : CombatChoice.AssaultHealth;
        if (armoured && health > line) return (CombatMode.AirAssault, "armoured and healthy");

        return (CombatMode.AirRange, !armoured ? "no armour" : "health low");
    }
}

/// <summary>
/// The air modes' planners (<see cref="CombatMode.AirAssault"/>, <see cref="CombatMode.AirRange"/>, <see cref="CombatMode.AirEvade"/>) and
/// what they share: the orbit (<see cref="Orbit"/>, round a point with the side its worked guns face toward the middle) and the reach of the
/// hostiles that shoot (<see cref="Danger"/>: a crossbow's or a manned turret's bolt by its height factor). Melee can't reach a vehicle in
/// the air: only what shoots hurts it, so the modes go by that. Every plan moves: a vehicle hanging still over a crossbow is its easiest mark.
/// A plan's height is over the ground (<see cref="FlightTactic"/>); figures of speed and room come from the definition (its top speed, lean,
/// turn rate and sweep), so a helicopter and an airship each fly them as they can.
/// </summary>
internal static class AirTactics
{
    public static CombatPlan? Plan(in TacticContext c) => c.State.Mode switch
    {
        CombatMode.AirAssault => AirAssault.Plan(c),
        CombatMode.AirRange => AirRange.Plan(c),
        CombatMode.AirEvade => AirEvade.Plan(c),
        _ => null,
    };

    /// <summary>
    /// How far ahead of the vehicle the steered point lies (units: the pilot brakes for a point nearer than its stopping way).
    /// </summary>
    const float PointAhead = 600;
    /// <summary>
    /// The orbit: the share of its lean (or of its turn rate, for an airship) the turn round it takes at most, how hard it closes onto the circle
    /// (per share of the radius off it) and the most it turns in toward it (as a share of the tangent; out, at most <see cref="MostOut"/>), and how
    /// far ahead on the circle (seconds of its speed, at least <see cref="LeastLead"/> units) a shy orbit looks for danger.
    /// </summary>
    const float TurnShare = 0.6f, RadialGain = 1.5f, MostIn = 4, MostOut = 1, LeadSeconds = 3, LeastLead = 100;
    /// <summary>
    /// The seconds a shy orbit keeps its way round after turning back, and how much farther out (a share of the radius each step, at most
    /// <see cref="PushSteps"/> steps) it goes when both ways round lead into danger.
    /// </summary>
    const float ReverseSeconds = 4, PushShare = 0.25f;
    const int PushSteps = 6;
    /// <summary>
    /// The room kept past a bolt's reach (units), and the height a shooter's bolt leaves from over its feet (units).
    /// </summary>
    const float DangerMargin = 60, ShooterBarrel = 15;
    /// <summary>
    /// How far ahead a plan looks for what stands taller than it flies (units).
    /// </summary>
    const float TallLook = 400;
    /// <summary>
    /// How fast the middle of an orbit follows the hostiles (units per second).
    /// </summary>
    public const float CentreSpeed = 50;
    /// <summary>
    /// How far from where a mode began the middle it circles may go (units).
    /// </summary>
    const float Leash = 300;
    /// <summary>
    /// The most hostiles that shoot that are kept in mind.
    /// </summary>
    const int MostShooters = 32;

    [ThreadStatic] static Shooter[]? t_shooters;

    /// <summary>
    /// A hostile that shoots: where its bolt leaves from (world) and its weapon's range (units, before the height factor).
    /// </summary>
    readonly record struct Shooter(Vector3 From, float Range);

    /// <summary>
    /// The hostiles of the picture that shoot (a crossbow in hand, or manning a turret), into a scratch buffer of this thread.
    /// </summary>
    static ReadOnlySpan<Shooter> Shooters(in TacticContext c)
    {
        var buffer = t_shooters ??= new Shooter[MostShooters];
        var table = c.World.Characters;
        var combat = c.World.SystemOf<CombatSystem>();
        int n = 0;
        for (int i = 0; i < c.Picture.Count && n < buffer.Length; i++)
        {
            ref readonly var h = ref c.Picture.Hostiles[i];
            if (!h.Ranged || table.Cold(h.Slot) is not { } cold) continue;

            var at = table.Next[h.Slot].Position;
            if (cold.Gunning is { } key && combat?.TurretOf(key) is { } turret && combat.TurretGuns?.Get(turret.BuildingId) is { } gun)
                buffer[n++] = new Shooter(turret.Position, gun.Gun.Range);
            else if (cold.Fighter?.Crossbow is { } crossbow)
                buffer[n++] = new Shooter(at + new Vector3(0, ShooterBarrel, 0), crossbow.Stats.Range);
        }

        return buffer.AsSpan(0, n);
    }

    /// <summary>
    /// How many of <paramref name="shooters"/> reach (world x, z) <paramref name="p"/> at <paramref name="height"/> over the ground there: their
    /// bolt's range by its height factor (a bolt shot upward falls short), and <see cref="DangerMargin"/>.
    /// </summary>
    static int Danger(World world, ReadOnlySpan<Shooter> shooters, Vector2 p, float height)
    {
        float y = Ground(world, p) + height;
        int n = 0;
        foreach (var s in shooters)
        {
            float reach = s.Range * RangedFormulas.HeightFactor(s.From.Y, y) + DangerMargin;
            if (Vector3.DistanceSquared(s.From, new Vector3(p.X, y, p.Y)) < reach * reach) n++;
        }

        return n;
    }

    /// <summary>
    /// Whether something stands on the way from <paramref name="from"/> along <paramref name="dir"/> (<see cref="TallLook"/> ahead, a survey
    /// cell apart) taller than <paramref name="height"/> less half its clearance: its pilot would climb over it, out of the fight (a spire went
    /// 200 m up), so the plan turns away instead. What the survey does not know yet counts as open.
    /// </summary>
    static bool Tall(World world, Vehicle v, Vector2 from, Vector2 dir, float height)
    {
        if (world.SystemOf<VehicleSystem>()?.Survey is not { } survey) return false;

        float most = height - v.Definition.Flight!.Clearance / 2;
        for (float s = FlightSurvey.Cell; s <= TallLook; s += FlightSurvey.Cell)
        {
            var p = from + dir * s;
            if (survey.Top(p.X, p.Y, world.Tick) is { } top && top - Ground(world, p) > most) return true;
        }

        return false;
    }

    public static float Ground(World world, Vector2 p) => MathF.Max(world.Walkability.TerrainHeight(p.X, p.Y), Meitou.Data.World.WorldWater.Height);

    /// <summary>
    /// The fastest it goes round a circle of <paramref name="radius"/> (units per second): what its lean holds there, or for an airship (which
    /// turns its nose to turn) its turn rate, each by <see cref="TurnShare"/>.
    /// </summary>
    static float RoundSpeed(Vehicle v, float radius)
    {
        var flight = v.Definition.Flight!;
        return flight.Gas is not null
            ? TurnShare * flight.TurnRate * radius
            : MathF.Sqrt(TurnShare * VehiclePhysics.Gravity * MathF.Tan(flight.MaxTilt) * radius);
    }

    /// <summary>
    /// The least radius it circles at: its sweep twice over (an airship's bag needs its room).
    /// </summary>
    public static float LeastRadius(Vehicle v) => 2 * v.Definition.Flight!.Sweep;

    /// <summary>
    /// A heading as an angle (radians; 0 along +z, as the vehicles' yaw).
    /// </summary>
    static float Angle(Vector2 d) => MathF.Atan2(d.X, d.Y);

    /// <summary>
    /// The way round <paramref name="radial"/> (from the middle out to the vehicle) whose worked turrets face the middle best: 1 turning one way,
    /// -1 the other; <paramref name="kept"/> on a tie (both sides armed alike).
    /// </summary>
    static float GunSide(Vehicle v, Vector2 radial, float kept)
    {
        float toMiddle = Angle(-radial), best = 0, side = kept;
        float[] sides = [kept, -kept];
        foreach (float s in sides)
        {
            float heading = Angle(s * Perp(radial)), score = 0;
            for (int seat = 0; seat < v.Riders.Length; seat++)
                if (v.Mans(seat) && v.Definition.Seats[seat].Turret is { } turret) score += MathF.Max(0, MathF.Cos(heading + turret.Yaw - toMiddle));
            if (score > best + 1e-3f) (best, side) = (score, s);
        }

        return side;
    }

    /// <summary>
    /// <paramref name="d"/> turned a quarter round (the tangent of a circle whose radial it is).
    /// </summary>
    static Vector2 Perp(Vector2 d) => new(d.Y, -d.X);

    /// <summary>
    /// The middle an orbit goes round now: the one it had, moved toward <paramref name="want"/> at <see cref="CentreSpeed"/> at most, and never
    /// farther than <see cref="Leash"/> from where the mode began (<see cref="CombatState.Anchor"/>): it lets the enemy come to it rather than
    /// chase them into their town, where it flew high over the roofs and its bolts met walls. A mode's first look takes it as it is. Kept in
    /// <see cref="CombatState.Hold"/>.
    /// </summary>
    public static Vector2 Follow(in TacticContext c, Vector2 want, bool fresh)
    {
        var state = c.State;
        if (fresh) state.Anchor = c.At;
        var off = want - state.Anchor;
        if (off.Length() > Leash) want = state.Anchor + Vector2.Normalize(off) * Leash;
        if (fresh) return state.Hold = want;

        var to = want - state.Hold;
        float most = CentreSpeed * VehicleCombat.LookTicks * c.World.TickSeconds;
        state.Hold += to.Length() > most ? Vector2.Normalize(to) * most : to;
        return state.Hold;
    }

    /// <summary>
    /// Round <paramref name="centre"/> at <paramref name="radius"/> and <paramref name="height"/>, at <paramref name="speed"/> at most (what its
    /// turn there allows; faster on its way in from far), the side its worked guns face toward the middle (<see cref="GunSide"/>, chosen as the
    /// mode starts and kept, <see cref="CombatState.Side"/>). A <paramref name="shy"/> one turns back where its way round runs into a shooter's
    /// reach, and goes farther out where both ways do (to <paramref name="widest"/> at most: farther, its guns reached nobody and the fight
    /// ended with nothing done).
    /// </summary>
    public static CombatPlan Orbit(in TacticContext c, Vector2 centre, float radius, float height, float speed, float approach, CombatIntent intent,
        bool shy, bool fresh, float widest = float.MaxValue)
    {
        var state = c.State;
        var v = c.Vehicle;
        var at = c.At;
        var rel = at - centre;
        float d = rel.Length();
        var radial = d > 1 ? rel / d : Perp(c.Forward);
        if (fresh) state.Side = GunSide(v, radial, state.Side);

        if (shy)
        {
            var shooters = Shooters(c);
            if (shooters.Length > 0)
            {
                float lead = MathF.Max(LeastLead, LeadSeconds * speed);
                var world = c.World;
                int push = 0;
                while (push < PushSteps && radius * (1 + (push + 1) * PushShare) <= widest && Bad(world, shooters, centre, radial, radius * (1 + push * PushShare), state.Side, lead, height)
                       && Bad(world, shooters, centre, radial, radius * (1 + push * PushShare), -state.Side, lead, height)) push++;
                radius *= 1 + push * PushShare;
                if (Bad(world, shooters, centre, radial, radius, state.Side, lead, height) && !Bad(world, shooters, centre, radial, radius, -state.Side, lead, height)
                    && c.World.Tick >= state.HoldUntil)
                    (state.Side, state.HoldUntil) = (-state.Side, c.World.Tick + c.Ticks(ReverseSeconds));
            }
        }

        var dir = Round(radial, state.Side, d, radius);
        // Its way round runs into something taller than it flies: round the other way, if that way is clear.
        if (c.World.Tick >= state.HoldUntil && Tall(c.World, v, at, dir, height) && !Tall(c.World, v, at, Round(radial, -state.Side, d, radius), height))
        {
            (state.Side, state.HoldUntil) = (-state.Side, c.World.Tick + c.Ticks(ReverseSeconds));
            dir = Round(radial, state.Side, d, radius);
        }

        float round = MathF.Min(speed, RoundSpeed(v, radius));
        // From far it heads in at its approach speed, coming down to the speed round as it reaches the circle.
        float pace = d > 2 * radius ? approach : round + (approach - round) * Math.Clamp((d - radius) / radius, 0, 1);
        return new CombatPlan(at + dir * PointAhead, MathF.Max(round, pace), false, intent, height);
    }

    /// <summary>
    /// The way to fly to go round <paramref name="side"/> on a circle of <paramref name="radius"/> from <paramref name="d"/> off its middle
    /// (<paramref name="radial"/> out to the vehicle): along it, turned in or out toward it by how far off it is.
    /// </summary>
    static Vector2 Round(Vector2 radial, float side, float d, float radius)
    {
        float off = Math.Clamp(RadialGain * (d - radius) / radius, -MostOut, MostIn);
        return Vector2.Normalize(side * Perp(radial) - radial * off);
    }

    /// <summary>
    /// Whether going round <paramref name="centre"/> at <paramref name="r"/> the <paramref name="side"/> way leads into a shooter's reach: the
    /// circle's point by the vehicle, or the one <paramref name="lead"/> on.
    /// </summary>
    static bool Bad(World world, ReadOnlySpan<Shooter> shooters, Vector2 centre, Vector2 radial, float r, float side, float lead, float height) =>
        Danger(world, shooters, centre + GroundTactics.Rotate(radial, side * lead / r) * r, height) > 0 || Danger(world, shooters, centre + radial * r, height) > 0;

    /// <summary>
    /// The middle of the hostiles whose fight is with the vehicle (its riders their target, or besieging it), each counted alike; the picture's
    /// middle without any. The picture's own middle weighs the nearest most: circled, it drew the vehicle on toward whoever stood ahead of it,
    /// into the town behind them.
    /// </summary>
    public static Vector2 Threats(in TacticContext c)
    {
        var p = c.Picture;
        Vector2 sum = Vector2.Zero;
        int n = 0;
        for (int i = 0; i < p.Count; i++)
            if (p.Hostiles[i].Targets || p.Hostiles[i].Besieges) (sum, n) = (sum + p.Hostiles[i].At, n + 1);

        return n > 0 ? sum / n : p.Centre;
    }

    /// <summary>
    /// The least reach of the turrets worked now as their height factor gives it from <paramref name="height"/> over hostiles on the ground
    /// (units; a bolt shot downward flies farther, <see cref="RangedFormulas.InRange"/>).
    /// </summary>
    public static float Reach(World world, Vehicle v, float height) =>
        GroundTactics.TurretReach(world, v) * MathF.Sqrt(RangedFormulas.HeightFactor(height + ShooterBarrel, 1e-3f));

    /// <summary>
    /// The away heading from the threats (the vehicle's nose's way when it stands on them) that leads out of the shooters' reach soonest: of
    /// <see cref="Headings"/> headings, the one most away whose point <see cref="FleeLook"/> ahead is reached by the fewest shooters, the one held
    /// (<see cref="CombatState.Hold"/>) a little preferred.
    /// </summary>
    public static Vector2 Away(in TacticContext c, float height, Vector2 keep)
    {
        var shooters = Shooters(c);
        var away = GroundTactics.Away(c);
        var best = away;
        float bestScore = float.MinValue;
        for (int k = 0; k < Headings; k++)
        {
            float heading = k * MathF.Tau / Headings;
            var dir = new Vector2(MathF.Sin(heading), MathF.Cos(heading));
            float score = Vector2.Dot(dir, away) + KeepWeight * Vector2.Dot(dir, keep) - DangerWeight * Danger(c.World, shooters, c.At + dir * FleeLook, height)
                - (Tall(c.World, c.Vehicle, c.At, dir, height) ? TallWeight : 0);
            if (score > bestScore) (best, bestScore) = (dir, score);
        }

        return best;
    }

    const int Headings = 16;
    const float FleeLook = 400, KeepWeight = 0.3f, DangerWeight = 0.5f, TallWeight = 1;
}

/// <summary>
/// <see cref="CombatMode.AirAssault"/>: low and close, round the hostiles that hurt it, so its gunners shoot from near and along its turn (an
/// orbit keeps the middle where a side's gun bears and still relative to the body, which a turret's steady aim needs). It circles the
/// shooters nearest the crowd first (melee can't reach it; they can), else the crowd's middle, at <see cref="Radius"/> and
/// <see cref="Height"/>, never hanging still.
/// </summary>
internal static class AirAssault
{
    /// <summary>
    /// The height over the ground (units: well over a crowd's heads and blows, near enough for its bolts), the radius round the middle (units; at
    /// least <see cref="AirTactics.LeastRadius"/>), its share of its top speed round it and on its way in, and how far from the crowd's middle a
    /// shooter is still the middle it circles (units).
    /// </summary>
    const float Height = 200, Radius = 130, RoundShare = 0.5f, InShare = 0.8f, Hunt = 600;
    /// <summary>
    /// How far over the ground a shooter stands to count as up on something (units).
    /// </summary>
    const float Raised = 30;

    public static CombatPlan Plan(in TacticContext c)
    {
        var v = c.Vehicle;
        bool fresh = c.State.HoldUntil == long.MinValue;
        if (fresh) c.State.HoldUntil = c.World.Tick;
        var centre = AirTactics.Follow(c, Target(c), fresh);
        float radius = MathF.Max(Radius, AirTactics.LeastRadius(v));
        float top = v.Definition.TopSpeed;
        return AirTactics.Orbit(c, centre, radius, Height, RoundShare * top, InShare * top, CombatIntent.Orbit, shy: false, fresh);
    }

    /// <summary>
    /// What it circles: the nearest hostile with a crossbow in hand within <see cref="Hunt"/> of the threats' middle
    /// (<see cref="AirTactics.Threats"/>), else that middle. Only one on the ground: one on a wall or a roof (or at a turret) stands behind
    /// its parapet, where the bolts met stone and the circle hugged the wall in its reach.
    /// </summary>
    static Vector2 Target(in TacticContext c)
    {
        var p = c.Picture;
        var middle = AirTactics.Threats(c);
        Vector2 best = middle;
        float nearest = float.MaxValue;
        for (int i = 0; i < p.Count; i++)
        {
            ref readonly var h = ref p.Hostiles[i];
            if (!h.Ranged || Vector2.Distance(h.At, middle) > Hunt || c.World.Characters.Cold(h.Slot) is not { Gunning: null }
                || c.World.Characters.Next[h.Slot].Position.Y - AirTactics.Ground(c.World, h.At) > Raised) continue;
            if (h.Gap < nearest) (best, nearest) = (h.At, h.Gap);
        }

        return best;
    }
}

/// <summary>
/// <see cref="CombatMode.AirRange"/>: high and farther out, round the crowd's leading edge (the picture's middle weighs the near ones most) at
/// a radius its turrets reach from, turning back or going wider where its way runs into a shooter's reach: its gunners work the front of the
/// enemy while their bolts fall short, and it backs off as they come on (the middle moves with them).
/// </summary>
internal static class AirRange
{
    /// <summary>
    /// The height over the ground (units: from 30 m over its targets its bolts get the most from it and theirs the least), the radius as a
    /// share of its turrets' reach from there (at least <see cref="AirTactics.LeastRadius"/>) and the widest it goes from shooters, and its share of its top speed round it and on
    /// its way in.
    /// </summary>
    const float Height = 320, ReachShare = 0.55f, WidestShare = 0.9f, RoundShare = 0.3f, InShare = 0.7f;

    public static CombatPlan Plan(in TacticContext c)
    {
        var v = c.Vehicle;
        bool fresh = c.State.HoldUntil == long.MinValue;
        if (fresh) c.State.HoldUntil = c.World.Tick;
        var centre = AirTactics.Follow(c, AirTactics.Threats(c), fresh);
        float reach = AirTactics.Reach(c.World, v, Height);
        float flat = MathF.Sqrt(MathF.Max(0, reach * reach - Height * Height));
        float radius = MathF.Max(ReachShare * flat, AirTactics.LeastRadius(v));
        float top = v.Definition.TopSpeed;
        return AirTactics.Orbit(c, centre, radius, Height, RoundShare * top, InShare * top, CombatIntent.Orbit, shy: true, fresh, WidestShare * flat);
    }
}

/// <summary>
/// <see cref="CombatMode.AirEvade"/>: away from the threats at full speed and high, out of the shooters' reach soonest, holding its heading a
/// while, until nobody fights it (the AI then lets it go and it hovers where it is: it is far from them, and it lands nowhere near them).
/// </summary>
internal static class AirEvade
{
    /// <summary>
    /// The least height over the ground (units; its cruise height if higher) and the seconds a heading is held.
    /// </summary>
    const float Height = 320, HoldSeconds = 3;
    /// <summary>
    /// How far ahead the point it flies at lies (units: far past its stopping way, so it goes at its top speed).
    /// </summary>
    const float FleeAhead = 3000;

    public static CombatPlan Plan(in TacticContext c)
    {
        var state = c.State;
        var v = c.Vehicle;
        float height = MathF.Max(Height, v.Definition.Flight!.CruiseHeight);
        bool held = c.World.Tick < state.HoldUntil;
        var keep = held ? state.Hold : Vector2.Zero;
        var dir = AirTactics.Away(c, height, keep);
        if (!held) (state.Hold, state.HoldUntil) = (dir, c.World.Tick + c.Ticks(HoldSeconds));
        return new CombatPlan(c.At + dir * FleeAhead, v.Definition.TopSpeed, false, CombatIntent.Flee, height);
    }
}
