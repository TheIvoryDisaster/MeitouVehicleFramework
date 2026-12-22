using System.Numerics;
using Meitou.Simulation.Combat;

namespace VehicleFramework.Vehicles;

/// <summary>
/// What a mode's planner sees: the world, the vehicle, its combat state and picture, the ground map of what it gets over (null: none) and the
/// group it fights with (null: alone) and the one whose vehicles it keeps its ways off (null: no other, <see cref="GroundTactics.Mates"/>).
/// </summary>
internal readonly record struct TacticContext(World World, Vehicle Vehicle, CombatState State, CombatPicture Picture, GroundMap? Map,
    CombatGroup? Group = null, CombatGroup? Kin = null)
{
    public Vector2 At => new(Vehicle.Position.X, Vehicle.Position.Z);
    public Vector2 Forward => Vector2.Normalize(new Vector2(Vehicle.Forward.X, Vehicle.Forward.Z) + new Vector2(0, 1e-6f));
    public long Ticks(float seconds) => (long)MathF.Round(seconds / World.TickSeconds);
    /// <summary>
    /// Where the vehicle belongs: its group's anchor, else its own (<see cref="CombatState.Home"/>).
    /// </summary>
    public Vector2 Anchor => Group is { } g ? g.Anchor : new Vector2(State.Home.X, State.Home.Z);
    public bool Anchored => Group is not null || State.HasHome;
    /// <summary>
    /// Whether it has no hostile of its own in sight while its group's others have: it goes back to its place in the group's fight.
    /// </summary>
    public bool Idle => Picture.Count == 0 && Group is { Facing: true };
}

/// <summary>
/// The ground modes' planners (<see cref="CombatMode.GroundAssault"/>, <see cref="CombatMode.GroundRange"/>,
/// <see cref="CombatMode.GroundAvoid"/>) and the heading choice they share: a fan of headings round the vehicle, each scored by how well it goes
/// the way the mode wants, how far the ground is open along it and how rough it is, the hostiles in its way, and keeping to the heading it
/// had, and the soft leash to its anchor (<see cref="Choose"/>). Every plan but an avoiding vehicle's at its hold point moves.
/// </summary>
internal static class GroundTactics
{
    /// <summary>
    /// The plan of the vehicle's mode; a walker's minds its balance (<see cref="Steady"/>) and its footing (<see cref="Footing"/>), its fight
    /// laid in an open area (<see cref="CombatArena"/>).
    /// </summary>
    public static CombatPlan? Plan(in TacticContext c)
    {
        if (c.Vehicle.Walk is not null) c.State.Sight = MechSight.Look(c);
        var plan = c.State.Mode switch
        {
            CombatMode.MechArmed => MechFight.Plan(c),
            CombatMode.GroundAssault => GroundAssault.Plan(c),
            CombatMode.GroundRange => GroundRange.Plan(c),
            CombatMode.GroundAvoid or CombatMode.MechAvoid => GroundAvoid.Plan(c),
            _ => (CombatPlan?)null,
        };
        if (plan is not { } planned) return null;
        if (Tether(c) && c.State.Phase is not (CombatIntent.Charge or CombatIntent.BreakOut or CombatIntent.Smash or CombatIntent.Back or CombatIntent.Trample)
            && (c.State.Mode != CombatMode.MechArmed || MechFight.Settled(c)))
        {
            c.State.Phase = CombatIntent.None;
            planned = Return(c);
        }

        // Wheels keep their own probes and no open area: laid in one, they made one pass a run and broke out for the rest (stage 5).
        if (c.Vehicle.Walk is not { } walk) return Leg(c, c.Vehicle.Tip < TippyTip ? planned with { Speed = MathF.Min(planned.Speed, TippySpeed) } : planned);

        // The armed mode keeps its fight where its arcs need it, not in an open area: it backs over ground its own look sweeps.
        if (c.State.Mode == CombatMode.MechArmed) return Turn(c, Footing(c, Steady(c, walk, planned), gather: false));

        return Turn(c, Footing(c, Arc(c, Steady(c, walk, planned))));
    }

    /// <summary>
    /// A walker's way to a heading nearly behind it: turned toward on the side it chose first while it stays behind (aimed at
    /// <see cref="BehindFrom"/> off its nose on that side), until it comes within <see cref="SideFree"/> of its nose. Its heading swung across
    /// its back from one look to the next (a run's best way changing by a little), it turned on the spot left, then right, standing.
    /// </summary>
    internal static CombatPlan Turn(in TacticContext c, CombatPlan plan)
    {
        var state = c.State;
        var to = plan.Point - c.At;
        if (plan.Reverse || plan.Seek || plan.Speed <= 0 || to.LengthSquared() < 1)
        {
            state.TurnSide = 0;
            return plan;
        }

        float nose = MathF.Atan2(c.Forward.X, c.Forward.Y), off = GroundFeel.Angle(MathF.Atan2(to.X, to.Y) - nose);
        if (MathF.Abs(off) < SideFree) state.TurnSide = 0;
        if (MathF.Abs(off) < BehindFrom) return plan;

        if (state.TurnSide == 0) state.TurnSide = off >= 0 ? 1 : -1;
        if (MathF.Sign(off) == state.TurnSide) return plan;

        float heading = nose + state.TurnSide * BehindFrom;
        return plan with { Point = c.At + new Vector2(MathF.Sin(heading), MathF.Cos(heading)) * to.Length() };
    }

    /// <summary>
    /// How far off its nose a heading is behind a walker (radians), and how near its nose it must come for the side it turns to to be let go.
    /// </summary>
    const float BehindFrom = 2.6f, SideFree = MathF.PI / 2;

