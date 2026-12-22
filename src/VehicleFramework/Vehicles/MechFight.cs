using System.Numerics;

namespace VehicleFramework.Vehicles;

/// <summary>
/// <see cref="CombatMode.MechArmed"/>: a walker that fights by its weapons' arcs. Pursued, it runs backward at once (<see cref="CombatIntent.Back"/>),
/// its pursuers in front of it and in its arcs, steering its tail along open ground clear of hostiles and its leash, as long as they come at it;
/// with nobody coming at it, it turns to bring the most of them into its arcs (<see cref="CombatIntent.Face"/>) and stands while its weapons
/// work (<see cref="CombatIntent.Fire"/>). Each choice is scored by a short prediction of the fight (<see cref="Predict"/>): the walker turns at
/// its turn rate and speeds up as its legs let it, its pursuers run at it at their pace. It never backs into anyone; with no way behind it
/// runs forward to open ground (<see cref="CombatIntent.Run"/>), and with no way at all free of hostiles it breaks out by the one with fewest
/// in it (<see cref="CombatIntent.BreakOut"/>).
/// </summary>
internal static class MechFight
{
    /// <summary>
    /// How it moves as the prediction has it: its turn rate (radians a second), how fast it speeds up (units a second each second), its speed
    /// now along its nose and the angle off its nose past which it stands to turn (radians: its driver's pivot).
    /// </summary>
    public readonly record struct Mover(float Turn, float Accel, float Speed, float Pivot = 0.5f);

    /// <summary>
    /// What the prediction weighs: the seconds a hostile stands in an arc and reach, the seconds the nearest of them stands in two arcs,
    /// how much melee hostiles outside every arc within <see cref="MechSight.BehindReach"/> weigh (by nearness, a second each), the seconds a
    /// melee hostile is at its body, and the nearest melee hostile's gap at the end (units).
    /// </summary>
    public readonly record struct Outcome(float Fire, float Both, float Rear, float Contact, float EndGap);

    /// <summary>
    /// How far ahead the prediction looks and its step (seconds).
    /// </summary>
    public const float Horizon = 5, Step = 0.5f;
    /// <summary>
    /// A melee hostile's reach past the footprint: at its body (units).
    /// </summary>
    public const float Reach = 25;
    /// <summary>
    /// The least pace its pursuers are taken to run at (units a second: a guard's run), whatever they do this moment.
    /// </summary>
    public const float PaceFloor = 70;

    /// <summary>
    /// The pace its melee pursuers run at (units a second): the third quarter of the speeds of those whose fight is with it, at least
    /// <see cref="PaceFloor"/>.
    /// </summary>
    public static float Pace(ReadOnlySpan<Hostile> hostiles)
    {
        Span<float> speeds = stackalloc float[hostiles.Length];
        int n = 0;
        foreach (var h in hostiles)
            if (!h.Ranged && (h.Targets || h.Besieges)) speeds[n++] = h.Velocity.Length();

        if (n == 0) return PaceFloor;

        var sorted = speeds[..n];
        sorted.Sort();
        return MathF.Max(PaceFloor, sorted[Math.Min(n - 1, 3 * n / 4)]);
    }

    /// <summary>
    /// The fight as it goes over <see cref="Horizon"/> if the walker at <paramref name="at"/> with its nose at <paramref name="nose"/> turns
    /// to <paramref name="heading"/> and goes along it at <paramref name="speed"/> (units a second; 0: it stands, negative: it backs): it stands
    /// to turn past its pivot, then turns as it goes, speeding up at its rate. Melee hostiles whose fight is with it run at it at
    /// <paramref name="pace"/> or their own speed if faster, up to its body; others keep their way; ranged ones stand.
    /// </summary>
    public static Outcome Predict(ReadOnlySpan<Hostile> hostiles, ReadOnlySpan<FireArc> arcs, Vector2 at, float nose, Mover m, float pace,
        float heading, float speed)
    {
        int n = hostiles.Length;
        Span<Vector2> where = stackalloc Vector2[n];
        Span<float> offset = stackalloc float[n];
        for (int i = 0; i < n; i++)
        {
            where[i] = hostiles[i].At;
            offset[i] = MathF.Max(0, Vector2.Distance(at, hostiles[i].At) - hostiles[i].Gap);
        }

        float fire = 0, both = 0, rear = 0, contact = 0, end = CombatPicture.Radius;
        float now = MathF.Abs(GroundFeel.Angle(heading - nose)) > m.Pivot ? 0 : MathF.Abs(m.Speed) * MathF.Sign(speed);
        var p = at;
        for (float t = Step; t <= Horizon + 1e-3f; t += Step)
        {
            // The walker: turned toward the heading, standing while it is past its pivot, else going and speeding up.
            float off = GroundFeel.Angle(heading - nose);
            nose += Math.Clamp(off, -m.Turn * Step, m.Turn * Step);
            if (MathF.Abs(GroundFeel.Angle(heading - nose)) > m.Pivot) now = 0;
            else now += Math.Clamp(speed - now, -m.Accel * Step, m.Accel * Step);
            p += new Vector2(MathF.Sin(nose), MathF.Cos(nose)) * (now * Step);

            float nearest = CombatPicture.Radius, nearestGap = float.MaxValue;
            int nearestArcs = 0;
            bool any = false;
            for (int i = 0; i < n; i++)
            {
                ref readonly var h = ref hostiles[i];
                var to = p - where[i];
                float distance = to.Length();
                if (!h.Ranged)
                {
                    if (h.Targets || h.Besieges)
                    {
                        float run = MathF.Min(MathF.Max(pace, h.Velocity.Length()) * Step, MathF.Max(0, distance - offset[i] - Reach * 0.5f));
                        if (distance > 1e-3f) where[i] += to / distance * run;
                    }
                    else where[i] += h.Velocity * Step;

                    distance = Vector2.Distance(p, where[i]);
                }

                float gap = MathF.Max(0, distance - offset[i]);
                int covering = MechSight.Covering(arcs, MechSight.Bearing(p, nose, where[i]), distance);
                any |= covering > 0;
                if (h.Ranged) continue;

                if (gap < nearest) nearest = gap;
                if (gap <= Reach) contact += Step;
                if (covering == 0 && gap < MechSight.BehindReach) rear += Step * (1 - gap / MechSight.BehindReach);
                if (covering > 0 && gap < nearestGap) (nearestGap, nearestArcs) = (gap, covering);
            }

            if (any) fire += Step;
            if (nearestArcs > 1) both += Step;
            end = nearest;
        }

        return new Outcome(fire, both, rear, MathF.Min(contact, Horizon), end);
    }

