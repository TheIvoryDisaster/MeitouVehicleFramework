using System.Numerics;

namespace VehicleFramework.Vehicles;

/// <summary>
/// The combat AI's state of one vehicle (<see cref="VehicleCombat"/>). Not saved: like a driver's route, it is found again after a load (the
/// picture at the next look, the mode chosen afresh); what shows of it (fighting, its mode and intent) is hashed while it fights.
/// </summary>
internal sealed class CombatState
{
    public readonly CombatPicture Picture = new();
    /// <summary>
    /// The console's setting (<see cref="CombatSetting"/>; auto by default).
    /// </summary>
    public CombatSetting Setting = CombatSetting.Auto;
    /// <summary>
    /// Whether the AI has the vehicle (it is in a fight), the mode and the tick it was chosen, what it does now and why the mode was chosen.
    /// </summary>
    public bool Engaged;
    /// <summary>
    /// Whether the vehicle is in a fight, the AI driving it or not (it yielded to the player, nobody can drive): its riders stay aboard.
    /// </summary>
    public bool Fighting;
    public CombatMode Mode;
    public long ModeTick;
    public CombatIntent Intent;
    /// <summary>
    /// The tick a threat was last seen (a hostile whose fight is with the vehicle, or a blow on it), and the last attacker's blow on the vehicle.
    /// </summary>
    public long ThreatTick = long.MinValue, HurtTick = long.MinValue;
    /// <summary>
    /// The tick a gunner last aimed at a hostile in sight: its riders' fight, which keeps them aboard but does not by itself make the AI drive.
    /// </summary>
    public long AimTick = long.MinValue;
    /// <summary>
    /// The tick of the player's last driving order (move or stop) and whether it was given in the fight (the AI leaves it to the player then).
    /// </summary>
    public long OrderTick = long.MinValue;
    public bool PlayerDrives;
    /// <summary>
    /// The plan being driven (null: none, the vehicle is left as it is).
    /// </summary>
    public CombatPlan? Plan;
    /// <summary>
    /// A mode's memory between looks: a point it holds to (a pass's far end, a leg's end), the tick it holds to it until, and the side it keeps
    /// to (1 right, -1 left).
    /// </summary>
    public Vector2 Hold;
    public long HoldUntil = long.MinValue;
    public float Side = 1;
    /// <summary>
    /// The ground an air mode keeps to: where the vehicle was as the mode began (<see cref="AirTactics.Follow"/>).
    /// </summary>
    public Vector2 Anchor;
    /// <summary>
    /// An assault's phase (<see cref="GroundAssault"/>: drawing out, coming round, a pass, breaking out), the tick it began, whether its way out
    /// backs, and the seconds it has been slowed among the hostiles.
    /// </summary>
    public CombatIntent Phase;
    public long PhaseTick;
    public bool Reverse;
    public float Slow;
    /// <summary>
    /// Whether a walker is getting its balance back (<see cref="GroundTactics.Plan"/>).
    /// </summary>
    public bool Steadying;
    /// <summary>
    /// Why an assault's last look refused its lines (none on it, shut, a crowd at its end, too many on it): for the trace.
    /// </summary>
    public readonly int[] Refused = new int[4];
    /// <summary>
    /// A walker's footing (<see cref="WalkerGround"/>): the open spot it regains and until when that is kept, the middle of the open area its
    /// fight is laid in and whether it is on its way back there, and whether the route is the AI's near search (<see cref="CombatPlan.Seek"/>).
    /// </summary>
    public System.Numerics.Vector2? RegainTo, Arena;
    public long RegainUntil = long.MinValue;
    public bool Gathering, Seeking, ArenaAsked;
    /// <summary>
    /// For the trace: whether the ground under its feet was open at the last look, and how far it was open along its nose (units).
    /// </summary>
    public bool OnOpen = true;
    public float OpenAhead;
    /// <summary>
    /// The roughest ground on the line it holds to (<see cref="GroundFeel.Probe"/>; 1 open flat ground).
    /// </summary>
    public float Rough = 1;
    /// <summary>
    /// The open way and roughest ground the last speed was capped by (<see cref="GroundFeel.Safe"/>), for the trace.
    /// </summary>
    public float Free, Roughest;
    /// <summary>
    /// Getting unstuck (<see cref="GroundFeel"/>): seconds it has pushed without getting anywhere, the tick its backing out ends, the point it
    /// backs to, and the heading it got stuck going (radians) with the tick until that way is avoided.
    /// </summary>
    public float Stalled;
    public long UnstickUntil = long.MinValue;
    public Vector2 UnstickTo;
    public float BlockedHeading;
    public long BlockedUntil = long.MinValue;
}

