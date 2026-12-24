using System.Numerics;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Combat;
using Meitou.Simulation.Items;

namespace VehicleFramework.Vehicles;

/// <summary>
/// The vehicles' weapons, once a tick after the bodies have moved: each station (<see cref="WeaponStation"/>) finds who works it, takes a
/// target (<see cref="IWeaponTargeting"/>), turns its carriage toward it and lets its weapons work (<see cref="IVehicleWeapon"/>). The
/// engine's own turret step has no part in it: a station's operator is a gunner to the game through <c>CharacterCold.ModGun</c>, and its
/// shots are the engine's bolts in the operator's name (<see cref="WeaponTick.Shoot"/>).
/// </summary>
internal sealed class VehicleWeapons(RngPurpose rolls, VehicleShells shells)
{
    /// <summary>
    /// The prefix of the gunner key a station's operator carries; no turret of the game has it.
    /// </summary>
    const string GunKey = "vehicle-weapon:";
    /// <summary>
    /// How fast a carriage with no target goes back to its rest, of its turn rate.
    /// </summary>
    const float RestRate = 0.5f;

    /// <summary>
    /// What <see cref="Step"/> keeps of each station while it steps a vehicle: its tick and its target (<see cref="Unworked"/>,
    /// <see cref="Pending"/>, else a slot or -1); and the stations sharing a choice.
    /// </summary>
    const int Unworked = -3, Pending = -2;

    readonly List<StationTick> _ticks = [];
    int[] _picked = [];
    readonly List<StationTick> _mates = [];
    readonly WeaponTick _weapon = new();
    /// <summary>
    /// The shells in flight, which a weapon's <see cref="WeaponTick.Launch"/> adds to.
    /// </summary>
    internal VehicleShells Shells => shells;
    /// <summary>
    /// The station whose operator's game choice takes only targets one of its mates can bear on, while that choice runs (null: none).
    /// </summary>
    internal StationTick? Bearing;
    /// <summary>
    /// The operators paid their aiming XP this tick: one who works several stations earns it once.
    /// </summary>
    readonly List<int> _paid = [];
    long _paidTick = -1;

    #region State

    /// <summary>
    /// The states for <paramref name="next"/>'s stations: a station kept (its id) keeps its targets and its last shot's alert, its carriage's
    /// stand while the carriage is the same, and each weapon still in its slot its switches and numbers. The alerts of the stations that go are
    /// added to <paramref name="dropped"/>, for their shooters to leave those targets' engaged lists.
    /// </summary>
    public static StationState[] Refit(StationState[] old, VehicleDefinition? before, VehicleDefinition next, List<(CharacterId Target, CharacterId By)>? dropped = null)
    {
        var made = new StationState[next.Stations.Count];
        for (int i = 0; i < made.Length; i++)
        {
            var station = next.Stations[i];
            int was = Array.FindIndex(old, s => s.Id == station.Id);
            var kept = was >= 0 ? old[was] : null;
            var state = made[i] = new StationState(station.Id);
            if (kept is not null)
                (state.Target, state.Ordered, state.Alerted, state.AlertedBy) = (kept.Target, kept.Ordered, kept.Alerted, kept.AlertedBy);
            bool same = kept is not null && before is not null && was < before.Stations.Count && Same(before.Stations[was], station);
            if (same) state.Angles = kept!.Angles;
            state.Weapons = [.. station.Weapons.Select(w => Kept(kept, before, was, w) ?? new WeaponState { Memory = new float[w.Weapon.Memory] })];
        }

        foreach (var gone in old)
            if (!gone.Alerted.IsNone && !made.Any(s => s.Id == gone.Id)) dropped?.Add((gone.Alerted, gone.AlertedBy));

        return made;
    }

    static bool Same(WeaponStation a, WeaponStation b) => a.Building == b.Building && (ReferenceEquals(a.Carriage, b.Carriage) || a.Carriage == b.Carriage);

    /// <summary>
    /// The state of <paramref name="weapon"/> on the station it stood on before; null: it was not there (all of the game's turrets share one
    /// behaviour, so its building tells them apart).
    /// </summary>
    static WeaponState? Kept(StationState? kept, VehicleDefinition? before, int was, MountedWeapon weapon)
    {
        if (kept is null || before is null || was >= before.Stations.Count) return null;

        var old = before.Stations[was].Weapons;
        for (int k = 0; k < old.Count && k < kept.Weapons.Length; k++)
            if (old[k].Index == weapon.Index && old[k].Slot == weapon.Slot && ReferenceEquals(old[k].Weapon.Behaviour, weapon.Weapon.Behaviour)
                && old[k].Weapon.Building == weapon.Weapon.Building && kept.Weapons[k].Memory.Length == weapon.Weapon.Memory)
                return kept.Weapons[k];

        return null;
    }

    /// <summary>
    /// <paramref name="v"/>'s stations for the save, by id (null: it has none): each the count of its weapons, its carriage's angles (their
    /// count first) and each weapon's count of numbers, shots, switches (<see cref="Switches"/>) and numbers.
    /// </summary>
    public static Dictionary<string, float[]>? Saved(Vehicle v)
    {
        if (v.Stations.Length == 0) return null;

        var saved = new Dictionary<string, float[]>();
        foreach (var state in v.Stations)
        {
            var numbers = new List<float> { state.Weapons.Length, state.Angles.Length };
            numbers.AddRange(state.Angles);
            foreach (var weapon in state.Weapons)
            {
                numbers.Add(weapon.Memory.Length);
                numbers.Add(weapon.Shots);
                numbers.Add(Switches(weapon));
                numbers.AddRange(weapon.Memory);
            }

            saved[state.Id] = [.. numbers];
        }

        return saved;
    }

    /// <summary>
    /// <paramref name="weapon"/>'s switches as one number: 1 armed, 2 firing at will, their sum both.
    /// </summary>
    static int Switches(WeaponState weapon) => (weapon.Armed ? 1 : 0) + (weapon.AtWill ? 2 : 0);

    /// <summary>
    /// Gives <paramref name="v"/>'s stations what <paramref name="saved"/> holds of them: a station the save does not know, or one that
    /// is another by now (another count of angles, of weapons or of a weapon's numbers), stays as it is made.
    /// </summary>
    public static void Restore(Vehicle v, Dictionary<string, float[]>? saved)
    {
        if (saved is null) return;

        foreach (var state in v.Stations)
        {
            if (!saved.TryGetValue(state.Id, out var numbers) || numbers is null || !Fits(state, numbers)) continue;

            int at = 2 + (int)numbers[1];
            state.Angles = numbers[2..at];
            foreach (var weapon in state.Weapons)
            {
                int switches = (int)numbers[at + 2];
                (weapon.Shots, weapon.Armed, weapon.AtWill) = ((int)numbers[at + 1], (switches & 1) != 0, (switches & 2) != 0);
                numbers.AsSpan(at + WeaponHead, weapon.Memory.Length).CopyTo(weapon.Memory);
                at += WeaponHead + weapon.Memory.Length;
            }
        }
    }

    /// <summary>
    /// What a save holds of a weapon before its own numbers: their count, its shots and its switches.
    /// </summary>
    const int WeaponHead = 3;

    /// <summary>
    /// Whether <paramref name="numbers"/> are a save of exactly <paramref name="state"/>'s weapons (<see cref="Saved"/>).
    /// </summary>
    static bool Fits(StationState state, float[] numbers)
    {
        if (numbers.Length < 2 || !numbers.All(float.IsFinite) || numbers[0] != state.Weapons.Length || !(numbers[1] >= 0) || numbers[1] > numbers.Length) return false;

        int at = 2 + (int)numbers[1];
        foreach (var weapon in state.Weapons)
        {
            if (at + WeaponHead > numbers.Length || numbers[at] != weapon.Memory.Length || numbers[at + 2] is not (0 or 1 or 2 or 3)) return false;

            at += WeaponHead + weapon.Memory.Length;
        }

        return at == numbers.Length;
    }