    /// <summary>
    /// The weights of a facing's score: fire, two arms on the nearest, hostiles at its back, at its body.
    /// </summary>
    const float FireWeight = 1, BothWeight = 0.5f, RearWeight = 0.5f, ContactWeight = 2;
    /// <summary>
    /// The weights of a run's score: the gap it ends with (per <see cref="GapUnit"/>), fire on the way, the time hostiles stand at its back or
    /// its body.
    /// </summary>
    const float GapWeight = 1, GapUnit = 100, RunFire = 0.3f, RunRear = 0.3f, RunContact = 2;

    /// <summary>
    /// A facing's score (<see cref="Predict"/> standing).
    /// </summary>
    public static float FaceScore(in Outcome o) =>
        FireWeight * o.Fire + BothWeight * o.Both - RearWeight * o.Rear - ContactWeight * o.Contact;

    /// <summary>
    /// A run's score by the fight alone (<see cref="Predict"/> at its speed); the ground, the leash and the mates are added by the planner.
    /// </summary>
    public static float RunScore(in Outcome o) =>
        GapWeight * MathF.Min(o.EndGap, CombatPicture.Close * 4) / GapUnit + RunFire * o.Fire - RunRear * o.Rear - RunContact * o.Contact;

    /// <summary>
    /// The facings looked at (a full turn), and the run headings.
    /// </summary>
    const int Facings = 24, Headings = 16;
    /// <summary>
    /// How near its facing its nose must be to stand and fire (radians), how much better another facing must score to be turned to (an
    /// arm's swing is no reason to turn the body), and the run heading's and the tail's hold (seconds) and margin.
    /// </summary>
    const float Faced = 0.3f, FaceSwitch = 0.5f, RunHold = 2, RunSwitch = 0.5f;
    /// <summary>
    /// How long it stays pursued with no pursuer seen (seconds), and how much further off it takes them for pursuers the more health it lost
    /// (at none left, by this share).
    /// </summary>
    const float QuietSeconds = 3, HealthMargin = 0.5f;
    /// <summary>
    /// The weights a run heading's ground and place add: open way (share of the probe), rough ground, a short way, keeping its group's
    /// mates' ways clear.
    /// </summary>
    const float OpenWeight = 1, RoughWeight = 0.3f, ShortWeight = 10, MateWeight = 1.5f;

    public static CombatPlan Plan(in TacticContext c)
    {
        var state = c.State;
        var v = c.Vehicle;
        var walker = v.Definition.Walker!;
        Span<FireArc> arcs = stackalloc FireArc[MechSight.MostArcs];
        arcs = arcs[..MechSight.Arcs(c.World, v, arcs)];
        var hostiles = c.Picture.Hostiles.AsSpan(0, c.Picture.Count);
        float nose = MathF.Atan2(c.Forward.X, c.Forward.Y);
        if (hostiles.Length == 0)
        {
            // Those it outran, past its picture: it faces them and waits (VehicleCombat.WalkerWatch).
            var to = c.Picture.WatchCentre - c.At;
            return c.Picture.Watched + c.Picture.Others > 0 && to.LengthSquared() > 1 ? Face(c, nose, MathF.Atan2(to.X, to.Y)) : new CombatPlan(c.At, 0, false, CombatIntent.Fire);
        }

        var m = new Mover(MathF.Min(walker.TurnRate, walker.TurnIn(walker.QuickStance)), MathF.Max(walker.Acceleration, 1), v.Speed);
        float pace = Pace(hostiles);
        state.Pace = pace;
        if (Pursued(c, hostiles))
        {
            Smooth(c, hostiles);
            // A break-out is held while its heading is: let go the moment a way back opened between two looks, it went back and forth
            // between backing and breaking out among them.
            if (state.Phase == CombatIntent.BreakOut && c.World.Tick < state.HoldUntil) return BreakOut(c, hostiles);

            // Too slow to open the gap, it walks over those at its feet rather than backing into them.
            float nearest = MechSight.Chase(hostiles, c.At, Vector2.Zero).Gap;
            if (CloseQuarters(Outruns(VehicleDriver.Backing(v.Definition), state.Closing), nearest, state.Phase == CombatIntent.Trample))
            {
                Enter(c, CombatIntent.Trample);
                return Trample(c, hostiles);
            }

            // With its pursuers still far it backs only onto open ground: into a pocket it went on backing until they closed round it there.
            float gap = MechSight.Pursuit(hostiles, c.At, PursuitReach(c)).Gap;
            bool far = gap > PursuerFar;
            if (Retreat(c, arcs, hostiles, nose, m, pace, gap) is { } backing)
            {
                Enter(c, CombatIntent.Back);
                return backing;
            }

            if (far)
            {
                if (Open(c, hostiles) is { } open)
                {
                    if (CombatTrace.On && c.State.Phase != CombatIntent.Run) CombatTrace.State(c.World, c.Vehicle, "ai-open", $"gap={gap / 10:0}");
                    Enter(c, CombatIntent.Run);
                    return open;
                }

                var (stand, _) = Facing(c, arcs, hostiles, nose, m, pace);
                return Face(c, nose, stand);
            }

            Enter(c, CombatIntent.Run);
            if (Run(c, arcs, hostiles, nose, m, pace) is { } running) return running;

            Enter(c, CombatIntent.BreakOut);
            return BreakOut(c, hostiles);
        }

        var (facing, _) = Facing(c, arcs, hostiles, nose, m, pace);
        return Face(c, nose, facing);
    }

