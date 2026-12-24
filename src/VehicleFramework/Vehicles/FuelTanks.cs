using Meitou.Simulation.Items;

namespace VehicleFramework.Vehicles;

/// <summary>
/// A vehicle's two kinds of tank: regular ones, whose fuel an engine may burn (<see cref="VehicleDefinition.FuelCapacity"/>), and transport
/// ones, whose fuel it only carries (<see cref="VehicleDefinition.FuelCargoCapacity"/>). Each kind is worked at by one worker at a time unless
/// it is shared.
/// </summary>
internal enum FuelPool
{
    Tanks,
    Cargo,
}

/// <summary>
/// What a tank's switches for workers (<see cref="FuelTap.Gives"/>, <see cref="FuelTap.Takes"/>) make of it.
/// </summary>
internal enum FuelClass
{
    /// <summary>
    /// Refuelled from any fuel, never drawn from: the usual tank, and the chassis' own.
    /// </summary>
    TakesOnly,
    /// <summary>
    /// Drawn from for tanks that take only, and refuelled only with spare fuel (fuel items or a gives-only tank).
    /// </summary>
    Both,
    /// <summary>
    /// Neither: workers leave it alone (the engine still burns it when it is used).
    /// </summary>
    Neither,
    /// <summary>
    /// A pure source: drawn from, never refuelled.
    /// </summary>
    GivesOnly,
}

/// <summary>
/// One of a vehicle's tanks: a fuel slot's (its index in <see cref="VehicleDefinition.FuelSlots"/>) or the chassis' own of a kind
/// (<see cref="OwnFuel"/>, <see cref="OwnCargo"/>), the kind, the litres it holds and its switches.
/// </summary>
internal readonly record struct FuelTank(int Slot, FuelPool Pool, float Capacity, FuelTap Tap)
{
    public const int OwnFuel = -1, OwnCargo = -2;

    public bool Own => Slot < 0;

    public FuelClass Class => FuelTanks.ClassOf(Tap);
}

/// <summary>
/// The fuel in a vehicle's tanks, each holding its own. A fuel slot's tank keeps it in its component's item, as a kit keeps its charges: the
/// item's record has the tank's litres as its charges (<see cref="VehicleComponents.AddRecords"/>), so a full tank's
/// <see cref="ItemInstance.Charges"/> are its litres, and the engine shows them in its tooltip and charge bar and keeps them wherever the item
/// goes (a tank taken out keeps its fuel, in another vehicle too). In a vehicle a tank holds its share of full of its slot's
/// <see cref="FuelSlot.Capacity"/> (the same litres unless the slot adapts the component). A part-full tank's item carries a mark of the
/// framework's own (<see cref="Mark"/>, one per tank) that keeps it out of every stack and join: the engine pools two charged items of a kind
/// into one unit where their charges fit in one, and two half-empty tanks would have made one, the other gone. The chassis' own tank of each
/// kind has no item: the vehicle keeps its litres (<see cref="Vehicle.OwnFuel"/>, <see cref="Vehicle.OwnCargo"/>); it takes fuel, has no
/// switches and is burnt last.
/// <para>The engine burns only regular tanks that are used (<see cref="FuelTap.Use"/>): gives-only first, then both, neither and takes-only,
/// slot order within a class, the chassis' own last, so what workers may draw goes first and the reserve last. Workers fill takes-only room
/// from any fuel and both-on room only from spare fuel (<see cref="Room"/>), draw from giving tanks (<see cref="Drawable"/>), and leave
/// gives-only and neither tanks unfilled: fuel goes from gives-only tanks to the others and from both-on ones to takes-only ones, never round.</para>
/// </summary>
internal static class FuelTanks
{
    /// <summary>
    /// Litres a tank is taken to be empty or full within (what is poured and drawn is worked out in floats).
    /// </summary>
    public const float Snap = 1e-4f;

    public static float Capacity(VehicleDefinition d, FuelPool pool) => pool == FuelPool.Tanks ? d.FuelCapacity : d.FuelCargoCapacity;

