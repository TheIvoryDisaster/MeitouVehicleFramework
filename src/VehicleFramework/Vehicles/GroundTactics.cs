using System.Numerics;
using Meitou.Simulation.Combat;

namespace VehicleFramework.Vehicles;

/// <summary>
/// What a mode's planner sees: the world, the vehicle, its combat state and picture, and the ground map of what it gets over (null: none).
/// </summary>
internal readonly record struct TacticContext(World World, Vehicle Vehicle, CombatState State, CombatPicture Picture, GroundMap? Map)
{
    public Vector2 At => new(Vehicle.Position.X, Vehicle.Position.Z);
    public Vector2 Forward => Vector2.Normalize(new Vector2(Vehicle.Forward.X, Vehicle.Forward.Z) + new Vector2(0, 1e-6f));
    public long Ticks(float seconds) => (long)MathF.Round(seconds / World.TickSeconds);
}

/// <summary>
/// The ground modes' planners (<see cref="CombatMode.GroundAssault"/>, <see cref="CombatMode.GroundRange"/>,
/// <see cref="CombatMode.GroundEvade"/>) and the heading choice they share: a fan of headings round the vehicle, each scored by how well it goes
/// the way the mode wants, how far the ground is open along it and how rough it is, the hostiles in its way, and keeping to the heading it
/// had (<see cref="Choose"/>). Every plan moves: the AI never parks a vehicle in a fight.
/// </summary>
internal static class GroundTactics
{
    /// <summary>
    /// The plan of the vehicle's mode; a walker's minds its balance (<see cref="Steady"/>) and its footing (<see cref="Footing"/>), its fight
    /// laid in an open area (<see cref="CombatArena"/>).
    /// </summary>
    public static CombatPlan? Plan(in TacticContext c)
    {
        var plan = c.State.Mode switch
        {
            CombatMode.GroundAssault or CombatMode.MechAssault => GroundAssault.Plan(c),
            CombatMode.GroundRange or CombatMode.MechRange => GroundRange.Plan(c),
            CombatMode.GroundEvade or CombatMode.MechEvade => GroundEvade.Plan(c),
            _ => (CombatPlan?)null,
        };
        if (plan is not { } planned) return null;
        // Wheels keep their own probes and no open area: laid in one, they made one pass a run and broke out for the rest (stage 5).
        if (c.Vehicle.Walk is not { } walk) return planned;

        return Footing(c, Arc(c, Steady(c, walk, planned)));
    }

    /// <summary>
    /// A walker's plan kept on open ground (<see cref="WalkerGround"/>): first out to an open area as its fight starts and back into it after a
    /// manoeuvre took it out, and regaining open ground when it stands on closed ground or its plan has no open way.
    /// </summary>
    static CombatPlan Footing(in TacticContext c, CombatPlan plan)
    {
        var state = c.State;
        CombatArena.Ask(c);
        (state.OnOpen, state.OpenAhead) = (WalkerGround.OnOpen(c), WalkerGround.Ahead(c));
        if (!state.OnOpen) return WalkerGround.Regain(c);

        if (CombatArena.Gather(c, plan) is { } gather) return gather;

        return WalkerGround.Constrain(c, plan) ?? WalkerGround.Regain(c);
    }

    /// <summary>
    /// How near the nearest hostile a walker keeps walking instead of turning on the spot (units), and how far off its nose it aims then
    /// (radians: the driver pivots from 0.5). Standing and turning among them, its feet landed on rough ground under the turn and it fell
    /// (3 of 4 falls in the balance trace).
    /// </summary>
    const float ArcWithin = CombatPicture.Middle, ArcMost = 0.45f;

    /// <summary>
    /// A walker near hostiles goes forward in an arc toward its plan's point rather than standing to turn or backing, unless the ground
    /// ahead closes: then it turns where it stands.
    /// </summary>
    static CombatPlan Arc(in TacticContext c, CombatPlan plan)
    {
        if (c.Picture.Nearest > ArcWithin || OpenAhead(c) < WalkerShortWay) return plan;

        var to = plan.Point - c.At;
        float length = MathF.Max(to.Length(), c.Vehicle.Definition.Size.Z);
        float nose = MathF.Atan2(c.Forward.X, c.Forward.Y);
        float off = GroundFeel.Angle(MathF.Atan2(to.X, to.Y) - nose);
        if (!plan.Reverse && MathF.Abs(off) <= ArcMost) return plan;

        float heading = nose + Math.Clamp(off, -ArcMost, ArcMost);
        return plan with { Point = c.At + new Vector2(MathF.Sin(heading), MathF.Cos(heading)) * length, Reverse = false };
    }

