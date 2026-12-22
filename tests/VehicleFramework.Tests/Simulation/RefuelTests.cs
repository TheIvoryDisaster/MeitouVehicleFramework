using Meitou.Data.Fcs;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// A refuel order (<see cref="VehicleRefuels"/>): fuel poured by the litre over time out of a fuel item (<see cref="FuelItems"/>), what is
/// poured staying in the tanks and the rest in the item whenever it stops, an emptied item gone, no litre ever lost; a part-used item first,
/// what the worker carries and the vehicle's storage before another vehicle standing near, from which it fetches only what is missing; a
/// vehicle taken from a litre missing, and one worker a vehicle. The Refuelling job is run by the game's job chooser, which needs a mod
/// context: not covered here.
/// </summary>
public class RefuelTests
{
    const float CanLitres = VehicleFrameworkMod.GameFuelLitres;
    /// <summary>
    /// How long a full item takes to pour (s of game time).
    /// </summary>
    const float PourSeconds = CanLitres * VehicleRefuels.SecondsPerLitre;

    /// <summary>
    /// A stack of the game's Fuel as the game makes it with the framework's data edit (10 charges, 4 l each): <paramref name="quantity"/>
    /// units, the last holding <paramref name="share"/> of a full one.
    /// </summary>
    internal static ItemInstance Can(int quantity = 1, float share = 1)
    {
        var can = FuelItems.Make(null, VehicleFrameworkMod.GameFuel, CanLitres, share * CanLitres);
        can.Quantity = quantity;
        return can;
    }

    internal static (SimWorld Sim, Vehicle Car, CharacterId Worker) Beside(float fuel)
    {
        var sim = FuelTests.World();
        var car = sim.Get(sim.Spawn(FuelTests.FuelCar));
        sim.Send(tick => new SetVehicleFuel(car.Id, fuel) { Tick = tick });
        sim.RunSeconds(1);
        var worker = sim.AddCharacter(car.Position.X - car.Definition.Size.X, car.Position.Z, player: true);
        return (sim, car, worker);
    }

    internal static Inventory Carried(SimWorld sim, CharacterId id)
    {
        Assert.True(sim.World.Characters.TryResolveNext(id, out int slot));
        return sim.World.Characters.Cold(slot)!.Inventory!;
    }

    internal static int Cans(Inventory inventory) => inventory.Items.Where(i => i.Record == VehicleFrameworkMod.GameFuel).Sum(i => i.Quantity);

    /// <summary>
    /// The litres in the fuel items of <paramref name="inventory"/>.
    /// </summary>
    internal static float Litres(Inventory inventory) =>
        inventory.Items.Where(i => i.Record == VehicleFrameworkMod.GameFuel).Sum(i => FuelItems.Litres(i, VehicleFrameworkMod.GameFuelLitres));

    internal static void Give(SimWorld sim, Inventory into, int quantity, float share = 1) => sim.InTick(_ => Assert.True(into.Add(Can(quantity, share))));

    [Fact]
    public void AnOlderSavesFuelItemsAreGivenTheirChargesOnceAndTheMarkGoesThroughASave()
    {
        var (sim, car, worker) = Beside(FuelTests.Full);
        using var _ = sim;
        // As an older save loads them: one charge each, a unit worth a whole one then.
        var old = Can(3, share: 1 / VehicleFrameworkMod.GameFuelCharges);
        var stored = Can(2, share: 1 / VehicleFrameworkMod.GameFuelCharges);
        sim.InTick(_ =>
        {
            Assert.True(Carried(sim, worker).Add(old));
            Assert.True(car.Inventories[0].Add(stored));
        });
        Assert.True(sim.Vehicles.FuelCharged);

        sim.InTick(world => sim.Vehicles.ChargeFuel(world));
        Assert.Equal((3 * CanLitres, 2 * CanLitres), (Litres(Carried(sim, worker)), Litres(car.Inventories[0])));

        sim.RunSeconds(1);
        using var loaded = FuelTests.World(sim.Save());
        Assert.True(loaded.Vehicles.FuelCharged);
    }

    static void Order(SimWorld sim, CharacterId worker, Vehicle car)
    {
        sim.Send(tick => new RefuelVehicleOrder([worker], car.Id) { Tick = tick });
        sim.Run(1);
    }

