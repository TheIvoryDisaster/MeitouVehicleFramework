using System.Numerics;
using Meitou.Data.World;

namespace VehicleFramework.Vehicles;

/// <summary>
/// One of a hull's anchors (<see cref="Vehicle.Anchors"/>, by its <see cref="AnchorGear.Places"/>); saved and hashed.
/// </summary>
internal sealed class AnchorState
{
    public AnchorPhase Phase;
    /// <summary>
    /// The seconds left before it is let go (<see cref="AnchorPhase.Waiting"/>).
    /// </summary>
    public float Wait;
    /// <summary>
    /// How far it is out of its place (0 in it, 1 its shackle at the hawse): it runs out before it falls and back in after it is hauled up.
    /// </summary>
    public float Out;
    /// <summary>
    /// Where its shackle is in the world once it is out (units).
    /// </summary>
    public Vector3 Position;
    /// <summary>
    /// How fast it falls (units a second, down).
    /// </summary>
    public float Sink;
    /// <summary>
    /// Its heading about the up (radians): hanging, the hull's as it was let go; down, the way its shank points along the bed.
    /// </summary>
    public float Yaw;
    /// <summary>
    /// The chain out to it once it is down (units): from the hawse down to it and on to the leash's reach; hauled, the line still out, which
    /// it never lies further from the hawse than.
    /// </summary>
    public float Chain;
}

/// <summary>
/// A hull's anchors (<see cref="AnchorGear"/>): the driver's order lets them go, each after a random wait of its own (seeded by the world, the
/// hull and the tick), to run out of its place to its hawse and fall from there through the water (<see cref="AnchorGear.SinkSpeed"/>) to the bed
/// (the terrain's height, <c>TerrainHeight</c>), into which it digs by half its size: hanging on its chain, it goes along under the hawse,
/// trailing behind it the faster the hull goes (<see cref="TrailSpeed"/>, never more than half the leash). Down, it is static and holds the hull
/// on its chain (<see cref="Tether"/>, level, <see cref="AnchorGear.Leash"/> round it from the hawse, a static radius), the chain's pull taken
/// along its line down to the bed (<see cref="Tether.Slope"/>, steep: pulled in, that end of the hull goes down and the other rises); its sag
/// takes up a crawl's way softly (<see cref="CalmSpeed"/>), past that it comes bar taut and hardly gives (<see cref="TautScale"/>), so a hull let
/// go fast is snatched as hard as the forces make it (decided by the user: an accident with its real consequences, not a safe stop), its
/// whole tension no more than the anchor holds (<see cref="Bound"/>); pulled past that,
/// the anchor drags over the bed (<see cref="Tether.Yield"/>) and holds where it comes to rest. Weighed, its line is hauled in at
/// <see cref="AnchorGear.HaulSpeed"/>, its reach shrinking with the line, so a hull nothing drives is drawn over its anchor and one that sets off
/// drags it along (<see cref="AnchorPhase.Heaving"/>), and once the line is nearly up and down it breaks out and comes up hanging under the hawse on the line
/// still out, trailing as a falling one does, and runs into its place: it never lies further from the hawse than the line out, and ends
/// stowed within the time the line takes to come in, whatever the hull does meanwhile (hauled straight toward where the hawse was, it was
/// left hanging in the air by a drifting hull for good). Not over a bed deeper than the chain reaches; never weighed while a ramp is down or moving. It may be let go at any speed (decided by
/// the user: dropped under way it stops the ship hard, its deck rears, and that may throw people): until one is down on the bed the hull is an
/// ordinary one under way in every respect (its order, its course and speed, new orders, the player's hand, the combat AI), and being at
/// anchor starts the moment the first takes hold and ends as it is weighed (decided by the user: nobody waits for a long line to come in): its
/// order ends silently and its screws idle while the chain arrests it (<see cref="Bite"/>). The jolt and the pitch reach the crash and deck rules as any other's; the hull itself takes no
/// crash damage from a line, only from touching something. While any anchor is down the hull takes no move order (all of a group refused with it),
/// its driver holds, the combat AI leaves it and it takes less of the waves (<see cref="HullSea"/>). A hull with anchors lowers a ramp only anchored (every anchor down) or touching the bottom, besides the sea's own rule
/// (<see cref="RampRefusal"/>). A hull without anchors is untouched. Serial phases.
/// </summary>
internal static class VehicleAnchors
{
    /// <summary>
    /// The salt of the let-go rolls.
    /// </summary>
    const ulong Salt = 0x616E63686F72;
    /// <summary>
    /// The leash's give past its reach, as a share of the reach (<see cref="Tether.Give"/>), the period a hull swings in on its stretched
    /// chain (seconds, <see cref="Tether.Period"/>) and how much the chain dragged over the bed damps the hawse's motion (<see cref="Tether.Drag"/>):
    /// with none a hull at anchor was swept round its circle by the waves' push.
    /// </summary>
    const float GiveShare = 0.25f, LeashPeriod = 6, ChainDrag = 0.2f;
    /// <summary>
    /// The least share of its <see cref="AnchorGear.HaulSpeed"/> a line comes in at while the hull lags behind it (the anchor dragged then):
    /// what bounds the time weighing takes whatever holds the hull off.
    /// </summary>
    const float HeaveShare = 0.25f;
    /// <summary>
    /// How near its stowed place a hauled anchor counts as home (units).
    /// </summary>
    const float Home = 0.5f;
    /// <summary>
    /// What its anchors hold a hull with before they drag, all together (<see cref="Bound"/>): this times its mass's cube root, by its weight
    /// (an anchor is sized by its hull's displacement to the two thirds, as the classification rules' equipment number has it), at most
    /// <see cref="MostHold"/> g. Set for a game, as the line's stiffness is: a real grapnel drags long before it stops a boat this hard.
    /// </summary>
    const float HoldScale = 60, MostHold = 20;
    /// <summary>
    /// The speed whose way the chain's sag takes up softly before it comes bar taut (<see cref="Tether.Taut"/>, units a second): a hull let go
    /// at a crawl lies back on its chain as gently as ever, a faster one is snatched.
    /// </summary>
    const float CalmSpeed = 25;
    /// <summary>
    /// A bar-taut line's period (<see cref="Tether.TautPeriod"/>) is this times its hull's mass's cube root (seconds): a line's stretch grows
    /// with its length and its section with its hull's displacement to the two thirds, so its stiffness for the hull's mass falls with the
    /// hull's size (a 500 kg boat's rope snatches it in a tenth of a second, a 6,000 t barge's chain gives over seconds).
    /// </summary>
    const float TautScale = 0.05f;
    /// <summary>
    /// The steepest a chain pulls its hawse down (the tangent of its angle: three times as hard down as across); the hull's speed at which a falling anchor
    /// trails behind its hawse as far as it hangs under it (units a second).
    /// </summary>
    const float MostSlope = 3, TrailSpeed = 30;