    /// <summary>
    /// The balance a walker lost over which it steadies itself, and under which it goes back to its mode, and its share of its top speed
    /// meanwhile. A fall is the worst a fight can bring it: a reserve is kept. Steadied from 0.2 at full speed, it ran through the crowd, its
    /// feet met more of them and it fell more often (4 of 5 runs, against 1 of 3).
    /// </summary>
    const float SteadyFrom = 0.45f, SteadyTo = 0.2f, SteadyShare = 0.6f;

    /// <summary>
    /// A walker whose balance runs low (<see cref="WalkState.Balance"/>) leaves the crowd at an easy pace until it has it back: each foot that
    /// meets somebody and every blow cost it some. Its mode starts afresh then.
    /// </summary>
    static CombatPlan Steady(in TacticContext c, WalkState walk, CombatPlan plan)
    {
        var state = c.State;
        bool was = state.Steadying;
        state.Steadying = walk.Balance > SteadyFrom || was && walk.Balance > SteadyTo;
        if (!state.Steadying)
        {
            if (was) (state.Phase, state.HoldUntil) = (CombatIntent.None, long.MinValue);
            return plan;
        }

        if (!was)
        {
            (state.Phase, state.HoldUntil) = (CombatIntent.None, long.MinValue);
            if (CombatTrace.On) CombatTrace.State(c.World, c.Vehicle, "ai-steady", null);
        }

        var away = GroundEvade.Plan(c);
        return away with { Speed = MathF.Min(away.Speed, c.Vehicle.Definition.TopSpeed * SteadyShare), Intent = CombatIntent.Steady };
    }

    /// <summary>
    /// How far the ground is open along the nose (units, up to <see cref="WalkerShortWay"/>).
    /// </summary>
    static float OpenAhead(in TacticContext c)
    {
        int budget = GroundFeel.BlockBudget;
        var from = c.At + c.Forward * (c.Vehicle.Definition.Size.Z / 2);
        return GroundFeel.Probe(c.Map, from, c.Forward, WalkerShortWay, c.Vehicle.Definition.HalfWidth, ref budget).Free;
    }

    /// <summary>
    /// The headings looked at, how far along each the ground is probed (units), and the gap kept past the body's half width for hostiles in the
    /// way (units).
    /// </summary>
    const int Headings = 16;
    public const float ProbeLength = 400;
    public const float WayMargin = 30;
    /// <summary>
    /// How near a new heading's cosine to the held one's it counts as the same heading (about 25 degrees off): the hold goes on.
    /// </summary>
    public const float SameHeading = 0.9f;
    /// <summary>
    /// How far ahead the hostiles in a heading's way are counted (units).
    /// </summary>
    const float WayLength = 250;
    /// <summary>
    /// A way closed this near ahead (units: an edge or a wall at its nose) and what that costs a heading's score: as an open share alone,
    /// a heading the mode wanted won over open ones and drove it off a ledge.
    /// </summary>
    const float ShortWay = 80, ShortWeight = 3;
    /// <summary>
    /// The same for a walker, whose closed ground is a slope its feet don't hold, not a wall it pushes against: it walked onto it at the
    /// least speed and fell (most falls of MA1 and MA2r). Far enough to turn before it, and no other weight outweighs it.
    /// </summary>
    const float WalkerShortWay = 160, WalkerShortWeight = 10;
    /// <summary>
    /// The weights of a heading's score: going the way wanted, open ground (share of the probe), roughness (per unit over open flat ground,
    /// at most <see cref="RoughMost"/>), each hostile in the way, the heading it got stuck on, keeping its nose's way, keeping the heading
    /// held.
    /// </summary>
    const float WantWeight = 2, OpenWeight = 1.5f, RoughWeight = 0.4f, RoughMost = 3, CrowdWeight = 0.5f, BlockedWeight = 3, NoseWeight = 0.4f,
        KeepWeight = 0.6f;