    /// <summary>
    /// <paramref name="v"/>'s stations' targets for the save, by id: the lasting ids of its target and of the one it was ordered onto (none:
    /// <see cref="LastingId.None"/>'s); null when none has either. Given when they were taken (<see cref="Lasting"/>), never during the save.
    /// </summary>
    public static Dictionary<string, ulong[]>? Targets(World? world, Vehicle v)
    {
        if (world is null || v.Stations.All(s => s.Target.IsNone && s.Ordered.IsNone)) return null;

        ulong Of(CharacterId id) => world.Characters.TryResolveNext(id, out int slot) ? world.Characters.Cold(slot)?.LastingId.Value ?? 0 : 0;
        return v.Stations.Where(s => !s.Target.IsNone || !s.Ordered.IsNone).ToDictionary(s => s.Id, s => new[] { Of(s.Target), Of(s.Ordered) });
    }

    /// <summary>
    /// Gives <paramref name="v"/>'s stations the targets a save named (<see cref="Targets"/>), once the characters are in the world.
    /// </summary>
    public static void Retarget(World world, Vehicle v, Dictionary<string, ulong[]> saved)
    {
        foreach (var state in v.Stations)
        {
            if (!saved.TryGetValue(state.Id, out var ids) || ids is not { Length: 2 }) continue;

            state.Target = world.LastingIds.Find(new LastingId(ids[0]));
            state.Ordered = world.LastingIds.Find(new LastingId(ids[1]));
        }
    }

    /// <summary>
    /// Adds <paramref name="v"/>'s stations to the state hash: nothing for a vehicle without any.
    /// </summary>
    public static void Hash(ref StateHasher hasher, Vehicle v)
    {
        foreach (var state in v.Stations)
        {
            hasher.Add(state.Target);
            hasher.Add(state.Ordered);
            foreach (float angle in state.Angles) hasher.Add(angle);
            foreach (var weapon in state.Weapons)
            {
                hasher.Add(weapon.Shots);
                hasher.Add(Switches(weapon));
                foreach (float number in weapon.Memory) hasher.Add(number);
            }
        }
    }

    /// <summary>
    /// Gives <paramref name="target"/> a lasting id, as the save names a station's targets by it (serial phases).
    /// </summary>
    static void Lasting(World world, CharacterId target)
    {
        if (!target.IsNone && world.Characters.Phase != TablePhase.Parallel) world.LastingIds.GetOrGive(target);
    }

    #endregion

    #region Operators and orders

    /// <summary>
    /// The seat whose rider works station <paramref name="index"/> of <paramref name="v"/> now (-1: nobody): its seat's rider, or
    /// whoever drives, acting there (not <see cref="Vehicle.Passive"/>).
    /// </summary>
    public static int Seat(Vehicle v, int index)
    {
        int seat = v.Definition.Stations[index].Seat;
        if (seat >= 0) return seat < v.Riders.Length && !v.Riders[seat].IsNone && !v.Passive[seat] ? seat : -1;

        for (int s = 0; s < v.Riders.Length; s++)
            if (v.Steers(s)) return s;

        return -1;
    }

    /// <summary>
    /// Whether the rider of <paramref name="seat"/> is station <paramref name="index"/>'s operator: its seat's, or the driver's while it drives.
    /// </summary>
    static bool Operates(Vehicle v, int index, int seat)
    {
        int own = v.Definition.Stations[index].Seat;
        return own >= 0 ? own == seat && seat < v.Riders.Length && !v.Riders[seat].IsNone && !v.Passive[seat] : v.Steers(seat);
    }

    /// <summary>
    /// Whether the rider of <paramref name="seat"/> is the operator of a station with an armed weapon.
    /// </summary>
    static bool Gunner(Vehicle v, int seat)
    {
        for (int i = 0; i < v.Stations.Length; i++)
            if (v.Stations[i].Armed && Operates(v, i, seat)) return true;

        return false;
    }

    /// <summary>
    /// Who has station <paramref name="index"/>'s place, acting there or not: its seat's rider, or whoever drives, else one in a seat that
    /// drives who can't. Known before a loaded vehicle's riders are seated too (<see cref="Vehicle.Waiting"/>).
    /// </summary>
    public static StationSitter Sitter(World? world, Vehicle v, int index)
    {
        int seat = v.Definition.Stations[index].Seat;
        if (seat >= 0) return SitterOf(world, v, seat);

        var found = StationSitter.Nobody;
        for (int s = 0; s < v.Riders.Length; s++)
        {
            if (!v.Definition.Drives(s) || SitterOf(world, v, s) is not { Id.IsNone: false } sitter) continue;
            if (sitter.Acts) return sitter;
            if (found.Id.IsNone) found = sitter;
        }

        return found;
    }

    static StationSitter SitterOf(World? world, Vehicle v, int seat)
    {
        var loaded = v.Waiting;
        if (seat >= (loaded?.Length ?? v.Riders.Length)) return StationSitter.Nobody;

        var id = loaded is null ? v.Riders[seat] : world?.LastingIds.Find(loaded[seat]) ?? CharacterId.None;
        if (id.IsNone) return StationSitter.Nobody;

        var cold = world is not null && world.Characters.TryResolveNext(id, out int slot) ? world.Characters.Cold(slot) : null;
        bool acts = loaded is null ? !v.Passive[seat] : cold is not null && VehicleRiders.Acts(cold);
        return new StationSitter(id, cold, acts, v.Definition.Seats[seat].LoadsWeapons);
    }

    /// <summary>
    /// The player's attack order to the rider of <paramref name="seat"/>: every station it works with a weapon on it is ordered onto
    /// <paramref name="target"/> (none: the order is taken back). Whether it has an armed weapon to follow it with (serial phases).
    /// </summary>
    public static bool Order(World world, Vehicle v, int seat, CharacterId target)
    {
        bool gunner = Gunner(v, seat);
        for (int i = 0; i < v.Stations.Length; i++)
            if (v.Stations[i].Weapons.Length > 0 && Operates(v, i, seat)) v.Stations[i].Ordered = gunner ? target : CharacterId.None;

        if (gunner) Lasting(world, target);
        return gunner;
    }

    /// <summary>
    /// The player's attack order to whoever drives <paramref name="v"/>: every one of its operators is ordered onto <paramref name="target"/>
    /// (none: their orders are taken back). Whether any of them has an armed weapon to follow it with (serial phases).
    /// </summary>
    public static bool Order(World world, Vehicle v, CharacterId target)
    {
        bool any = false;
        for (int seat = 0; seat < v.Riders.Length; seat++) any |= Order(world, v, seat, target);

        return any;
    }

    /// <summary>
    /// Sets a player's switch of a weapon (<see cref="SetWeaponSwitch"/>); false when there is no such weapon.
    /// </summary>
    public static bool Set(Vehicle v, SetWeaponSwitch order)
    {
        if (Array.Find(v.Stations, s => s.Id == order.Station) is not { } state || (uint)order.Weapon >= (uint)state.Weapons.Length) return false;

        var weapon = state.Weapons[order.Weapon];
        if (order.Switch == WeaponSwitch.Armed) weapon.Armed = order.On;
        else weapon.AtWill = order.On;
        return true;
    }

    /// <summary>
    /// Drops the order of station <paramref name="index"/> once its target is gone, dead or down, or nobody with an armed weapon sits at its place.
    /// </summary>
    static void DropOrder(World world, Vehicle v, int index)
    {
        var state = v.Stations[index];
        if (state.Ordered.IsNone) return;

        var table = world.Characters;
        bool gone = !table.TryResolveNext(state.Ordered, out int slot) || !table.Previous[slot].Alive
            || Meitou.Simulation.Bodies.CharacterFacts.TargetDown(table.Cold(slot));
        if (gone || !Gunner(v, Seat(v, index))) state.Ordered = CharacterId.None;
    }