    /// <summary>
    /// The anchors of <paramref name="d"/> (null: none; only a hull has them).
    /// </summary>
    public static AnchorGear? Gear(VehicleDefinition d) => d.Medium == VehicleMedium.Water && d.Hull?.Anchors is { Places.Count: > 0 } gear ? gear : null;

    /// <summary>
    /// A stowed state for each anchor of <paramref name="d"/>.
    /// </summary>
    public static AnchorState[] Make(VehicleDefinition d) => [.. Enumerable.Range(0, Gear(d)?.Places.Count ?? 0).Select(_ => new AnchorState())];

    /// <summary>
    /// Keeps <paramref name="v"/>'s anchors as many as its definition has (a refit): those it keeps as they are, the others stowed.
    /// </summary>
    public static void Fit(Vehicle v)
    {
        int count = Gear(v.Definition)?.Places.Count ?? 0;
        if (v.Anchors.Length == count) return;

        var fitted = Make(v.Definition);
        for (int i = 0; i < count && i < v.Anchors.Length; i++) fitted[i] = v.Anchors[i];
        v.Anchors = fitted;
    }

    /// <summary>
    /// Whether any anchor of <paramref name="v"/> is down: the hull is at anchor. One being weighed holds nobody back, on the bed or not.
    /// </summary>
    public static bool Holding(Vehicle v)
    {
        foreach (var a in v.Anchors)
            if (a.Phase == AnchorPhase.Down) return true;

        return false;
    }

