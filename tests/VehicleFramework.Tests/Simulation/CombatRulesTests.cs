using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// Rules of the ground combat AI that hold whatever the fight: who of two mates goes first (<see cref="VehicleCombat.Outranks"/>).
/// </summary>
public class CombatRulesTests
{
    [Fact]
    public void AnAssaultingMateGoesFirstThenTheHeavierThenTheLowerId()
    {
        using var sim = new SimWorld();
        var car = sim.Get(sim.Spawn(TestVehicles.Car, 0, 0));
        var other = sim.Get(sim.Spawn(TestVehicles.Car, 100, 0));
        var bike = sim.Get(sim.Spawn(TestVehicles.Bike, 200, 0));

        Assert.True(VehicleCombat.Outranks(car, bike) && !VehicleCombat.Outranks(bike, car));
        Assert.True(VehicleCombat.Outranks(car, other) && !VehicleCombat.Outranks(other, car));

        (bike.Combat, car.Combat) = (new CombatState { Mode = CombatMode.GroundAssault }, new CombatState { Mode = CombatMode.GroundRange });
        Assert.True(VehicleCombat.Outranks(bike, car) && !VehicleCombat.Outranks(car, bike));
    }
}