    /// <summary>
    /// The electricity station <paramref name="index"/> asks for now (units): its armed weapons' draw while somebody works it.
    /// </summary>
    public static float Asks(Vehicle v, int index) => Seat(v, index) >= 0 ? Draw(v, index) : 0;

    /// <summary>
    /// What station <paramref name="index"/>'s armed weapons draw together, worked or not (units).
    /// </summary>
    public static float Draw(Vehicle v, int index)
    {
        float draw = 0;
        var (weapons, states) = (v.Definition.Stations[index].Weapons, v.Stations[index].Weapons);
        for (int k = 0; k < states.Length; k++)
            if (states[k].Armed) draw += weapons[k].Weapon.Draw;

        return draw;
    }

    /// <summary>
    /// Whether station <paramref name="index"/> is worked now: it has an armed weapon, an operator who acts and the electricity it draws.
    /// </summary>
    public static bool Works(Vehicle v, int index) =>
        !v.Destroyed && v.Stations[index] is { Unpowered: false, Armed: true } && Seat(v, index) >= 0;

    /// <summary>
    /// The least range among <paramref name="v"/>'s worked stations that could shoot (infinite: none): the distance its weapons all reach from.
    /// </summary>
    public static float Reach(Vehicle v)
    {
        float least = float.PositiveInfinity;
        for (int i = 0; i < v.Stations.Length; i++)
            if (Works(v, i) && v.Stations[i] is { Ready: true, Range: > 0 } state) least = MathF.Min(least, state.Range);

        return least;
    }

    #endregion

    #region Ammunition and status

    /// <summary>
    /// The shots the operator of station <paramref name="index"/> carries for its weapon <paramref name="weapon"/>; -1: the weapon needs none,
    /// its operator's seat loads nothing (<see cref="SeatDefinition.LoadsWeapons"/>) or nobody sits there.
    /// </summary>
    public static int Carried(World? world, Vehicle v, int index, int weapon)
    {
        var station = v.Definition.Stations[index];
        var kinds = station.Weapons[weapon].Weapon.Ammo;
        if (kinds.Count == 0 || Sitter(world, v, index) is not { Loads: true, Cold: { } cold }) return -1;

        return VehicleAmmo.Carried(cold.Inventory, kinds);
    }

    /// <summary>
    /// Whether weapon <paramref name="weapon"/> of station <paramref name="index"/> has ammunition or needs none: loaded
    /// (<see cref="WeaponLook.Loads"/>), in the ammo store or carried by the operator who loads it. Found from what is saved, so it is right
    /// before a loaded vehicle's first tick too.
    /// </summary>
    public static bool Fed(World? world, Vehicle v, int index, int weapon)
    {
        var definition = v.Definition.Stations[index].Weapons[weapon].Weapon;
        return definition.Ammo.Count == 0 || definition.Behaviour.Look(v.Stations[index].Weapons[weapon].Memory).Loads > 0
            || HasMore(world, v, index, weapon);
    }

    /// <summary>
    /// Whether there is ammunition for the weapon to take, beside what it has loaded (<see cref="VehicleCheat.FreeAmmo"/>: always).
    /// </summary>
    static bool HasMore(World? world, Vehicle v, int index, int weapon) =>
        v.Cheats.Contains(VehicleCheat.FreeAmmo) || VehicleAmmo.Count(v.AmmoStore, v.Definition.Stations[index].Weapons[weapon].Weapon.Ammo) > 0
        || Carried(world, v, index, weapon) > 0;

    /// <summary>
    /// Whether weapon <paramref name="weapon"/> of station <paramref name="index"/> could fire, else the first thing that keeps it from it
    /// (<paramref name="unpowered"/>: the station asks for electricity and gets none).
    /// </summary>
    public static WeaponStatus Status(World? world, Vehicle v, int index, int weapon, bool unpowered)
    {
        if (!v.Stations[index].Weapons[weapon].Armed) return WeaponStatus.Disarmed;

        var sitter = Sitter(world, v, index);
        if (sitter.Id.IsNone) return WeaponStatus.NoOperator;
        if (!sitter.Acts) return WeaponStatus.OperatorDown;
        if (unpowered) return WeaponStatus.NoPower;
        if (!Fed(world, v, index, weapon)) return WeaponStatus.NoAmmo;

        return Loading(world, v, index, weapon) ? WeaponStatus.Reloading : WeaponStatus.Ready;
    }

    /// <summary>
    /// Whether a weapon with ammunition is being loaded (<see cref="WeaponLook.Loading"/>, with something left to load), or said at its last
    /// tick that it was not ready.
    /// </summary>
    static bool Loading(World? world, Vehicle v, int index, int weapon)
    {
        var state = v.Stations[index].Weapons[weapon];
        var definition = v.Definition.Stations[index].Weapons[weapon].Weapon;
        return state.Unready || definition.Behaviour.Look(state.Memory).Loading && (definition.Ammo.Count == 0 || HasMore(world, v, index, weapon));
    }

    #endregion

    #region Step

    /// <summary>
    /// One tick of <paramref name="v"/>'s stations: each finds who works it and what its weapons say of themselves, then each takes its
    /// target (<see cref="Pick"/>), and then each aims and its weapons work.
    /// </summary>
    public void Step(World world, Vehicle v)
    {
        Clear(world, v);
        var combat = world.SystemOf<Combat.CombatSystem>();
        ReleaseDropped(world, combat, v);
        Sized(v.Stations.Length);
        for (int i = 0; i < v.Stations.Length; i++)
        {
            DropOrder(world, v, i);
            int seat = combat is null || !Works(v, i) ? -1 : Seat(v, i);
            if (seat < 0 || !world.Characters.TryResolveNext(v.Riders[seat], out int slot) || world.Characters.Cold(slot) is not { } cold)
            {
                _picked[i] = Unworked;
                Idle(world, combat, v, i);
                continue;
            }

            _picked[i] = Pending;
            Ready(world, combat!, v, i, seat, slot, cold);
        }

        for (int i = 0; i < v.Stations.Length; i++)
            if (_picked[i] == Pending) Pick(v, i);

        for (int i = 0; i < v.Stations.Length; i++)
            if (_picked[i] != Unworked) Fire(v, i);
    }

    /// <summary>
    /// Gives the step's lists room for <paramref name="count"/> stations.
    /// </summary>
    void Sized(int count)
    {
        while (_ticks.Count < count) _ticks.Add(new StationTick());
        if (_picked.Length < count) _picked = new int[count];
    }
    /// <summary>
    /// The shooters of stations that went with a refit (<see cref="Vehicle.Unalerted"/>) leave their targets' engaged lists.
    /// </summary>
    static void ReleaseDropped(World world, Combat.CombatSystem? combat, Vehicle v)
    {
        if (v.Unalerted.Count == 0) return;

        foreach (var (target, by) in v.Unalerted)
            if (combat is not null && world.Characters.TryResolveNext(by, out int shooter)) combat.ModShotOver(world, shooter, target);

        v.Unalerted.Clear();
    }

    /// <summary>
    /// <paramref name="v"/> leaves the world (removed): its stations' shooters leave their targets' engaged lists.
    /// </summary>
    public static void Forget(World world, Vehicle v)
    {
        var combat = world.SystemOf<Combat.CombatSystem>();
        ReleaseDropped(world, combat, v);
        foreach (var state in v.Stations) Release(world, combat, state);
    }