    /// <summary>
    /// Whether an anchor in <paramref name="phase"/> lies on the bed.
    /// </summary>
    static bool OnBed(AnchorPhase phase) => phase is AnchorPhase.Down or AnchorPhase.Heaving;

    /// <summary>
    /// Whether <paramref name="v"/> lies fully at anchor: it has anchors and every one is down (what a ramp asks).
    /// </summary>
    public static bool Anchored(Vehicle v)
    {
        foreach (var a in v.Anchors)
            if (a.Phase != AnchorPhase.Down) return false;

        return v.Anchors.Length > 0;
    }

    /// <summary>
    /// Whether any anchor of <paramref name="v"/> is out of its place (waiting, falling, down or hauled): the hull stays where it is.
    /// </summary>
    public static bool Out(Vehicle v)
    {
        foreach (var a in v.Anchors)
            if (a.Phase != AnchorPhase.Stowed) return true;

        return false;
    }

    /// <summary>
    /// How far the hawse of <paramref name="d"/> goes freely from over its anchor (units).
    /// </summary>
    public static float LeashOf(VehicleDefinition d, AnchorGear gear) => gear.Leash ?? d.Size.X;

    /// <summary>
    /// The player's order to drop or weigh <paramref name="v"/>'s anchors: carried out, or refused with the reason told.
    /// </summary>
    public static void Order(World world, Vehicle v, bool drop, RngPurpose rolls)
    {
        if (Gear(v.Definition) is null || v.Destroyed) return;

        string? refused = drop ? DropRefusal(world, v) : WeighRefusal(v);
        if (refused is not null)
        {
            world.Post(refused);
            return;
        }

        if (drop) LetGo(world, v, rolls);
        else Weigh(v);
    }

    /// <summary>
    /// Why <paramref name="v"/>'s anchors can't be let go now (null: they can): the bed under one is deeper than its chain reaches.
    /// </summary>
    public static string? DropRefusal(World world, Vehicle v) => InReach(world, v) ? null : TooDeep();

    static string TooDeep() => Texts.Tr("The water is too deep to anchor here.");

    /// <summary>
    /// The first of <paramref name="v"/>'s anchors takes hold: whatever drove the hull (an order, the player's hand, the combat AI) ends there as a
    /// done order does, silently, and its screws go to idle (<see cref="HullDynamics.Idle"/>): the chain does the stopping.
    /// </summary>
    static void Bite(Vehicle v)
    {
        if (!Holding(v)) v.Route.Set(null);
    }

    /// <summary>
    /// Why <paramref name="v"/>'s anchors can't be weighed now (null: they can): a ramp is down or moving.
    /// </summary>
    public static string? WeighRefusal(Vehicle v) =>
        VehicleRamps.AnyMoved(v) ? Texts.Tr("The anchor can't be weighed while the ramp is down.") : null;

    /// <summary>
    /// Whether an anchor in <paramref name="phase"/> was let go by the last order (waiting, falling or down): the next order weighs it.
    /// </summary>
    public static bool Released(AnchorPhase phase) => phase is AnchorPhase.Waiting or AnchorPhase.Falling or AnchorPhase.Down;

    /// <summary>
    /// Whether the next order for <paramref name="v"/>'s anchors weighs them (any is <see cref="Released"/>), else it drops them.
    /// </summary>
    public static bool Weighs(Vehicle v) => v.Anchors.Any(a => Released(a.Phase));

    /// <summary>
    /// Why the next order for <paramref name="v"/>'s anchors (<see cref="Weighs"/>) would be refused now (null: it would not, or no anchors).
    /// </summary>
    public static string? NextRefusal(World world, Vehicle v) =>
        Gear(v.Definition) is null || v.Destroyed ? null : Weighs(v) ? WeighRefusal(v) : DropRefusal(world, v);