    /// <summary>
    /// Whether it is pursued: a melee hostile comes at it (<see cref="MechSight.Pursuit"/>, from further off the more health it lost, and
    /// once pursued from further still, <see cref="PursuitKeep"/>), or did within the last <see cref="QuietSeconds"/>.
    /// </summary>
    static bool Pursued(in TacticContext c, ReadOnlySpan<Hostile> hostiles)
    {
        var state = c.State;
        if (MechSight.Pursuit(hostiles, c.At, KeptReach(c)).Count > 0) (state.Pursued, state.QuietTick) = (true, c.World.Tick);
        else if (state.Pursued && c.World.Tick - state.QuietTick >= c.Ticks(QuietSeconds)) state.Pursued = false;
        return state.Pursued;
    }

    /// <summary>
    /// How long it has had no pursuer before its leash takes it back toward its group (seconds): returning as soon as it was not pursued, it
    /// walked back into the pursuit, backed off again, and went to and fro between the two.
    /// </summary>
    const float ReturnQuiet = 8;

    /// <summary>
    /// Whether its leash may take it back toward its group: no pursuer for <see cref="ReturnQuiet"/>.
    /// </summary>
    public static bool Settled(in TacticContext c) => !c.State.Pursued && c.World.Tick - c.State.QuietTick >= c.Ticks(ReturnQuiet);

    static float PursuitReach(in TacticContext c) => MechSight.PursuitReach * (1 + HealthMargin * (1 - CombatChoice.Health(c.Vehicle)));

    /// <summary>
    /// How much further off than its pursuit's reach a pursued walker still counts those coming at it: its guns downed the leading runner
    /// as it closed, the next was just past the reach, and it stopped and backed again with every one.
    /// </summary>
    const float PursuitKeep = 1.35f;

    static float KeptReach(in TacticContext c) => PursuitReach(c) * (c.State.Pursued ? PursuitKeep : 1);

    static void Enter(in TacticContext c, CombatIntent phase)
    {
        if (c.State.Phase == phase) return;

        (c.State.Phase, c.State.PhaseTick, c.State.HoldUntil) = (phase, c.World.Tick, long.MinValue);
        if (CombatTrace.On) CombatTrace.State(c.World, c.Vehicle, "ai-phase", phase.ToString());
    }

    /// <summary>
    /// The best facing (a heading of its nose, radians) and its score: the most fire over the prediction standing, by
    /// <see cref="FaceScore"/>; its nose now and the facing it held win ties within <see cref="FaceSwitch"/>.
    /// </summary>
    static (float Heading, float Score) Facing(in TacticContext c, ReadOnlySpan<FireArc> arcs, ReadOnlySpan<Hostile> hostiles, float nose, Mover m,
        float pace)
    {
        var state = c.State;
        float held = state.Phase is CombatIntent.Face or CombatIntent.Fire ? MathF.Atan2(state.Hold.X, state.Hold.Y) : nose;
        float bestHeading = held, best = FaceScore(Predict(hostiles, arcs, c.At, nose, m, pace, held, 0)) + FaceSwitch;
        float here = FaceScore(Predict(hostiles, arcs, c.At, nose, m, pace, nose, 0)) + FaceSwitch;
        if (here > best) (bestHeading, best) = (nose, here);
        for (int k = 0; k < Facings; k++)
        {
            float heading = GroundFeel.Angle(k * MathF.Tau / Facings);
            float score = FaceScore(Predict(hostiles, arcs, c.At, nose, m, pace, heading, 0));
            if (score > best) (bestHeading, best) = (heading, score);
        }

        return (bestHeading, best);
    }

    /// <summary>
    /// Standing to its facing: turning on the spot to it, then firing, a creep along its nose (the driver turns only toward a point it goes for).
    /// </summary>
    static CombatPlan Face(in TacticContext c, float nose, float facing)
    {
        var state = c.State;
        var dir = new Vector2(MathF.Sin(facing), MathF.Cos(facing));
        state.Hold = dir;
        bool faced = MathF.Abs(GroundFeel.Angle(facing - nose)) <= Faced;

        Enter(c, faced ? CombatIntent.Fire : CombatIntent.Face);
        return new CombatPlan(c.At + dir * GroundTactics.ProbeLength, Creep, false, faced ? CombatIntent.Fire : CombatIntent.Face);
    }

