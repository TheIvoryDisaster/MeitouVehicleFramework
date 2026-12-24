using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation.Combat;

namespace VehicleFramework.Vehicles;

/// <summary>
/// One of the game's turrets as a vehicle's weapon (<see cref="Of"/>): the game's own turret rules worked by the framework's station.
/// Its gun's data is the BUILDING's (range, aim speed, reload, shots, deviation, the harpoon's mesh and the shot's sound); it reloads by
/// its operator's Turrets and dexterity, holds its aim steady before a shot and fires the game's harpoon. It stands on a vehicle, not on a
/// wall: no mount bonus, and its electricity is the vehicle's. It needs no ammunition unless a mod gives it some with <c>with</c>
/// (<see cref="WeaponDefinition.Ammo"/>; the game's bolts: <see cref="RegularBolts"/>, <see cref="HeavyBolts"/>): then each harpoon it fires
/// uses one of them (<see cref="WeaponTick.TakeAmmo()"/>), and without them it does not fire.
/// </summary>
public sealed class TurretWeapon : IVehicleWeapon
{
    const int Loaded = 0, ReloadLeft = 1, Reloading = 2, Steady = 3, Made = 4, Numbers = 5;

    /// <summary>
    /// The game's own bolts, by ITEM record id: Bolts [Regulars] and Bolts [Heavies].
    /// </summary>
    public const string RegularBolts = "95781-rebirth.mod", HeavyBolts = "95872-Newwworld.mod";

    static readonly TurretWeapon s_shared = new();

    /// <summary>
    /// The weapon that is the game's turret <paramref name="building"/> (a BUILDING record's id), drawing <paramref name="draw"/> units of
    /// electricity while it is worked.
    /// </summary>
    public static WeaponDefinition Of(string building, float draw = 0) => new(s_shared) { Building = building, Draw = draw, Memory = Numbers };

    public WeaponFacts Facts(WeaponTick tick)
    {
        if (tick.Turret is not { } gun) return new WeaponFacts(0, 1) { Ready = false };

        return new WeaponFacts(gun.Gun.Range, gun.Gun.ShotSpeed)
        {
            Ready = Fed(tick),
            TurnRate = TurretFormulas.TurnRate(1, gun.Gun.AimSpeed, gun.Damage),
            Tolerance = TurretFormulas.AimedDegrees,
        };
    }

    /// <summary>
    /// Whether it has ammunition, or needs none.
    /// </summary>
    static bool Fed(WeaponTick tick) => tick.Weapon.Weapon.Ammo.Count == 0 || tick.Ammo() > 0;

    public void Work(WeaponTick tick)
    {
        if (tick.Turret is not { } gun) return;

        var m = tick.Memory;
        if (m[Made] == 0) (m[Loaded], m[Steady], m[Made]) = (Math.Max(gun.Gun.NumShots, 1), RangedFormulas.SteadyAim, 1);
        if (!Reload(tick, gun, m) || !tick.Bears) return;

        m[Steady] -= tick.Seconds;
        if (m[Steady] > 0 || !Fed(tick) || !tick.LineClear()) return;

        // Taken once the shot is fired: one the game refuses costs nothing.
        if (Fire(tick, gun) && tick.Weapon.Weapon.Ammo.Count > 0) tick.TakeAmmo();
        m[Loaded]--;
        m[Steady] = RangedFormulas.SteadyAim;
    }

    public WeaponLook Look(ReadOnlySpan<float> memory) =>
        memory.Length < Numbers || memory[Made] == 0 ? default : new WeaponLook(0, 0) { Loading = memory[Reloading] != 0 || memory[Loaded] <= 0 };

    /// <summary>
    /// The game's reload: an empty gun takes a time between its two reload times by the operator's Turrets and dexterity, which earn XP
    /// meanwhile. True when it is loaded.
    /// </summary>
    static bool Reload(WeaponTick tick, Meitou.Data.Gameplay.Combat.TurretGun gun, Span<float> m)
    {
        if (m[Reloading] == 0)
        {
            if (m[Loaded] > 0) return true;

            float s = RangedFormulas.SkillBlend(tick.Skill(StatsEnumerated.Turrets), tick.Skill(StatsEnumerated.Dexterity));
            (m[ReloadLeft], m[Reloading]) = (RangedFormulas.ReloadTime(s, gun.Gun.ReloadTimeMin, gun.Gun.ReloadTimeMax), 1);
            return false;
        }

        m[ReloadLeft] -= tick.Seconds;
        if (m[ReloadLeft] <= 0) (m[ReloadLeft], m[Reloading], m[Loaded], m[Steady]) = (0, 0, Math.Max(gun.Gun.NumShots, 1), RangedFormulas.SteadyAim);
        tick.ReloadXp();
        return false;
    }