    /// <summary>
    /// Whether the bed under every anchor of <paramref name="v"/> not down yet lies within its chain's reach of its hawse.
    /// </summary>
    static bool InReach(World world, Vehicle v)
    {
        var gear = Gear(v.Definition)!;
        for (int i = 0; i < v.Anchors.Length; i++)
        {
            if (OnBed(v.Anchors[i].Phase)) continue;

            var hawse = World(v, gear.Places[i].Hawse);
            if (hawse.Y - world.Walkability.TerrainHeight(hawse.X, hawse.Z) > gear.ChainLength) return false;
        }

        return true;
    }

    /// <summary>
    /// Lets go every anchor of <paramref name="v"/> that hangs (the first at once, the others after random waits) and every one being hauled up
    /// (at once, from where it is). Until one takes hold (<see cref="Bite"/>) the hull is an ordinary one under way.
    /// </summary>
    public static void LetGo(World world, Vehicle v, RngPurpose rolls)
    {
        var gear = Gear(v.Definition)!;
        float first = float.PositiveInfinity;
        for (int i = 0; i < v.Anchors.Length; i++)
        {
            var a = v.Anchors[i];
            if (a.Phase == AnchorPhase.Stowed)
            {
                float roll = Rng.Float(Rng.Hash(world.Seed, Salt ^ (ulong)v.Id.Value, rolls, (ulong)world.Tick * 8 + (ulong)i));
                (a.Phase, a.Wait) = (AnchorPhase.Waiting, roll * gear.LetGoSpread);
                first = MathF.Min(first, a.Wait);
            }
            else if (a.Phase == AnchorPhase.Hauling) (a.Phase, a.Sink, a.Yaw) = (AnchorPhase.Falling, 0, a.Out < 1 ? v.Yaw : a.Yaw);
            // Still on the bed: its line is paid out again.
            else if (a.Phase == AnchorPhase.Heaving)
            {
                Bite(v);
                (a.Phase, a.Chain) = (AnchorPhase.Down, Paid(v, gear, gear.Places[i], a.Position.Y));
            }
        }

        // The spread is between the anchors, not before the first: a single anchor waited for nothing.
        if (float.IsFinite(first))
            foreach (var a in v.Anchors)
                if (a.Phase == AnchorPhase.Waiting) a.Wait -= first;
    }

    /// <summary>
    /// Weighs every anchor of <paramref name="v"/>: the line of one down is hauled in until it breaks out (<see cref="AnchorPhase.Heaving"/>); one falling is hauled up from where it hangs; one waiting stays in its place.
    /// </summary>
    public static void Weigh(Vehicle v)
    {
        if (Gear(v.Definition) is not { } gear) return;

        for (int i = 0; i < v.Anchors.Length; i++)
        {
            var a = v.Anchors[i];
            float line = Vector3.Distance(World(v, gear.Places[i].Hawse), a.Position);
            if (a.Phase == AnchorPhase.Down) (a.Phase, a.Chain) = (AnchorPhase.Heaving, MathF.Max(a.Chain, line));
            else if (a.Phase == AnchorPhase.Falling) (a.Phase, a.Chain, a.Sink) = (AnchorPhase.Hauling, a.Out < 1 ? 0 : line, 0);
            else if (a.Phase == AnchorPhase.Waiting) a.Phase = AnchorPhase.Stowed;
        }
    }

    /// <summary>
    /// Every anchor of <paramref name="v"/> back in its place at once (the hull is put somewhere else).
    /// </summary>
    public static void Stow(Vehicle v)
    {
        foreach (var a in v.Anchors) (a.Phase, a.Wait, a.Out, a.Sink, a.Chain) = (AnchorPhase.Stowed, 0, 0, 0, 0);
    }