/// <summary>
/// The combat AI of vehicles (serial, in the vehicles' step before the columns and the drivers): a vehicle whose riders a hostile fights, that
/// is besieged or struck by an attacker, is driven by it until no hostile has fought it for <see cref="CalmSeconds"/>, then stopped and handed
/// back (its goal cleared). It looks round (<see cref="CombatPicture"/>) every <see cref="LookTicks"/>, chooses a mode
/// (<see cref="CombatChoice"/>) and lets the mode plan where to go (<see cref="GroundTactics"/>, <see cref="AirTactics"/>); every tick it drives
/// the plan as the AI's steer (<see cref="VehicleRoute.Tactic"/>), watching for getting stuck (<see cref="GroundFeel"/>; an air vehicle's height
/// goes to its pilot, <see cref="FlightTactic"/>). While it has the vehicle its riders stay aboard (<see cref="Holds"/>). Only a vehicle with somebody at its controls, working, fuelled and able to move; the player's own driving
/// order wins (<see cref="Yields"/>). Stock behaviour of a vehicle never in a fight is untouched.
/// </summary>
internal sealed class VehicleCombat(VehicleSystem vehicles)
{
    /// <summary>
    /// Ticks between looks round (a vehicle's own offset spreads them), seconds without a threat before the fight ends, and seconds an
    /// attacker's blow on the body counts as a threat.
    /// </summary>
    public const int LookTicks = 8;
    const float CalmSeconds = 10, HurtSeconds = 3;
    /// <summary>
    /// How long a driving order the player gives in a fight keeps the AI off at least (seconds; it stays off while the order still drives).
    /// </summary>
    const float YieldSeconds = 10;

    /// <summary>
    /// Whether <paramref name="v"/> is in a fight now (<see cref="CombatState.Fighting"/>): its riders stay aboard, nobody gets out to fight nor
    /// for a job.
    /// </summary>
    public static bool Holds(Vehicle v) => v.Combat is { Fighting: true };

    /// <summary>
    /// The player gave <paramref name="v"/>'s driver a move or stop order.
    /// </summary>
    public void Ordered(World world, Vehicle v)
    {
        var state = v.Combat ??= new CombatState();
        state.OrderTick = world.Tick;
        state.PlayerDrives = state.Engaged;
    }

    /// <summary>
    /// The player set <paramref name="v"/>'s flight mode: in a fight, a driving order that drops the AI's steer, and a landing it then makes where
    /// it is (its pilot lands only from a hover without a goal).
    /// </summary>
    public void Ordered(World world, Vehicle v, FlightMode mode)
    {
        bool fought = v.Combat is { Engaged: true };
        Ordered(world, v);
        if (!fought || v.Route.Tactic is null) return;

        Let(v, v.Combat!);
        if (mode == FlightMode.Land) v.Flight!.LandAsked = true;
    }

    /// <summary>
    /// An attacker's blow cost <paramref name="v"/> health (a bash, a strike over the side, a hit on a rider).
    /// </summary>
    public static void Hurt(World world, Vehicle v) => (v.Combat ??= new CombatState()).HurtTick = world.Tick;

    /// <summary>
    /// The console's setting for <paramref name="v"/>; one turned off lets the vehicle go at once.
    /// </summary>
    public void Set(World world, Vehicle v, CombatSetting setting)
    {
        var state = v.Combat ??= new CombatState();
        state.Setting = setting;
        if (setting.Off && state.Engaged) Release(world, v, state, "turned off");
        else if (state.Engaged && setting.Forced != CombatMode.None) Switch(world, v, state, setting.Forced, "forced");
    }

    /// <summary>
    /// One tick of the AI for every vehicle: run after the sieges and before the riders are checked.
    /// </summary>
    public void Step(World world, IReadOnlyList<Vehicle> list, Func<Vehicle, GroundMap?> maps)
    {
        foreach (var v in list) Step(world, v, maps);
    }