    [Fact]
    public void ItPoursByTheLitreOverTimeAndAnEmptiedItemIsGone()
    {
        var (sim, car, worker) = Beside(fuel: 30);
        using var _ = sim;
        var own = Carried(sim, worker);
        Give(sim, own, 1);

        Order(sim, worker, car);
        sim.RunSeconds(PourSeconds / 2);
        Assert.InRange(car.Fuel, 30 + CanLitres / 4, 30 + 3 * CanLitres / 4);
        Assert.Equal(1, Cans(own));
        Assert.Equal(30 + CanLitres, car.Fuel + Litres(own), 0.01f);

        sim.RunSeconds(PourSeconds);
        Assert.Equal(30 + CanLitres, car.Fuel, 0.01f);
        Assert.Equal(0, Cans(own));
        Assert.Equal(0, sim.Vehicles.Refuels.Count);
    }

    [Fact]
    public void WhatTheTanksDoNotTakeStaysInTheItem()
    {
        var (sim, car, worker) = Beside(fuel: FuelTests.Full - 4);
        using var _ = sim;
        var own = Carried(sim, worker);
        Give(sim, own, 3);

        Order(sim, worker, car);
        sim.RunSeconds(PourSeconds);

        Assert.Equal(FuelTests.Full, car.Fuel, 0.01f);
        Assert.Equal(3, Cans(own));
        Assert.Equal(3 * CanLitres - 4, Litres(own), 0.01f);
        // The can drained stays in its stack, as a kit's charges do: two full units and the one partly used.
        var stack = Assert.Single(own.Items);
        Assert.Equal((3, (CanLitres - 4) / CanLitres * VehicleFrameworkMod.GameFuelCharges), (stack.Quantity, stack.Charges), new ToleranceComparer());
    }

    [Fact]
    public void AnotherOrderStopsItAndBothSidesKeepWhatTheyHave()
    {
        var (sim, car, worker) = Beside(fuel: 30);
        using var _ = sim;
        var own = Carried(sim, worker);
        Give(sim, own, 1);

        Order(sim, worker, car);
        sim.RunSeconds(PourSeconds / 2);
        sim.Send(tick => new MoveOrder([worker], car.Position + new System.Numerics.Vector3(-200, 0, 0)) { Tick = tick });
        sim.Run(1);
        float poured = car.Fuel - 30;
        sim.RunSeconds(2 * PourSeconds);

        Assert.InRange(poured, CanLitres / 4, 3 * CanLitres / 4);
        Assert.Equal(30 + poured, car.Fuel, 0.01f);
        Assert.Equal(1, Cans(own));
        Assert.Equal(CanLitres - poured, Litres(own), 0.01f);
        Assert.Equal(0, sim.Vehicles.Refuels.Count);
    }

    [Fact]
    public void APartUsedItemIsPouredFirstThenWhatTheWorkerCarriesBeforeTheVehiclesOwnStorage()
    {
        var (sim, car, worker) = Beside(fuel: 30);
        using var _ = sim;
        var own = Carried(sim, worker);
        Give(sim, own, 1);
        Give(sim, car.Inventory!, 1);
        Give(sim, car.Inventory!, 1, share: 0.3f);

        Order(sim, worker, car);
        sim.RunSeconds(0.3f * PourSeconds + 0.2f);
        Assert.DoesNotContain(car.Inventory!.Items, FuelItems.Used);
        Assert.Equal(CanLitres, Litres(car.Inventory!));
        Assert.InRange(car.Fuel, 30 + 0.3f * CanLitres, 30 + 0.5f * CanLitres);
        Assert.Equal(CanLitres - (car.Fuel - 30 - 0.3f * CanLitres), Litres(own), 0.01f);

        sim.RunSeconds(PourSeconds);
        Assert.Equal(0, Cans(own));
        Assert.InRange(Litres(car.Inventory!), 0.01f, CanLitres - 0.01f);
        Assert.Equal(30 + 2.3f * CanLitres, car.Fuel + Litres(car.Inventory!), 0.01f);
    }

    [Theory]
    [InlineData(0f, 1, 1f)]
    [InlineData(30f, 3, 1f)]
    [InlineData(55.5f, 2, 1f)]
    [InlineData(51f, 1, 0.35f)]
    [InlineData(10f, 4, 0.8f)]
    public void NoFuelIsEverLost(float fuel, int cans, float share)
    {
        var (sim, car, worker) = Beside(fuel);
        using var _ = sim;
        var own = Carried(sim, worker);
        Give(sim, own, cans, share);
        Give(sim, car.Inventory!, 1, share: 0.5f);
        float before = car.Fuel + Litres(own) + Litres(car.Inventory!);

        Order(sim, worker, car);
        for (int i = 0; i < 30; i++)
        {
            sim.RunSeconds(PourSeconds / 3);
            Assert.Equal(before, car.Fuel + Litres(own) + Litres(car.Inventory!), 0.01f);
        }

        Assert.True(car.Fuel > FuelTests.Full - 0.01f || Litres(own) + Litres(car.Inventory!) < 0.01f, $"{car.Fuel} l in the tanks");
    }