    /// <summary>
    /// One tick of <paramref name="v"/>'s anchors: waits run down, let-go anchors run out of their places and fall to the bed and dig in, hauled
    /// ones come up to their hawses and go back into their places.
    /// </summary>
    public static void Step(World world, Vehicle v, float dt)
    {
        Fit(v);

        if (Gear(v.Definition) is not { } gear) return;

        for (int i = 0; i < v.Anchors.Length; i++)
        {
            var a = v.Anchors[i];
            var place = gear.Places[i];
            switch (a.Phase)
            {
                case AnchorPhase.Waiting:
                    a.Wait -= dt;
                    if (a.Wait <= 0) (a.Phase, a.Wait, a.Out, a.Sink, a.Yaw) = (AnchorPhase.Falling, 0, 0, 0, v.Yaw);
                    break;
                case AnchorPhase.Falling when a.Out < 1:
                    a.Out = MathF.Min(1, a.Out + Run(gear, place, dt));
                    if (a.Out >= 1) a.Position = World(v, place.Hawse);
                    break;
                case AnchorPhase.Falling:
                    a.Sink = MathF.Min(a.Sink + VehiclePhysics.Gravity * dt, gear.SinkSpeed);
                    a.Position.Y -= a.Sink * dt;
                    Trail(v, gear, place, a);
                    float bed = world.Walkability.TerrainHeight(a.Position.X, a.Position.Z);
                    float paid = Vector3.Distance(World(v, place.Hawse), a.Position);
                    // Its chain runs out before it reaches the bed: it does not hold.
                    if (paid >= gear.ChainLength && a.Position.Y > bed)
                    {
                        (a.Phase, a.Sink, a.Chain) = (AnchorPhase.Hauling, 0, gear.ChainLength);
                        world.Post(TooDeep());
                        break;
                    }

                    if (a.Position.Y - gear.Size > bed - gear.Size / 2) break;

                    if (Vector3.Distance(World(v, place.Hawse), a.Position with { Y = bed }) > gear.ChainLength)
                    {
                        (a.Phase, a.Sink, a.Chain) = (AnchorPhase.Hauling, 0, MathF.Min(paid, gear.ChainLength));
                        world.Post(TooDeep());
                    }
                    else
                    {
                        Bite(v);
                        Land(v, gear, place, a, bed);
                    }

                    break;

                case AnchorPhase.Down or AnchorPhase.Heaving:
                    var at = World(v, place.Hawse);
                    if (a.Phase == AnchorPhase.Heaving)
                    {
                        // Its line comes in as fast as the hull is drawn after it (no tauter than the leash's give), never slower than
                        // a share of its speed, dragging the anchor if the hull will not come; it breaks out once the line is nearly up and down.
                        // A hull under way is not drawn to it: the line comes in at its full speed, the anchor dragged after the hull.
                        float taut = HullDynamics.Idle(v) ? Vector3.Distance(at, a.Position) - GiveShare * LeashOf(v.Definition, gear) : 0;
                        a.Chain = MathF.Min(a.Chain - HeaveShare * gear.HaulSpeed * dt, MathF.Max(a.Chain - gear.HaulSpeed * dt, taut));
                        Within(world, a, at, a.Chain);
                        float deep = MathF.Max(0, at.Y - a.Position.Y);
                        if (a.Chain * a.Chain <= deep * deep + gear.Size * gear.Size / 4)
                        {
                            (a.Phase, a.Sink, a.Yaw) = (AnchorPhase.Hauling, 0, v.Yaw);
                            break;
                        }
                    }

                    // Pulled past its bound it drags over the bed toward the hawse, so the chain stretches no further.
                    if (TetherOf(v, i) is { } line && line.Stretch(at) - line.Yield(v.Mass) is > 0 and var past) Drag(world, a, at, past);
                    break;
                case AnchorPhase.Hauling when a.Out < 1:
                    a.Out -= Run(gear, place, dt);
                    if (a.Out <= 0) (a.Phase, a.Out, a.Sink, a.Chain) = (AnchorPhase.Stowed, 0, 0, 0);
                    break;
                case AnchorPhase.Hauling:
                    a.Chain -= gear.HaulSpeed * dt;
                    if (a.Chain <= Home)
                    {
                        (a.Position, a.Out, a.Chain) = (World(v, place.Hawse), MathF.BitDecrement(1), 0);
                        break;
                    }

                    Hang(world, v, gear, place, a);
                    break;
            }
        }
    }

    /// <summary>
    /// Anchor <paramref name="a"/> on the bed dragged <paramref name="past"/> (units) across it toward the hawse at <paramref name="at"/>, no
    /// further than under it.
    /// </summary>
    static void Drag(World world, AnchorState a, Vector3 at, float past)
    {
        var toward = new Vector2(at.X - a.Position.X, at.Z - a.Position.Z);
        float far = toward.Length();
        if (far > 1e-3f) (a.Position.X, a.Position.Z) = (a.Position.X + toward.X / far * MathF.Min(past, far), a.Position.Z + toward.Y / far * MathF.Min(past, far));
        a.Position.Y = world.Walkability.TerrainHeight(a.Position.X, a.Position.Z);
    }

