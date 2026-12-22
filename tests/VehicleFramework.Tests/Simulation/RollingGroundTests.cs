using System.Numerics;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// What goes over easily (a motorcycle, one on long forks with a strong engine, one with a sidecar) driven fast over rolling
/// ground: its driver slows for the crests, keeps its front wheel down and turns no harder than it takes.
/// </summary>
public class RollingGroundTests
{
    static readonly Dictionary<string, VehicleDefinition> s_definitions = new(TestVehicles.All) { [TestVehicles.TallBike] = TestVehicles.TallBikeDefinition };

    /// <summary>
    /// The ground's height: crests a few body lengths apart, another ground for each <paramref name="part"/>.
    /// </summary>
    static float Rolling(float x, float z, float part) =>
        3 * MathF.Sin(x / 23 + part) + 4 * MathF.Sin(z / 24 + 2 * part) + 12 * MathF.Sin((x - z) / 90 + 3 * part);

    [Theory]
    [InlineData(TestVehicles.Bike, false)]
    [InlineData(TestVehicles.TallBike, false)]
    [InlineData(TestVehicles.Bike, true)]
    public void TheyStayUpOverCrests(string definition, bool sidecar)
    {
        var fallen = new List<string>();
        for (int part = 0; part < 8; part++)
        {
            float ground = part;
            using var sim = new SimWorld(definitions: s_definitions, shape: (x, z) => Rolling(x, z, ground));
            var id = sim.Spawn(definition);
            if (sidecar) sim.Fit(id, TestVehicles.SidecarSlot, TestVehicles.Sidecar);
            var rider = sim.AddCharacter(-20, 0);
            Assert.True(sim.Seat(id, rider));
            sim.RunSeconds(3);
            var v = sim.Get(id);
            var goal = new Vector3(1000, SimWorld.Ground, 3000);
            sim.Vehicles.DriveTo(id, goal);
            for (int tick = 0; tick < 3000 && v.Route.Goal is not null && v.Driver == rider; tick++) sim.Run(1);

            float left = Vector2.Distance(new(v.Position.X, v.Position.Z), new(goal.X, goal.Z));
            if (v.Down || v.Driver != rider || left > 100) fallen.Add($"ground {part}: {left:0} short, down {v.Down}, driver {v.Driver == rider}");
        }

        Assert.True(fallen.Count == 0, string.Join("; ", fallen));
    }
}
