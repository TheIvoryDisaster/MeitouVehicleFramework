using Meitou.Data.World;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// The room round a hull the display brings its drawn waves to rest by (<see cref="HullRoom"/>): little beside another hull, none to speak of
/// in open water, and looked at without changing anything hashed.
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
    static VehicleViews Published(SimWorld sim, int ticks)
    {
        var views = VehicleViews.None;
        for (int i = 0; i < ticks; i++)
        {
            sim.Run(1);
            views = (VehicleViews)sim.Vehicles.Publish(sim.World)!;
        }

        return views;
    }

    [Fact]
    public void AHullBesideAnotherHasLittleRoomAndOneInOpenWaterAllItNeeds()
    {
        var (sim, lone, moored) = Lake(20);
        using var _ = sim;
        var views = Published(sim, 3 * HullRoom.Every);

        var definition = TestVehicles.BoatDefinition;
        Assert.True(views.All.Single(v => v.Id == moored).Room < 0.2f * HullRoom.Open(definition));
        Assert.Equal(float.PositiveInfinity, views.All.Single(v => v.Id == lone).Room);
    }

    [Fact]
    public void LookingAtTheRoomChangesNothingHashed()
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