    /// <summary>
    /// Anchor <paramref name="a"/> on the bed kept within <paramref name="line"/> (units) of the hawse at <paramref name="at"/>: a hull
    /// pulled off further drags it after it.
    /// </summary>
    static void Within(World world, AnchorState a, Vector3 at, float line)
    {
        float depth = MathF.Max(0, at.Y - a.Position.Y), reach = MathF.Sqrt(MathF.Max(0, line * line - depth * depth));
        float across = new Vector2(at.X - a.Position.X, at.Z - a.Position.Z).Length();
        if (across > reach) Drag(world, a, at, across - reach);
    }

    /// <summary>
    /// Anchor <paramref name="a"/> hauled up hangs under the hawse on the line still out (<see cref="AnchorState.Chain"/>), trailing behind it
    /// as a falling one does (never further than half the line) and lying on the bed where that is higher: never further from the hawse than
    /// the line, wherever the hull goes meanwhile.
    /// </summary>
    static void Hang(World world, Vehicle v, AnchorGear gear, AnchorPlace place, AnchorState a)
    {
        var hawse = World(v, place.Hawse);
        var way = new Vector2(v.Velocity.X, v.Velocity.Z);
        float speed = way.Length(), line = a.Chain;
        float behind = speed > 1e-3f ? MathF.Min(MathF.Min(line * speed / TrailSpeed, LeashOf(v.Definition, gear) / 2), line / 2) : 0;
        var back = speed > 1e-3f ? -way / speed * behind : Vector2.Zero;
        (a.Position.X, a.Position.Z) = (hawse.X + back.X, hawse.Z + back.Y);
        a.Position.Y = MathF.Max(hawse.Y - MathF.Sqrt(line * line - behind * behind), world.Walkability.TerrainHeight(a.Position.X, a.Position.Z));
    }

    /// <summary>
    /// The chain out to an anchor of <paramref name="v"/> lying on a bed at <paramref name="bed"/> (units): down to it and on to the leash's
    /// reach.
    /// </summary>
    static float Paid(Vehicle v, AnchorGear gear, AnchorPlace place, float bed)
    {
        float depth = MathF.Max(0, World(v, place.Hawse).Y - bed), leash = LeashOf(v.Definition, gear);
        return MathF.Sqrt(depth * depth + leash * leash);
    }

    /// <summary>
    /// How much of the way out of its place (or back in) an anchor goes in <paramref name="dt"/> seconds: all of it with no way to go.
    /// </summary>
    static float Run(AnchorGear gear, AnchorPlace place, float dt)
    {
        float pipe = Vector3.Distance(place.Shackle, place.Hawse);
        return pipe < Home ? 1 : gear.HaulSpeed * dt / pipe;
    }

    /// <summary>
    /// Anchor <paramref name="a"/> comes to lie on the bed at <paramref name="bed"/> (units) under where it is: its shackle on the bed, its
    /// shank pointing away from the hull (out from its middle through the hawse) and down, its crown half its size into the bed; its chain paid
    /// out from the hawse down to it and on to the leash's reach.
    /// </summary>
    static void Land(Vehicle v, AnchorGear gear, AnchorPlace place, AnchorState a, float bed)
    {
        var hawse = World(v, place.Hawse);
        var away = new Vector2(hawse.X - v.Position.X, hawse.Z - v.Position.Z);
        a.Yaw = away.LengthSquared() > 1e-6f ? MathF.Atan2(away.X, away.Y) : v.Yaw;
        (a.Phase, a.Sink, a.Position.Y, a.Chain) = (AnchorPhase.Down, 0, bed, Paid(v, gear, place, bed));
    }