    /// <summary>
    /// The tails looked at while it backs (a full turn, besides its tail now); what a tail's score adds to the fight's (<see cref="FaceScore"/>):
    /// the gap it ends with (per <see cref="GapUnit"/>), its room (<see cref="Room"/>, a share of <see cref="RoomReach"/>), less
    /// <see cref="ShortWeight"/> for a way back shorter than <see cref="LongBack"/> stops at its backing speed, and keeping its tail (a dot
    /// product); and how far its way back is kept clear of hostiles (seconds at its backing speed).
    /// </summary>
    const int Tails = 16;
    const float BackGap = 0.5f, BackRoom = 3, LongBack = 2, TailSwitch = 0.5f, BackLook = 2;
    /// <summary>
    /// How far its room behind is looked at (units), and the angle off its way back its sides are looked along (radians).
    /// </summary>
    const float RoomReach = 2 * GroundTactics.ProbeLength, RoomSide = 0.9f;
    /// <summary>
    /// The map's blocks a look may work out for its ways back (unknown ground closes a way back).
    /// </summary>
    const int BackBudget = 16;

    /// <summary>
    /// The open ground along <paramref name="dir"/> from its tail (units, up to <see cref="RoomReach"/>) and its room: that and the less open of
    /// its sides from halfway along it (each up to half of it), a share of the most. Straight lines alone took it back up gullies and into
    /// pockets, where the pursuit caught it with no way out.
    /// </summary>
    static (float Free, float Room) Room(in TacticContext c, Vector2 dir, float feet, ref int budget)
    {
        if (c.Map is null) return (0, 0);

        var tail = c.At + dir * (c.Vehicle.Definition.Size.Z / 2);
        float free = GroundFeel.Probe(c.Map, tail, dir, RoomReach, feet, ref budget).Free, side = RoomReach / 2;
        var mid = tail + dir * (free / 2);
        foreach (float turn in (ReadOnlySpan<float>)[RoomSide, -RoomSide])
        {
            var way = new Vector2(dir.X * MathF.Cos(turn) + dir.Y * MathF.Sin(turn), -dir.X * MathF.Sin(turn) + dir.Y * MathF.Cos(turn));
            side = MathF.Min(side, GroundFeel.Probe(c.Map, mid, way, RoomReach / 2, feet, ref budget).Free);
        }

        return (free, (free + side) / (1.5f * RoomReach));
    }

    /// <summary>
    /// Backing from its pursuers: the tail whose prediction at its backing speed keeps the most of them in its arcs and away from its body, on
    /// ground open behind it as far as it takes to stop (<see cref="WalkerGround.Backable"/>), with no hostile in its way back, by its place;
    /// held a while. Null: no way back is open and clear.
    /// </summary>
    static CombatPlan? Retreat(in TacticContext c, ReadOnlySpan<FireArc> arcs, ReadOnlySpan<Hostile> hostiles, float nose, Mover m, float pace,
        float gap)
    {
        var state = c.State;
        var d = c.Vehicle.Definition;
        int budget = GroundFeel.BlockBudget, backBudget = BackBudget;
        float reach = KeptReach(c), full = BackPace(state.Closing, MechSight.Pursuit(hostiles, c.At, reach).Gap, VehicleDriver.Backing(d), reach), half = d.Size.Z / 2, feet = WalkerGround.Feet(d), tail = nose + MathF.PI;
        var keep = state.Phase == CombatIntent.Back && c.World.Tick < state.HoldUntil ? state.Hold : Vector2.Zero;
        (Vector2 Dir, float Speed, float Score) best = (Vector2.Zero, 0, float.MinValue);
        for (int k = -1; k < Tails; k++)
        {
            float heading = k < 0 ? tail : k * MathF.Tau / Tails;
            var dir = new Vector2(MathF.Sin(heading), MathF.Cos(heading));
            if (InWay(hostiles, c.At, dir, half + full * BackLook + GroundTactics.WayMargin, feet + GroundTactics.WayMargin) > 0) continue;

            float speed = WalkerGround.Backable(c, -dir, full, ref backBudget);
            if (speed <= 0) continue;

            var (free, room) = Room(c, dir, feet, ref budget);
            if (Pocket(gap, room)) continue;

            var o = Predict(hostiles, arcs, c.At, nose, m, pace, heading + MathF.PI, -speed);
            float score = FaceScore(o) + BackGap * MathF.Min(o.EndGap, CombatPicture.Close * 4) / GapUnit + BackRoom * room
                + TailSwitch * Vector2.Dot(dir, keep) + Place(c, dir);
            if (free < LongBack * WalkerGround.Need(c.Vehicle, speed)) score -= ShortWeight;
            if (score > best.Score) best = (dir, speed, score);
        }

        if (best.Score == float.MinValue) return null;

        if (c.World.Tick >= state.HoldUntil || Vector2.Dot(best.Dir, state.Hold) < GroundTactics.SameHeading)
            (state.Hold, state.HoldUntil) = (best.Dir, c.World.Tick + c.Ticks(RunHold));
        return new CombatPlan(c.At + best.Dir * GroundTactics.ProbeLength, best.Speed, true, CombatIntent.Back);
    }