    /// <summary>
    /// The best heading for <paramref name="want"/> (a unit vector; zero: any), with <paramref name="crowd"/> how much the hostiles in the way
    /// count against it (an assault's charge does not mind them). Returns the heading, how far it is open and its score.
    /// </summary>
    public static (Vector2 Dir, float Free, float Score, float Roughest) Choose(in TacticContext c, Vector2 want, float crowd, Vector2 keep)
    {
        var v = c.Vehicle;
        var at = c.At;
        var forward = c.Forward;
        var front = at + forward * (v.Definition.Size.Z / 2);
        int budget = GroundFeel.BlockBudget;
        (Vector2 Dir, float Free, float Score, float Roughest) best = (forward, 0, float.MinValue, 1);
        for (int k = 0; k < Headings; k++)
        {
            float heading = k * 2 * MathF.PI / Headings;
            var dir = new Vector2(MathF.Sin(heading), MathF.Cos(heading));
            // Probed from the middle's side of the body the heading leaves by: from the nose ahead, the tail behind.
            var from = Vector2.Dot(dir, forward) >= 0 ? front : at - forward * (v.Definition.Size.Z / 2);
            // A walker's heading whose way crosses closed ground at even the least speed is none (WalkerGround).
            if (v.Walk is not null && WalkerGround.Fastest(c, dir, GroundFeel.Least, ref budget) < 0) continue;

            var (free, cost, roughest) = GroundFeel.Probe(c.Map, from, dir, ProbeLength, v.Walk is null ? v.Definition.HalfWidth : WalkerGround.Feet(v.Definition), ref budget);
            float score = WantWeight * Vector2.Dot(dir, want) + OpenWeight * free / ProbeLength - RoughWeight * MathF.Min(MathF.Max(0, cost - 1), RoughMost)
                - RoughWeight * MathF.Min(MathF.Max(0, roughest - 1), RoughMost)
                - crowd * CrowdWeight * InWay(c, dir) + NoseWeight * Vector2.Dot(dir, forward) + KeepWeight * Vector2.Dot(dir, keep);
            if (GroundFeel.Blocked(c.World, c.State, heading)) score -= BlockedWeight;
            if (free < (v.Walk is null ? ShortWay : WalkerShortWay)) score -= v.Walk is null ? ShortWeight : WalkerShortWeight;
            if (score > best.Score) best = (dir, free, score, roughest);
        }

        return best;
    }

    /// <summary>
    /// The hostiles in the way along <paramref name="dir"/>: within the body's half width and <see cref="WayMargin"/> of the line, up to
    /// <see cref="WayLength"/> ahead.
    /// </summary>
    public static int InWay(in TacticContext c, Vector2 dir)
    {
        var at = c.At;
        float half = c.Vehicle.Definition.HalfWidth + WayMargin, ahead = c.Vehicle.Definition.Size.Z / 2 + WayLength;
        int n = 0;
        var p = c.Picture;
        for (int i = 0; i < p.Count; i++)
        {
            var to = p.Hostiles[i].At - at;
            float along = Vector2.Dot(to, dir);
            if (along > 0 && along < ahead && MathF.Abs(to.X * dir.Y - to.Y * dir.X) < half) n++;
        }

        return n;
    }

    /// <summary>
    /// The direction from the threats' middle to the vehicle (its nose's way when it stands on it).
    /// </summary>
    public static Vector2 Away(in TacticContext c)
    {
        var away = c.At - c.Picture.Centre;
        return away.LengthSquared() > 1 ? Vector2.Normalize(away) : c.Forward;
    }

    /// <summary>
    /// The least reach of the turrets worked now (units; <see cref="DefaultReach"/> when none is known).
    /// </summary>
    public static float TurretReach(World world, Vehicle v)
    {
        var guns = world.SystemOf<CombatSystem>()?.TurretGuns;
        float least = float.MaxValue;
        for (int s = 0; s < v.Riders.Length; s++)
            if (v.Mans(s) && v.Definition.Seats[s].Turret is { } turret && guns?.Get(turret.Building) is { } gun) least = MathF.Min(least, gun.Gun.Range);

        return least < float.MaxValue ? least : DefaultReach;
    }

    const float DefaultReach = 600;