    /// <summary>
    /// A station nobody works: no target, its shooter off its last target's engaged list, its carriage eased back to its rest.
    /// </summary>
    static void Idle(World world, Combat.CombatSystem? combat, Vehicle v, int index)
    {
        var state = v.Stations[index];
        Release(world, combat, state);
        (state.Worked, state.Operator, state.Target, state.Aim, state.Bears) = (false, CharacterId.None, CharacterId.None, null, false);
        foreach (var weapon in state.Weapons) (weapon.Bears, weapon.Unready) = (false, false);
        var station = v.Definition.Stations[index];
        for (int k = 0; k < station.Weapons.Count && k < state.Weapons.Length; k++)
            station.Weapons[k].Weapon.Behaviour.Unworked(state.Weapons[k].Memory, world.TickSeconds);
        if (station.Carriage is { } carriage && Sized(state, 2))
            WeaponAiming.Rest(carriage, ref state.Angles[0], ref state.Angles[1], carriage.TurnRate * RestRate * world.TickSeconds);
    }

    static void Release(World world, Combat.CombatSystem? combat, StationState state)
    {
        if (!state.Alerted.IsNone && combat is not null && world.Characters.TryResolveNext(state.AlertedBy, out int shooter))
            combat.ModShotOver(world, shooter, state.Alerted);

        (state.Alerted, state.AlertedBy) = (CharacterId.None, CharacterId.None);
    }

    /// <summary>
    /// A worked station before it takes its target: its operator a gunner, its tick (<see cref="StationTick"/>) set and what its weapons say
    /// of themselves.
    /// </summary>
    void Ready(World world, Combat.CombatSystem combat, Vehicle v, int index, int seat, int slot, CharacterCold cold)
    {
        var station = v.Definition.Stations[index];
        var state = v.Stations[index];
        (state.Worked, state.Operator) = (true, world.Characters.IdOf(slot));
        cold.ModGun = GunKey + v.Id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        cold.UseSkill(StatsEnumerated.Turrets, world.Tick);

        var gun = station.Building is { } building ? combat.TurretGuns?.Get(building) : null;
        Sized(state, gun?.Parts.Count ?? (station.Carriage is null ? 0 : 2));
        var tick = _ticks[index].Set(this, world, combat, v, index, seat, slot, cold, gun);
        tick.Rolls = rolls;
        Facts(tick, station, state);
    }

    /// <summary>
    /// Station <paramref name="index"/>'s target this tick, with every station that shares it: one with a targeting of its own chooses alone,
    /// and the stations of one operator on the game's choice (<see cref="WeaponTargeting.Game"/>) share one target, chosen for them all
    /// (<see cref="StationTick.Mates"/>): an operator aims at one thing at a time. A station with no weapon that fires at will takes no target
    /// but the one it is ordered onto.
    /// </summary>
    void Pick(Vehicle v, int index)
    {
        var tick = _ticks[index];
        var station = v.Definition.Stations[index];
        if (!OnGameChoice(station.Definition))
        {
            _picked[index] = tick.AtWill ? station.Definition.Targeting!.Choose(tick) : tick.Ordered;
            return;
        }

        _mates.Clear();
        for (int j = index; j < v.Stations.Length; j++)
            if (_picked[j] == Pending && _ticks[j].Slot == tick.Slot && OnGameChoice(v.Definition.Stations[j].Definition)) _mates.Add(_ticks[j]);

        tick.Mates = _mates;
        int target = WeaponTargeting.Game.Choose(tick);
        tick.Mates = null;
        for (int j = index; j < v.Stations.Length; j++)
            if (_mates.Contains(_ticks[j])) _picked[j] = _ticks[j].AtWill || target == _ticks[j].Ordered ? target : -1;
    }

    static bool OnGameChoice(WeaponStationDefinition station) => station.Targeting is null || ReferenceEquals(station.Targeting, WeaponTargeting.Game);

    /// <summary>
    /// A worked station takes its picked target, turns toward it and lets its armed weapons work, each with the target only if it may shoot at
    /// it (<see cref="StationTick.Allowed"/>); a disarmed one rests.
    /// </summary>
    void Fire(Vehicle v, int index)
    {
        var tick = _ticks[index];
        var station = v.Definition.Stations[index];
        var state = v.Stations[index];
        int target = Take(tick, state, _picked[index]);
        if (Aim(tick, station, state, target)) Pay(tick.World, tick.CombatSystem, tick.Slot);
        for (int k = 0; k < station.Weapons.Count; k++)
        {
            var behaviour = station.Weapons[k].Weapon.Behaviour;
            if (state.Weapons[k].Armed) behaviour.Work(_weapon.Set(tick, k, tick.Allowed(k, target) ? target : -1));
            else behaviour.Unworked(state.Weapons[k].Memory, tick.World.TickSeconds);
        }
    }

    /// <summary>
    /// The station's target this tick (-1: none): <paramref name="target"/>, if it is a live character other than the operator. A new target
    /// is given its lasting id, and the shooter leaves the engaged list of the one it aimed at before.
    /// </summary>
    static int Take(StationTick tick, StationState state, int target)
    {
        var world = tick.World;
        var table = world.Characters;
        if (target >= 0 && ((uint)target >= (uint)table.HighWater || !table.Previous[target].Alive || target == tick.Slot)) target = -1;

        var targetId = target >= 0 ? table.IdOf(target) : CharacterId.None;
        if (state.Alerted != targetId || state.AlertedBy != state.Operator) Release(world, tick.CombatSystem, state);
        if (targetId != state.Target) Lasting(world, targetId);
        state.Target = targetId;
        return target;
    }

    /// <summary>
    /// The engine's ask of a target choice under way for a station's operator (<see cref="StationTick.GameChoice"/>, serial): whether one of
    /// its mates can bear on the candidate (<see cref="StationTick.CanBear"/>); null for any other ask.
    /// </summary>
    internal bool? Bearable(World world, in Combat.EngageAsk ask)
    {
        if (Bearing is not { } tick || ask.Kind != Combat.EngageKind.Choice || ask.Attacker != tick.Operator) return null;

        return world.Characters.TryResolveNext(ask.Target, out int slot) && tick.MatesBear(slot);
    }

    /// <summary>
    /// Gives <paramref name="state"/> its <paramref name="count"/> angles, at rest, when it has another number. True.
    /// </summary>
    static bool Sized(StationState state, int count)
    {
        if (state.Angles.Length != count) state.Angles = new float[count];
        return true;
    }

    /// <summary>
    /// What the station's armed weapons say of themselves: each its reach, tolerance, elevation and least range, the station's range the
    /// furthest (its shot speed and elevation that weapon's), ready when one is.
    /// </summary>
    void Facts(StationTick tick, WeaponStation station, StationState state)
    {
        (state.Range, state.Ready) = (0, false);
        (tick.ShotSpeed, tick.TurnRate, tick.Elevation, tick.RangeAtWill) = (0, null, null, 0);
        for (int k = 0; k < station.Weapons.Count; k++)
        {
            var weapon = state.Weapons[k];
            weapon.Unready = false;
            if (!weapon.Armed) continue;

            var facts = station.Weapons[k].Weapon.Behaviour.Facts(_weapon.Set(tick, k, -1));
            (weapon.Range, weapon.Tolerance, weapon.Elevation, weapon.MinRange) = (facts.Range, facts.Tolerance, facts.Elevation, facts.MinRange);
            weapon.Unready = !facts.Ready && Fed(tick.World, tick.Vehicle, tick.Index, k);
            state.Ready |= facts.Ready;
            if (weapon.AtWill) tick.RangeAtWill = MathF.Max(tick.RangeAtWill, facts.Range);
            if (facts.Range <= state.Range) continue;

            (state.Range, tick.ShotSpeed, tick.TurnRate, tick.Elevation) = (facts.Range, facts.ShotSpeed, facts.TurnRate, facts.Elevation);
        }

        tick.Range = state.Range;
    }