    /// <summary>
    /// Paced backing: how much faster than its pursuers close it backs (the gap opens slowly and its arcs stay on them), the gap (units from its
    /// footprint) under which it backs faster, rising to its full backing at <see cref="PaceFull"/>, the gap past which it eases off, down to
    /// <see cref="PaceSlack"/> of their speed at its pursuit's reach (the gap then holds short of it), the least speed it backs at (units a
    /// second), and how long the pursuers' closing speed is smoothed over (seconds). Backing at its full speed at once, it opened the gap in
    /// seconds, stopped, waited for them and went again; paced but not eased off, it opened the gap past its pursuit's reach and did the same.
    /// </summary>
    public const float PaceMargin = 1.15f, PaceClose = 200, PaceFull = 100, PaceOpen = 300, PaceSlack = 0.85f, PaceLeast = 30, PaceSeconds = 1.5f;

    /// <summary>
    /// The speed it backs at (units a second) from pursuers closing at <paramref name="closing"/> with the nearest <paramref name="gap"/> off,
    /// its full backing <paramref name="full"/> and its pursuit's reach <paramref name="reach"/>: <see cref="PaceMargin"/> above theirs, more
    /// the nearer they are under <see cref="PaceClose"/>, less past <see cref="PaceOpen"/>; at least <see cref="PaceLeast"/>, never over its full.
    /// </summary>
    public static float BackPace(float closing, float gap, float full, float reach = MechSight.PursuitReach)
    {
        float easing = Math.Clamp((gap - PaceOpen) / MathF.Max(reach - PaceOpen, 1), 0, 1);
        float paced = MathF.Min(full, MathF.Max(PaceLeast, closing * float.Lerp(PaceMargin, PaceSlack, easing)));
        return paced + (full - paced) * Math.Clamp((PaceClose - gap) / (PaceClose - PaceFull), 0, 1);
    }

    /// <summary>
    /// How fast its leading pursuers come at it (units a second, their own speed toward it): the third quarter of those within
    /// <see cref="LeadBand"/> of the nearest one's gap among its pursuers (<see cref="MechSight.Pursuit"/>); 0 with none.
    /// </summary>
    public static float Closing(ReadOnlySpan<Hostile> hostiles, Vector2 at, float reach)
    {
        float nearest = MechSight.Pursuit(hostiles, at, reach).Gap;
        Span<float> speeds = stackalloc float[hostiles.Length];
        int n = 0;
        foreach (var h in hostiles)
        {
            if (h.Ranged || h.Gap > reach || h.Gap > nearest + LeadBand) continue;

            var to = at - h.At;
            float coming = to.LengthSquared() > 1e-6f ? Vector2.Dot(h.Velocity, Vector2.Normalize(to)) : 0;
            if (coming >= MechSight.PursuitSpeed) speeds[n++] = coming;
        }

        if (n == 0) return 0;

        var sorted = speeds[..n];
        sorted.Sort();
        return sorted[Math.Min(n - 1, 3 * n / 4)];
    }

    /// <summary>
    /// How far behind the nearest pursuer the leading pack reaches (units).
    /// </summary>
    const float LeadBand = 100;

    /// <summary>
    /// The pursuers' closing speed smoothed over <see cref="PaceSeconds"/> (<see cref="CombatState.Closing"/>), taken afresh after a quiet spell;
    /// a look with no pursuer coming keeps it.
    /// </summary>
    static void Smooth(in TacticContext c, ReadOnlySpan<Hostile> hostiles)
    {
        var state = c.State;
        float closing = Closing(hostiles, c.At, KeptReach(c));
        if (closing <= 0) return;

        float dt = (c.World.Tick - state.ClosingTick) * c.World.TickSeconds;
        state.Closing = state.ClosingTick == long.MinValue || dt > QuietSeconds ? closing : state.Closing + (closing - state.Closing) * MathF.Min(1, dt / PaceSeconds);
        state.ClosingTick = c.World.Tick;
    }

    /// <summary>
    /// How far its nearest pursuer must be (units from its footprint) for it to keep off ways back with less room than
    /// <see cref="ShortRoom"/> (of <see cref="Room"/>'s most), going to open ground instead (<see cref="Open"/>).
    /// </summary>
    const float PursuerFar = 250, ShortRoom = 0.4f;
    /// <summary>
    /// How much going toward its anchor adds to a way to open ground (a dot product).
    /// </summary>
    const float OpenHome = 0.5f;

    /// <summary>
    /// Whether a way back with <paramref name="room"/> (of <see cref="Room"/>'s most) is a pocket to keep out of, its nearest pursuer
    /// <paramref name="gap"/> off: one closing on it backs into any way back open and clear.
    /// </summary>
    public static bool Pocket(float gap, float room) => gap > PursuerFar && room < ShortRoom;