    /// <summary>
    /// The game's harpoon: off the barrel by the gun's deviation for the operator's Turrets and perception, its damage, range and speed
    /// by the gun's and the height it is shot from. False when the game refused it.
    /// </summary>
    static bool Fire(WeaponTick tick, Meitou.Data.Gameplay.Combat.TurretGun gun)
    {
        var muzzle = tick.Muzzle;
        float deviation = RangedFormulas.Deviation(gun.Gun.AccuracyDeviationAtZeroSkill, tick.Skill(StatsEnumerated.Turrets), tick.Skill(StatsEnumerated.Perception));
        float height = RangedFormulas.HeightFactor(muzzle.Y, tick.World.Characters.Previous[tick.Target].Position.Y);
        var (lo, hi) = TurretFormulas.PierceEnds(gun.Damage);
        var (damage, range, speed) = TurretFormulas.Harpoon(lo, hi, gun.Gun.Range, gun.Gun.ShotSpeed, TurretFormulas.PowerFactor(1), height, tick.Roll(2));
        return tick.Shoot(speed, range, damage, gun.Gun.LiveAmmoMesh, tick.Roll(0) * deviation, gun.Gun.ShootSound);
    }
}

/// <summary>
/// A gun that shoots the game's bolts (<see cref="GunWeapon"/>), as data: one shot every <see cref="Interval"/> while its station bears and
/// the line is clear, each a shot of one of <see cref="Ammo"/> where it needs any; several on one station fire in turn, spread over the interval.
/// An interval shorter than a tick fires as many shots a tick as it makes up, each a bolt, a roll and a round of its own. One that spins
/// (<see cref="SpinUp"/>, a rotary gun) fires only at full spin.
/// </summary>
public sealed record GunDefinition
{
    /// <summary>
    /// The most shots one tick fires, whatever the interval: a bound for a mistaken figure, far over any gun's rate (1800 a second at 30 ticks).
    /// </summary>
    internal const int MostShotsATick = 60;

    /// <summary>
    /// How far it reaches (units) and how fast its shot flies (units a second).
    /// </summary>
    public float Range { get; init; } = 1500;
    public float ShotSpeed { get; init; } = 3000;
    /// <summary>
    /// The seconds between two shots.
    /// </summary>
    public float Interval { get; init; } = 1;
    /// <summary>
    /// A shot's pierce damage, between the two by its roll: what the game's bolt carries (worn armour takes its flat pierce defence off it, up
    /// to 90 for the best plate a piece, and it bleeds twice as a cut does).
    /// </summary>
    public float DamageMin { get; init; } = 20;
    public float DamageMax { get; init; } = 30;
    /// <summary>
    /// How far a shot goes off the barrel at most (degrees): the gun's own <see cref="Spread"/>, whoever works it, and on top of it the
    /// operator's unsteadiness (<see cref="Unsteady"/>), <see cref="Deviation"/> at no Turrets skill and none at 100. The shots fill that cone
    /// evenly (uniform in its disc).
    /// </summary>
    public float Spread { get; init; } = 0.5f;
    public float Deviation { get; init; } = 4;
    /// <summary>
    /// How far off its aim its station may be and still shoot (degrees).
    /// </summary>
    public float Tolerance { get; init; } = 2;
    /// <summary>
    /// How fast it lets its carriage turn (radians a second; null: the carriage's own).
    /// </summary>
    public float? TurnRate { get; init; }
    /// <summary>
    /// The mesh a shot shows in flight (empty: none).
    /// </summary>
    public string Mesh { get; init; } = "";
    /// <summary>
    /// How long a shot's tracer is in flight (units; the engine's tracers option), a short streak for a bullet; null: the engine's, 0.2 s of
    /// its flight. Display only.
    /// </summary>
    public float? TracerLength { get; init; }
    /// <summary>
    /// The items it can use, a shot each (their records' ids, in the order it takes them; none: it needs none): its weapon's
    /// <see cref="WeaponDefinition.Ammo"/> (<see cref="WeaponTick.TakeAmmo()"/>).
    /// </summary>
    public IReadOnlyList<string> Ammo { get; init; } = [];
    /// <summary>
    /// The seconds it takes to spin up from rest to full spin and to run down from full spin to rest (0 both: it does not spin, today's gun).
    /// It spins up while its station has a target it can bear on (<see cref="WeaponTick.CanBear"/>: in its arc and reach, so it spins up while
    /// its carriage still turns, and not for a target in its dead zone), it is loaded and the station is worked; it runs down otherwise, also
    /// with nobody at it. It fires only at full spin.
    /// </summary>
    public float SpinUp { get; init; }
    public float SpinDown { get; init; }

