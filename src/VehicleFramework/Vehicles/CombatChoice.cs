namespace VehicleFramework.Vehicles;

/// <summary>
/// Which combat mode a vehicle fights in: one that can attack (a turret worked now, <see cref="Vehicle.Mans"/>) assaults while it keeps more than
/// <see cref="AssaultHealth"/> of its health and is armoured (<see cref="VehicleDefinition.Armoured"/>), else keeps its range; one that cannot
/// attack evades. A mode is kept at least <see cref="DwellSeconds"/> and assault until under <see cref="AssaultHold"/>, so a gunner knocked out
/// for a moment or health at the line does not make it flap. A walker assaults with no armour. An air vehicle's are its own (<see cref="AirChoice"/>).
/// </summary>
internal static class CombatChoice
{
    /// <summary>
    /// The share of its health over which an armoured vehicle that can attack assaults, and the one under which it stops.
    /// </summary>
    public const float AssaultHealth = 0.6f, AssaultHold = 0.57f;
    /// <summary>
    /// The least time in a mode before another is chosen (seconds).
    /// </summary>
    public const float DwellSeconds = 3;

    /// <summary>
    /// Whether the AI fights <paramref name="v"/> at all: a ground vehicle, on wheels, tracks or legs, or an air vehicle.
    /// </summary>
    public static bool Fights(Vehicle v) => v.Definition.Medium == VehicleMedium.Ground || v.Definition.Flight is not null;

    /// <summary>
    /// Whether a rider of <paramref name="v"/> works a turret now.
    /// </summary>
    public static bool CanAttack(Vehicle v)
    {
        for (int s = 0; s < v.Riders.Length; s++)
            if (v.Mans(s)) return true;

        return false;
    }

    public static float Health(Vehicle v) => 1 - v.Damage / MathF.Max(v.Definition.Health, 1);

    /// <summary>
    /// The mode for <paramref name="v"/> now, from <paramref name="current"/> (<see cref="CombatMode.None"/>: it just started), and why
    /// (for the trace). Kept while it has been in it under <see cref="DwellSeconds"/> (<paramref name="inMode"/>).
    /// </summary>
    public static (CombatMode Mode, string Why) Choose(Vehicle v, CombatMode current, float inMode)
    {
        if (current != CombatMode.None && inMode < DwellSeconds) return (current, "");
        if (v.Definition.Flight is not null) return AirChoice.Choose(v, current);

        bool walker = v.Definition.Walker is not null;
        if (!CanAttack(v)) return (walker ? CombatMode.MechEvade : CombatMode.GroundEvade, "no turret worked");

        float health = Health(v);
        // A walker needs no armour to wade in: its legs are its weapon, its balance what it minds.
        if (walker)
            return health > (current == CombatMode.MechAssault ? AssaultHold : AssaultHealth) ? (CombatMode.MechAssault, "healthy") : (CombatMode.MechRange, "health low");

        bool armoured = v.Definition.Armoured;
        float line = current == CombatMode.GroundAssault ? AssaultHold : AssaultHealth;
        if (armoured && health > line) return (CombatMode.GroundAssault, "armoured and healthy");

        return (CombatMode.GroundRange, armoured ? "health low" : "no armour");
    }
}