    /// <summary>
    /// A wheeled vehicle's leg as it is driven: a pass, a break-out and a reverse smash straight along their line (checked on the searches'
    /// window when they were chosen, <see cref="Lines"/>), anything else to its point by near searches on its own map (<see cref="CombatPlan.Seek"/>), as every
    /// other drive gets there: a leg's point is where to go, not a heading pushed at (a heading's put out to <see cref="LegLength"/>, a place in
    /// its group kept). Steered straight at a point along a heading, vehicles
    /// climbed faces their map had closed and turned round off ledges.
    /// </summary>
    static CombatPlan Leg(in TacticContext c, CombatPlan plan)
    {
        if (plan.Intent is CombatIntent.Charge or CombatIntent.BreakOut or CombatIntent.Smash || plan.Speed <= 0) return plan;

        var to = plan.Point - c.At;
        float length = to.Length();
        var point = plan.Intent != CombatIntent.Hold && length > 1 && length < LegLength ? c.At + to * (LegLength / length) : plan.Point;
        return plan with { Point = point, Seek = true };
    }

    /// <summary>
    /// How far out a wheeled vehicle's leg point is put at least (units): far enough that the driver does not brake for its end before the
    /// next look moves it on, within a near search's reach.
    /// </summary>
    const float LegLength = 600;

    /// <summary>
    /// The window of the vehicle's own map its lines are checked on (<see cref="GroundPaths.Lines"/>): its climb and tilt rules, its group's
    /// other bodies closed. Null for a walker (its feet have rules of their own) or without a map.
    /// </summary>
    internal static GroundPaths.Window? Lines(in TacticContext c)
    {
        var v = c.Vehicle;
        if (v.Walk is not null || c.Map is null) return null;

        var blocks = new List<GroundPaths.Block>();
        if (c.Kin is { } kin)
            foreach (var m in kin.Bodies)
                if (m != v) AddBody(blocks, m);

        return GroundPaths.Lines(c.Map, c.At, v.Definition.HalfWidth, Climb(v), Stability.Across(Stability.Tip(v.Definition)), blocks);
    }

    /// <summary>
    /// Straight on along its nose, as far as the line is open on its window (<see cref="Lines"/>) and at the speed that stops short of its end:
    /// null when that is under <see cref="ShortWay"/> or there is no window.
    /// </summary>
    internal static (Vector2 Point, float Speed)? Onward(in TacticContext c)
    {
        if (Lines(c) is not { } w) return null;

        float half = c.Vehicle.Definition.Size.Z / 2;
        var (free, _, rough) = w.Free(c.At, c.Forward, ProbeLength + half, GroundFeel.RoughReach + half);
        free = MathF.Max(0, free - half);
        return free < ShortWay ? null : (c.At + c.Forward * free, GroundFeel.Safe(c.Vehicle, free, rough, pressed: true));
    }

    /// <summary>
    /// A vehicle's body as closed patches (a row of discs along its length), as the searches close another's.
    /// </summary>
    internal static void AddBody(List<GroundPaths.Block> blocks, Vehicle m)
    {
        var size = m.Definition.Size;
        int count = Math.Max(1, (int)MathF.Ceiling(size.Z / size.X));
        var along = new Vector2(m.Forward.X, m.Forward.Z);
        along = along.LengthSquared() > 1e-6f ? Vector2.Normalize(along) : Vector2.UnitY;
        for (int k = 0; k < count; k++)
        {
            float offset = count == 1 ? 0 : (k / (float)(count - 1) - 0.5f) * (size.Z - size.X);
            blocks.Add(new GroundPaths.Block(new Vector2(m.Position.X, m.Position.Z) + along * offset, size.X / 2 + GroundMap.Cell / 2));
        }
    }

    /// <summary>
    /// The tip (<see cref="Stability.Tip"/>) under which a wheeled vehicle is driven no faster than <see cref="TippySpeed"/> in a fight (units per
    /// second: faster than a guard runs). Its turns are held to what its tip takes at the speed it has (<see cref="VehicleDriver"/>), and at
    /// 12-15 m/s a manoeuvre's turn back took it 50-80 m out; at 8-14 m/s, turned at once, a sidecar rig went over.
    /// </summary>
    const float TippyTip = 1, TippySpeed = 100;

    /// <summary>
    /// The soft leash (units from the anchor, <see cref="TacticContext.Anchor"/>): no pull within <see cref="LeashSoft"/>, a pull on every
    /// heading's score rising to <see cref="LeashWeight"/> at <see cref="LeashFirm"/>; <see cref="LeashSeconds"/> beyond the soft radius and
    /// the next leg is a return (<see cref="Return"/>), until it is within <see cref="ReturnTo"/> of it. No hard stop: a manoeuvre may take it
    /// out, the crowd and the ground still count. Left on its own, a vehicle drew the pursuit out 200-400 m from its group and fought there alone.
    /// </summary>
    public const float LeashSoft = 1500, LeashFirm = 2500, LeashSeconds = 20;
    /// <summary>
    /// An armed walker's soft and firm leash (units): it backs from its pursuers while it fires, which takes room.
    /// </summary>
    public const float MechLeashSoft = 2500, MechLeashFirm = 4000;

    static (float Soft, float Firm) Leashes(in TacticContext c) =>
        c.State.Mode == CombatMode.MechArmed ? (MechLeashSoft, MechLeashFirm) : (LeashSoft, LeashFirm);
    const float LeashWeight = 2 * WantWeight, ReturnTo = 0.8f;
    /// <summary>
    /// How far from the threats' middle on its group's side a returning vehicle heads (units).
    /// </summary>
    const float SideGap = 600;

    /// <summary>
    /// The leash's pull toward the anchor for a vehicle at <paramref name="at"/> (a heading's score weight).
    /// </summary>
    internal static float Leash(in TacticContext c, Vector2 at)
    {
        var (soft, firm) = Leashes(c);
        return !c.Anchored ? 0 : LeashWeight * Math.Clamp((Vector2.Distance(at, c.Anchor) - soft) / (firm - soft), 0, 1);
    }

    /// <summary>
    /// Counts the time out beyond the soft radius at each look; whether it is on its way back.
    /// </summary>
    static bool Tether(in TacticContext c)
    {
        var state = c.State;
        if (!c.Anchored) return false;

        float far = Vector2.Distance(c.At, c.Anchor), soft = Leashes(c).Soft;
        state.Far = far > soft ? state.Far + VehicleCombat.LookTicks * c.World.TickSeconds : 0;
        if (!state.Returning && state.Far >= LeashSeconds)
        {
            state.Returning = true;
            if (CombatTrace.On) CombatTrace.State(c.World, c.Vehicle, "ai-return", $"far={far / 10:0}");
        }
        else if (state.Returning && far < ReturnTo * soft) (state.Returning, state.Far) = (false, 0);

        return state.Returning;
    }