    [Fact]
    public void WithNoneAtHandItIsFetchedFromAnotherVehicleStandingNear()
    {
        var (sim, car, worker) = Beside(fuel: 30);
        using var _ = sim;
        var store = sim.Get(sim.Spawn(FuelTests.FuelCar, car.Position.X + 300, car.Position.Z));
        Give(sim, store.Inventory!, 2);

        Order(sim, worker, car);
        for (int i = 0; i < 120 && car.Fuel < 30 + 2 * CanLitres - 0.01f; i++) sim.RunSeconds(1);

        Assert.Equal(30 + 2 * CanLitres, car.Fuel, 0.01f);
        Assert.Equal(0, Cans(store.Inventory!));
        Assert.Equal(0, Cans(Carried(sim, worker)));
    }

    [Fact]
    public void AFetchTakesOnlyTheLitresMissing()
    {
        var (sim, car, worker) = Beside(fuel: FuelTests.Full - 5);
        using var _ = sim;
        var store = sim.Get(sim.Spawn(FuelTests.FuelCar, car.Position.X + 300, car.Position.Z));
        Give(sim, store.Inventory!, 3);

        Order(sim, worker, car);
        for (int i = 0; i < 120 && sim.Vehicles.Refuels.Count > 0; i++) sim.RunSeconds(1);

        Assert.Equal(FuelTests.Full, car.Fuel, 0.01f);
        Assert.Equal(2, Cans(store.Inventory!));
        Assert.Equal(CanLitres - 5, Litres(Carried(sim, worker)), 0.01f);
    }

    [Fact]
    public void WithNoFuelToBeHadTheOrderIsNotTakenUp()
    {
        var (sim, car, worker) = Beside(fuel: 30);
        using var _ = sim;

        Order(sim, worker, car);
        sim.RunSeconds(PourSeconds);

        Assert.Equal(0, sim.Vehicles.Refuels.Count);
        Assert.Equal(30, car.Fuel);
    }

    [Fact]
    public void AVehicleTakesFuelFromALitreMissing()
    {
        var (sim, car, worker) = Beside(fuel: FuelTests.Full - VehicleRefuels.LeastMissing / 2);
        using var _ = sim;
        Give(sim, Carried(sim, worker), 1);

        Order(sim, worker, car);
        Assert.Equal(0, sim.Vehicles.Refuels.Count);
        Assert.False(VehicleRefuels.Refuelable(car));

        sim.Send(tick => new SetVehicleFuel(car.Id, FuelTests.Full - VehicleRefuels.LeastMissing) { Tick = tick });
        sim.Run(1);
        Assert.True(VehicleRefuels.Refuelable(car));
        Order(sim, worker, car);
        sim.RunSeconds(PourSeconds);
        Assert.Equal(FuelTests.Full, car.Fuel, 0.01f);
    }

    [Fact]
    public void OneWorkerAVehicle()
    {
        var (sim, car, first) = Beside(fuel: 10);
        using var _ = sim;
        var second = sim.AddCharacter(car.Position.X - car.Definition.Size.X, car.Position.Z + 20, player: true);
        Give(sim, Carried(sim, first), 2);
        Give(sim, Carried(sim, second), 2);

        // Of the two ordered together only the first takes it.
        sim.Send(tick => new RefuelVehicleOrder([first, second], car.Id) { Tick = tick });
        sim.Run(1);
        Assert.Equal(1, sim.Vehicles.Refuels.Count);
        sim.RunSeconds(PourSeconds / 2);
        Assert.True(Litres(Carried(sim, first)) < 2 * CanLitres);
        Assert.Equal(2 * CanLitres, Litres(Carried(sim, second)));

        // The other ordered alone while the first works is refused.
        Order(sim, second, car);
        Assert.Equal(1, sim.Vehicles.Refuels.Count);
        Assert.Equal(2 * CanLitres, Litres(Carried(sim, second)));

        // Once the first stops, it is the other's.
        sim.Send(tick => new MoveOrder([first], car.Position + new System.Numerics.Vector3(-200, 0, 0)) { Tick = tick });
        sim.Run(1);
        Assert.Equal(0, sim.Vehicles.Refuels.Count);
        Order(sim, second, car);
        Assert.Equal(1, sim.Vehicles.Refuels.Count);
        sim.RunSeconds(PourSeconds / 2);
        Assert.True(Litres(Carried(sim, second)) < 2 * CanLitres);
    }

