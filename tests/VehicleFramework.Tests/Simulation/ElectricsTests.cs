using Meitou.Simulation;
using Meitou.Simulation.Carriers;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// A vehicle's engine as only its driver starts and stops it, the electricity its generator makes for what is drawn aboard, and the
/// turrets installed in its mounts.
/// </summary>
public class ElectricsTests
{
    /// <summary>
    /// Longer than any engine idles before its driver stops it (seconds).
    /// </summary>
    const float PastIdle = VehicleEngines.IdleMost + 2;

    static readonly IReadOnlyDictionary<string, VehicleDefinition> Definitions =
        new Dictionary<string, VehicleDefinition>(TestVehicles.All) { [TestVehicles.Powered] = TestVehicles.PoweredDefinition };

    /// <summary>
    /// A world with the powered car, its gun rack fitted with <paramref name="first"/> and <paramref name="second"/> in its mounts.
    /// </summary>
    static (SimWorld Sim, VehicleId Car) Armed(ComponentDefinition? first, ComponentDefinition? second = null, byte[]? save = null)
    {
        var sim = new SimWorld(definitions: Definitions, save: save);
        if (save is not null) return (sim, sim.Vehicles.All[0].Id);

        var car = sim.Spawn(TestVehicles.Powered);
        sim.Fit(car, TestVehicles.RackSlot, TestVehicles.GunRack);
        sim.Fit(car, TestVehicles.GunSlot1, first);
        sim.Fit(car, TestVehicles.GunSlot2, second);
        sim.RunSeconds(1);
        return (sim, car);
    }

    static CharacterId Seated(SimWorld sim, VehicleId car, int seat)
    {
        var who = sim.AddCharacter(-20, seat);
        Assert.True(sim.Seat(car, who, seat));
        return who;
    }

    static void Leave(SimWorld sim, CharacterId who) => sim.InTick(world => Assert.True(sim.Vehicles.Unseat(world, who)));

    [Fact]
    public void AMountHasTheTurretInstalledInItsSlotAndIsAnOrdinarySeatWithout()
    {
        var (sim, car) = Armed(TestVehicles.Harpoon);
        using var _ = sim;
        Seated(sim, car, TestVehicles.Gunner1);
        Seated(sim, car, TestVehicles.Gunner2);
        var v = sim.Get(car);
        var stations = v.Definition.Stations;

        Assert.Equal("harpoon", stations[TestVehicles.Mount1].Building);
        Assert.Equal(TestVehicles.HarpoonDraw, stations[TestVehicles.Mount1].Draw);
        Assert.Equal(TestVehicles.Gunner1, stations[TestVehicles.Mount1].Seat);
        Assert.Empty(stations[TestVehicles.Mount2].Weapons);
        Assert.False(v.Mans(TestVehicles.Gunner2));
        Assert.Null(v.Definition.Problem());

        sim.Fit(car, TestVehicles.GunSlot1, null);

        Assert.Empty(sim.Get(car).Definition.Stations[TestVehicles.Mount1].Weapons);
        Assert.False(sim.Get(car).Mans(TestVehicles.Gunner1));
    }

    [Fact]
    public void AMannedTurretKeepsTheEngineRunningAndItsElectricityComesOffTheDrive()
    {
        var (sim, car) = Armed(TestVehicles.Harpoon);
        using var _ = sim;
        Seated(sim, car, 0);
        var gunner = Seated(sim, car, TestVehicles.Gunner1);

        sim.RunSeconds(PastIdle);

        var v = sim.Get(car);
        Assert.True(v.EngineOn);
        Assert.True(v.Mans(TestVehicles.Gunner1));
        Assert.Equal(TestVehicles.Gunner1, Array.IndexOf(v.Riders, gunner));
        Assert.Equal(TestVehicles.HarpoonDraw, v.ElectricLoad);
        Assert.Equal(v.Definition.Power.Watts - TestVehicles.HarpoonDraw * v.Definition.Power.UnitWatts, v.Watts);
    }

    [Fact]
    public void WithNothingToSupplyTheDriverStopsTheEngineAndTheLampsGoOutWithIt()
    {
        var (sim, car) = Armed(null);
        using var _ = sim;
        sim.World.GameHours = 24;
        Seated(sim, car, 0);
        sim.RunSeconds(3);
        var v = sim.Get(car);
        Assert.True(v.EngineOn);
        Assert.False(v.LampsDead);
        Assert.Equal(2 * TestVehicles.LampDraw, v.ElectricLoad);

        sim.RunSeconds(PastIdle);

        Assert.False(v.EngineOn);
        Assert.True(v.LampsDead);
        Assert.Equal(0, v.ElectricLoad);
        Assert.Equal(v.Definition.Power.Watts, v.Watts);
    }

