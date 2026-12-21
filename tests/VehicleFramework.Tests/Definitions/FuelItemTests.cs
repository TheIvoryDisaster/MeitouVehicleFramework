using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Simulation.Items;
using VehicleFramework.Tests.Simulation;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Definitions;

/// <summary>
/// A fuel item's litres (<see cref="FuelItems"/>) kept in its charges as a first aid kit's, under the engine's own item rules: a function-0
/// item of ten charges is a charged item that stays what it is, stacking pools the partly used units, splits keep each unit's litres, a stack
/// drained gives up its partly used unit's litres first, and none of it creates or loses a litre; an item saved before the record had its
/// charges is given them once.
/// </summary>
public class FuelItemTests
{
    const float Litres = VehicleFrameworkMod.GameFuelLitres;

    static float In(Inventory grid) => grid.Items.Sum(i => FuelItems.Litres(i, Litres));

    [Fact]
    public void AnOrdinaryItemWithTenChargesIsChargedAndKeepsItsFunction()
    {
        var fuel = new FcsRecord { RecordType = FcsRecordType.Item, StringId = VehicleFrameworkMod.GameFuel, Name = "Fuel" };
        fuel.Ints["item function"] = 0;
        fuel.Floats["charges"] = 1;
        Assert.Equal((0, 1f), ItemInfo.FunctionOf(GameRecord.Local(fuel, "test")));

        fuel.Floats["charges"] = VehicleFrameworkMod.GameFuelCharges;
        Assert.Equal((0, VehicleFrameworkMod.GameFuelCharges), ItemInfo.FunctionOf(GameRecord.Local(fuel, "test")));
    }

    [Fact]
    public void AFullUnitHoldsItsLitresInItsCharges()
    {
        var can = RefuelTests.Can(3);

        Assert.Equal((VehicleFrameworkMod.GameFuelCharges, VehicleFrameworkMod.GameFuelCharges), (can.Charges, can.MaxCharges));
        Assert.Equal(3 * Litres, FuelItems.Litres(can, Litres));
        Assert.False(FuelItems.Used(can));
        Assert.Equal(0.4f, RefuelTests.Can(share: 0.4f).ChargeFraction!.Value, 4);
    }

    [Fact]
    public void StackingPoolsThePartlyUsedUnitsAsKitsDo()
    {
        var grid = new Inventory(6, 6);
        Assert.True(grid.Add(RefuelTests.Can(2)));
        Assert.True(grid.Add(RefuelTests.Can(share: 0.5f)));
        Assert.True(grid.Add(RefuelTests.Can(share: 0.7f)));

        var stack = Assert.Single(grid.Items);
        Assert.Equal(4, stack.Quantity);
        Assert.Equal(0.2f * VehicleFrameworkMod.GameFuelCharges, stack.Charges, 3);
        Assert.Equal(3.2f * Litres, In(grid), 3);
    }

    [Fact]
    public void AUnitSplitOffIsFullAndTheStackKeepsItsPart()
    {
        var stack = RefuelTests.Can(3, share: 0.4f);
        var unit = stack.WithQuantity(1);
        stack.Quantity--;

        Assert.Equal(Litres, FuelItems.Litres(unit, Litres));
        Assert.Equal(1.4f * Litres, FuelItems.Litres(stack, Litres), 3);
        // The whole stack copied keeps its part.
        Assert.Equal(1.4f * Litres, FuelItems.Litres(stack.WithQuantity(stack.Quantity), Litres), 3);
    }

    [Fact]
    public void DrainingTakesThePartFirstAndAnEmptiedUnitGivesWayToAFullOne()
    {
        var grid = new Inventory(6, 6);
        Assert.True(grid.Add(RefuelTests.Can(3, share: 0.4f)));
        var stack = grid.Items[0];

        Assert.Equal(0.3f * Litres, FuelItems.Drain(grid, stack, Litres, 0.3f * Litres), 3);
        Assert.Equal(3, stack.Quantity);
        Assert.Equal(0.1f * VehicleFrameworkMod.GameFuelCharges, stack.Charges, 3);
        // No more than the part: the unit emptied is gone and the next one is full.
        Assert.Equal(0.1f * Litres, FuelItems.Drain(grid, stack, Litres, 0.5f * Litres), 3);
        Assert.Equal((2, VehicleFrameworkMod.GameFuelCharges), (stack.Quantity, stack.Charges));
        Assert.Equal(2 * Litres, In(grid), 3);

        Assert.Equal(Litres, FuelItems.Drain(grid, stack, Litres, Litres));
        Assert.Equal(Litres, FuelItems.Drain(grid, stack, Litres, Litres));
        Assert.Empty(grid.Items);
    }

    [Fact]
    public void NoLitreIsMadeOrLostByDrainsSplitsMergesAndTheEnginesJoins()
    {
        var random = new Random(7);
        var grids = new[] { new Inventory(4, 4), new Inventory(3, 4), new Inventory(2, 2) };
        foreach (var grid in grids) Assert.True(grid.Add(RefuelTests.Can(1 + random.Next(6), share: 0.1f + 0.9f * (float)random.NextDouble())));
        float total = grids.Sum(In), drained = 0;

        for (int step = 0; step < 400; step++)
        {
            var from = grids[random.Next(grids.Length)];
            var into = grids[random.Next(grids.Length)];
            if (from.Items.Count == 0) continue;

            var item = from.Items[random.Next(from.Items.Count)];
            switch (random.Next(4))
            {
                case 0:
                    drained += FuelItems.Drain(from, item, Litres, 0.5f + 4 * (float)random.NextDouble());
                    break;
                case 1 when item.Quantity > 1:
                    // A unit split off and put elsewhere, as a hand or a hauler moves one.
                    int n = 1 + random.Next(item.Quantity - 1);
                    var moved = item.WithQuantity(n);
                    item.Quantity -= n;
                    if (!into.Add(moved)) from.Items.Add(moved);
                    break;
                case 2 when into.Items.Count > 0 && into.Items[0] is var other && !ReferenceEquals(other, item):
                    // The engine's join of a held stack dropped on another, up to the stack's limit.
                    InventoryCommands.Join(other, item, other.StackLimit);
                    if (item.Quantity <= 0) from.Remove(item);
                    break;
                case 3:
                    // The whole stack moved over.
                    from.Remove(item);
                    if (!into.Add(item)) from.Items.Add(item);
                    break;
            }

            Assert.Equal(total, grids.Sum(In) + drained, 2);
        }
    }

    [Fact]
    public void AnItemSavedBeforeTheChargesIsGivenItsShareOfThemOnceAndLosesTheOldMark()
    {
        var old = RefuelTests.Can(2);
        old.Charges = FuelItems.OldCharges;
        var part = RefuelTests.Can();
        part.Charges = 0.4f;
        part.SetTag(VehicleFrameworkMod.Id, "0.4");

        Assert.True(FuelItems.TopUp(old));
        Assert.True(FuelItems.TopUp(part));
        Assert.Equal(2 * Litres, FuelItems.Litres(old, Litres));
        Assert.Equal(0.4f * Litres, FuelItems.Litres(part, Litres), 3);
        Assert.Equal("", part.Tags);
        Assert.True(InventoryCommands.Stackable(part, old));

        // Once is enough: a unit with its charges is left alone.
        Assert.False(FuelItems.TopUp(old));
        Assert.False(FuelItems.TopUp(RefuelTests.Can(share: 0.3f)));
    }
}
