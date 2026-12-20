using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// An older save naming components no mod registers any more (removed from a mod): it loads without an error, with those slots empty.
/// </summary>
public class UnknownComponentTests
{
    static readonly ComponentDefinition GoneWheels = TestVehicles.SmallWheels with { Id = "test-wheels-gone" };
    static readonly ComponentDefinition GoneRack = TestVehicles.Rack with { Id = "test-rack-gone" };

    /// <summary>
    /// A save of the car with the components that are gone now in its required wheels slot and its optional rack slot.
    /// </summary>
    static byte[] Saved()
    {
        using var sim = new SimWorld(components: [GoneWheels, GoneRack]);
        var id = sim.Spawn(TestVehicles.Car);
        sim.Fit(id, TestVehicles.WheelSlot, GoneWheels);
        sim.Fit(id, TestVehicles.RackSlot, GoneRack);
        sim.RunSeconds(2);
        Assert.Same(GoneWheels, sim.Get(id).Definition.Installed[TestVehicles.WheelSlot]);
        return sim.Save();
    }

    [Fact]
    public void ACarSavedWithComponentsNoLongerRegisteredLoadsWithThoseSlotsEmptyAndDrivesOnceFitted()
    {
        using var loaded = new SimWorld(save: Saved());
        loaded.RunSeconds(1);

        var car = Assert.Single(loaded.Vehicles.All);
        Assert.False(car.Definition.Installed.ContainsKey(TestVehicles.WheelSlot));
        Assert.False(car.Definition.Installed.ContainsKey(TestVehicles.RackSlot));
        Assert.Null(VehicleComponents.In(car.Components, TestVehicles.WheelSlot));
        Assert.Null(VehicleComponents.In(car.Components, TestVehicles.RackSlot));
        Assert.Equal(TestVehicles.WeakEngine.Id, VehicleComponents.In(car.Components, TestVehicles.EngineSlot)?.Record);
        Assert.False(car.Definition.Operable);
        Assert.Equal(0, loaded.World.GroundItems.Count);

        loaded.Fit(car.Id, TestVehicles.WheelSlot, TestVehicles.SmallWheels);
        loaded.Fit(car.Id, TestVehicles.RackSlot, TestVehicles.Rack);
        Assert.True(car.Definition.Operable);
        loaded.RunSeconds(3);

        // Saved again, the fitted car stays in step with the world it was saved from, and drives.
        using var again = new SimWorld(save: loaded.Save());
        Assert.Same(TestVehicles.SmallWheels, Assert.Single(again.Vehicles.All).Definition.Installed[TestVehicles.WheelSlot]);
        for (int tick = 0; tick < 150; tick++)
        {
            loaded.Run(1);
            again.Run(1);
            Assert.True(loaded.Hash() == again.Hash(), $"the loaded world parted at tick {tick}");
        }

        var fitted = Assert.Single(again.Vehicles.All);
        var driver = again.AddCharacter(-20, 0);
        Assert.True(again.Seat(fitted.Id, driver));
        var start = fitted.Position;
        again.Send(tick => new MoveOrder([driver], fitted.Position + fitted.Forward * 500) { Tick = tick });
        again.RunSeconds(10);
        Assert.True(Vector3.Distance(start, fitted.Position) > 100, $"moved {Vector3.Distance(start, fitted.Position)}");
    }

    /// <summary>
    /// As any car without its wheels, one whose saved wheels are gone takes no move order.
    /// </summary>
    [Fact]
    public void ACarWhoseSavedWheelsAreGoneTakesNoMoveOrder()
    {
        using var loaded = new SimWorld(save: Saved());
        var car = Assert.Single(loaded.Vehicles.All);
        var driver = loaded.AddCharacter(-20, 0);
        Assert.True(loaded.Seat(car.Id, driver));
        var start = car.Position;
        loaded.Send(tick => new MoveOrder([driver], car.Position + car.Forward * 500) { Tick = tick });
        loaded.RunSeconds(6);

        Assert.Equal(driver, car.Driver);
        Assert.Null(car.Route.Goal);
        Assert.True(Vector3.Distance(start, car.Position) < 1, $"moved {Vector3.Distance(start, car.Position)}");
    }

    [Fact]
    public void TwoWorldsLoadedFromASaveWithComponentsNoLongerRegisteredStayInStep()
    {
        byte[] save = Saved();
        using var one = new SimWorld(save: save);
        using var two = new SimWorld(save: save);
        for (int tick = 0; tick < 150; tick++)
        {
            one.Run(1);
            two.Run(1);
            Assert.True(one.Hash() == two.Hash(), $"the loaded worlds parted at tick {tick}");
        }
    }

    /// <summary>
    /// Saved items of a record the data no longer has, in a vehicle's storage and its ammo store, are left out as the engine leaves out any
    /// unknown record (the game's own containers too), without an error; the rest loads.
    /// </summary>
    [Fact]
    public void ItemsNoLongerRegisteredInAStorageOrAnAmmoStoreAreLeftOut()
    {
        var then = SimWorld.Records([GoneRack, TestVehicles.Rack, TestVehicles.Ammo]);
        var now = SimWorld.Records([TestVehicles.Rack, TestVehicles.Ammo]);
        var saved = new Inventory(8, 8);
        saved.AddTo("main", then.Create(GoneRack.Id)!);
        saved.AddTo("main", then.Create(TestVehicles.Rack.Id)!);
        saved.AddTo("main", then.Create(TestVehicles.Ammo.Id)!);
        string text = Meitou.Simulation.Locks.ContainerSave.Write(saved)!;

        var grids = new[] { new Inventory(8, 8) };
        Assert.Empty(VehicleInventories.Load([text], grids, now, null));
        Assert.Equal([TestVehicles.Ammo.Id, TestVehicles.Rack.Id], grids[0].Items.Select(i => i.Record).Order(StringComparer.Ordinal));

        Inventory? store = new(8, 8);
        var left = VehicleAmmo.Load(text, store, now, record => record == TestVehicles.Ammo.Id);
        Assert.Equal(TestVehicles.Ammo.Id, Assert.Single(store.Items).Record);
        Assert.Equal(TestVehicles.Rack.Id, Assert.Single(left).Record);
    }
}