    /// <summary>
    /// Whether it spins (<see cref="SpinUp"/>, <see cref="SpinDown"/>).
    /// </summary>
    public bool Spins => SpinUp > 0 || SpinDown > 0;

    /// <summary>
    /// The operator's unsteadiness at <paramref name="turrets"/> (its Turrets level, 0 to 100; degrees): <see cref="Deviation"/> times
    /// (1 - level / 100) squared, so a novice is about as wild as the game's crossbow rule makes it and the last levels still count, and none at 100.
    /// </summary>
    public float Unsteady(float turrets)
    {
        float left = 1 - Math.Clamp(turrets / 100, 0, 1);
        return Deviation * left * left;
    }

    /// <summary>
    /// How far off its barrel a shot goes (degrees) with <paramref name="roll"/> (0 to 1): the cone of <see cref="Spread"/> and the
    /// operator's <see cref="Unsteady"/> at <paramref name="turrets"/>, filled evenly over its disc (the square root of the roll).
    /// </summary>
    public float Off(float turrets, float roll) => (Spread + Unsteady(turrets)) * MathF.Sqrt(Math.Clamp(roll, 0, 1));

    internal string? Problem()
    {
        if (!(Range > 0) || !(ShotSpeed > 0) || !(Interval > 0) || !(DamageMin >= 0) || !(DamageMax >= DamageMin) || !(Spread >= 0) || !(Deviation >= 0))
            return "A gun needs a range, a shot speed and an interval, and no negative damage or spread.";

        if (TracerLength is { } tracer && !(tracer >= 0 && float.IsFinite(tracer))) return "A gun's tracer length is units, 0 or more.";

        return SpinUp >= 0 && SpinDown >= 0 && float.IsFinite(SpinUp + SpinDown) ? null : "A gun's spin-up and spin-down are seconds, 0 or more.";
    }
}

/// <summary>
/// The framework's gun (<see cref="GunDefinition"/>): a weapon a mod makes of numbers. Its ammunition is its weapon's
/// (<see cref="WeaponDefinition.Ammo"/>, the gun's own unless a mod sets it with <c>with</c>). For one that does more (a burst, a charge, a
/// projectile of its own) a mod writes its own <see cref="IVehicleWeapon"/>.
/// </summary>
public sealed class GunWeapon(GunDefinition gun) : IVehicleWeapon
{
    /// <summary>
    /// Its numbers: the seconds to its next shot (below 0 while it fires faster than ticks: owed shots), whether its station's guns have
    /// fallen in step, its spin (0 to 1), and the seconds since it last counted as firing (below 0 while it does, so one just installed, all 0,
    /// does not).
    /// </summary>
    const int Wait = 0, InStep = 1, Spin = 2, Quiet = 3, Numbers = 4;

    /// <summary>
    /// How long past its interval a gun still counts as firing for the display (seconds): a tick's worth of slack.
    /// </summary>
    const float FiringSlack = 0.05f;

    /// <summary>
    /// The weapon of <paramref name="gun"/>: give it its look, its carriage and its sound with <c>with</c>.
    /// </summary>
    public static WeaponDefinition Of(GunDefinition gun)
    {
        if (gun.Problem() is { } problem) throw new ArgumentException(problem, nameof(gun));

        return new WeaponDefinition(new GunWeapon(gun)) { Memory = Numbers, Ammo = gun.Ammo };
    }