    /// <summary>
    /// A worker's distance from <paramref name="v"/>'s footprint (units).
    /// </summary>
    static float FromBody(SimWorld sim, CharacterId worker, Vehicle v)
    {
        Assert.True(sim.World.Characters.TryResolveNext(worker, out int slot));
        var local = System.Numerics.Vector3.Transform(sim.World.Characters.Next[slot].Position - v.Position, System.Numerics.Quaternion.Conjugate(v.Rotation));
        float dx = MathF.Max(0, MathF.Abs(local.X) - v.Definition.Size.X / 2), dz = MathF.Max(0, MathF.Abs(local.Z) - v.Definition.Size.Z / 2);
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>
    /// A player's move order ends some way short of its point (the engine's own arrival test), and the worker it leaves standing 1.6 to 2.5 m
    /// from the body works there, as one that stood nearer or walked from further; one from far off walks up first.
    /// </summary>
    [Theory]
    [InlineData(10f)]
    [InlineData(16.5f)]
    [InlineData(17f)]
    [InlineData(20f)]
    [InlineData(24f)]
    [InlineData(25f)]
    [InlineData(200f)]
    public void AWorkerTheEngineTakesForArrivedIsInReach(float gap)
    {
        using var sim = FuelTests.World();
        var car = sim.Get(sim.Spawn(FuelTests.FuelCar));
        sim.Send(tick => new SetVehicleFuel(car.Id, 30) { Tick = tick });
        sim.RunSeconds(1);
        var worker = sim.AddCharacter(car.Position.X - car.Definition.Size.X / 2 - gap, car.Position.Z, player: true);
        Give(sim, Carried(sim, worker), 1);

        Order(sim, worker, car);
        float at = -1;
        for (int i = 0; i < 400 && car.Fuel < 30 + CanLitres - 0.01f; i++)
        {
            sim.RunSeconds(0.1f);
            if (at < 0 && car.Fuel > 30) at = FromBody(sim, worker, car);
        }

        Assert.Equal(30 + CanLitres, car.Fuel, 0.01f);
        Assert.InRange(at, 0, MathF.Max(gap, 25));
    }

    [Theory]
    [InlineData(17f)]
    [InlineData(20f)]
    [InlineData(200f)]
    public void ARepairerTheEngineTakesForArrivedIsInReach(float gap)
    {
        using var sim = FuelTests.World();
        var car = sim.Get(sim.Spawn(FuelTests.FuelCar));
        sim.RunSeconds(1);
        sim.Hit(car.Id, car.Definition.Health / 2);
        float damage = car.Damage;
        var worker = sim.AddCharacter(car.Position.X - car.Definition.Size.X / 2 - gap, car.Position.Z, player: true);

        sim.Send(tick => new RepairVehicleOrder([worker], car.Id) { Tick = tick });
        sim.Run(1);
        for (int i = 0; i < 300 && car.Damage >= damage; i++) sim.RunSeconds(0.1f);

        Assert.True(car.Damage < damage);
        Assert.InRange(FromBody(sim, worker, car), 0, MathF.Max(gap, 25));
    }

    [Fact]
    public void ARepairOrderReplacesARefuellingAndTheOtherWayRound()
    {
        var (sim, car, worker) = Beside(fuel: 30);
        using var _ = sim;
        Give(sim, Carried(sim, worker), 1);
        sim.Hit(car.Id, car.Definition.Health / 2);

        Order(sim, worker, car);
        Assert.Equal(1, sim.Vehicles.Refuels.Count);
        sim.Send(tick => new RepairVehicleOrder([worker], car.Id) { Tick = tick });
        sim.Run(1);
        Assert.Equal((0, 1), (sim.Vehicles.Refuels.Count, sim.Vehicles.Repairs.Count));

        Order(sim, worker, car);
        Assert.Equal((1, 0), (sim.Vehicles.Refuels.Count, sim.Vehicles.Repairs.Count));
    }

    [Fact]
    public void AFullVehicleIsNotRefuelled()
    {
        var (sim, car, worker) = Beside(fuel: FuelTests.Full);
        using var _ = sim;
        Give(sim, Carried(sim, worker), 1);

        Order(sim, worker, car);

        Assert.Equal(0, sim.Vehicles.Refuels.Count);
        Assert.False(VehicleRefuels.Refuelable(car));
    }

    sealed class ToleranceComparer : IEqualityComparer<(int, float)>
    {
        public bool Equals((int, float) a, (int, float) b) => a.Item1 == b.Item1 && MathF.Abs(a.Item2 - b.Item2) < 1e-3f;
        public int GetHashCode((int, float) v) => v.Item1;
    }
}