    public static Vector2 Rotate(Vector2 d, float radians)
    {
        float cos = MathF.Cos(radians), sin = MathF.Sin(radians);
        return new Vector2(d.X * cos + d.Y * sin, -d.X * sin + d.Y * cos);
    }
}

/// <summary>
/// <see cref="CombatMode.GroundEvade"/>: away from the threats where the ground is open and nobody stands in the way, at full speed, holding a
/// heading a while so it runs rather than weaves, until nobody fights it.
/// </summary>
internal static class GroundEvade
{
    /// <summary>
    /// The seconds a heading is held before another is taken, unless one scores better by <see cref="Switch"/>.
    /// </summary>
    const float HoldSeconds = 2, Switch = 0.4f;
    /// <summary>
    /// The gap to the nearest hostile under which it runs at its top speed (units), and its share of that farther off.
    /// </summary>
    const float Hurry = 400, CruiseShare = 0.7f;

    public static CombatPlan Plan(in TacticContext c)
    {
        var state = c.State;
        var keep = c.World.Tick < state.HoldUntil ? state.Hold : Vector2.Zero;
        var (dir, free, _, rough) = GroundTactics.Choose(c, GroundTactics.Away(c), 1, keep * (1 + Switch));
        if (c.World.Tick >= state.HoldUntil || Vector2.Dot(dir, state.Hold) < GroundTactics.SameHeading) (state.Hold, state.HoldUntil) = (dir, c.World.Tick + c.Ticks(HoldSeconds));

        var d = c.Vehicle.Definition;
        float speed = c.Picture.Nearest < Hurry ? d.TopSpeed : d.TopSpeed * CruiseShare;
        return new CombatPlan(c.At + dir * GroundTactics.ProbeLength, MathF.Min(speed, GroundFeel.Safe(c.Vehicle, free, rough, c.Picture.Near > 0)), false,
            CombatIntent.Flee);
    }
}

/// <summary>
/// <see cref="CombatMode.GroundRange"/>: keeps the nearest hostile that fights hand to hand between <see cref="KeepOut"/> and its gunners'
/// reach, circling the crowd on long legs (a turret fires only steady, and the body's turns swing its base): out and round when they come
/// near, round at a cruise in the band, in toward the crowd when they are out of reach.
/// </summary>
internal static class GroundRange
{
    /// <summary>
    /// The least gap kept to a hostile that fights hand to hand (units), the gap it settles at (a share of the turrets' reach, no less than
    /// twice the least), and how far out past it counts as too far.
    /// </summary>
    const float KeepOut = 150, Settle = 0.35f, TooFar = 1.6f;
    /// <summary>
    /// How far round from straight away it circles (radians: about 50 degrees out of reach of them and 90 in the band) and its share of its top
    /// speed in the band and closing in.
    /// </summary>
    const float OutArc = 0.9f, BandArc = 1.57f, CruiseShare = 0.7f, CloseShare = 0.6f;
    /// <summary>
    /// The seconds a leg is held, and how much better another must score to be taken before.
    /// </summary>
    const float LegSeconds = 3, Switch = 0.5f;
    /// <summary>
    /// How short the open way along its side's tangent may be before it turns the other way round (units).
    /// </summary>
    const float SideRoom = 150;
    /// <summary>
    /// The cosine between the heading taken and the one wanted under which its way round counts as turned off (60 degrees).
    /// </summary>
    const float SideTurn = 0.5f;