    public GunDefinition Gun { get; } = gun;

    public WeaponFacts Facts(WeaponTick tick) => new(Gun.Range, Gun.ShotSpeed)
    {
        Ready = Fed(tick),
        TurnRate = Gun.TurnRate,
        Tolerance = Gun.Tolerance,
    };

    public void Work(WeaponTick tick)
    {
        var m = tick.Memory;
        m[Wait] -= tick.Seconds;
        m[Quiet] += tick.Seconds;
        // The guns of one station open fire one after another, spread over the interval, and keep that step while they bear.
        if (!tick.Bears) m[InStep] = 0;
        else if (m[InStep] == 0) (m[InStep], m[Wait]) = (1, MathF.Max(m[Wait], Gun.Interval * tick.Index / tick.Count));

        SpinFor(tick, m);
        int fired = Volley(tick, m);
        if (fired == 0) m[Wait] = MathF.Max(0, m[Wait]);
    }

    public void Unworked(Span<float> memory, float seconds)
    {
        if (memory.Length < Numbers) return;

        memory[Spin] = Down(memory[Spin], seconds);
        memory[Quiet] += seconds;
        memory[Wait] = MathF.Max(0, memory[Wait] - seconds);
        memory[InStep] = 0;
    }

    public WeaponLook Look(ReadOnlySpan<float> memory) =>
        memory.Length < Numbers ? default : new WeaponLook(Gun.Spins ? memory[Spin] : 0, memory[Quiet] < 0 ? 1 / Gun.Interval : 0);

    /// <summary>
    /// Whether it has ammunition, or needs none.
    /// </summary>
    static bool Fed(WeaponTick tick) => tick.Weapon.Weapon.Ammo.Count == 0 || tick.Ammo() > 0;

    /// <summary>
    /// Spins it up toward full while it has a target it can bear on and ammunition, down otherwise.
    /// </summary>
    void SpinFor(WeaponTick tick, Span<float> m)
    {
        if (!Gun.Spins) return;

        bool wanted = tick.Target >= 0 && Fed(tick) && tick.CanBear;
        m[Spin] = wanted ? (Gun.SpinUp > 0 ? MathF.Min(1, m[Spin] + tick.Seconds / Gun.SpinUp) : 1) : Down(m[Spin], tick.Seconds);
    }

    float Down(float spin, float seconds) => Gun.SpinDown > 0 ? MathF.Max(0, spin - seconds / Gun.SpinDown) : 0;

    /// <summary>
    /// The shots this tick owes, each a bolt, a roll and a round of its own, while it bears, is spun up, the line is clear and it has rounds.
    /// How many it fired.
    /// </summary>
    int Volley(WeaponTick tick, Span<float> m)
    {
        if (m[Wait] > 0 || !tick.Bears || Gun.Spins && m[Spin] < 1 || !tick.LineClear()) return 0;

        int fired = 0;
        while (m[Wait] <= 0 && fired < GunDefinition.MostShotsATick && Shot(tick))
        {
            m[Wait] += Gun.Interval;
            fired++;
        }

        if (fired > 0) m[Quiet] = -(Gun.Interval + FiringSlack);
        return fired;
    }

    /// <summary>
    /// One shot, off the barrel by the gun's cone for the operator's Turrets level (<see cref="GunDefinition.Off"/>), its ammunition taken
    /// once the game took it. False when none went (no rounds, or the game refused it).
    /// </summary>
    bool Shot(WeaponTick tick)
    {
        bool fed = tick.Weapon.Weapon.Ammo.Count > 0;
        if (fed && tick.Ammo() <= 0) return false;

        float damage = float.Lerp(Gun.DamageMin, Gun.DamageMax, tick.Roll(2));
        float off = Gun.Off(tick.Skill(StatsEnumerated.Turrets), tick.Roll(0));
        if (!tick.Shoot(Gun.ShotSpeed, Gun.Range, damage, Gun.Mesh, off, null, Gun.TracerLength)) return false;

        // Taken once the shot is fired: one the game refuses costs nothing.
        if (fed) tick.TakeAmmo();
        return true;
    }
}
