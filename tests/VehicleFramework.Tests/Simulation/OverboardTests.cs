using System.Numerics;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// Riders put out of a hull into water deeper than they stand in: thrown in, a swimmer goes in at the surface beside the hull, awake; on its
/// feet a rider who gets out stands at the surface, not on the bed.
/// </summary>
public class OverboardTests
{
    /// <summary>
    /// The lake's bed: 5 m under the water, deeper than anyone stands in.
    /// </summary>
    const float LakeBed = WorldWater.Height - 50;

    const string OpenBoat = "test-open-boat";
    const int Seat = 1;

    /// <summary>
    /// The test boat with open seats, whose riders a capsize throws out.
    /// </summary>
    static readonly Dictionary<string, VehicleDefinition> Definitions = new(TestVehicles.All)
    {
        [OpenBoat] = TestVehicles.BoatDefinition with
        {
            Id = OpenBoat,
            Seats = [.. TestVehicles.BoatDefinition.Seats.Select(s => s with { Secured = false })],
        },
    };

    static CharacterCold Cold(SimWorld sim, CharacterId id)
    {
        Assert.True(sim.World.Characters.TryResolveNext(id, out int slot));
        return sim.World.Characters.Cold(slot)!;
    }

    static CharacterHot Hot(SimWorld sim, CharacterId id)
    {
        Assert.True(sim.World.Characters.TryResolveNext(id, out int slot));
        return sim.World.Characters.Previous[slot];
    }

    /// <summary>
    /// A boat on the lake with a rider of a race that swims or not in its seat.
    /// </summary>
    static (SimWorld Sim, VehicleId Boat, CharacterId Rider) Afloat(bool swims)
    {
        var sim = new SimWorld(definitions: Definitions, lakeBed: LakeBed);
        var (x, z) = (FlatGround.LakeCentre.X, FlatGround.LakeCentre.Y);
        var boat = sim.Spawn(OpenBoat, x, z);
        var rider = sim.AddCharacter(x + 20, z, player: true);
        var cold = Cold(sim, rider);
        cold.Medical = new MedicalState([]);
        cold.Race = new RaceData { StringId = "test-race", Swims = swims };
        Assert.True(sim.Seat(boat, rider, Seat));
        sim.RunSeconds(2);
        return (sim, boat, rider);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACapsizeThrowsASwimmerIntoTheSeaAtTheSurfaceAwakeAndAnyoneElseAsOnLand(bool swims)
    {
        var (sim, boat, rider) = Afloat(swims);
        using var _ = sim;
        var v = sim.Get(boat);
        sim.Send(tick => new PlaceVehicle(boat, v.Position, v.Rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 150 * MathF.PI / 180))
        {
            Tick = tick,
        });
        sim.Run(3);

        Assert.True(v.Riders[Seat].IsNone);
        Assert.Null(Cold(sim, rider).Riding);
        Assert.Equal(!swims, Cold(sim, rider).Medical!.Incapacitated);
        if (!swims) return;

        var at = Hot(sim, rider).Position;
        Assert.Equal(WorldWater.Height, at.Y, 0.01f);
        Assert.True(Vector2.Distance(new(at.X, at.Z), new(v.Position.X, v.Position.Z)) > v.Definition.Size.X / 2, "it went in inside the hull");
    }

    [Fact]
    public void ARiderWhoGetsOutAtSeaIsAtTheSurface()
    {
        var (sim, boat, rider) = Afloat(swims: true);
        using var _ = sim;
        sim.Send(tick => new LeaveVehicleOrder([rider]) { Tick = tick });
        sim.RunSeconds(1);

        Assert.True(sim.Get(boat).Riders[Seat].IsNone);
        Assert.Equal(WorldWater.Height, Hot(sim, rider).Position.Y, 0.01f);
    }
}