    public static bool Shared(VehicleDefinition d, FuelPool pool) => pool == FuelPool.Tanks ? d.FuelShared : d.FuelCargoShared;

    public static FuelPool PoolOf(FuelSlot slot) => slot.Cargo > 0 ? FuelPool.Cargo : FuelPool.Tanks;

    /// <summary>
    /// The litres of <paramref name="pool"/> the chassis holds of its own (no slot's).
    /// </summary>
    public static float Own(VehicleDefinition d, FuelPool pool) =>
        MathF.Max(0, Capacity(d, pool) - d.FuelSlots.Where(s => PoolOf(s) == pool).Sum(s => s.Capacity));

    /// <summary>
    /// <paramref name="tap"/>'s switch <paramref name="which"/>, and the switches with it set to <paramref name="on"/>.
    /// </summary>
    public static bool Is(this FuelTap tap, FuelSwitch which) => which switch
    {
        FuelSwitch.Use => tap.Use,
        FuelSwitch.Gives => tap.Gives,
        _ => tap.Takes,
    };

    public static FuelTap With(this FuelTap tap, FuelSwitch which, bool on) => which switch
    {
        FuelSwitch.Use => tap with { Use = on },
        FuelSwitch.Gives => tap with { Gives = on },
        _ => tap with { Takes = on },
    };

    public static FuelClass ClassOf(FuelTap tap) => (tap.Gives, tap.Takes) switch
    {
        (false, true) => FuelClass.TakesOnly,
        (true, true) => FuelClass.Both,
        (false, false) => FuelClass.Neither,
        _ => FuelClass.GivesOnly,
    };

    /// <summary>
    /// <paramref name="d"/>'s tanks: the chassis' own regular and transport ones (where it has them), then its fuel slots' in their order, each
    /// with its switches from <paramref name="taps"/> (one per fuel slot; one missing is its component's default).
    /// </summary>
    public static List<FuelTank> Of(VehicleDefinition d, IReadOnlyList<FuelTap> taps)
    {
        var tanks = new List<FuelTank>(d.FuelSlots.Count + 2);
        float fuel = Own(d, FuelPool.Tanks), cargo = Own(d, FuelPool.Cargo);
        if (fuel > 0) tanks.Add(new FuelTank(FuelTank.OwnFuel, FuelPool.Tanks, fuel, new FuelTap(Use: true, Gives: false, Takes: true)));
        if (cargo > 0) tanks.Add(new FuelTank(FuelTank.OwnCargo, FuelPool.Cargo, cargo, new FuelTap(Use: false, Gives: false, Takes: true)));
        for (int i = 0; i < d.FuelSlots.Count; i++)
        {
            var slot = d.FuelSlots[i];
            var tap = i < taps.Count ? taps[i] : slot.Default;
            if (slot.Capacity > 0) tanks.Add(new FuelTank(i, PoolOf(slot), slot.Capacity, slot.Cargo > 0 ? tap with { Use = false } : tap));
        }

        return tanks;
    }

    public static List<FuelTank> Of(Vehicle v) => Of(v.Definition, v.Taps);

    /// <summary>
    /// The charges of a full item of a tank (its record's).
    /// </summary>
    static float Full(ItemInstance item) => item.MaxCharges > 0 ? item.MaxCharges : 1;

    /// <summary>
    /// How full the tank <paramref name="item"/> is (0 to 1).
    /// </summary>
    public static float Share(ItemInstance item) => Math.Clamp(item.Charges / Full(item), 0, 1);

    /// <summary>
    /// The litres in the tank <paramref name="item"/> holding <paramref name="capacity"/> when full.
    /// </summary>
    public static float Litres(ItemInstance item, float capacity) =>
        Full(item) == capacity ? Math.Clamp(item.Charges, 0, capacity) : capacity * Share(item);

    /// <summary>
    /// The framework's mark on a tank's item while it is not full: one of its own (made of the tick, the vehicle and the tank), so that it never
    /// stacks or joins with another.
    /// </summary>
    internal static string Mark(long tick, Vehicle v, int slot) => FormattableString.Invariant($"tank {tick}.{v.Id.Value}.{slot}");

