using System.Numerics;
using VehicleFramework.Tests.Paths;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// Rules of the ground combat AI that hold whatever the fight: who of two mates goes first (<see cref="VehicleCombat.Outranks"/>), and
/// where a pass through a crowd may end (<see cref="GroundAssault"/>).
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

    /// <summary>
    /// A vehicle <paramref name="length"/> long before a crowd <paramref name="distance"/> off with a ledge behind it, nearer and farther: a
    /// pass it takes ends with its nose, both corners, short of the ledge, and with room behind them for its nose and 25 m more it takes one.
    /// </summary>
    [Theory]
    [InlineData(78, 300)]
    [InlineData(78, 450)]
    [InlineData(300, 300)]
    public void APassEndsWithTheNoseShortOfALedgeAndIsTakenWithRoomBehindTheCrowd(float length, float distance)
    {
        const string id = "test-hauler";
        var hauler = TestVehicles.CarDefinition with
        {
            Id = id, Size = new Vector3(24, 8, length), Mass = 5000, Power = VehiclePower.Engine(150000), Slots = [],
            Wheels = [.. TestVehicles.Wheels().Select(w => w with { Mount = w.Mount with { X = w.Mount.X * 1.6f, Z = MathF.Sign(w.Mount.Z) * length / 3 } })],
        };
        using var sim = new SimWorld(definitions: new Dictionary<string, VehicleDefinition> { [id] = hauler });
        var v = sim.Get(sim.Spawn(id));
        sim.RunSeconds(1);

        float half = length / 2;
        for (float ledge = distance + 50; ledge <= distance + half + 400; ledge += 10)
        {
            var map = new GroundMap(SyntheticWorld.Terrain((_, z) => z > ledge ? SimWorld.Ground - 100 : SimWorld.Ground), null);
            var state = new CombatState { Mode = CombatMode.GroundAssault, Phase = CombatIntent.ComeRound, PhaseTick = sim.World.Tick };
            var crowd = state.Picture;
            for (int k = 0; k < 5; k++) crowd.Hostiles[k] = new Hostile(k, new Vector2(15 * (k - 2), distance - 10 * (k % 2)), distance - half, true, false, false);
            (crowd.Count, crowd.Centre, crowd.Nearest) = (5, new Vector2(0, distance), distance - half);

            var c = new TacticContext(sim.World, v, state, crowd, map);
            var plan = GroundAssault.Plan(c);
            if (plan.Intent != CombatIntent.Charge)
            {
                Assert.True(ledge < distance + half + 250, $"no pass with the ledge {ledge - distance} behind them");
                continue;
            }

            var dir = Vector2.Normalize(plan.Point - c.At);
            var across = new Vector2(dir.Y, -dir.X) * hauler.HalfWidth;
            float nose = (plan.Point + dir * half).Y + MathF.Abs(across.Y);
            Assert.True(nose < ledge, $"its nose ends {nose - ledge} over the ledge {ledge - distance} behind them");
        }
    }
}