    /// <summary>
    /// Turns the station toward <paramref name="target"/> (-1: back to its rest) and finds which weapons bear: the station within a weapon's
    /// tolerance of the led aim point (a lofted weapon's: its elevation on the point's bearing, <see cref="StationTick.Pointed"/>) and the target
    /// within that weapon's reach, by the game's range rule from the operator's place, and beyond its least range; one that may not shoot at it
    /// (<see cref="StationTick.Allowed"/>) does not. Whether the target is within the station's range (the operator's XP, as a turret's gunner
    /// earns it).
    /// </summary>
    static bool Aim(StationTick tick, WeaponStation station, StationState state, int target)
    {
        (state.Aim, state.Bears) = (null, false);
        foreach (var weapon in state.Weapons) weapon.Bears = false;
        var carriage = station.Carriage;
        if (target < 0)
        {
            float rest = (tick.TurnRate ?? carriage?.TurnRate ?? 0) * RestRate * tick.World.TickSeconds;
            if (carriage is not null) WeaponAiming.Rest(carriage, ref state.Angles[0], ref state.Angles[1], rest);
            return false;
        }

        var (muzzle, _) = tick.Barrel(0);
        if (Combat.CombatSystem.GunAim(tick.World, target, muzzle, tick.ShotSpeed) is not { } aim) return false;

        state.Aim = aim;
        float off = Turn(tick, carriage, state, tick.Pointed(aim, tick.Elevation));
        for (int k = 0; k < state.Weapons.Length; k++)
        {
            if (!tick.Allowed(k, target)) continue;

            var weapon = state.Weapons[k];
            float own = weapon.Elevation == tick.Elevation ? off : tick.Off(k, tick.Pointed(aim, weapon.Elevation));
            weapon.Bears = own <= weapon.Tolerance && tick.Reaches(target, weapon.Range) && tick.Beyond(target, weapon.MinRange);
            state.Bears |= weapon.Bears;
        }

        return tick.Reaches(target, state.Range);
    }

    /// <summary>
    /// Turns the station's carriage toward <paramref name="aim"/> by a tick's turn; how far it points off it then (degrees).
    /// </summary>
    static float Turn(StationTick tick, CarriageDefinition? carriage, StationState state, Vector3 aim)
    {
        float dt = tick.World.TickSeconds;
        if (tick.Gun is { } gun)
        {
            float rate = tick.TurnRate ?? 0;
            return rate > 0 && gun.Parts.Count > 0 ? TurretRig.Turn(gun.Parts, state.Angles, tick.Position, tick.Yaw, gun.Scale, aim, rate * dt) : 0;
        }

        if (carriage is not null)
        {
            Matrix4x4.Invert(tick.Frame, out var back);
            return WeaponAiming.Turn(carriage, Vector3.Transform(aim, back), ref state.Angles[0], ref state.Angles[1], (tick.TurnRate ?? carriage.TurnRate) * dt);
        }

        return tick.Off(0, aim);
    }

    void Pay(World world, Combat.CombatSystem combat, int slot)
    {
        if (_paidTick != world.Tick)
        {
            _paid.Clear();
            _paidTick = world.Tick;
        }

        if (_paid.Contains(slot)) return;

        _paid.Add(slot);
        combat.GunXp(world, slot, world.TickSeconds, reloading: false);
    }

    /// <summary>
    /// A rider who left <paramref name="v"/> works none of its stations any more.
    /// </summary>
    public static void Left(CharacterCold cold)
    {
        if (cold.ModGun is { } key && key.StartsWith(GunKey, StringComparison.Ordinal)) cold.ModGun = null;
    }

    /// <summary>
    /// A tick's start for <paramref name="v"/>: its riders are gunners only while they work a station this tick.
    /// </summary>
    public static void Clear(World world, Vehicle v)
    {
        foreach (var rider in v.Riders)
            if (!rider.IsNone && world.Characters.TryResolveNext(rider, out int slot) && world.Characters.Cold(slot) is { } cold) Left(cold);
    }

    #endregion
}

/// <summary>
/// A worked station in one tick, as its targeting and its weapons see it: the world, who works it and where it stands. Reused: keep
/// nothing of it past the call.
/// </summary>
public class StationTick
{
    internal Vehicle Vehicle = null!;
    internal Combat.CombatSystem CombatSystem = null!;
    internal StationState State = null!;
    internal TurretGun? Gun;
    internal float ShotSpeed;
    internal float? TurnRate;
    /// <summary>
    /// The elevation the station's furthest-reaching weapon holds (<see cref="WeaponFacts.Elevation"/>; null: it aims along the line).
    /// </summary>
    internal float? Elevation;
    /// <summary>
    /// How far its weapons that fire at will reach (the furthest of them; 0: none does): the range its operator looks for targets in.
    /// </summary>
    internal float RangeAtWill;
    internal RngPurpose Rolls;
    VehicleWeapons? _owner;
    /// <summary>
    /// The weapon tick <see cref="CanBear"/> asks a weapon's <see cref="IVehicleWeapon.Takes"/> through: never the one a weapon works with.
    /// </summary>
    readonly WeaponTick _ask = new();

    /// <summary>
    /// The weapons' step this tick belongs to (its shells).
    /// </summary>
    internal VehicleWeapons? Owner => _owner;
    /// <summary>
    /// The stations of the same operator that share this one's target while it is chosen (<see cref="WeaponTargeting.Game"/>), this one
    /// first; null: this one alone.
    /// </summary>
    internal IReadOnlyList<StationTick>? Mates;

    public World World { get; private set; } = null!;
    /// <summary>
    /// The vehicle (<see cref="VehicleSystem.View"/> gives its state) and the station on it.
    /// </summary>
    public VehicleId VehicleId => Vehicle.Id;
    public WeaponStation Station { get; private set; } = null!;
    internal int Index { get; private set; }
    /// <summary>
    /// The operator: its slot in the character table and its id.
    /// </summary>
    public int Slot { get; private set; }
    public CharacterId Operator => State.Operator;
    internal CharacterCold Cold { get; private set; } = null!;
    /// <summary>
    /// The inventory of an operator whose seat has it load by hand (<see cref="SeatDefinition.LoadsWeapons"/>); null: nothing is taken from it.
    /// </summary>
    internal Inventory? Loader { get; private set; }
    /// <summary>
    /// Where the station stands in the world and the way it faces at rest (radians).
    /// </summary>
    public Vector3 Position { get; private set; }
    public float Yaw { get; private set; }
    /// <summary>
    /// The station's frame in the world, tilted as the vehicle is.
    /// </summary>
    public Matrix4x4 Frame { get; private set; }
    /// <summary>
    /// How far its armed weapons reach (the furthest of them).
    /// </summary>
    public float Range { get; internal set; }
    /// <summary>
    /// Whether a weapon of it fires at will (<see cref="WeaponSwitch.AtWill"/>; its operator takes targets of its own only then), and the target
    /// the player ordered it onto (-1: none).
    /// </summary>
    public bool AtWill => State.AtWill;
    public int Ordered => World.Characters.TryResolveNext(State.Ordered, out int slot) && World.Characters.Previous[slot].Alive ? slot : -1;
    /// <summary>
    /// The target it had last tick (none: none).
    /// </summary>
    public CharacterId Current => State.Target;

    internal StationTick Set(VehicleWeapons owner, World world, Combat.CombatSystem combat, Vehicle v, int index, int seat, int slot, CharacterCold cold, TurretGun? gun)
    {
        (_owner, World, CombatSystem, Vehicle, Index, Station, State, Slot, Cold, Gun) = (owner, world, combat, v, index, v.Definition.Stations[index], v.Stations[index], slot, cold, gun);
        Mates = null;
        Loader = v.Definition.Seats[seat].LoadsWeapons ? cold.Inventory : null;
        var body = Matrix4x4.CreateFromQuaternion(v.Rotation) * Matrix4x4.CreateTranslation(v.Position);
        Frame = WeaponAiming.Station(Station.Definition) * body;
        Position = Frame.Translation;
        Yaw = v.Yaw + Station.Definition.Yaw;
        return this;
    }