    /// <summary>
    /// Its place in the fight: <paramref name="gap"/> from the threats' middle (its group's, else its own) on the side of its group (or its
    /// anchor), kept within <see cref="ReturnTo"/> of the soft radius from the anchor; the anchor with no threats in sight.
    /// </summary>
    public static Vector2 Slot(in TacticContext c, float gap)
    {
        var anchor = c.Anchor;
        Vector2? enemy = c.Group is { Facing: true } g ? g.Enemy : c.Picture.Count > 0 ? c.Picture.Centre : null;
        var slot = anchor;
        if (enemy is { } e)
        {
            var side = (c.Group is { Facing: true } h ? h.Centre : anchor) - e;
            slot = e + (side.LengthSquared() > 1 ? Vector2.Normalize(side) : -c.Forward) * gap;
        }

        var off = slot - anchor;
        float most = ReturnTo * LeashSoft;
        return off.Length() > most ? anchor + Vector2.Normalize(off) * most : slot;
    }

    /// <summary>
    /// A return leg: toward its place on its group's side of the fight (<see cref="Slot"/>), at the speed the ground allows, round the crowd.
    /// </summary>
    static CombatPlan Return(in TacticContext c)
    {
        var to = Slot(c, SideGap) - c.At;
        var want = to.LengthSquared() > 1 ? Vector2.Normalize(to) : Vector2.Zero;
        var (dir, free, _, rough) = Choose(c, want, 1, Vector2.Zero);
        return new CombatPlan(c.At + dir * ProbeLength, GroundFeel.Safe(c.Vehicle, free, rough, c.Picture.Near > 0), false, CombatIntent.Return);
    }