    public static CombatPlan Plan(in TacticContext c)
    {
        var state = c.State;
        var v = c.Vehicle;
        float near = Nearest(c.Picture);
        float settle = MathF.Max(2 * KeepOut, Settle * GroundTactics.TurretReach(c.World, v));
        var away = GroundTactics.Away(c);
        Vector2 want;
        float speed;
        CombatIntent intent;
        if (near < settle)
        {
            // Out and round: the nearer they are, the straighter away.
            float arc = near < KeepOut ? OutArc : OutArc + (BandArc - OutArc) * (near - KeepOut) / (settle - KeepOut);
            want = GroundTactics.Rotate(away, state.Side * arc);
            speed = near < KeepOut ? v.Definition.TopSpeed : v.Definition.TopSpeed * CruiseShare;
            intent = CombatIntent.Kite;
        }
        else if (near > TooFar * settle)
        {
            want = GroundTactics.Rotate(-away, state.Side * OutArc / 2);
            speed = v.Definition.TopSpeed * CloseShare;
            intent = CombatIntent.Close;
        }
        else
        {
            want = GroundTactics.Rotate(away, state.Side * BandArc);
            speed = v.Definition.TopSpeed * CruiseShare;
            intent = CombatIntent.Kite;
        }

        var keep = c.World.Tick < state.HoldUntil ? state.Hold : Vector2.Zero;
        var (dir, free, _, rough) = GroundTactics.Choose(c, want, 1, keep * (1 + Switch));
        // Its way round runs into the ground or the crowd: round the other way.
        if (free < SideRoom && Vector2.Dot(dir, want) < SideTurn) state.Side = -state.Side;
        if (c.World.Tick >= state.HoldUntil || Vector2.Dot(dir, state.Hold) < GroundTactics.SameHeading) (state.Hold, state.HoldUntil) = (dir, c.World.Tick + c.Ticks(LegSeconds));

        return new CombatPlan(c.At + dir * GroundTactics.ProbeLength, MathF.Min(speed, GroundFeel.Safe(v, free, rough, near < KeepOut)), false, intent);
    }

    /// <summary>
    /// The gap to the nearest hostile that fights hand to hand (units; the picture's radius without one).
    /// </summary>
    static float Nearest(CombatPicture p)
    {
        float near = CombatPicture.Radius;
        for (int i = 0; i < p.Count; i++)
            if (!p.Hostiles[i].Ranged && p.Hostiles[i].Gap < near) near = p.Hostiles[i].Gap;

        return near;
    }
}

/// <summary>
/// <see cref="CombatMode.GroundAssault"/>: hit and run in the open. It draws the pursuit out to open ground (<see cref="CombatIntent.DrawOut"/>),
/// where the hostiles string out behind it by their speeds, comes round wide (<see cref="CombatIntent.ComeRound"/>) and runs back through the
/// strung-out line at speed (<see cref="CombatIntent.Charge"/>), on past it into the open, and again. A line is taken only through as many
/// standing hostiles as its momentum carries it through (<see cref="Carry"/>) and only where it ends in open ground, clear of the crowd and short
/// of anything closed. Slowed among them or pressed at its body, it drops the pass and breaks out by the open way out, backing if that lies
/// behind (<see cref="CombatIntent.BreakOut"/>). Plunged into the middle of a horde at a crawl, it was pinned among the bodies and broken.
/// </summary>
internal static class GroundAssault
{
    /// <summary>
    /// The share of its speed a vehicle loses to each body it runs over (from the run-over trace: 1.6 to 1.9% at any speed), the speed it must
    /// still have leaving a line (units per second: faster than a guard runs) and the share of what that allows a line is given (a margin).
    /// </summary>
    const float LossPerBody = 0.018f, ExitSpeed = 50, CarryMargin = 0.5f;
    /// <summary>
    /// The nearest hostile's gap at which it turns for a pass (units), and the least and most seconds it draws them out.
    /// </summary>
    const float DrawGap = 300, DrawLeast = 4, DrawMost = 20;
    /// <summary>
    /// The seconds a heading is held drawing out, and how much better another must score to be taken before.
    /// </summary>
    const float DrawHoldSeconds = 2, DrawSwitch = 0.5f;
    /// <summary>
    /// The lines looked at either side of the way to the threats' middle (radians, about 60 degrees), how many, and how far along one the
    /// hostiles are counted (units).
    /// </summary>
    const float LineArc = 1.05f, LineReach = 600;
    const int Lines = 9;
    /// <summary>
    /// How far round from its nose a line may lie to be charged (radians, about 30 degrees; else it comes round to it first), and the most
    /// seconds coming round takes before it draws them out again.
    /// </summary>
    const float FaceArc = 0.5f, RoundSeconds = 8;
    /// <summary>
    /// How far past the last hostile on its line a pass runs (units), how near its end counts as through, the most seconds a pass takes, how far
    /// short of closed ground it ends, and how many hostiles may stand within <see cref="EndClear"/> of its end.
    /// </summary>
    const float Overshoot = 250, Through = 60, PassSeconds = 12, WallGap = 100, EndClear = 80;
    const int EndMost = 2;
    /// <summary>
    /// What makes it break out: under <see cref="SlowSpeed"/> with hostiles within <see cref="CloseGap"/> for <see cref="SlowSeconds"/>, or
    /// more than <see cref="PressMost"/> of them that near; how far it heads out (units) and the most seconds that takes.
    /// </summary>
    const float SlowSpeed = 20, SlowSeconds = 2.5f, CloseGap = 60, BreakRun = 300, BreakSeconds = 4;
    const int PressMost = 8;
    /// <summary>
    /// The crowd weight of the way out (hostiles in the way count double), and its share of its top speed coming round.
    /// </summary>
    const float OutCrowd = 2, RoundShare = 0.7f;
    /// <summary>
    /// The cosine off its nose under which the way out lies behind it (about 107 degrees): it backs out.
    /// </summary>
    const float Behind = -0.3f;