    /// <summary>
    /// One vehicle's tick: whether it fights, who drives, and the manoeuvre driven.
    /// </summary>
    void Step(World world, Vehicle v, Func<Vehicle, GroundMap?> maps)
    {
        float dt = world.TickSeconds;
        var state = v.Combat;
        if (Down(v) && state is { Engaged: true })
        {
            // A fallen walker is left to get up: no plan, no stuck watch, and no release that drops its fight while it lies.
            (state.Plan, state.Stalled, state.UnstickUntil) = (null, 0, long.MinValue);
            Let(v, state);
            return;
        }

        if (!Watched(v))
        {
            if (state is { Engaged: true }) Release(world, v, state, "unable");
            if (state is not null) state.Fighting = false;
            return;
        }

        int reference = Reference(world, v);
        // A vehicle with no state yet (just loaded: the state is not saved) looks at once, before its riders are checked this tick: left to
        // its turn, a rider in a fight got out on the first tick after a load.
        bool look = state is null || (world.Tick + v.Id.Value) % LookTicks == 0;

        state ??= v.Combat = new CombatState();
        if (state.Setting.Off)
        {
            state.Fighting = false;
            return;
        }

        if (look) Sense(world, v, state, reference);
        bool threatened = state.ThreatTick != long.MinValue && world.Tick - state.ThreatTick <= CalmSeconds / dt;
        // Its gunners firing at guards who never come for it keep the riders aboard; driving into a fight on that alone kept it by the town
        // and brought in hostiles who would not have joined (more downs, less health, a loss: A/B of stage 5).
        state.Fighting = threatened || state.AimTick != long.MinValue && world.Tick - state.AimTick <= CalmSeconds / dt;
        if (!threatened)
        {
            if (state.Engaged) Release(world, v, state, "calm");
            return;
        }

        if (!Eligible(v) && (!look || !TakeOver(world, v) || !Eligible(v)))
        {
            if (state.Engaged) Release(world, v, state, "unable");
            return;
        }

        if (!state.Engaged)
        {
            if (!look) return;

            Engage(world, v, state);
        }

        if (Yields(world, v, state))
        {
            state.Plan = null;
            return;
        }

        if (vehicles.Exits.Waiting(world, v.Id))
        {
            // The player ordered a rider out: it stops for it (the order waits however long, and a fight never stops on its own).
            state.Plan = null;
            Let(v, state);
            return;
        }

        if (look) Plan(world, v, state, maps(v));
        Drive(world, v, state, maps(v), dt);
    }

    /// <summary>
    /// Looks round: the picture, the threat's time when there is a threat, a rider's own fight or a recent hurt, and the gunners' aim's time.
    /// </summary>
    void Sense(World world, Vehicle v, CombatState state, int reference)
    {
        state.Picture.Sense(world, vehicles, v, reference);
        bool hurt = state.HurtTick != long.MinValue && world.Tick - state.HurtTick <= HurtSeconds / world.TickSeconds;
        if (state.Picture.Threats > 0 || state.Picture.Answered > 0 || hurt) state.ThreatTick = world.Tick;
        if (state.Picture.Aiming > 0) state.AimTick = world.Tick;
    }

    /// <summary>
    /// Chooses the mode (unless forced) and plans the next manoeuvre.
    /// </summary>
    static void Plan(World world, Vehicle v, CombatState state, GroundMap? map)
    {
        float inMode = (world.Tick - state.ModeTick) * world.TickSeconds;
        var (mode, why) = state.Setting.Forced != CombatMode.None ? (state.Setting.Forced, "forced") : CombatChoice.Choose(v, state.Mode, inMode);
        if (mode != state.Mode) Switch(world, v, state, mode, why);

        var context = new TacticContext(world, v, state, state.Picture, map);
        state.Plan = v.Flight is not null ? AirTactics.Plan(context) : GroundTactics.Plan(context);
        state.Intent = state.Plan?.Intent ?? CombatIntent.None;
    }