    /// <summary>
    /// Falling anchor <paramref name="a"/> goes along under the hawse on its chain, behind it by as far as it hangs under the hull's bottom
    /// times the hull's speed over <see cref="TrailSpeed"/>, never more than half the leash: it comes down near the hull wherever it was let
    /// go. Down to the bottom it hangs straight under the hawse: trailing from the hawse's height, it went back into the hull.
    /// </summary>
    static void Trail(Vehicle v, AnchorGear gear, AnchorPlace place, AnchorState a)
    {
        var hawse = World(v, place.Hawse);
        var way = new Vector2(v.Velocity.X, v.Velocity.Z);
        float speed = way.Length();
        float bottom = World(v, place.Hawse with { Y = -v.Definition.Size.Y / 2 }).Y;
        float behind = speed > 1e-3f ? MathF.Min(MathF.Max(0, bottom - a.Position.Y) * speed / TrailSpeed, LeashOf(v.Definition, gear) / 2) : 0;
        var back = speed > 1e-3f ? -way / speed * behind : Vector2.Zero;
        (a.Position.X, a.Position.Z) = (hawse.X + back.X, hawse.Z + back.Y);
    }

    /// <summary>
    /// The most one of <paramref name="v"/>'s chains pulls before its anchor drags (g of its mass): its share of what they hold together
    /// (<see cref="HoldScale"/>).
    /// </summary>
    static float Bound(Vehicle v, AnchorGear gear) =>
        MathF.Min(MostHold, HoldScale / MathF.Cbrt(MathF.Max(v.Mass, 1))) / gear.Places.Count;

    /// <summary>
    /// The stretch past its reach at which a chain comes bar taut (units): its sag, over which the soft line (<paramref name="give"/>,
    /// <see cref="LeashPeriod"/>, damped at the tether's default) takes up the way of a hull at <see cref="CalmSpeed"/>.
    /// </summary>
    static float Taut(float give) => give / 2 + CalmSpeed / (4 * new Tether(default, default, 0).Damping * 2 * MathF.PI / LeashPeriod);

    /// <summary>
    /// The chain of anchor <paramref name="i"/> of <paramref name="v"/> as a leash (null: it is not down, or it is weighed and the hull under way).
    /// </summary>
    public static Tether? TetherOf(Vehicle v, int i)
    {
        if (Gear(v.Definition) is not { } gear || i >= v.Anchors.Length || v.Anchors[i] is not { } a || !OnBed(a.Phase)) return null;
        if (a.Phase == AnchorPhase.Heaving && !HullDynamics.Idle(v)) return null;

        float leash = LeashOf(v.Definition, gear);
        var hawse = World(v, gear.Places[i].Hawse);
        // Hauled in, its reach shrinks with the line: a hull nothing drives is drawn over its anchor.
        float depth = MathF.Max(0, hawse.Y - a.Position.Y);
        float reach = a.Phase == AnchorPhase.Heaving ? MathF.Min(leash, MathF.Sqrt(MathF.Max(0, a.Chain * a.Chain - depth * depth))) : leash;
        float across = new Vector2(hawse.X - a.Position.X, hawse.Z - a.Position.Z).Length();
        float bound = Bound(v, gear);
        float slope = MathF.Min(MostSlope, MathF.Max(0, hawse.Y - a.Position.Y) / MathF.Max(across, leash));
        return new Tether(gear.Places[i].Hawse, a.Position, reach)
        {
            Give = GiveShare * leash, Period = LeashPeriod, Drag = ChainDrag, Level = true, Slope = slope, MostPull = bound, Taut = Taut(GiveShare * leash),
            TautPeriod = TautScale * MathF.Cbrt(MathF.Max(v.Mass, 1)),
        };
    }

    /// <summary>
    /// Why <paramref name="v"/> may not lower a ramp for its anchors (null: it may): one with anchors only lies at anchor or touching the bottom
    /// (<paramref name="grounded"/>).
    /// </summary>
    public static string? RampRefusal(World world, Vehicle v, Func<World, Vehicle, bool> grounded) =>
        Gear(v.Definition) is null || Anchored(v) || grounded(world, v) ? null : Texts.Tr("The ramp can only be lowered at anchor or aground.");