    public static CombatPlan Plan(in TacticContext c)
    {
        var state = c.State;
        var v = c.Vehicle;
        var at = c.At;
        long tick = c.World.Tick;
        int close = Close(c);
        float look = VehicleCombat.LookTicks * c.World.TickSeconds;
        state.Slow = MathF.Abs(v.Speed) < SlowSpeed && close > 0 ? state.Slow + look : 0;

        // A pass going through at speed has many at its body for a moment: only slowing ends it. Slowed: under SlowSpeed for SlowSeconds (a start from rest takes a second or two to pass it).
        if (state.Phase != CombatIntent.BreakOut && (state.Slow >= SlowSeconds || close > PressMost && state.Phase != CombatIntent.Charge)) return BreakOut(c);

        switch (state.Phase)
        {
            case CombatIntent.BreakOut:
                if (tick < state.HoldUntil && Vector2.Distance(at, state.Hold) > Through && (close > 0 || MathF.Abs(v.Speed) < SlowSpeed))
                    return new CombatPlan(state.Hold, Out(c, state.Hold), state.Reverse, CombatIntent.BreakOut);
                state.Slow = 0;
                return DrawOut(c, start: true);

            case CombatIntent.Charge:
                if (tick < state.HoldUntil && Vector2.Distance(at, state.Hold) > Through)
                    return new CombatPlan(state.Hold, Charge(v, state), false, CombatIntent.Charge);
                return c.Picture.Nearest < DrawGap ? DrawOut(c, start: true) : ComeRound(c, start: true);

            case CombatIntent.DrawOut:
                float drawn = (tick - state.PhaseTick) * c.World.TickSeconds;
                if (drawn >= DrawMost || drawn >= DrawLeast && c.Picture.Nearest >= DrawGap) return ComeRound(c, start: true);
                return DrawOut(c, start: false);

            case CombatIntent.ComeRound:
                return ComeRound(c, start: false);

            default:
                return c.Picture.Nearest < DrawGap ? DrawOut(c, start: true) : ComeRound(c, start: true);
        }
    }

    static void Enter(TacticContext c, CombatIntent phase)
    {
        if (c.State.Phase == phase) return;

        (c.State.Phase, c.State.PhaseTick, c.State.HoldUntil) = (phase, c.World.Tick, long.MinValue);
    }

    /// <summary>
    /// Away from the threats where the ground is open and smooth, at the speed the ground allows, holding a heading a while.
    /// </summary>
    static CombatPlan DrawOut(in TacticContext c, bool start)
    {
        var state = c.State;
        if (start) Enter(c, CombatIntent.DrawOut);
        var keep = c.World.Tick < state.HoldUntil ? state.Hold : Vector2.Zero;
        var (dir, free, _, rough) = GroundTactics.Choose(c, GroundTactics.Away(c), 1, keep * (1 + DrawSwitch));
        if (c.World.Tick >= state.HoldUntil || Vector2.Dot(dir, state.Hold) < GroundTactics.SameHeading)
            (state.Hold, state.HoldUntil) = (dir, c.World.Tick + c.Ticks(DrawHoldSeconds));
        return new CombatPlan(c.At + dir * GroundTactics.ProbeLength, GroundFeel.Safe(c.Vehicle, free, rough, c.Picture.Nearest < DrawGap), false,
            CombatIntent.DrawOut);
    }