    /// <summary>
    /// The plan driven this tick: getting unstuck first when it stopped against something (<see cref="GroundFeel.Watch"/>).
    /// </summary>
    static void Drive(World world, Vehicle v, CombatState state, GroundMap? map, float dt)
    {
        if (state.Plan is not { } plan)
        {
            Let(v, state);
            return;
        }

        // An air vehicle's pilot flies the point at the plan's height (FlightPilot): no ground to get stuck on.
        if (v.Flight is { } flight)
        {
            flight.Tactic = new FlightTactic(plan.Height);
            v.Route.Steer(new Vector3(plan.Point.X, plan.Height, plan.Point.Y), new TacticalSteer(plan.Speed, false));
            return;
        }

        if (plan.Seek)
        {
            var target = new Vector3(plan.Point.X, v.Position.Y, plan.Point.Y);
            if (!state.Seeking || v.Route.Chase is null) v.Route.Set(null);
            v.Route.Seek(target, WalkerGround.SeekMove);
            state.Seeking = true;
            return;
        }

        // A walker's plans are already kept on open ground (WalkerGround): backing out blind would undo that.
        if (v.Walk is null && GroundFeel.Watch(world, v, state, plan, map, dt) is { } unstick) plan = unstick;
        state.Seeking = false;
        var point = new Vector3(plan.Point.X, v.Position.Y, plan.Point.Y);
        v.Route.Steer(point, new TacticalSteer(plan.Speed, plan.Reverse));
    }

    /// <summary>
    /// Drops the AI's route (its steer or its near search's) from <paramref name="v"/>; a route the player gave is left.
    /// </summary>
    static void Let(Vehicle v, CombatState state)
    {
        if (v.Route.Tactic is not null || state.Seeking && v.Route.Chase is not null) v.Route.Set(null);
        state.Seeking = false;
    }

    /// <summary>
    /// Whether the AI leaves <paramref name="v"/> to the player now: for <see cref="YieldSeconds"/> after a driving order, and on while an order
    /// given in the fight still drives (its goal stands, the player steers, or an air vehicle lands). An order given before the fight is taken
    /// over when it starts.
    /// </summary>
    static bool Yields(World world, Vehicle v, CombatState state)
    {
        bool recent = state.OrderTick != long.MinValue && world.Tick - state.OrderTick < YieldSeconds / world.TickSeconds;
        bool driving = state.PlayerDrives && v.Route.Tactic is null
            && (v.Route.Goal is not null || v.Route.Final is not null || v.Route.Steering || v.Flight is { Landing: true } or { LandAsked: true });
        if (!recent && !driving) state.PlayerDrives = false;
        return state.PlayerDrives && (recent || driving);
    }

    /// <summary>
    /// Whether <paramref name="v"/>'s fights are watched: a vehicle the AI fights (<see cref="CombatChoice.Fights"/>), usable, on no carrier,
    /// with somebody aboard; an air vehicle only while it flies (not parked, taking off or falling: on the ground its riders fight as ever).
    /// </summary>
    static bool Watched(Vehicle v)
    {
        if (!CombatChoice.Fights(v) || v.Destroyed || v.Carrier is not null || !VehicleRiders.Usable(v)) return false;
        if (v.Flight is { Phase: not (FlightPhase.Climb or FlightPhase.Cruise or FlightPhase.Hover or FlightPhase.Descend) }) return false;

        foreach (var rider in v.Riders)
            if (!rider.IsNone) return true;

        return false;
    }

    /// <summary>
    /// Whether <paramref name="v"/> is a walker falling, fallen or getting up.
    /// </summary>
    static bool Down(Vehicle v) => v.Walk is { } walk && (walk.Fallen || walk.Toppling || walk.Rise > 0);

    /// <summary>
    /// Whether the AI may drive <paramref name="v"/>: a watched one (<see cref="Watched"/>) with somebody at its controls, operable, able to move
    /// and fuelled.
    /// </summary>
    static bool Eligible(Vehicle v) => !v.Driver.IsNone && v.Definition.Operable && !v.Definition.Powerless && !v.Dry;

    /// <summary>
    /// Whose enemies are the vehicle's: its driver's, else the first rider's who acts.
    /// </summary>
    static int Reference(World world, Vehicle v)
    {
        if (world.Characters.TryResolveNext(v.Driver, out int slot)) return slot;

        for (int s = 0; s < v.Riders.Length; s++)
            if (!v.Passive[s] && world.Characters.TryResolveNext(v.Riders[s], out slot)) return slot;

        return -1;
    }