    [Fact]
    public void WhenMoreIsAskedThanIsMadeTheTurretsGoWithoutBeforeTheLamps()
    {
        var (sim, car) = Armed(TestVehicles.Harpoon, TestVehicles.Harpoon);
        using var _ = sim;
        Seated(sim, car, 0);
        var first = Seated(sim, car, TestVehicles.Gunner1);
        var second = Seated(sim, car, TestVehicles.Gunner2);
        sim.RunSeconds(3);

        // By day the generator's four units take one turret of three, the first seat's.
        var v = sim.Get(car);
        Assert.Equal([false, true], [v.Stations[TestVehicles.Mount1].Unpowered, v.Stations[TestVehicles.Mount2].Unpowered]);
        Assert.True(v.Mans(TestVehicles.Gunner1));
        Assert.False(v.Mans(TestVehicles.Gunner2));
        Assert.Equal([TestVehicles.Gunner1, TestVehicles.Gunner2], [Array.IndexOf(v.Riders, first), Array.IndexOf(v.Riders, second)]);

        // At night the lamps take two, which leaves neither turret its three.
        sim.World.GameHours = 24;
        sim.RunSeconds(1);

        Assert.False(v.LampsDead);
        Assert.Equal([true, true], [v.Stations[TestVehicles.Mount1].Unpowered, v.Stations[TestVehicles.Mount2].Unpowered]);
        Assert.Equal(2 * TestVehicles.LampDraw, v.ElectricLoad);
        Assert.Equal(2 * TestVehicles.LampDraw + 2 * TestVehicles.HarpoonDraw, v.ElectricAsked);
        Assert.True(v.EngineOn);
    }

    [Fact]
    public void WithFreePowerEverythingIsSuppliedWithTheEngineOffAndNothingComesOffTheDrive()
    {
        var (sim, car) = Armed(TestVehicles.Harpoon, TestVehicles.Harpoon);
        using var _ = sim;
        sim.World.GameHours = 24;
        Seated(sim, car, 0);
        Seated(sim, car, TestVehicles.Gunner1);
        Seated(sim, car, TestVehicles.Gunner2);
        var v = sim.Get(car);
        bool[] Without() => [v.LampsDead, .. v.Stations.Select(s => s.Unpowered)];
        sim.Cheat(VehicleCheat.FreePower, true);
        sim.RunSeconds(1);
        Assert.True(v.EngineOn);
        Assert.DoesNotContain(true, Without());
        Assert.Equal((0f, v.Definition.Power.Watts), (v.ElectricLoad, v.Watts));

        sim.RunSeconds(PastIdle);
        Assert.False(v.EngineOn);
        Assert.DoesNotContain(true, Without());
        Assert.DoesNotContain(true, VehicleElectrics.Unpowered(sim.World, v, night: true));
        Assert.True(v.Mans(TestVehicles.Gunner1) && v.Mans(TestVehicles.Gunner2));

        sim.Cheat(VehicleCheat.FreePower, false);
        sim.RunSeconds(3);
        Assert.True(v.EngineOn);
        Assert.Contains(true, Without());
    }

    [Fact]
    public void WithNobodyDrivingTheEngineStaysAsItWasLeft()
    {
        var (sim, car) = Armed(TestVehicles.Harpoon, TestVehicles.Crossbow);
        using var _ = sim;
        Seated(sim, car, TestVehicles.Gunner1);
        Seated(sim, car, TestVehicles.Gunner2);
        sim.RunSeconds(PastIdle);

        // Off, and no gunner starts it: the turret that draws is dead, the one that draws nothing is manned.
        var v = sim.Get(car);
        Assert.False(v.EngineOn);
        Assert.False(v.Mans(TestVehicles.Gunner1));
        Assert.True(v.Mans(TestVehicles.Gunner2));

        var driver = Seated(sim, car, 0);
        sim.RunSeconds(3);
        Leave(sim, driver);
        sim.RunSeconds(PastIdle);

        Assert.True(v.Driver.IsNone);
        Assert.True(v.EngineOn);
        Assert.True(v.Mans(TestVehicles.Gunner1));
    }

    [Fact]
    public void ARunningEngineWithNoDriverIsStillRunningAfterALoad()
    {
        var (before, car) = Armed(TestVehicles.Harpoon);
        using var _ = before;
        var driver = Seated(before, car, 0);
        before.RunSeconds(3);
        Leave(before, driver);
        before.RunSeconds(3);
        Assert.True(before.Get(car).EngineOn);

        var (after, loaded) = Armed(null, save: before.Save());
        using var __ = after;
        after.RunSeconds(PastIdle);

        Assert.True(after.Get(loaded).EngineOn);
        Assert.True(after.Get(loaded).EngineRuns);
    }

    [Fact]
    public void AParkedHelicoptersPilotStopsItsEngineAndStartsItForTheNextFlight()
    {
        using var sim = new SimWorld();
        var id = sim.Spawn(TestVehicles.Heli);
        Assert.True(sim.Seat(id, sim.AddCharacter(-20, 0)));
        sim.RunSeconds(PastIdle);
        var heli = sim.Get(id);
        Assert.False(heli.EngineOn);
        float start = heli.Position.Y;

        sim.Vehicles.DriveTo(id, new System.Numerics.Vector3(0, SimWorld.Ground, 2000));
        sim.RunSeconds(8);

        Assert.True(heli.EngineOn);
        Assert.True(heli.Position.Y > start + 50, $"only at {heli.Position.Y}");
    }
}