    /// <summary>
    /// Round toward the best line through the pursuit; once its nose is on it, the pass. With no line to take for <see cref="RoundSeconds"/>, it
    /// draws them out again.
    /// </summary>
    static CombatPlan ComeRound(in TacticContext c, bool start)
    {
        var state = c.State;
        var v = c.Vehicle;
        if (start) Enter(c, CombatIntent.ComeRound);
        var line = Line(c);
        if (line is { } l && MathF.Abs(GroundFeel.Angle(MathF.Atan2(l.Dir.X, l.Dir.Y) - MathF.Atan2(c.Forward.X, c.Forward.Y))) < FaceArc)
        {
            Enter(c, CombatIntent.Charge);
            (state.Hold, state.HoldUntil, state.Rough) = (l.End, c.World.Tick + c.Ticks(PassSeconds), l.Rough);
            if (CombatTrace.On) CombatTrace.State(c.World, v, "ai-pass", $"bodies={l.Bodies} carry={l.Carry:0}");
            return new CombatPlan(l.End, Charge(v, state), false, CombatIntent.Charge);
        }

        if ((c.World.Tick - state.PhaseTick) * c.World.TickSeconds > RoundSeconds && line is null)
        {
            if (CombatTrace.On) CombatTrace.State(c.World, v, "ai-noline", $"empty={state.Refused[0]} shut={state.Refused[1]} crowded={state.Refused[2]} heavy={state.Refused[3]}");
            return DrawOut(c, start: true);
        }

        // A wide turn in the open toward it (or toward the threats).
        var want = line?.Dir ?? -GroundTactics.Away(c);
        var (dir, free, _, rough) = GroundTactics.Choose(c, want, 1, Vector2.Zero);
        return new CombatPlan(c.At + dir * GroundTactics.ProbeLength, MathF.Min(v.Definition.TopSpeed * RoundShare, GroundFeel.Safe(v, free, rough)), false,
            CombatIntent.ComeRound);
    }

    /// <summary>
    /// Out of the crowd by the open way out with the fewest in it, forward or backing when it lies behind.
    /// </summary>
    static CombatPlan BreakOut(in TacticContext c)
    {
        var state = c.State;
        var v = c.Vehicle;
        Enter(c, CombatIntent.BreakOut);
        state.Slow = 0;
        // Ahead where it can: backing is slow (under the speed that counts as slowed, it broke out again and again in place).
        var (dir, _, _, rough) = GroundTactics.Choose(c, GroundTactics.Away(c), OutCrowd, c.Forward);
        state.Reverse = Vector2.Dot(dir, c.Forward) < Behind;
        (state.Hold, state.HoldUntil, state.Rough) = (c.At + dir * BreakRun, c.World.Tick + c.Ticks(BreakSeconds), rough);
        if (CombatTrace.On) CombatTrace.State(c.World, v, "ai-breakout", state.Reverse ? "backing" : "ahead");
        return new CombatPlan(state.Hold, Out(c, state.Hold), state.Reverse, CombatIntent.BreakOut);
    }

    /// <summary>
    /// A break-out's speed toward <paramref name="point"/>: pressed, but never faster than it stops short of closed ground on the way (taken at
    /// any speed, a walker broke out onto ground its feet don't hold and fell).
    /// </summary>
    static float Out(in TacticContext c, Vector2 point)
    {
        var v = c.Vehicle;
        var way = point - c.At;
        if (way.LengthSquared() < 1) return GroundFeel.Safe(v, 0, c.State.Rough, pressed: true);

        int budget = GroundFeel.BlockBudget;
        var dir = Vector2.Normalize(way);
        var from = c.At + dir * (v.Definition.Size.Z / 2);
        var (free, _, rough) = GroundFeel.Probe(c.Map, from, dir, way.Length(), v.Definition.HalfWidth, ref budget);
        return GroundFeel.Safe(v, free >= way.Length() ? float.MaxValue : free, rough, pressed: true);
    }

    /// <summary>
    /// A charge's speed: its top, or what the roughest ground of its line allows, never under the pressed least.
    /// </summary>
    static float Charge(Vehicle v, CombatState state) => GroundFeel.Safe(v, float.MaxValue, state.Rough, pressed: true);