    /// <summary>
    /// Going to open ground while its pursuers are far: the heading, nose first, with the most room (<see cref="Room"/>) from it, toward its
    /// anchor and by its place, no hostile in its way, at a safe speed; held a while. Null: none with room enough.
    /// </summary>
    static CombatPlan? Open(in TacticContext c, ReadOnlySpan<Hostile> hostiles)
    {
        var state = c.State;
        var v = c.Vehicle;
        int budget = GroundFeel.BlockBudget, roomBudget = BackBudget;
        float feet = WalkerGround.Feet(v.Definition), half = v.Definition.Size.Z / 2;
        var keep = c.World.Tick < state.HoldUntil ? state.Hold : Vector2.Zero;
        var home = Toward(c.At, c.Anchor);
        (Vector2 Dir, float Speed, float Score) best = (Vector2.Zero, 0, float.MinValue);
        for (int k = 0; k < Headings; k++)
        {
            float heading = k * MathF.Tau / Headings;
            var dir = new Vector2(MathF.Sin(heading), MathF.Cos(heading));
            if (WalkerGround.Fastest(c, dir, GroundFeel.Least, ref budget) < 0) continue;

            var (free, room) = Room(c, dir, feet, ref roomBudget);
            if (room < ShortRoom) continue;

            var (_, _, rough) = GroundFeel.Probe(c.Map, c.At + dir * half, dir, GroundTactics.ProbeLength, feet, ref budget);
            float speed = GroundFeel.Safe(v, free, rough, pressed: false);
            if (InWay(hostiles, c.At, dir, speed * Horizon + half, feet + GroundTactics.WayMargin) > 0) continue;

            float score = room + OpenHome * Vector2.Dot(dir, home) + RunSwitch * Vector2.Dot(dir, keep) + Place(c, dir);
            if (score > best.Score) best = (dir, speed, score);
        }

        if (best.Score == float.MinValue) return null;

        if (c.World.Tick >= state.HoldUntil || Vector2.Dot(best.Dir, state.Hold) < GroundTactics.SameHeading)
            (state.Hold, state.HoldUntil) = (best.Dir, c.World.Tick + c.Ticks(RunHold));
        return new CombatPlan(c.At + best.Dir * GroundTactics.ProbeLength, best.Speed, false, CombatIntent.Run);
    }

    /// <summary>
    /// The speed asked standing to a facing (units a second): the driver turns a walker toward a point asked for under its stuck speed but takes no step.
    /// </summary>
    const float Creep = 1;

    /// <summary>
    /// The run: the heading whose prediction at its fastest safe speed ends with the widest gap (<see cref="RunScore"/>), on open ground, with
    /// no hostile in its way, by the ground and its place; held a while. Null: every way is closed or has hostiles in it.
    /// </summary>
    static CombatPlan? Run(in TacticContext c, ReadOnlySpan<FireArc> arcs, ReadOnlySpan<Hostile> hostiles, float nose, Mover m, float pace)
    {
        var state = c.State;
        var v = c.Vehicle;
        int budget = GroundFeel.BlockBudget;
        float feet = WalkerGround.Feet(v.Definition), half = v.Definition.Size.Z / 2;
        var keep = c.World.Tick < state.HoldUntil ? state.Hold : Vector2.Zero;
        (Vector2 Dir, float Speed, float Score) best = (Vector2.Zero, 0, float.MinValue);
        for (int k = 0; k < Headings; k++)
        {
            float heading = k * MathF.Tau / Headings;
            var dir = new Vector2(MathF.Sin(heading), MathF.Cos(heading));
            if (WalkerGround.Fastest(c, dir, GroundFeel.Least, ref budget) < 0) continue;

            var from = Vector2.Dot(dir, c.Forward) >= 0 ? c.At + c.Forward * half : c.At - c.Forward * half;
            var (free, cost, rough) = GroundFeel.Probe(c.Map, from, dir, GroundTactics.ProbeLength, feet, ref budget);
            float speed = GroundFeel.Safe(v, free, rough, pressed: true);
            if (InWay(hostiles, c.At, dir, speed * Horizon + half, feet + GroundTactics.WayMargin) > 0) continue;

            float score = RunScore(Predict(hostiles, arcs, c.At, nose, m, pace, heading, speed)) + OpenWeight * free / GroundTactics.ProbeLength
                - RoughWeight * MathF.Min(MathF.Max(0, cost - 1), 3) + RunSwitch * Vector2.Dot(dir, keep) + Place(c, dir);
            if (free < GroundTactics.WalkerShortWay) score -= ShortWeight;
            if (score > best.Score) best = (dir, speed, score);
        }

        if (best.Score == float.MinValue) return null;

        if (c.World.Tick >= state.HoldUntil || Vector2.Dot(best.Dir, state.Hold) < GroundTactics.SameHeading)
            (state.Hold, state.HoldUntil) = (best.Dir, c.World.Tick + c.Ticks(RunHold));
        return new CombatPlan(c.At + best.Dir * GroundTactics.ProbeLength, best.Speed, false, CombatIntent.Run);
    }

    /// <summary>
    /// What its place adds to a heading's score: the leash's pull toward its anchor and its group's mates' ways.
    /// </summary>
    static float Place(in TacticContext c, Vector2 dir)
    {
        float score = GroundTactics.Leash(c, c.At) * Vector2.Dot(dir, Toward(c.At, c.Anchor));
        if (c.Kin is not null) score -= MateWeight * GroundTactics.Mates(c, dir, GroundTactics.ProbeLength);
        return score;
    }

    static Vector2 Toward(Vector2 from, Vector2 to) => (to - from).LengthSquared() > 1 ? Vector2.Normalize(to - from) : Vector2.Zero;

    /// <summary>
    /// The hostiles in the way from <paramref name="at"/> along <paramref name="dir"/> for <paramref name="length"/> (units): within
    /// <paramref name="half"/> of the line (its feet's half width and a margin).
    /// </summary>
    public static int InWay(ReadOnlySpan<Hostile> hostiles, Vector2 at, Vector2 dir, float length, float half)
    {
        int n = 0;
        foreach (var h in hostiles)
        {
            var to = h.At - at;
            float along = Vector2.Dot(to, dir);
            if (along > 0 && along < length && MathF.Abs(to.X * dir.Y - to.Y * dir.X) < half) n++;
        }

        return n;
    }

