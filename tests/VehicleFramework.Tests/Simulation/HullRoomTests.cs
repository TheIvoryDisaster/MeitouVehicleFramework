using Meitou.Data.World;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// The room round a hull the waves are calmed by (<see cref="HullRoom"/>): little beside another hull, none to speak of in open water, and
/// publishing the vehicles changes nothing hashed.
/// </summary>
public class HullRoomTests
{
    const float LakeBed = WorldWater.Height - 50;

    /// <summary>
    /// The lake with a lone boat and two moored side by side <paramref name="apart"/> units between their middles.
    /// </summary>
    static (SimWorld Sim, VehicleId Lone, VehicleId Moored) Lake(float apart)
    {
        var sim = new SimWorld(lakeBed: LakeBed);
        var (x, z) = (FlatGround.LakeCentre.X, FlatGround.LakeCentre.Y);
        var lone = sim.Spawn(TestVehicles.Boat, x - 600, z);
        var moored = sim.Spawn(TestVehicles.Boat, x, z);
        sim.Spawn(TestVehicles.Boat, x + apart, z);
        return (sim, lone, moored);
    }

    /// <summary>
    /// Runs the world a while, publishing every tick as a game does.
    /// </summary>
    static void Published(SimWorld sim, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            sim.Run(1);
            sim.Vehicles.Publish(sim.World);
        }
    }

    [Fact]
    public void AHullBesideAnotherHasLittleRoomAndOneInOpenWaterAllItNeeds()
    {
        var (sim, lone, moored) = Lake(20);
        using var _ = sim;
        sim.Run(3 * HullRoom.Every);

        var definition = TestVehicles.BoatDefinition;
        Assert.True(sim.Get(moored).Room < 0.2f * HullRoom.Open(definition));
        Assert.Equal(float.PositiveInfinity, sim.Get(lone).Room);
    }

    [Fact]
    public void PublishingChangesNothingHashed()
    {
        var (looked, _, _) = Lake(20);
        var (plain, _, _) = Lake(20);
        using var a = looked;
        using var b = plain;

        Published(looked, 3 * HullRoom.Every);
        plain.Run(3 * HullRoom.Every);

        Assert.Equal(plain.Hash(), looked.Hash());
    }
}