    /// <summary>
    /// A walker's plan kept on open ground (<see cref="WalkerGround"/>): first out to an open area as its fight starts and back into it after a
    /// manoeuvre took it out, and regaining open ground when it stands on closed ground or its plan has no open way.
    /// </summary>
    static CombatPlan Footing(in TacticContext c, CombatPlan plan, bool gather = true)
    {
        var state = c.State;
        if (gather) CombatArena.Ask(c);
        (state.OnOpen, state.OpenAhead) = (WalkerGround.OnOpen(c), WalkerGround.Ahead(c));
        if (!state.OnOpen || WalkerGround.Regaining(c)) return WalkerGround.Regain(c);

        if (gather && CombatArena.Gather(c, plan) is { } gathering) return gathering;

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
    /// The seconds its heading away is held, unless another scores better by <see cref="SteadySwitch"/>.
    /// </summary>
    const float SteadyHold = 2, SteadySwitch = 0.4f;

    /// <summary>
    /// A walker whose balance runs low (<see cref="WalkState.Balance"/>) walks away from the crowd at an easy pace until it has it back: each
    /// foot that meets somebody and every blow cost it some. Its mode starts afresh then.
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

        var keep = c.World.Tick < state.HoldUntil ? state.Hold : Vector2.Zero;
        var (dir, free, _, rough) = Choose(c, Away(c), 1, keep * (1 + SteadySwitch));
        if (c.World.Tick >= state.HoldUntil || Vector2.Dot(dir, state.Hold) < SameHeading) (state.Hold, state.HoldUntil) = (dir, c.World.Tick + c.Ticks(SteadyHold));
        return new CombatPlan(c.At + dir * ProbeLength, MathF.Min(GroundFeel.Safe(c.Vehicle, free, rough, c.Picture.Near > 0), c.Vehicle.Definition.TopSpeed * SteadyShare),
            false, CombatIntent.Steady);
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
    /// The nearest hostile's gap within which a wheeled vehicle counts as pressed (units): its leg takes rough ground faster
    /// (<see cref="GroundFeel.Fight"/>) and, running from them, keeps its way out ahead (<see cref="Choose"/>'s escape).
    /// </summary>
    public const float PressedGap = 300;

    /// <summary>
    /// The headings looked at, how far along each the ground is probed (units), and the gap kept past the body's half width for hostiles in the
    /// way (units).
    /// </summary>
    const int Headings = 16;
    public const float ProbeLength = 400;
    public const float WayMargin = 30;

    /// <summary>
    /// The tip a probe closes banks by (<see cref="GroundFeel.Probe"/>): a wheeled vehicle's; a walker's feet have rules of their own.
    /// </summary>
    internal static float Bank(Vehicle v) => v.Walk is null ? v.Tip : float.PositiveInfinity;

    /// <summary>
    /// The climb limits a probe closes ground by (<see cref="GroundFeel.Probe"/>): a wheeled vehicle's own as loaded now, as its plans have them
    /// (<see cref="ClimbLimits"/>); a walker's feet have rules of their own (null). Without them the AI's headings went straight at slopes its
    /// plans refuse and pushed up them, backed off and tried again.
    /// </summary>
    internal static float[]? Climb(Vehicle v) => v.Walk is null && v.Definition.Medium == VehicleMedium.Ground ? ClimbLimits.Of(v.Definition, v.Mass) : null;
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
    /// a heading the mode wanted won over open ones and drove it off a ledge; at 3 the way wanted, the leash and the nose outvoted it and a
    /// vehicle pushed at a face its map had closed. More than every other weight but a stuck heading's together.
    /// </summary>
    const float ShortWay = 80, ShortWeight = 16;
    /// <summary>
    /// The same for a walker, whose closed ground is a slope its feet don't hold, not a wall it pushes against: it walked onto it at the
    /// least speed and fell (most falls of MA1 and MA2r). Far enough to turn before it, and no other weight outweighs it.
    /// </summary>
    internal const float WalkerShortWay = 160;
    const float WalkerShortWeight = 10;
    /// <summary>
    /// The weights of a heading's score: going the way wanted, open ground (share of the probe), roughness (per unit over open flat ground,
    /// at most <see cref="RoughMost"/>), each hostile in the way, the heading it got stuck on, keeping its nose's way, keeping the heading
    /// held. A heading it got stuck on loses to any other: at 3 the way wanted and the leash outweighed it, and the vehicle pushed up the
    /// same slope again.
    /// </summary>
    const float WantWeight = 2, OpenWeight = 1.5f, RoughWeight = 0.4f, RoughMost = 3, CrowdWeight = 0.5f, BlockedWeight = 12, NoseWeight = 0.4f,
        KeepWeight = 0.6f, MateWeight = 1.5f;
    /// <summary>
    /// The room kept past both bodies' half widths from a mate's body or its line (units), and how far along a mate's line it counts (units).
    /// </summary>
    public const float MateRoom = 30, MateLine = 400;

    /// <summary>
    /// What its group's other vehicles cost the way along <paramref name="dir"/> for <paramref name="length"/> (units) from the vehicle: one for
    /// each mate's body in it, one for each mate's line it crosses (the way the mate announced, <see cref="CombatState.Ahead"/>; else where its
    /// plan takes it, <see cref="MateLine"/> of it), two for a mate's pass. Two never charge the same line, and none drives through a mate or
    /// parks in its line.
    /// </summary>
    public static float Mates(in TacticContext c, Vector2 dir, float length)
    {
        var v = c.Vehicle;
        var at = c.At;
        var end = at + dir * length;
        float cost = 0;
        foreach (var m in c.Kin!.Bodies)
        {
            if (m == v) continue;

            var mat = new Vector2(m.Position.X, m.Position.Z);
            float room = v.Definition.HalfWidth + m.Definition.Radius + MateRoom;
            if (Near(at, end, mat) < room && Vector2.Dot(mat - at, dir) > 0) cost++;
        }

        foreach (var m in c.Kin.Members)
        {
            if (m == v || m.Combat is not { Engaged: true, Plan: { } plan } mate) continue;

            float room = v.Definition.HalfWidth + m.Definition.HalfWidth, weight = mate.Phase == CombatIntent.Charge || plan.Intent == CombatIntent.Charge ? 2 : 1;
            if (mate.AheadCount > 1)
            {
                for (int k = 1; k < mate.AheadCount; k++)
                    if (Crosses(at, end, mate.Ahead[k - 1], mate.Ahead[k], room))
                    {
                        cost += weight;
                        break;
                    }

                continue;
            }

            var mat = new Vector2(m.Position.X, m.Position.Z);
            var to = plan.Point - mat;
            if (to.LengthSquared() < 1) continue;

            var lineEnd = mat + Vector2.Normalize(to) * MathF.Min(to.Length(), MateLine);
            if (Crosses(at, end, mat, lineEnd, room)) cost += weight;
        }

        return cost;
    }

    /// <summary>
    /// How far <paramref name="p"/> lies from the segment <paramref name="a"/>-<paramref name="b"/> (units).
    /// </summary>
    public static float Near(Vector2 a, Vector2 b, Vector2 p)
    {
        var ab = b - a;
        float t = ab.LengthSquared() < 1e-6f ? 0 : Math.Clamp(Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0, 1);
        return Vector2.Distance(p, a + ab * t);
    }

    /// <summary>
    /// Whether two segments cross or pass within <paramref name="room"/> of each other (units; its first point beside the other's line does not
    /// count: a vehicle leaving from beside a mate's line).
    /// </summary>
    public static bool Crosses(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float room)
    {
        static float Cross(Vector2 o, Vector2 p, Vector2 q) => (p.X - o.X) * (q.Y - o.Y) - (p.Y - o.Y) * (q.X - o.X);
        float d1 = Cross(c, d, a), d2 = Cross(c, d, b), d3 = Cross(a, b, c), d4 = Cross(a, b, d);
        if ((d1 > 0) != (d2 > 0) && (d3 > 0) != (d4 > 0)) return true;

        return Near(c, d, b) < room || Near(a, b, d) < room;
    }

    /// <summary>
    /// Running from hostiles within <see cref="PressedGap"/> faster than <see cref="EscapeSpeed"/> (units per second), a wheeled vehicle's
    /// heading more than about 60 degrees off the way it goes (<see cref="EscapeCone"/>, a cosine) loses <see cref="EscapeWeight"/>: a
    /// sharp turn is taken at the crawl of its full lock. Kiting Rats turned back at 5 m/s whenever the way away swung, the guards caught
    /// them and broke them standing. Less than a closed way: boxed in ahead, it still turns.
    /// </summary>
    const float EscapeSpeed = 30, EscapeCone = 0.5f, EscapeWeight = 6;

    /// <summary>
    /// The best heading for <paramref name="want"/> (a unit vector; zero: any), with <paramref name="crowd"/> how much the hostiles in the way
    /// count against it (an assault's charge does not mind them), and the soft leash unless <paramref name="leash"/> is off (a break-out); an
    /// <paramref name="escape"/> from pressing hostiles keeps ahead (<see cref="EscapeCone"/>). Returns the heading, how far it is open and its
    /// score.
    /// </summary>
    public static (Vector2 Dir, float Free, float Score, float Roughest) Choose(in TacticContext c, Vector2 want, float crowd, Vector2 keep,
        bool leash = true, bool escape = false)
    {
        var v = c.Vehicle;
        var at = c.At;
        var forward = c.Forward;
        var front = at + forward * (v.Definition.Size.Z / 2);
        int budget = GroundFeel.BlockBudget;
        var climb = Climb(v);
        var lines = Lines(c);
        float half = v.Definition.Size.Z / 2;
        float pull = leash ? Leash(c, at) : 0;
        var home = c.Anchor - at;
        home = home.LengthSquared() > 1 ? Vector2.Normalize(home) : Vector2.Zero;
        (Vector2 Dir, float Free, float Score, float Roughest) best = (forward, 0, float.MinValue, 1);
        bool ahead = escape && v.Walk is null && v.Speed > EscapeSpeed && c.Picture.Nearest < PressedGap;
        for (int k = 0; k < Headings; k++)
        {
            float heading = k * 2 * MathF.PI / Headings;
            var dir = new Vector2(MathF.Sin(heading), MathF.Cos(heading));
            // Probed from the middle's side of the body the heading leaves by: from the nose ahead, the tail behind.
            var from = Vector2.Dot(dir, forward) >= 0 ? front : at - forward * (v.Definition.Size.Z / 2);
            // A walker's heading whose way crosses closed ground at even the least speed is none (WalkerGround).
            if (v.Walk is not null && WalkerGround.Fastest(c, dir, GroundFeel.Least, ref budget) < 0) continue;

            // A wheeled vehicle's way is read from its middle as its searches read it (the ground under its body counts): from its nose, a
            // nose already over an edge saw open ground below and drove the body off it.
            var (free, cost, roughest) = lines is { } w ? w.Free(at, dir, ProbeLength + half, GroundFeel.RoughReach + half)
                : GroundFeel.Probe(c.Map, from, dir, ProbeLength, v.Walk is null ? v.Definition.HalfWidth : WalkerGround.Feet(v.Definition), ref budget, Bank(v), climb);
            if (lines is not null) free = MathF.Max(0, free - half);
            float score = WantWeight * Vector2.Dot(dir, want) + OpenWeight * free / ProbeLength - RoughWeight * MathF.Min(MathF.Max(0, cost - 1), RoughMost)
                - RoughWeight * MathF.Min(MathF.Max(0, roughest - 1), RoughMost)
                - crowd * CrowdWeight * InWay(c, dir) + NoseWeight * Vector2.Dot(dir, forward) + KeepWeight * Vector2.Dot(dir, keep);
            if (GroundFeel.Blocked(c.World, c.State, heading)) score -= BlockedWeight;
            score += pull * Vector2.Dot(dir, home);
            if (c.Kin is not null) score -= MateWeight * Mates(c, dir, ProbeLength);
            if (free < (v.Walk is null ? ShortWay : WalkerShortWay)) score -= v.Walk is null ? ShortWeight : WalkerShortWeight;
            if (ahead && Vector2.Dot(dir, forward) < EscapeCone) score -= EscapeWeight;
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
    /// <paramref name="away"/> turned toward its group's middle by <paramref name="weight"/>; as it was alone (or the group facing nothing).
    /// </summary>
    public static Vector2 ToGroup(in TacticContext c, Vector2 away, float weight)
    {
        if (c.Group is not { Facing: true } g) return away;

        var rear = g.Centre - c.At;
        if (rear.LengthSquared() < 1) return away;

        var want = away + Vector2.Normalize(rear) * weight;
        return want.LengthSquared() > 1e-6f ? Vector2.Normalize(want) : away;
    }

    /// <summary>
    /// The middle of its group's other members that assault (null: none): where a cautious member draws its pursuers, onto them.
    /// </summary>
    public static Vector2? Heavy(in TacticContext c)
    {
        if (c.Group is not { } g) return null;

        Vector2 sum = Vector2.Zero;
        int n = 0;
        foreach (var m in g.Members)
            if (m != c.Vehicle && m.Combat is { Engaged: true, Mode: CombatMode.GroundAssault or CombatMode.MechArmed })
                (sum, n) = (sum + new Vector2(m.Position.X, m.Position.Z), n + 1);

        return n > 0 ? sum / n : null;
    }

    /// <summary>
    /// Where a cautious member runs for when pressed: between its group's rear (<see cref="RearGap"/> behind its middle along the axis) and its
    /// heavy mates (<see cref="Heavy"/>); null alone or with its group facing nothing.
    /// </summary>
    public static Vector2? Refuge(in TacticContext c)
    {
        if (c.Group is not { Facing: true } g) return null;

        var rear = g.Centre - g.Axis * RearGap;
        return Heavy(c) is { } heavy ? (rear + heavy) / 2 : rear;
    }

    internal const float RearGap = 600;

    /// <summary>
    /// The direction from the threats' middle to the vehicle (its group's threats' with none of its own; its nose's way when it stands on it).
    /// </summary>
    public static Vector2 Away(in TacticContext c)
    {
        // None of its own in sight: its group's (its own picture's middle is then where it stands, and it went on along its nose).
        var away = c.At - (c.Picture.Count == 0 && c.Group is { Facing: true } g ? g.Enemy : c.Picture.Centre);
        return away.LengthSquared() > 1 ? Vector2.Normalize(away) : c.Forward;
    }

    /// <summary>
    /// The least reach of the weapons worked now (units; <see cref="DefaultReach"/> when none is known).
    /// </summary>
    public static float TurretReach(World world, Vehicle v)
    {
        float least = VehicleWeapons.Reach(v);
        return float.IsFinite(least) ? least : DefaultReach;
    }

    const float DefaultReach = 600;

    public static Vector2 Rotate(Vector2 d, float radians)
    {
        float cos = MathF.Cos(radians), sin = MathF.Sin(radians);
        return new Vector2(d.X * cos + d.Y * sin, -d.X * sin + d.Y * cos);
    }
}

/// <summary>
/// <see cref="CombatMode.GroundAvoid"/> (nothing to fight with): keeps out of the hostiles' way while staying with its group, there for the
/// player's orders (taking the injured, pulling back, stopping for repairs: all the player's, none of its own). It stands at its hold point
/// behind its group (<see cref="Point"/>) and, when a hostile comes near or runs for it, moves on at its top speed away from them, toward its
/// hold point and its heavy mates, holding a heading a while, then back to the point. It never flees the fight: a straight run away took a
/// vehicle 300-500 m from its group, alone with its pursuers.
/// </summary>
internal static class GroundAvoid
{
    /// <summary>
    /// The hold point: how far behind its group's middle along the group's axis (units), how far apart its members stand across it (units), and
    /// how near counts as there (units).
    /// </summary>
    const float Back = GroundTactics.RearGap, Apart = 200, There = 100;
    /// <summary>
    /// The nearest hostile's gap that moves it on (or one after it within <see cref="Chased"/>) and the gap beyond which it goes back to its
    /// point (units).
    /// </summary>
    const float Pressed = 400, Chased = 600, Clear = 600;
    /// <summary>
    /// What the way back to its point and to its heavy mates weigh against straight away from the hostiles, moving on.
    /// </summary>
    const float PointWeight = 0.6f, HeavyWeight = 0.4f;
    /// <summary>
    /// The seconds a heading is held before another is taken, unless one scores better by <see cref="Switch"/>; its share of its top speed on
    /// its way to its point.
    /// </summary>
    const float HoldSeconds = 2, Switch = 0.4f, CruiseShare = 0.6f;

    public static CombatPlan Plan(in TacticContext c)
    {
        var state = c.State;
        var v = c.Vehicle;
        var point = Point(c);
        state.Avoiding = state.Avoiding ? c.Picture.Nearest < Clear : c.Picture.Nearest < Pressed || Chaser(c.Picture);
        if (!state.Avoiding)
        {
            var to = point - c.At;
            if (to.Length() <= There) return new CombatPlan(c.At, 0, false, CombatIntent.Hold);

            var (way, open, _, bumps) = GroundTactics.Choose(c, Vector2.Normalize(to), 1, Vector2.Zero);
            // Wheels go to the place itself by near searches (GroundTactics.Leg); a walker steers along the heading.
            return new CombatPlan(v.Walk is null ? point : c.At + way * GroundTactics.ProbeLength,
                MathF.Min(v.Definition.TopSpeed * CruiseShare, GroundFeel.Safe(v, open, bumps)), false, CombatIntent.Hold);
        }

        var want = GroundTactics.Away(c) + PointWeight * Toward(c.At, point) + HeavyWeight * Toward(c.At, GroundTactics.Heavy(c) ?? c.At);
        want = want.LengthSquared() > 1e-6f ? Vector2.Normalize(want) : GroundTactics.Away(c);
        var keep = c.World.Tick < state.HoldUntil ? state.Hold : Vector2.Zero;
        var (dir, free, _, rough) = GroundTactics.Choose(c, want, 1, keep * (1 + Switch), escape: true);
        if (c.World.Tick >= state.HoldUntil || Vector2.Dot(dir, state.Hold) < GroundTactics.SameHeading) (state.Hold, state.HoldUntil) = (dir, c.World.Tick + c.Ticks(HoldSeconds));

        return new CombatPlan(c.At + dir * GroundTactics.ProbeLength, GroundFeel.Safe(v, free, rough, c.Picture.Near > 0), false, CombatIntent.Avoid);
    }

    /// <summary>
    /// Its hold point: behind the middle of its group's members the AI drives (<see cref="CombatGroup.Centre"/>), across the axis by its place
    /// among them, within the soft leash of the anchor; alone, its own anchor.
    /// </summary>
    public static Vector2 Point(in TacticContext c)
    {
        if (c.Group is not { } g) return c.Anchor;

        int index = g.Members.IndexOf(c.Vehicle);
        var across = new Vector2(g.Axis.Y, -g.Axis.X) * ((index - (g.Members.Count - 1) / 2f) * Apart);
        var point = g.Centre - (g.Facing ? g.Axis * Back : Vector2.Zero) + across;
        var off = point - g.Anchor;
        return off.Length() > GroundTactics.LeashSoft ? g.Anchor + Vector2.Normalize(off) * GroundTactics.LeashSoft : point;
    }

    /// <summary>
    /// Whether a hostile after it (its fight's target aboard, or besieging it) is within <see cref="Chased"/>.
    /// </summary>
    static bool Chaser(CombatPicture p)
    {
        for (int i = 0; i < p.Count; i++)
            if ((p.Hostiles[i].Targets || p.Hostiles[i].Besieges) && p.Hostiles[i].Gap < Chased) return true;

        return false;
    }

    static Vector2 Toward(Vector2 from, Vector2 to) => (to - from).LengthSquared() > 1 ? Vector2.Normalize(to - from) : Vector2.Zero;
}

/// <summary>
/// <see cref="CombatMode.GroundRange"/>: keeps the nearest hostile that fights hand to hand between <see cref="KeepOut"/> and its gunners'
/// reach, circling the crowd on long legs (a turret fires only steady, and the body's turns swing its base): out and round when they come
/// near, round at a cruise in the band, in toward the crowd when they are out of reach.
/// </summary>
internal static class GroundRange
{
    /// <summary>
    /// The least gap kept to a hostile that fights hand to hand (units: inside it, it goes at its top speed), the gap it settles at (a share of
    /// the turrets' reach, at least <see cref="SettleRoom"/> past the least), and how far out past it counts as too far. Kept at 15 m, a
    /// cruising vehicle was run down by guards faster than its cruise and had one at its side a third of the time.
    /// </summary>
    const float KeepOut = 300, Settle = 0.35f, SettleRoom = 150, TooFar = 1.6f;
    /// <summary>
    /// How much the way to its group's refuge (<see cref="GroundTactics.Refuge"/>) weighs against its way out and round when they come near:
    /// its pursuers run onto its heavy mates.
    /// </summary>
    const float RefugeWeight = 0.6f;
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
        float settle = MathF.Max(KeepOut + SettleRoom, Settle * GroundTactics.TurretReach(c.World, v));
        var away = GroundTactics.Away(c);
        Vector2 want;
        float speed;
        CombatIntent intent;
        if (near < settle)
        {
            // Out and round: the nearer they are, the straighter away.
            float arc = near < KeepOut ? OutArc : OutArc + (BandArc - OutArc) * (near - KeepOut) / (settle - KeepOut);
            want = GroundTactics.Rotate(away, state.Side * arc);
            if (GroundTactics.Refuge(c) is { } refuge && refuge - c.At is var to && to.LengthSquared() > 1)
                want = Vector2.Normalize(want + RefugeWeight * Vector2.Normalize(to));
            speed = near < KeepOut ? v.Definition.TopSpeed : v.Definition.TopSpeed * CruiseShare;
            intent = CombatIntent.Kite;
        }
        // Closing in only within the soft leash: beyond it, it circles where it is.
        else if (near > TooFar * settle && (!c.Anchored || Vector2.Distance(c.At, c.Anchor) <= GroundTactics.LeashSoft))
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

        if (Arc(c, settle) is { } back) (want, intent) = (back, CombatIntent.Kite);
        if (c.Idle && GroundTactics.Slot(c, settle) - c.At is { } slot && slot.LengthSquared() > 1)
            (want, speed, intent) = (Vector2.Normalize(slot), v.Definition.TopSpeed * CloseShare, CombatIntent.Close);

        var keep = c.World.Tick < state.HoldUntil ? state.Hold : Vector2.Zero;
        var (dir, free, _, rough) = GroundTactics.Choose(c, want, 1, keep * (1 + Switch), escape: intent == CombatIntent.Kite);
        // Its way round runs into the ground or the crowd: round the other way.
        if (free < SideRoom && Vector2.Dot(dir, want) < SideTurn) state.Side = -state.Side;
        if (c.World.Tick >= state.HoldUntil || Vector2.Dot(dir, state.Hold) < GroundTactics.SameHeading) (state.Hold, state.HoldUntil) = (dir, c.World.Tick + c.Ticks(LegSeconds));

        return new CombatPlan(c.At + dir * GroundTactics.ProbeLength, MathF.Min(speed, GroundFeel.Safe(v, free, rough, near < KeepOut)), false, intent);
    }

    /// <summary>
    /// How far round the threats' middle from its group's side a group's range vehicle may circle (radians, about 70 degrees): past it, it was
    /// round behind the gate's structures, out of its mates' fight.
    /// </summary>
    const float GroupArc = 1.2f;

    /// <summary>
    /// The way back into its group's arc (<see cref="GroupArc"/> either side of the group's side of the threats, at <paramref name="settle"/>
    /// from their middle) when it circled out of it; null within it or alone.
    /// </summary>
    static Vector2? Arc(in TacticContext c, float settle)
    {
        if (c.Group is not { Facing: true } g) return null;

        var from = c.At - g.Enemy;
        if (from.LengthSquared() < 1) return null;

        var side = -g.Axis;
        float off = GroundFeel.Angle(MathF.Atan2(from.X, from.Y) - MathF.Atan2(side.X, side.Y));
        if (MathF.Abs(off) <= GroupArc) return null;

        float heading = MathF.Atan2(side.X, side.Y) + Math.Clamp(off, -GroupArc, GroupArc);
        var to = g.Enemy + new Vector2(MathF.Sin(heading), MathF.Cos(heading)) * settle - c.At;
        return to.LengthSquared() > 1 ? Vector2.Normalize(to) : null;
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
    /// How much a group's member draws the pursuit toward its group's middle (against straight away from it): onto its mates' turrets.
    /// </summary>
    const float DrawToGroup = 0.6f;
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
    /// short of closed ground its middle ends and how far its nose at least (a long one's stood out over the ledge its middle kept off), and how
    /// many hostiles may stand within <see cref="EndClear"/> of its end.
    /// </summary>
    const float Overshoot = 250, Through = 60, PassSeconds = 12, WallGap = 100, NoseGap = 60, EndClear = 80;
    const int EndMost = 2;
    /// <summary>
    /// What makes it break out: under <see cref="SlowSpeed"/> with hostiles within <see cref="CloseGap"/> for <see cref="SlowSeconds"/>, or
    /// more than <see cref="PressMost"/> of them that near; how far it heads out (units) and the most seconds that takes.
    /// </summary>
    const float SlowSpeed = 20, SlowSeconds = 2.5f, BreakRun = 300, BreakSeconds = 4;
    public const float CloseGap = 60;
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
        // A reverse smash backs into them on purpose.
        if (state.Phase != CombatIntent.BreakOut && (state.Slow >= SlowSeconds || close > PressMost && state.Phase is not (CombatIntent.Charge or CombatIntent.Smash)))
        {
            if (state.Phase == CombatIntent.Smash) Smashed(c, "slowed");
            return BreakOut(c);
        }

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

            case CombatIntent.Smash:
                if (tick < state.HoldUntil && Vector2.Distance(at, state.Hold) > Through) return new CombatPlan(state.Hold, VehicleDriver.BackingSpeed, true, CombatIntent.Smash);
                Smashed(c, tick < state.HoldUntil ? "through" : "time");
                return ComeRound(c, start: true);

            case CombatIntent.DrawOut:
                if (Smash(c) is { } smash) return smash;
                float drawn = (tick - state.PhaseTick) * c.World.TickSeconds;
                if (drawn >= DrawMost || drawn >= DrawLeast && c.Picture.Nearest >= DrawGap || c.Idle) return ComeRound(c, start: true);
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
    /// A reverse smash: the melee hostiles behind its tail within <see cref="SmashReach"/> and the cone (<see cref="SmashCone"/>, a share of how
    /// far behind) that start one, at least <see cref="SmashPack"/> with the nearest within <see cref="SmashNear"/> (units); how far past the
    /// last it backs (units), the least seconds between two, how far its trail may stray from the straight way back (units) and the seconds its
    /// stop takes at most.
    /// </summary>
    const float SmashReach = 200, SmashCone = 0.7f, SmashNear = 80, SmashPast = 40, SmashEvery = 10, TrailSlack = 30, SmashStop = 2.5f;
    const int SmashPack = 4;

    /// <summary>
    /// Drawing the pursuit out, a vehicle that rams with a pack strung out close behind it stops and backs over its own track through them
    /// (<see cref="CombatIntent.Smash"/>): a heavy body knocks down whoever it backs into at any speed, and they run onto it. Only where its
    /// trail runs straight back that far (ground it has just driven over), open on its window with its mates' bodies closed and no mate's way
    /// on it, within the firm leash; with more of them than its backing carries through (<see cref="Carry"/> at
    /// <see cref="VehicleDriver.BackingSpeed"/>, the body's share of the hit by its own mass) it comes round for a pass instead. Null: none.
    /// </summary>
    static CombatPlan? Smash(in TacticContext c)
    {
        var state = c.State;
        var v = c.Vehicle;
        long tick = c.World.Tick;
        if (v.Walk is not null || v.Speed <= 0 || state.TrailCount < 2 || state.SmashTick != long.MinValue && tick - state.SmashTick < c.Ticks(SmashEvery))
            return null;

        var at = c.At;
        var back = -c.Forward;
        float half = v.Definition.Size.Z / 2;
        var p = c.Picture;
        int pack = 0;
        float last = 0, nearest = float.MaxValue;
        for (int i = 0; i < p.Count; i++)
        {
            ref readonly var h = ref p.Hostiles[i];
            if (h.Ranged) continue;

            var to = h.At - at;
            float along = Vector2.Dot(to, back) - half;
            if (along <= 0 || along > SmashReach || MathF.Abs(to.X * back.Y - to.Y * back.X) > v.Definition.HalfWidth + SmashCone * along) continue;

            pack++;
            (last, nearest) = (MathF.Max(last, along), MathF.Min(nearest, h.Gap));
        }

        if (pack < SmashPack || nearest > SmashNear) return null;

        float run = half + last + SmashPast;
        if (!Backed(state, at, back, run, v.Definition.HalfWidth)) return null;
        if (GroundTactics.Lines(c) is { } w && MathF.Max(0, w.Free(at, back, run + half).Free - half) < run) return null;
        if (c.Kin is not null && GroundTactics.Mates(c, back, run) > 0) return null;

        var end = at + back * run;
        if (c.Anchored && Vector2.Distance(end, c.Anchor) > GroundTactics.LeashFirm) return null;

        state.SmashTick = tick;
        float carry = CarryMargin * MathF.Log(SlowSpeed / VehicleDriver.BackingSpeed) / MathF.Log(1 - CombatChoice.BodyMass / (CombatChoice.BodyMass + v.Mass));
        if (pack > carry)
        {
            if (CombatTrace.On) CombatTrace.State(c.World, v, "ai-smash", $"round pack={pack} carry={carry:0}");
            return ComeRound(c, start: true);
        }

        Enter(c, CombatIntent.Smash);
        (state.Hold, state.HoldUntil) = (end, tick + c.Ticks(SmashStop + run / VehicleDriver.BackingSpeed * 1.5f));
        if (CombatTrace.On) CombatTrace.State(c.World, v, "ai-smash", $"back pack={pack} nearest={nearest / 10:0.0} run={run / 10:0} carry={carry:0}");
        return new CombatPlan(end, VehicleDriver.BackingSpeed, true, CombatIntent.Smash);
    }

    /// <summary>
    /// Whether the vehicle's trail runs straight back from <paramref name="at"/> along <paramref name="back"/> for <paramref name="run"/>
    /// (units), within its half width and <see cref="TrailSlack"/> of that line all the way.
    /// </summary>
    static bool Backed(CombatState state, Vector2 at, Vector2 back, float run, float halfWidth)
    {
        float covered = 0;
        for (int i = 0; i < state.TrailCount && covered < run; i++)
        {
            var p = state.Trail[(state.TrailHead - i + VehicleCombat.TrailPoints) % VehicleCombat.TrailPoints];
            var to = p - at;
            if (MathF.Abs(to.X * back.Y - to.Y * back.X) > halfWidth + TrailSlack) return false;

            covered = MathF.Max(covered, Vector2.Dot(to, back));
        }

        return covered >= run;
    }

    /// <summary>
    /// A reverse smash ends (for the trace).
    /// </summary>
    static void Smashed(in TacticContext c, string why)
    {
        if (CombatTrace.On) CombatTrace.State(c.World, c.Vehicle, "ai-smash-end", why);
    }

    /// <summary>
    /// Away from the threats where the ground is open and smooth, at the speed the ground allows, holding a heading a while.
    /// </summary>
    static CombatPlan DrawOut(in TacticContext c, bool start)
    {
        var state = c.State;
        if (start) Enter(c, CombatIntent.DrawOut);
        var keep = c.World.Tick < state.HoldUntil ? state.Hold : Vector2.Zero;
        var want = GroundTactics.ToGroup(c, GroundTactics.Away(c), DrawToGroup);
        var (dir, free, _, rough) = GroundTactics.Choose(c, want, 1, keep * (1 + DrawSwitch), escape: true);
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
            if (CombatTrace.On) CombatTrace.State(c.World, v, "ai-noline", $"empty={state.Refused[0]} shut={state.Refused[1]} crowded={state.Refused[2]} heavy={state.Refused[3]} mates={state.Refused[4]} far={state.Refused[5]}");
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
        var (dir, _, _, rough) = GroundTactics.Choose(c, GroundTactics.Away(c), OutCrowd, c.Forward, leash: false);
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
        float half = v.Definition.Size.Z / 2;
        var from = c.At + dir * half;
        var (free, _, rough) = GroundTactics.Lines(c) is { } lines ? lines.Free(c.At, dir, way.Length() + half)
            : GroundFeel.Probe(c.Map, from, dir, way.Length(), v.Definition.HalfWidth, ref budget, GroundTactics.Bank(v), GroundTactics.Climb(v));
        if (v.Walk is null) free = MathF.Max(0, free - half);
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
        // Half its length taken off every line, as the other looks do, would refuse an ordinary vehicle, whose nose WallGap keeps clear, passes
        // over open ground: these lines reach the window's edge, which ends them as closed ground does.
        float gap = MathF.Max(WallGap, v.Definition.Size.Z / 2 + NoseGap);
        int budget = GroundFeel.BlockBudget;
        var climb = GroundTactics.Climb(v);
        var lines = GroundTactics.Lines(c);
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
            // A wheeled vehicle's line is one its searches would drive (GroundPaths.Lines: the same map, room and rules), its mates' bodies closed.
            var (free, _, rough) = lines is { } w ? w.Free(at, dir, length + gap)
                : GroundFeel.Probe(c.Map, at, dir, length + gap, v.Walk is null ? v.Definition.HalfWidth : WalkerGround.Feet(v.Definition), ref budget, GroundTactics.Bank(v), climb);
            if (free < last + Through + gap)
            {
                refused[1]++;   // it would end among them or at a wall
                continue;
            }

            length = MathF.Min(length, free - gap);
            var end = at + dir * length;
            if (c.Kin is not null && GroundTactics.Mates(c, dir, length) > 0)
            {
                refused[4]++;   // a mate's body or line on it: its pass, or the mate's
                continue;
            }

            if (c.Anchored && Vector2.Distance(end, c.Anchor) > GroundTactics.LeashFirm)
            {
                refused[5]++;
                continue;
            }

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