    /// <summary>
    /// How far along a break-out's way its crowd is counted (units), what a heading's score weighs: each hostile in its way (the nearer, up to
    /// twice), its open ground (a share of the probe), going on along its nose, keeping its heading; and how long it holds a break-out's heading
    /// (seconds).
    /// </summary>
    const float BreakReach = GroundTactics.ProbeLength, BreakCrowd = 1, BreakOpen = 1, BreakNose = 0.3f, BreakKeep = 1, BreakHold = 2;

    /// <summary>
    /// Ringed with no way back and no way out free of hostiles: out forward through the thinnest of the ring (<see cref="Crowd"/>) along open
    /// ground at the speed it allows; the one manoeuvre that walks through hostiles. Its heading is held <see cref="BreakHold"/> while it stays
    /// open: changed at every look, it turned on the spot among them.
    /// </summary>
    static CombatPlan BreakOut(in TacticContext c, ReadOnlySpan<Hostile> hostiles)
    {
        var state = c.State;
        var v = c.Vehicle;
        int budget = GroundFeel.BlockBudget;
        float feet = WalkerGround.Feet(v.Definition), half = v.Definition.Size.Z / 2;
        var keep = state.Phase == CombatIntent.BreakOut && c.World.Tick < state.HoldUntil ? state.Hold : Vector2.Zero;
        if (keep != Vector2.Zero && WalkerGround.Fastest(c, keep, GroundFeel.Least, ref budget) >= 0)
        {
            // Held while it stays open: another heading scoring better a look later had it turn on the spot to and fro among them.
            var start = Vector2.Dot(keep, c.Forward) >= 0 ? c.At + c.Forward * half : c.At - c.Forward * half;
            var (held, _, roughHeld) = GroundFeel.Probe(c.Map, start, keep, GroundTactics.ProbeLength, feet, ref budget);
            return new CombatPlan(c.At + keep * GroundTactics.ProbeLength, GroundFeel.Safe(v, held, roughHeld, pressed: true), false, CombatIntent.BreakOut);
        }

        (Vector2 Dir, float Free, float Rough, float Score) best = (c.Forward, 0, 1, float.MinValue);
        for (int k = 0; k < Headings; k++)
        {
            float heading = k * MathF.Tau / Headings;
            var dir = new Vector2(MathF.Sin(heading), MathF.Cos(heading));
            if (WalkerGround.Fastest(c, dir, GroundFeel.Least, ref budget) < 0) continue;

            var from = Vector2.Dot(dir, c.Forward) >= 0 ? c.At + c.Forward * half : c.At - c.Forward * half;
            var (free, _, rough) = GroundFeel.Probe(c.Map, from, dir, GroundTactics.ProbeLength, feet, ref budget);
            float score = -BreakCrowd * Crowd(hostiles, c.At, dir, BreakReach, feet + GroundTactics.WayMargin) + BreakOpen * free / GroundTactics.ProbeLength
                + BreakNose * Vector2.Dot(dir, c.Forward) + BreakKeep * Vector2.Dot(dir, keep) + Place(c, dir);
            if (free < GroundTactics.WalkerShortWay) score -= ShortWeight;
            if (score > best.Score) best = (dir, free, rough, score);
        }

        if (best.Score == float.MinValue)
            return new CombatPlan(c.At + c.Forward * GroundTactics.ProbeLength, GroundFeel.Least, false, CombatIntent.BreakOut);

        if (keep == Vector2.Zero || Vector2.Dot(best.Dir, state.Hold) < GroundTactics.SameHeading)
            (state.Hold, state.HoldUntil) = (best.Dir, c.World.Tick + c.Ticks(BreakHold));
        return new CombatPlan(c.At + best.Dir * GroundTactics.ProbeLength, GroundFeel.Safe(v, best.Free, best.Rough, pressed: true), false,
            CombatIntent.BreakOut);
    }

    /// <summary>
    /// Close quarters: the melee hostile gap (units from its footprint) under which a walker that can't outrun its pursuers tramples them, and
    /// the gap past which it stops.
    /// </summary>
    public const float TrampleFrom = 80, TrampleTo = 150;
    /// <summary>
    /// What a trampling heading's score weighs: the hostiles it walks over within <see cref="TrampleReach"/> past its body (at most
    /// <see cref="TrampleMost"/> of them counted), going on along its nose, keeping its heading; and how long a heading is held (seconds).
    /// </summary>
    const float TrampleReach = 100, TrampleCrowd = 0.5f, TrampleMost = 3, TrampleNose = 0.5f, TrampleKeep = 1, TrampleHold = 3;
    /// <summary>
    /// The most melee hostiles within <see cref="TrampleTo"/> for it to stand and kick those at its body rather than walk on: among more it
    /// keeps moving.
    /// </summary>
    const int KickAmong = 3;

    /// <summary>
    /// Whether backing at <paramref name="full"/> opens the gap on pursuers closing at <paramref name="closing"/> (units a second).
    /// </summary>
    public static bool Outruns(float full, float closing) => full > closing;

    /// <summary>
    /// Whether it tramples: it can't outrun them and the nearest melee hostile is within <see cref="TrampleFrom"/> (once trampling, within
    /// <see cref="TrampleTo"/>).
    /// </summary>
    public static bool CloseQuarters(bool outruns, float nearest, bool trampling) => !outruns && nearest < (trampling ? TrampleTo : TrampleFrom);