    /// <summary>
    /// How many standing bodies a run at <paramref name="speed"/> goes through and still leaves at <see cref="ExitSpeed"/>, with the margin.
    /// </summary>
    static float Carry(float speed) => speed <= ExitSpeed ? 0 : CarryMargin * MathF.Log(ExitSpeed / speed) / MathF.Log(1 - LossPerBody);

    /// <summary>
    /// The hostiles within <see cref="CloseGap"/> of the footprint.
    /// </summary>
    static int Close(in TacticContext c)
    {
        int n = 0;
        for (int i = 0; i < c.Picture.Count; i++)
            if (c.Picture.Hostiles[i].Gap < CloseGap) n++;

        return n;
    }

    /// <summary>
    /// The hostiles in a corridor <paramref name="half"/> wide along <paramref name="dir"/> up to <see cref="LineReach"/>, and how far along
    /// the last of them stands (units).
    /// </summary>
    static (int Bodies, float Last) Along(in TacticContext c, Vector2 dir, float half)
    {
        var p = c.Picture;
        int bodies = 0;
        float last = 0;
        for (int i = 0; i < p.Count; i++)
        {
            var to = p.Hostiles[i].At - c.At;
            float along = Vector2.Dot(to, dir);
            if (along <= 0 || along > LineReach || MathF.Abs(to.X * dir.Y - to.Y * dir.X) > half) continue;

            bodies++;
            last = MathF.Max(last, along);
        }

        return (bodies, last);
    }

    /// <summary>
    /// The hostiles within <see cref="EndClear"/> of <paramref name="end"/>.
    /// </summary>
    static int Round(CombatPicture p, Vector2 end)
    {
        int n = 0;
        for (int i = 0; i < p.Count; i++)
            if (Vector2.DistanceSquared(p.Hostiles[i].At, end) < EndClear * EndClear) n++;

        return n;
    }

    /// <summary>
    /// The best line through the hostiles round the way to the threats' middle: the most bodies its momentum carries it through, ending
    /// <see cref="Overshoot"/> past the last of them in open ground with few round its end, short of anything closed; null when none.
    /// </summary>
    static (Vector2 Dir, Vector2 End, int Bodies, float Carry, float Rough)? Line(in TacticContext c)
    {
        var refused = c.State.Refused;
        Array.Clear(refused);
        var v = c.Vehicle;
        var at = c.At;
        var p = c.Picture;
        var toward = -GroundTactics.Away(c);
        float centre = MathF.Atan2(toward.X, toward.Y), nose = MathF.Atan2(c.Forward.X, c.Forward.Y);
        float half = v.Definition.HalfWidth + GroundTactics.WayMargin;
        int budget = GroundFeel.BlockBudget;
        (Vector2 Dir, Vector2 End, int Bodies, float Carry, float Rough)? best = null;
        float bestScore = 0;
        for (int k = 0; k < Lines; k++)
        {
            float heading = centre + (k / (float)(Lines - 1) * 2 - 1) * LineArc;
            var dir = new Vector2(MathF.Sin(heading), MathF.Cos(heading));
            if (GroundFeel.Blocked(c.World, c.State, heading)) continue;

            var (bodies, last) = Along(c, dir, half);
            if (bodies == 0)
            {
                refused[0]++;
                continue;
            }

            float length = last + Overshoot;
            var (free, _, rough) = GroundFeel.Probe(c.Map, at, dir, length + WallGap, v.Walk is null ? v.Definition.HalfWidth : WalkerGround.Feet(v.Definition), ref budget);
            if (free < last + Through + WallGap)
            {
                refused[1]++;   // it would end among them or at a wall
                continue;
            }

            length = MathF.Min(length, free - WallGap);
            var end = at + dir * length;
            if (Round(p, end) > EndMost)
            {
                refused[2]++;
                continue;
            }

            float speed = MathF.Min(v.Definition.TopSpeed, GroundFeel.Safe(v, float.MaxValue, rough, pressed: true));
            float carry = Carry(speed);
            if (bodies > carry)
            {
                refused[3]++;
                continue;
            }

            float score = bodies / (1 + MathF.Abs(GroundFeel.Angle(heading - nose)));
            if (score <= bestScore) continue;

            (best, bestScore) = ((dir, end, bodies, carry, rough), score);
        }

        return best;
    }
}