    /// <summary>
    /// Puts <paramref name="litres"/> into the tank <paramref name="item"/> holding <paramref name="capacity"/>, marked with
    /// <paramref name="mark"/> where it has no mark and is not full (a full one loses its mark: full tanks stack and join as new ones do).
    /// </summary>
    internal static void Put(ItemInstance item, float capacity, float litres, string mark)
    {
        // Taken as full only when filled: a full tank taken down by less than that (a small engine idling a tick) was put back full, and never burnt.
        bool filled = litres > Litres(item, capacity);
        litres = filled && capacity - litres < Snap ? capacity : litres < Snap ? 0 : Math.Clamp(litres, 0, capacity);
        float share = capacity > 0 ? litres / capacity : 0;
        // A tank in a slot that holds what its record does keeps the litres themselves.
        item.Charges = Full(item) == capacity ? litres : share * Full(item);
        bool marked = item.TagOf(VehicleFrameworkMod.Id).Length > 0;
        if (share >= 1 && marked) item.SetTag(VehicleFrameworkMod.Id, "");
        else if (share < 1 && !marked) item.SetTag(VehicleFrameworkMod.Id, mark);
    }

    /// <summary>
    /// The item of fuel slot tank <paramref name="slot"/> of <paramref name="v"/> (null: none lies there, or not yet the slot's component).
    /// </summary>
    static ItemInstance? Item(Vehicle v, int slot)
    {
        var fuel = v.Definition.FuelSlots[slot];
        return VehicleComponents.In(v.Components, fuel.Slot) is { } item && item.Record == fuel.Component ? item : null;
    }

    public static float Litres(Vehicle v, FuelTank t) => t.Slot switch
    {
        FuelTank.OwnFuel => v.OwnFuel,
        FuelTank.OwnCargo => v.OwnCargo,
        _ => Item(v, t.Slot) is { } item ? Litres(item, t.Capacity) : 0,
    };

    /// <summary>
    /// Sets the litres in tank <paramref name="t"/> of <paramref name="v"/> (within its capacity), at tick <paramref name="tick"/>.
    /// </summary>
    public static void Set(Vehicle v, FuelTank t, float litres, long tick)
    {
        litres = Math.Clamp(litres, 0, t.Capacity);
        if (t.Slot == FuelTank.OwnFuel) v.OwnFuel = litres;
        else if (t.Slot == FuelTank.OwnCargo) v.OwnCargo = litres;
        else if (Item(v, t.Slot) is { } item) Put(item, t.Capacity, litres, Mark(tick, v, t.Slot));
    }

    /// <summary>
    /// The litres in <paramref name="v"/>'s tanks of <paramref name="pool"/>.
    /// </summary>
    public static float Total(Vehicle v, FuelPool pool) => Of(v).Where(t => t.Pool == pool).Sum(t => Litres(v, t));

    /// <summary>
    /// The regular tanks its engine burns, in the order it burns them (see the type).
    /// </summary>
    public static IEnumerable<FuelTank> Burnt(Vehicle v) => Of(v)
        .Where(t => t.Pool == FuelPool.Tanks && t.Tap.Use)
        .OrderBy(t => t.Own ? 1 : 0)
        .ThenBy(t => t.Class switch { FuelClass.GivesOnly => 0, FuelClass.Both => 1, FuelClass.Neither => 2, _ => 3 });

    /// <summary>
    /// The litres in the tanks its engine burns.
    /// </summary>
    public static float Used(Vehicle v) => Burnt(v).Sum(t => Litres(v, t));

    /// <summary>
    /// Burns up to <paramref name="litres"/> out of <paramref name="v"/>'s used tanks in their order; the litres burnt.
    /// </summary>
    public static float Burn(Vehicle v, float litres, long tick)
    {
        float left = litres;
        foreach (var t in Burnt(v))
        {
            if (!(left > 0)) break;
            float has = Litres(v, t), take = MathF.Min(has, left);
            if (!(take > 0)) continue;

            Set(v, t, has - take, tick);
            left -= take;
        }

        return litres - left;
    }