    /// <summary>
    /// Trampling: on forward at its pace along open ground, over those at its feet in its way: a heading scored as a run's is (the open way, its
    /// roughness), with the hostiles it walks over a bonus, never a reason to keep off it; held while it stays open. Its weapons work on the
    /// rest. Turned into the thick of them at a crawl, it stood among them on rough ground and was beaten; kept moving, they mostly chase it.
    /// With a few at its feet and none in its way, on four legs or more it stands and kicks them (<see cref="WalkerDynamics.Strike"/>).
    /// </summary>
    static CombatPlan Trample(in TacticContext c, ReadOnlySpan<Hostile> hostiles)
    {
        var state = c.State;
        var v = c.Vehicle;
        int budget = GroundFeel.BlockBudget;
        float feet = WalkerGround.Feet(v.Definition), half = v.Definition.Size.Z / 2, reach = half + TrampleReach;
        if (Kickable(c, hostiles) is { } kick && InWay(hostiles, c.At, c.Forward, reach, feet) == 0
            && MechSight.Ring(hostiles, c.At, TrampleTo).Count <= KickAmong)
        {
            WalkerDynamics.Strike(v, kick);
            return new CombatPlan(c.At + c.Forward * GroundTactics.ProbeLength, Creep, false, CombatIntent.Kick);
        }

        var keep = state.Phase == CombatIntent.Trample && c.World.Tick < state.HoldUntil ? state.Hold : Vector2.Zero;
        if (keep != Vector2.Zero && WalkerGround.Fastest(c, keep, GroundFeel.Least, ref budget) >= 0)
        {
            var (held, _, roughHeld) = GroundFeel.Probe(c.Map, From(c, keep, half), keep, GroundTactics.ProbeLength, feet, ref budget);
            if (held >= GroundTactics.WalkerShortWay)
                return new CombatPlan(c.At + keep * GroundTactics.ProbeLength, GroundFeel.Safe(v, held, roughHeld, pressed: true), false, CombatIntent.Trample);
        }

        (Vector2 Dir, float Free, float Rough, float Score) best = (c.Forward, 0, 1, float.MinValue);
        for (int k = -1; k < Headings; k++)
        {
            var dir = k < 0 ? c.Forward : new Vector2(MathF.Sin(k * MathF.Tau / Headings), MathF.Cos(k * MathF.Tau / Headings));
            if (WalkerGround.Fastest(c, dir, GroundFeel.Least, ref budget) < 0) continue;

            var (free, cost, rough) = GroundFeel.Probe(c.Map, From(c, dir, half), dir, GroundTactics.ProbeLength, feet, ref budget);
            float score = OpenWeight * free / GroundTactics.ProbeLength - RoughWeight * MathF.Min(MathF.Max(0, cost - 1), 3)
                + TrampleCrowd * MathF.Min(Crowd(hostiles, c.At, dir, reach, feet), TrampleMost) + TrampleNose * Vector2.Dot(dir, c.Forward)
                + TrampleKeep * Vector2.Dot(dir, keep) + Place(c, dir);
            if (free < GroundTactics.WalkerShortWay) score -= ShortWeight;
            if (score > best.Score) best = (dir, free, rough, score);
        }

        if (best.Score == float.MinValue)
            return new CombatPlan(c.At + c.Forward * GroundTactics.ProbeLength, GroundFeel.Least, false, CombatIntent.Trample);

        (state.Hold, state.HoldUntil) = (best.Dir, c.World.Tick + c.Ticks(TrampleHold));
        return new CombatPlan(c.At + best.Dir * GroundTactics.ProbeLength, GroundFeel.Safe(v, best.Free, best.Rough, pressed: true), false, CombatIntent.Trample);
    }

    static Vector2 From(in TacticContext c, Vector2 dir, float half) => Vector2.Dot(dir, c.Forward) >= 0 ? c.At + c.Forward * half : c.At - c.Forward * half;

    /// <summary>
    /// How near its footprint a melee hostile is to be kicked (units).
    /// </summary>
    const float KickGap = Reach;

    /// <summary>
    /// The nearest melee hostile at its body that one of its legs reaches (<see cref="WalkerDynamics.Reaches"/>); null: none, or it does not kick.
    /// </summary>
    static Vector2? Kickable(in TacticContext c, ReadOnlySpan<Hostile> hostiles)
    {
        if (!WalkerDynamics.Kicks(c.Vehicle.Definition.Walker!)) return null;

        Vector2? best = null;
        float nearest = KickGap;
        foreach (var h in hostiles)
            if (!h.Ranged && h.Gap <= nearest && WalkerDynamics.Reaches(c.Vehicle, h.At)) (best, nearest) = (h.At, h.Gap);

        return best;
    }

    /// <summary>
    /// The hostiles in the way from <paramref name="at"/> along <paramref name="dir"/> (within <paramref name="half"/> of the line, up to
    /// <paramref name="length"/>), each weighing from 2 at its body to 1 at the far end.
    /// </summary>
    public static float Crowd(ReadOnlySpan<Hostile> hostiles, Vector2 at, Vector2 dir, float length, float half)
    {
        float crowd = 0;
        foreach (var h in hostiles)
        {
            var to = h.At - at;
            float along = Vector2.Dot(to, dir);
            if (along > 0 && along < length && MathF.Abs(to.X * dir.Y - to.Y * dir.X) < half) crowd += 2 - along / length;
        }

        return crowd;
    }
}