    /// <summary>
    /// Whether the character in slot <paramref name="target"/> is within <paramref name="range"/> of the operator by the game's range rule
    /// (its height over the target counted); within the station's range when none is given.
    /// </summary>
    public bool Reaches(int target, float? range = null)
    {
        var table = World.Characters;
        if ((uint)target >= (uint)table.HighWater) return false;

        var prev = table.Previous;
        float height = Combat.RangedFormulas.HeightFactor(prev[Slot].Position.Y, prev[target].Position.Y);
        return Combat.RangedFormulas.InRange(Vector3.DistanceSquared(prev[Slot].Position, prev[target].Position), range ?? Range, height);
    }

    /// <summary>
    /// Whether the player's switches let weapon <paramref name="index"/> shoot at the character in slot <paramref name="target"/>: armed, and
    /// firing at will or ordered onto that one.
    /// </summary>
    internal bool Allowed(int index, int target) => State.Weapons[index] is { Armed: true } weapon && (weapon.AtWill || target >= 0 && target == Ordered);

    /// <summary>
    /// Whether the station could bear on the character in slot <paramref name="target"/> now: one of its weapons may shoot at it by the
    /// player's switches (<see cref="WeaponSwitch"/>) and reaches it (<see cref="Reaches"/>, that weapon's range) and its carriage, settled on
    /// where that weapon would aim, points within that weapon's tolerance of it inside its limits (one of the game's turrets turns all round; a
    /// weapon that does not turn must already point at it). The question a target choice asks of a candidate; it does not turn the station.
    /// </summary>
    public bool CanBear(int target)
    {
        for (int k = 0; k < State.Weapons.Length; k++)
            if (CanBear(target, k)) return true;

        return false;
    }

    /// <summary>
    /// Whether weapon <paramref name="index"/> of the station could bear on the character in slot <paramref name="target"/> now (as
    /// <see cref="CanBear(int)"/> for one weapon): its switches allow it, it reaches it and not too near, its carriage settled on its aim points
    /// within its tolerance, and the weapon would take it (<see cref="IVehicleWeapon.Takes"/>).
    /// </summary>
    public bool CanBear(int target, int index)
    {
        var table = World.Characters;
        if ((uint)target >= (uint)table.HighWater || target == Slot || !table.Previous[target].Alive || (uint)index >= (uint)State.Weapons.Length || !Allowed(index, target))
            return false;

        var weapon = State.Weapons[index];
        if (!(weapon.Range > 0) || !Reaches(target, weapon.Range) || !Beyond(target, weapon.MinRange)) return false;

        var (muzzle, _) = Barrel(0);
        if (Combat.CombatSystem.GunAim(World, target, muzzle, ShotSpeed) is not { } aim || !Points(Pointed(aim, weapon.Elevation), weapon.Tolerance)) return false;

        return Station.Weapons[index].Weapon.Behaviour.Takes(_ask.Set(this, index, target), target);
    }

    /// <summary>
    /// Whether the character in slot <paramref name="target"/> stands at least <paramref name="least"/> units from the station, measured level.
    /// </summary>
    public bool Beyond(int target, float least)
    {
        if (!(least > 0)) return true;

        var at = World.Characters.Previous[target].Position;
        return new Vector2(at.X - Position.X, at.Z - Position.Z).LengthSquared() >= least * least;
    }

    /// <summary>
    /// The world point the station points at to aim at <paramref name="aim"/> (a world point): the point itself, or lofted at
    /// <paramref name="elevation"/> on its bearing (<see cref="WeaponAiming.Lofted"/>).
    /// </summary>
    internal Vector3 Pointed(Vector3 aim, float? elevation)
    {
        if (elevation is not { } up) return aim;

        Matrix4x4.Invert(Frame, out var back);
        return Vector3.Transform(WeaponAiming.Lofted(Station.Carriage, Vector3.Transform(aim, back), up), Frame);
    }

    /// <summary>
    /// How far weapon <paramref name="index"/> points off <paramref name="point"/> now (degrees), from its muzzle.
    /// </summary>
    internal float Off(int index, Vector3 point)
    {
        var (from, forward) = Barrel(index);
        return MathF.Acos(Math.Clamp(Vector3.Dot(forward, Vector3.Normalize(point - from)), -1, 1)) * (180 / MathF.PI);
    }

    /// <summary>
    /// Where <paramref name="shell"/> launched from <paramref name="from"/> at <paramref name="point"/> bursts: the point, or the first
    /// building in its way (a roof over it), as the shells themselves have it.
    /// </summary>
    public Vector3 Landing(ShellDefinition shell, Vector3 from, Vector3 point) =>
        World.SystemOf<VehicleSystem>()?.ShellCover?.Landing(World, shell, from, point) ?? point;

    /// <summary>
    /// Who stands round <paramref name="point"/>: the live hostiles not down within <paramref name="reach"/> (whom the operator takes for
    /// enemies, as the game's turret choice does: <c>CharacterFacts.RegardsEnemy</c>) that no building shelters from a burst there (as a shell's
    /// burst has it: <see cref="VehicleBlasts.Burst"/>), and the operator's own side within <paramref name="friendReach"/>, sheltered or not: its
    /// faction and the factions allied to it, whoever rides or stands on this vehicle, and the vehicle itself (its footprint). The question a
    /// weapon that hurts all round a point asks before it shoots there.
    /// </summary>
    public (int Hostiles, int Friends) Crowd(Vector3 point, float reach, float friendReach) => Crowd(point, point, reach, friendReach, int.MaxValue);

    /// <summary>
    /// <see cref="Crowd(Vector3, float, float)"/> with the shelter looked at from <paramref name="burst"/> (where a burst aimed at the point goes
    /// off: on a roof over it), the hostiles counted up to <paramref name="enough"/> and the look over at the first friend when that is given:
    /// what a yes-or-no question needs, with no more shelter tests than that.
    /// </summary>
    public (int Hostiles, int Friends) Crowd(Vector3 point, Vector3 burst, float reach, float friendReach, int enough)
    {
        var table = World.Characters;
        var cover = World.SystemOf<VehicleSystem>()?.ShellCover;
        bool quick = enough < int.MaxValue;
        int hostiles = 0, friends = CombatPicture.Gap(Vehicle, point) <= friendReach ? 1 : 0;
        float most = MathF.Max(reach, friendReach);
        for (int s = 0; s < table.HighWater && !(quick && friends > 0); s++)
        {
            var prev = table.Previous;
            if (!prev[s].Alive || s == Slot || table.Cold(s) is not { } cold) continue;

            float d2 = Vector3.DistanceSquared(prev[s].Position, point);
            if (d2 > most * most) continue;

            if (d2 <= friendReach * friendReach && OwnSide(cold, Relations)) friends++;
            else if (hostiles < enough && d2 <= reach * reach && Hostile(s, cold) && !Sheltered(cover, burst, prev[s].Position)) hostiles++;
        }

        return (hostiles, friends);
    }

    /// <summary>
    /// The game's relations between factions (none without its data).
    /// </summary>
    Meitou.Data.Gameplay.FactionRelations? Relations => World.SystemOf<VehicleSystem>()?.Data?.Relations;

    /// <summary>
    /// Whether the operator takes the live character in slot <paramref name="s"/>, not down, for an enemy (<see cref="Crowd(Vector3, float, float)"/>).
    /// </summary>
    bool Hostile(int s, CharacterCold cold) =>
        !Meitou.Simulation.Bodies.CharacterFacts.TargetDown(cold)
        && Meitou.Simulation.Bodies.CharacterFacts.RegardsEnemy(World, CombatSystem.Memory, Relations, Slot, Cold, s, cold);

    /// <summary>
    /// Whether a building of <paramref name="cover"/> shelters a character standing at <paramref name="feet"/> from a burst at
    /// <paramref name="point"/>.
    /// </summary>
    bool Sheltered(BuildingCover? cover, Vector3 point, Vector3 feet) =>
        cover?.Shelters(World, point, feet + new Vector3(0, BuildingCover.Chest, 0)) == true;

