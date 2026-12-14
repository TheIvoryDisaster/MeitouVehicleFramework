using System.Numerics;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// A group sent a short way from where it stands parked close together (<see cref="VehicleColumns"/>' set-off, no column): its members
/// leave one at a time, the others stand still until their turn, and all of them get to their places without their bodies meeting.
/// </summary>
public class SetOffTests
{
    [Fact]
    public void ACloseParkedGroupSetsOffOneAtATimeAndAllGetThere()
    {
        using var sim = new SimWorld();
        var cars = new List<Vehicle>();
        for (int i = 0; i < 3; i++)
        {
            var v = sim.Get(sim.Spawn(TestVehicles.Car, i * 20, 0, 0));
            Assert.True(sim.Seat(v.Id, sim.AddCharacter(i * 20 - 30, -30)));
            cars.Add(v);
        }

        sim.RunSeconds(1);
        var target = new Vector3(20, SimWorld.Ground, 800);
        VehicleConvoys.Send(sim.World, sim.Vehicles, cars, target, 1);
        Assert.All(cars, v => Assert.NotNull(sim.Vehicles.Columns.Role(v)));

        float least = float.MaxValue;
        bool seenWaiting = false;
        for (int tick = 0; tick < 60 / sim.World.TickSeconds && cars.Any(v => v.Route.Goal is not null); tick++)
        {
            sim.Run(1);
            var roles = cars.Select(sim.Vehicles.Columns.Role).ToList();
            Assert.True(roles.Count(r => r == "exit") <= 1, $"two on their way out at tick {sim.Tick}");
            for (int i = 0; i < cars.Count; i++)
                if (roles[i] == "wait")
                {
                    seenWaiting = true;
                    Assert.True(cars[i].GroundSpeed < 5, $"{cars[i].Id.Value} moved before its turn");
                }

            for (int i = 0; i < cars.Count; i++)
                for (int j = i + 1; j < cars.Count; j++)
                    least = MathF.Min(least, Vector2.Distance(Flat(cars[i].Position), Flat(cars[j].Position)));
        }

        Assert.True(seenWaiting, "nobody waited its turn");
        Assert.All(cars, v => Assert.Null(v.Route.Goal));
        Assert.All(cars, v => Assert.True(Vector2.Distance(Flat(v.Position), Flat(target)) < 300, $"{v.Id.Value} ended at {v.Position}"));
        Assert.True(least > TestVehicles.CarDefinition.Size.X, $"bodies met: {least}");
    }

    /// <summary>
    /// Only setting off together, not a column: one told to stop on the way leaves the others' orders as they were.
    /// </summary>
    [Fact]
    public void OneOfASetOffGroupStoppedLeavesTheOthersGoing()
    {
        using var sim = new SimWorld();
        var cars = new List<Vehicle>();
        for (int i = 0; i < 3; i++)
        {
            var v = sim.Get(sim.Spawn(TestVehicles.Car, i * 20, 0, 0));
            Assert.True(sim.Seat(v.Id, sim.AddCharacter(i * 20 - 30, -30)));
            cars.Add(v);
        }

        sim.RunSeconds(1);
        VehicleConvoys.Send(sim.World, sim.Vehicles, cars, new Vector3(20, SimWorld.Ground, 800), 1);
        sim.Run(2);
        var stopped = cars.First(v => sim.Vehicles.Columns.Role(v) == "wait");
        stopped.Route.Set(null);
        sim.Run(2);

        Assert.All(cars.Where(v => v != stopped), v => Assert.NotNull(v.Route.Goal));
    }

    static Vector2 Flat(Vector3 p) => new(p.X, p.Z);
}