    /// <summary>
    /// The tanks of <paramref name="pool"/> workers fill, in their order: the takes-only ones (the chassis' own first, then slot order), or
    /// with <paramref name="spare"/> the both-on ones.
    /// </summary>
    public static IEnumerable<FuelTank> Filled(Vehicle v, FuelPool pool, bool spare) =>
        Of(v).Where(t => t.Pool == pool && t.Class == (spare ? FuelClass.Both : FuelClass.TakesOnly));

    /// <summary>
    /// The litres workers fill <paramref name="pool"/> of <paramref name="v"/> with: its takes-only tanks' room, with <paramref name="spare"/>
    /// its both-on tanks'.
    /// </summary>
    public static float Room(Vehicle v, FuelPool pool, bool spare) => Filled(v, pool, spare).Sum(t => t.Capacity - Litres(v, t));

    /// <summary>
    /// The tanks of <paramref name="pool"/> workers draw from, in their order: the gives-only ones, then (unless for <paramref name="spare"/>
    /// room: one both-on tank never fills another) the both-on ones, slot order within each.
    /// </summary>
    public static IEnumerable<FuelTank> Drawn(Vehicle v, FuelPool pool, bool spare) => Of(v)
        .Where(t => t.Pool == pool && (t.Class == FuelClass.GivesOnly || !spare && t.Class == FuelClass.Both))
        .OrderBy(t => t.Class == FuelClass.GivesOnly ? 0 : 1);

    public static float Drawable(Vehicle v, FuelPool pool, bool spare) => Drawn(v, pool, spare).Sum(t => Litres(v, t));

    /// <summary>
    /// Pours up to <paramref name="litres"/> into <paramref name="v"/>'s tanks that workers fill (<see cref="Filled"/>) in their order; the
    /// litres poured.
    /// </summary>
    public static float Pour(Vehicle v, FuelPool pool, bool spare, float litres, long tick)
    {
        float left = litres;
        foreach (var t in Filled(v, pool, spare))
        {
            if (!(left > 0)) break;
            float has = Litres(v, t), put = MathF.Min(t.Capacity - has, left);
            if (!(put > 0)) continue;

            Set(v, t, has + put, tick);
            left -= put;
        }

        return litres - left;
    }

    /// <summary>
    /// Draws up to <paramref name="litres"/> out of <paramref name="v"/>'s giving tanks (<see cref="Drawn"/>) in their order; the litres drawn.
    /// </summary>
    public static float Draw(Vehicle v, FuelPool pool, bool spare, float litres, long tick)
    {
        float left = litres;
        foreach (var t in Drawn(v, pool, spare))
        {
            if (!(left > 0)) break;
            float has = Litres(v, t), take = MathF.Min(has, left);
            if (!(take > 0)) continue;

            Set(v, t, has - take, tick);
            left -= take;
        }

        return litres - left;
    }

    /// <summary>
    /// Sets <paramref name="v"/>'s fuel to <paramref name="litres"/> (a test tool): into the fuel slot <paramref name="slot"/>'s tank, else
    /// into its regular tanks in their order (the chassis' own first), the rest of them emptied.
    /// </summary>
    public static void Fill(Vehicle v, float litres, string? slot, long tick)
    {
        foreach (var t in Of(v))
        {
            if (slot is not null)
            {
                if (!t.Own && v.Definition.FuelSlots[t.Slot].Slot == slot) Set(v, t, litres, tick);
                continue;
            }
            if (t.Pool != FuelPool.Tanks) continue;

            float put = MathF.Min(t.Capacity, MathF.Max(litres, 0));
            Set(v, t, put, tick);
            litres -= put;
        }
    }

    /// <summary>
    /// Every tank of <paramref name="v"/> emptied (a destroyed vehicle's fuel burnt with it).
    /// </summary>
    public static void Spill(Vehicle v, long tick)
    {
        foreach (var t in Of(v)) Set(v, t, 0, tick);
    }
}