    /// <summary>
    /// Whether <paramref name="cold"/> is of the operator's own side (<see cref="Crowd"/>).
    /// </summary>
    bool OwnSide(CharacterCold cold, Meitou.Data.Gameplay.FactionRelations? relations) =>
        cold.Faction == Cold.Faction || relations?.IsAlly(Cold.Faction, cold.Faction) == true
        || (cold.Riding?.Vehicle ?? cold.Deck?.Vehicle) == Vehicle.Id;

    /// <summary>
    /// Whether the station, settled on <paramref name="aim"/> (a point of the world), points within <paramref name="tolerance"/> degrees of it.
    /// </summary>
    bool Points(Vector3 aim, float tolerance)
    {
        if (Gun is not null) return true;
        if (Station.Carriage is { } carriage)
        {
            Matrix4x4.Invert(Frame, out var back);
            return WeaponAiming.Bears(carriage, Vector3.Transform(aim, back), tolerance);
        }

        return Off(0, aim) <= tolerance;
    }

    /// <summary>
    /// Whether this station or one of its mates (<see cref="Mates"/>) could bear on <paramref name="target"/>.
    /// </summary>
    internal bool MatesBear(int target)
    {
        if (Mates is null) return CanBear(target);

        foreach (var mate in Mates)
            if (mate.CanBear(target)) return true;

        return false;
    }

    /// <summary>
    /// Whether this station or one of its mates fires at will.
    /// </summary>
    internal bool MatesAtWill => Mates is null ? AtWill : Mates.Any(m => m.AtWill);

    /// <summary>
    /// The game's turret's choice in the operator's name (the engine's <c>GunTarget</c>) from the mate that reaches furthest at will: its place,
    /// the way it faces and its range, keeping the current target while the game would. With <paramref name="bearable"/> only a candidate one of
    /// the mates can bear on is taken (the framework's engagement filter refuses the rest, <see cref="VehicleWeapons.Bearable"/>), so an
    /// unreachable target is dropped for one that can be shot. -1: none.
    /// </summary>
    internal int GameChoice(bool bearable)
    {
        var lead = this;
        if (Mates is not null)
            foreach (var mate in Mates)
                if (mate.RangeAtWill > lead.RangeAtWill) lead = mate;
        if (!(lead.RangeAtWill > 0)) return -1;

        if (bearable && _owner is null) return -1;
        if (bearable) _owner!.Bearing = this;
        try
        {
            return CombatSystem.GunTarget(World, Slot, lead.Position, lead.Yaw, lead.RangeAtWill, Current);
        }
        finally
        {
            if (_owner is not null) _owner.Bearing = null;
        }
    }

    /// <summary>
    /// The frame weapon <paramref name="index"/> lies in now, in the world: on the station's carriage, on its own, or fixed.
    /// </summary>
    internal Matrix4x4 WeaponFrame(int index) => WeaponAiming.Weapon(Station, index, State.Angles, Frame);

    /// <summary>
    /// Where weapon <paramref name="index"/>'s shots leave and the way they go (unit length), in the world.
    /// </summary>
    internal (Vector3 Muzzle, Vector3 Forward) Barrel(int index)
    {
        if (Gun is { } gun) return TurretRig.Barrel(gun, State.Angles, Position, Yaw);

        var frame = WeaponFrame(index);
        return (Vector3.Transform(Station.Weapons[index].Weapon.Muzzle, frame), Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitZ, frame)));
    }
}

/// <summary>
/// One weapon of a worked station in one tick (<see cref="IVehicleWeapon"/>): where it points, what its station aims at, its own numbers
/// and what it may do. Reused: keep nothing of it past the call.
/// </summary>
public sealed class WeaponTick
{
    /// <summary>
    /// The salt of a weapon's rolls among the operator's.
    /// </summary>
    const ulong Salt = 0x5745_4150_4F4EUL;

    StationTick _station = null!;
    int _index;

    public StationTick Station => _station;
    public World World => _station.World;
    /// <summary>
    /// What it is, and its place on the station.
    /// </summary>
    public MountedWeapon Weapon => _station.Station.Weapons[_index];
    /// <summary>
    /// Its number among its station's weapons (from 0), and how many those are.
    /// </summary>
    public int Index => _index;
    public int Count => _station.Station.Weapons.Count;
    /// <summary>
    /// The game's turret it is (<see cref="WeaponDefinition.Building"/>), as the game's data has it; null for any other weapon.
    /// </summary>
    public TurretGun? Turret => _station.Gun;
    /// <summary>
    /// The seconds this tick lasts.
    /// </summary>
    public float Seconds => World.TickSeconds;
    /// <summary>
    /// The operator's slot in the character table.
    /// </summary>
    public int Operator => _station.Slot;
    /// <summary>
    /// The slot of the character its station aims at (-1: none, or one this weapon may not shoot at: it does not fire at will and is not ordered
    /// onto it), the point it aims for, and whether this weapon bears on it: its station within the weapon's tolerance of the aim and the target
    /// within the weapon's own range (<see cref="WeaponFacts"/>). Not yet known in <see cref="IVehicleWeapon.Facts"/>.
    /// </summary>
    public int Target { get; private set; }
    public Vector3? Aim => Target >= 0 ? _station.State.Aim : null;
    public bool Bears => Target >= 0 && _station.State.Weapons[_index].Bears;
    /// <summary>
    /// Whether it could bear on its station's target once its carriage is round (<see cref="StationTick.CanBear(int, int)"/>): in its arc and
    /// reach, whatever the carriage points at now. A gun that spins up gets ready on it while the carriage turns.
    /// </summary>
    public bool CanBear => Target >= 0 && _station.CanBear(Target, _index);
    /// <summary>
    /// Where its shots leave and the way they go (unit length), in the world.
    /// </summary>
    public Vector3 Muzzle => _station.Barrel(_index).Muzzle;
    /// <summary>
    /// A point of the weapon's own space (its origin its place, +z along the barrel) in the world, as it stands now.
    /// </summary>
    public Vector3 ToWorld(Vector3 local) => Vector3.Transform(local, _station.WeaponFrame(_index));
    public Vector3 Forward => _station.Barrel(_index).Forward;
    /// <summary>
    /// Its own numbers (<see cref="WeaponDefinition.Memory"/> of them, all 0 when it is installed): saved and hashed.
    /// </summary>
    public Span<float> Memory => _station.State.Weapons[_index].Memory;
    /// <summary>
    /// The shots it has fired (<see cref="Fired"/>).
    /// </summary>
    public int Shots => _station.State.Weapons[_index].Shots;

    internal WeaponTick Set(StationTick station, int index, int target)
    {
        (_station, _index, Target) = (station, index, target);
        return this;
    }

    /// <summary>
    /// The operator's level in <paramref name="stat"/> as it is now (its injuries and gear counted).
    /// </summary>
    public float Skill(StatsEnumerated stat) => Bodies.StatGetter.Get(_station.Cold, stat, unmodified: false);

    /// <summary>
    /// A number from 0 to 1 of this weapon's own, the same for the same shot count and <paramref name="which"/> in every run.
    /// </summary>
    public float Roll(int which) =>
        Rng.Float(Rng.Hash(World.Seed, Rng.Key(_station.Operator) ^ Salt ^ ((ulong)(uint)_index << 48), _station.Rolls,
            ((ulong)(uint)Shots << 3) + (ulong)(uint)which));

    /// <summary>
    /// Whether a shot from the muzzle at the station's aim may go, by the game's fire decision (no friend first on the line, no building
    /// before the target).
    /// </summary>
    public bool LineClear()
    {
        if (Target < 0 || Aim is not { } aim) return false;

        return _station.CombatSystem.GunLineClear(World, Operator, Target, Muzzle, aim, _station.Range);
    }

