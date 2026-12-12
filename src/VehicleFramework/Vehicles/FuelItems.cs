using Meitou.Data.Fcs;
using Meitou.Simulation.Items;

namespace VehicleFramework.Vehicles;

/// <summary>
/// The fuel in a fuel item (<see cref="VehicleFrameworkMod.Fuels"/>), kept in its charges as a first aid kit's: a full unit holds its
/// registered litres in its record's charges (<see cref="ItemInstance.MaxCharges"/>; the game's Fuel has 10 by the framework's data edit,
/// one a litre), and a stack is full units and one partly used unit (its <see cref="ItemInstance.Charges"/>), which the engine's own
/// stacking pools (two parts that fit in one unit make one) and its splits keep, so it creates or loses no fuel. Drained by the litre out of
/// that partly used unit. The game's own systems see an ordinary item: its generators, hauling and storage count units (a partly used
/// unit as a whole one), and its trade prices a single partly used unit by its charges.
/// </summary>
internal static class FuelItems
{
    /// <summary>
    /// Litres under which a unit counts as empty (it is removed).
    /// </summary>
    public const float Empty = 1e-4f;
    /// <summary>
    /// The charges the game's Fuel had before the framework's data edit: a unit saved then holds its share of a full one in them
    /// (<see cref="TopUp"/>).
    /// </summary>
    public const float OldCharges = 1;

    /// <summary>
    /// The charges of a full unit: its record's, at least 1 (0: not known).
    /// </summary>
    static float Full(ItemInstance item) => item.MaxCharges > 1 ? item.MaxCharges : 1;

    /// <summary>
    /// The litres in the partly used unit of <paramref name="item"/> (its last), a full one holding <paramref name="perItem"/>.
    /// </summary>
    public static float UnitLitres(ItemInstance item, float perItem) => perItem * Math.Clamp(item.Charges / Full(item), 0, 1);

    /// <summary>
    /// The litres in the whole stack <paramref name="item"/>: its full units and its partly used one.
    /// </summary>
    public static float Litres(ItemInstance item, float perItem) => Math.Max(item.Quantity - 1, 0) * perItem + UnitLitres(item, perItem);

    public static bool Used(ItemInstance item) => item.Charges < Full(item);

    /// <summary>
    /// Takes up to <paramref name="litres"/> out of the partly used unit of <paramref name="item"/>, which lies in <paramref name="from"/>, a
    /// full unit holding <paramref name="perItem"/>; returns the litres taken. A unit emptied is removed and the stack's next unit (a full
    /// one) is its partly used one then.
    /// </summary>
    public static float Drain(Inventory from, ItemInstance item, float perItem, float litres)
    {
        float left = UnitLitres(item, perItem), taken = MathF.Min(litres, left);
        if (left - taken < Empty) taken = left;
        if (!(taken > 0)) return 0;

        if (left - taken >= Empty)
        {
            item.Charges = (left - taken) / perItem * Full(item);
            return taken;
        }

        bool more = item.Quantity > 1;
        from.RemoveOne(item);
        if (more) item.Charges = Full(item);
        return taken;
    }

    /// <summary>
    /// A new unit of <paramref name="record"/> holding <paramref name="litres"/> (no more than <paramref name="perItem"/>, a full one's): made by
    /// the game's item factory, else (no game data) as the game's Fuel is.
    /// </summary>
    public static ItemInstance Make(ItemFactory? factory, string record, float perItem, float litres)
    {
        var item = factory?.Create(record) ?? new ItemInstance
        {
            Record = record, Name = "Fuel", Type = FcsRecordType.Item, Width = 1, Height = 2, StackLimit = GameFuelStack, UnitWeight = GameFuelWeight,
            Charges = VehicleFrameworkMod.GameFuelCharges, MaxCharges = VehicleFrameworkMod.GameFuelCharges,
        };
        item.Charges = Math.Clamp(litres / perItem, 0, 1) * Full(item);
        return item;
    }

    /// <summary>
    /// The game's Fuel's stack and weight (kg), for a unit made without the game's data.
    /// </summary>
    const int GameFuelStack = 10;
    const float GameFuelWeight = 12;

    /// <summary>
    /// A unit saved before its record had more than one charge (its charges at or under <see cref="OldCharges"/>, its share of a full one)
    /// given that share of its charges now, and the mark the framework kept a part-used unit apart by then taken off (it would keep the unit
    /// out of every stack); true when it changed. Every unit of such a stack was full or the stack one unit, as part-used units stood apart.
    /// </summary>
    public static bool TopUp(ItemInstance item)
    {
        bool changed = false;
        if (item.TagOf(VehicleFrameworkMod.Id).Length > 0)
        {
            item.SetTag(VehicleFrameworkMod.Id, "");
            changed = true;
        }
        if (item.MaxCharges <= OldCharges || item.Charges > OldCharges) return changed;

        item.Charges = Math.Max(item.Charges, 0) * item.MaxCharges;
        return true;
    }
}