    /// <summary>
    /// With nobody able at the controls in a fight, an able rider takes them: the driver's seat swaps riders with it (one down there goes to its
    /// seat), or it moves there when the seat is empty. One who mans no turret is taken first, else the gunner whose turret reaches least; the
    /// lowest seat on a tie. Not for a walking driver's seat (a team's puller). Whether one took over.
    /// </summary>
    static bool TakeOver(World world, Vehicle v)
    {
        int seat = v.Definition.DriverSeat;
        if (seat < 0 || v.Definition.Seats[seat].Walks || !v.Driver.IsNone) return false;

        var table = world.Characters;
        var guns = world.SystemOf<Meitou.Simulation.Combat.CombatSystem>()?.TurretGuns;
        int best = -1;
        float bestCost = float.MaxValue;
        for (int s = 0; s < v.Riders.Length; s++)
        {
            if (s == seat || v.Riders[s].IsNone || v.Passive[s] || v.Definition.Seats[s].Walks || !table.TryResolveNext(v.Riders[s], out int slot)
                || table.Cold(slot) is not { } cold || !VehicleRiders.Takes(v, seat, cold))
            {
                continue;
            }

            // A gunner costs what its turret reaches.
            float cost = !v.Mans(s) ? 0 : v.Definition.Seats[s].Turret is { } turret && guns?.Get(turret.Building) is { } gun ? gun.Gun.Range : 1;
            if (cost < bestCost) (best, bestCost) = (s, cost);
        }

        if (best < 0) return false;
        if (!v.Riders[seat].IsNone && table.TryResolveNext(v.Riders[seat], out int there) && table.Cold(there) is { } down && !VehicleRiders.Takes(v, best, down))
            return false;

        if (CombatTrace.On) CombatTrace.State(world, v, "ai-takeover", $"seat {best}");
        if (v.Riders[seat].IsNone && table.TryResolveNext(v.Riders[best], out int taker)) VehicleRiders.Switch(world, v, seat, taker);
        else VehicleRiders.Exchange(world, v, seat, best);
        return true;
    }

    void Engage(World world, Vehicle v, CombatState state)
    {
        state.Engaged = true;
        (state.Mode, state.Intent, state.Plan, state.PlayerDrives) = (CombatMode.None, CombatIntent.None, null, false);
        (state.HoldUntil, state.UnstickUntil, state.BlockedUntil, state.Stalled) = (long.MinValue, long.MinValue, long.MinValue, 0);
        (state.Arena, state.ArenaAsked, state.Gathering, state.RegainTo, state.RegainUntil) = (null, false, false, null, long.MinValue);
        // Its convoy (or its wedge in the air) goes on without it.
        vehicles.Columns.Forget(v);
        vehicles.Wedges.Forget(v);
        v.Convoy = 0;
        if (CombatTrace.On) CombatTrace.State(world, v, "ai-on", Why(state.Picture));
    }

    static void Release(World world, Vehicle v, CombatState state, string why)
    {
        state.Engaged = false;
        (state.Mode, state.Intent, state.Plan, state.PlayerDrives) = (CombatMode.None, CombatIntent.None, null, false);
        Let(v, state);
        if (CombatTrace.On) CombatTrace.State(world, v, "ai-off", why);
    }

    static void Switch(World world, Vehicle v, CombatState state, CombatMode mode, string why)
    {
        if (CombatTrace.On) CombatTrace.Mode(world, v, CombatSetting.Name(state.Mode), CombatSetting.Name(mode), why);
        (state.Mode, state.ModeTick, state.HoldUntil, state.Phase, state.Slow) = (mode, world.Tick, long.MinValue, CombatIntent.None, 0);
    }

    static string Why(CombatPicture p) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"threats={p.Threats} besiegers={p.Besiegers} near={p.Near}");

    /// <summary>
    /// What shows of a vehicle's fight, only while it fights: a world without one keeps its hash.
    /// </summary>
    public static void Hash(ref StateHasher hasher, Vehicle v)
    {
        if (v.Combat is not { Fighting: true } state) return;

        hasher.Add(state.Engaged ? 1 : 0);
        hasher.Add((int)state.Mode);
        hasher.Add((int)state.Intent);
        hasher.Add(state.Anchor.X);
        hasher.Add(state.Anchor.Y);
    }
}