    /// <summary>
    /// Fires a bolt of the game's from the muzzle the way the weapon points, turned off it by <paramref name="degrees"/> in a direction of
    /// its own roll: the operator's shot, as a turret's harpoon is (its Turrets level, its crimes, the target's alert), flown and landed by
    /// the game. <paramref name="mesh"/> is shown in flight (empty: nothing); <paramref name="gameSound"/> is one of the game's turret
    /// shot sounds to play (null: the weapon's own, <see cref="WeaponDefinition.Sound"/>). Counts as a shot (<see cref="Fired"/>). False
    /// when nothing was fired (no target).
    /// </summary>
    public bool Shoot(float speed, float range, float damage, string mesh, float degrees, int? gameSound = null) =>
        Shoot(speed, range, damage, mesh, degrees, gameSound, null);

    /// <summary>
    /// <see cref="Shoot(float, float, float, string, float, int?)"/> with the length of the shot's tracer in units
    /// (<paramref name="tracerLength"/>, <see cref="GunDefinition.TracerLength"/>; null: the engine's).
    /// </summary>
    public bool Shoot(float speed, float range, float damage, string mesh, float degrees, int? gameSound, float? tracerLength)
    {
        if (Target < 0) return false;

        var direction = Combat.RangedFormulas.Deviate(Forward, degrees, Roll(7));
        var state = _station.State;
        var bolt = new Combat.ModBolt(Operator, Target, Muzzle, direction, speed, range, damage)
        {
            Mesh = mesh,
            Turret = true,
            ShootSound = gameSound,
            TracerLength = tracerLength,
        };
        if (_station.CombatSystem.ModShot(World, bolt) < 0) return false;

        (state.Alerted, state.AlertedBy) = (World.Characters.IdOf(Target), _station.Operator);
        Fired();
        return true;
    }

    /// <summary>
    /// Launches <paramref name="shell"/> (one of its weapon's <see cref="WeaponDefinition.Shells"/>) from <paramref name="from"/> (null: the
    /// muzzle) to land at <paramref name="point"/>, in the operator's name: it leaves at the shell's elevation on the point's bearing at the
    /// speed that brings it there (<see cref="ShellDefinition.Elevation"/>), flies under the shell's gravity and bursts where it meets the
    /// ground (<see cref="VehicleShells"/>). Counts as a shot (<see cref="Fired"/>); takes no ammunition. False when nothing was launched (a
    /// shell its weapon does not name, a point it cannot reach at that elevation).
    /// </summary>
    public bool Launch(ShellDefinition shell, Vector3 point, Vector3? from = null) => Launch(shell, point, from, default);

    /// <summary>
    /// <see cref="Launch(ShellDefinition, Vector3, Vector3?)"/>, the shell leaving off its solution by <paramref name="error"/> (its own
    /// dispersion, <see cref="LaunchError"/>).
    /// </summary>
    public bool Launch(ShellDefinition shell, Vector3 point, Vector3? from, LaunchError error)
    {
        ArgumentNullException.ThrowIfNull(shell);
        if (!Weapon.Weapon.Shells.Contains(shell) || _station.Owner is not { } owner) return false;
        if (!owner.Shells.Launch(World, shell, from ?? Muzzle, point, _station.Operator, error)) return false;

        Fired();
        return true;
    }

    /// <summary>
    /// A shot was fired: its sound and its flash are shown (<see cref="WeaponDefinition.Sound"/>, <see cref="WeaponDefinition.Flash"/>), and
    /// the rolls move on.
    /// </summary>
    public void Fired()
    {
        var state = _station.State.Weapons[_index];
        state.Shots++;
        state.FiredTick = World.Tick;
    }

    /// <summary>
    /// The operator's XP for <see cref="Seconds"/> of reloading, as a turret's gunner earns it.
    /// </summary>
    public void ReloadXp() => _station.CombatSystem.GunXp(World, Operator, Seconds, reloading: true);

    /// <summary>
    /// How many shots of its own ammunition (<see cref="WeaponDefinition.Ammo"/>) there are for it, as the game counts a crossbow's bolts (an
    /// item's charges, a plain item one): in the vehicle's ammo store and, where its operator's seat has it load by hand
    /// (<see cref="SeatDefinition.LoadsWeapons"/>), on its operator. With <see cref="VehicleCheat.FreeAmmo"/> always plenty.
    /// </summary>
    public int Ammo() => Ammo(Weapon.Weapon.Ammo);

    /// <summary>
    /// How many shots of the item <paramref name="item"/> (its record's id) there are for it, as <see cref="Ammo()"/>.
    /// </summary>
    public int Ammo(string item) => Ammo([item]);

    /// <summary>
    /// The shots a weapon is told there are when it needs none: more than any salvo asks for.
    /// </summary>
    const int FreeShots = 10_000;

    bool Free => _station.Vehicle.Cheats.Contains(VehicleCheat.FreeAmmo);

    int Ammo(IReadOnlyList<string> kinds) => Free && kinds.Count > 0
        ? FreeShots
        : VehicleAmmo.Carried(_station.Loader, kinds) + VehicleAmmo.Count(_station.Vehicle.AmmoStore, kinds);

    /// <summary>
    /// Takes one shot of its own ammunition as the game takes a bolt (a charge, the item gone with its last): where its operator loads by hand,
    /// first from what that one carries, the first kind in its list it has; then from the vehicle's ammo store, a started item first, else a
    /// fresh one of the first kind it holds (<see cref="VehicleAmmo.Next"/>). False when there is none.
    /// With <see cref="VehicleCheat.FreeAmmo"/> nothing is taken, and it is true.
    /// </summary>
    public bool TakeAmmo() => TakeAmmo(Weapon.Weapon.Ammo);

    /// <summary>
    /// Takes one shot of <paramref name="item"/>, as <see cref="TakeAmmo()"/>.
    /// </summary>
    public bool TakeAmmo(string item) => TakeAmmo([item]);

    bool TakeAmmo(IReadOnlyList<string> kinds) => Free && kinds.Count > 0
        || VehicleAmmo.Use(_station.Loader, kinds) || VehicleAmmo.Take(_station.Vehicle.AmmoStore, kinds);
}

/// <summary>
/// Who has a station's place (<see cref="VehicleWeapons.Sitter"/>): its id (none: nobody), the character (null outside a world), whether it
/// acts there (<see cref="VehicleRiders.Acts"/>) and whether its seat has it load by hand (<see cref="SeatDefinition.LoadsWeapons"/>).
/// </summary>
internal readonly record struct StationSitter(CharacterId Id, CharacterCold? Cold, bool Acts, bool Loads)
{
    public static readonly StationSitter Nobody = new(CharacterId.None, null, false, false);
}

/// <summary>
/// The framework's choice of target for a station.
/// </summary>
public static class WeaponTargeting
{
    /// <summary>
    /// The game's turret's choice in the operator's name, one target for every station of one operator that takes it (an operator aims at one
    /// thing at a time, decided by the user; a station with a targeting of its own chooses alone): the target the player ordered while one of those
    /// stations can bear on it (<see cref="StationTick.CanBear"/>), or always while no weapon of theirs fires at will; else, with one that does,
    /// whoever the game's own turret would take from there (the operator's senses and its squad's orders, the game's scores) among the
    /// candidates one of them can bear on, keeping the current target while one can and dropping it at once when none can; else the
    /// ordered one, which they follow toward their stops until it comes into their arcs; else the game's choice among all, followed the same
    /// way without shooting.
    /// </summary>
    public static IWeaponTargeting Game { get; } = new GameChoice();

    sealed class GameChoice : IWeaponTargeting
    {
        public int Choose(StationTick tick)
        {
            int ordered = tick.Ordered;
            bool atWill = tick.MatesAtWill;
            if (ordered >= 0 && (!atWill || tick.MatesBear(ordered))) return ordered;
            if (!atWill) return ordered;

            int bearable = tick.GameChoice(bearable: true);
            if (bearable >= 0) return bearable;

            return ordered >= 0 ? ordered : tick.GameChoice(bearable: false);
        }
    }
}