    /// <summary>
    /// Whether a ramp of <paramref name="v"/> falls by itself (spawned, broken) for its anchors: it has none, every one is let go (about to be,
    /// falling or down), or it touches the bottom (<paramref name="grounded"/>).
    /// </summary>
    public static bool RampFalls(World world, Vehicle v, Func<World, Vehicle, bool> grounded)
    {
        if (Gear(v.Definition) is null) return true;

        foreach (var a in v.Anchors)
            if (a.Phase is AnchorPhase.Stowed or AnchorPhase.Hauling or AnchorPhase.Heaving) return grounded(world, v);

        return true;
    }

    /// <summary>
    /// Anchor <paramref name="i"/> of <paramref name="v"/> as the display draws it.
    /// </summary>
    public static AnchorView View(Vehicle v, int i)
    {
        var gear = Gear(v.Definition)!;
        var place = gear.Places[i];
        var a = v.Anchors[i];
        var hawse = World(v, place.Hawse);
        if (a.Phase is AnchorPhase.Stowed or AnchorPhase.Waiting || a.Out < 1)
        {
            float out_ = a.Phase is AnchorPhase.Stowed or AnchorPhase.Waiting ? 0 : a.Out;
            return new AnchorView(a.Phase, World(v, Vector3.Lerp(place.Shackle, place.Hawse, out_)), v.Rotation * place.StowedRotation, hawse, 0, 0, out_);
        }

        float chain = a.Phase == AnchorPhase.Falling ? Vector3.Distance(hawse, a.Position) : a.Chain;
        float tension = TetherOf(v, i) is { } line ? line.Tension(hawse) : a.Phase is AnchorPhase.Hauling or AnchorPhase.Heaving ? 1 : 0;
        return new AnchorView(a.Phase, a.Position, OnBed(a.Phase) ? Lying(a.Yaw) : Hanging(a.Yaw), hawse, chain, tension, 1);
    }

    /// <summary>
    /// An anchor hanging from its shackle, its shank down, turned by <paramref name="yaw"/> about the up.
    /// </summary>
    static Quaternion Hanging(float yaw) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);

    /// <summary>
    /// An anchor lying on the bed from its shackle, its shank pointing to <paramref name="yaw"/> and down so that its crown lies half its size
    /// under the shackle (30 degrees).
    /// </summary>
    internal static Quaternion Lying(float yaw) => Hanging(yaw) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 3);

    /// <summary>
    /// The point <paramref name="local"/> of <paramref name="v"/>'s space in the world.
    /// </summary>
    static Vector3 World(Vehicle v, Vector3 local) => v.Position + Vector3.Transform(local, v.Rotation);

    /// <summary>
    /// <paramref name="v"/>'s anchors for the save: each its phase, wait, how far out, shackle (x, y, z), sink, yaw and chain (null: it has none).
    /// </summary>
    public static float[][]? Saved(Vehicle v) => v.Anchors.Length == 0 ? null
        : [.. v.Anchors.Select(a => new[] { (float)a.Phase, a.Wait, a.Out, a.Position.X, a.Position.Y, a.Position.Z, a.Sink, a.Yaw, a.Chain })];

    /// <summary>
    /// <paramref name="v"/>'s anchors as <paramref name="saved"/> has them; one missing or malformed stays stowed.
    /// </summary>
    public static void Restore(Vehicle v, float[][] saved)
    {
        for (int i = 0; i < v.Anchors.Length && i < saved.Length; i++)
        {
            if (saved[i] is not { Length: 9 } s || !s.All(float.IsFinite) || s[0] is < (float)AnchorPhase.Stowed or > (float)AnchorPhase.Heaving) continue;

            var a = v.Anchors[i];
            (a.Phase, a.Wait, a.Out, a.Position, a.Sink, a.Yaw, a.Chain) = ((AnchorPhase)(int)s[0], s[1], Math.Clamp(s[2], 0, 1), new Vector3(s[3], s[4], s[5]), s[6], s[7], s[8]);
        }
    }

    public static void Hash(ref StateHasher hasher, Vehicle v)
    {
        foreach (var a in v.Anchors)
        {
            hasher.Add((int)a.Phase);
            hasher.Add(a.Wait);
            hasher.Add(a.Out);
            hasher.Add(a.Position);
            hasher.Add(a.Sink);
            hasher.Add(a.Yaw);
            hasher.Add(a.Chain);
        }
    }
}
