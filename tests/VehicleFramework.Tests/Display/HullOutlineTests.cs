using System.Numerics;
using VehicleFramework.Display;
using VehicleFramework.Tests.Simulation;
using VehicleFramework.Vehicles;
using Xunit;

namespace VehicleFramework.Tests.Display;

/// <summary>
/// The water line the surf and the bow spray go by (<see cref="HullOutline"/>) follows the hull's form, not its body box.
/// </summary>
public class HullOutlineTests
{
    static VehicleDefinition Formed(float entrance) => TestVehicles.BoatDefinition with
    {
        Size = new Vector3(50, 24, 220),
        Mass = 69180,
        Hull = new WaterHull { Draft = 14, Form = new HullForm { Entrance = entrance, Transom = 1 } },
    };

    [Fact]
    public void AFineBowsPointsComeInTowardTheStem()
    {
        var probes = HullOutline.Probes(Formed(0.45f));
        Assert.All(probes, p => Assert.InRange(MathF.Abs(p.At.X), 0, 25.01f));
        // Three quarters of the way along the entrance the form is under half its beam wide.
        Assert.All(probes.Where(p => p.At.Y > 85), p => Assert.True(MathF.Abs(p.At.X) < 13));
        Assert.Contains(probes, p => p.At.Y > 85);
        Assert.Contains(probes, p => MathF.Abs(p.At.X) > 24);
    }

    [Fact]
    public void ABluntBowKeepsItsBeam()
    {
        var probes = HullOutline.Probes(Formed(0));
        Assert.Contains(probes, p => p.At.Y > 100 && MathF.Abs(p.At.X) > 20);
    }

    [Fact]
    public void EveryPointFacesAwayFromTheHull()
    {
        foreach (var probe in HullOutline.Probes(Formed(0.45f)))
        {
            Assert.Equal(1, probe.Out.Length(), 3);
            if (MathF.Abs(probe.At.X) > 1) Assert.True(probe.Out.X * probe.At.X > 0);
        }
    }

    [Fact]
    public void TheBowsSidesMirrorEachOther()
    {
        var d = Formed(0.45f);
        var (port, portOut) = HullOutline.FromStem(d, -1, 12);
        var (starboard, starboardOut) = HullOutline.FromStem(d, 1, 12);
        Assert.Equal(-port.X, starboard.X, 3);
        Assert.Equal(port.Y, starboard.Y, 3);
        Assert.True(starboard.X > 0 && starboardOut.X > 0 && portOut.X < 0);
        Assert.True(starboard.Y > 90);
    }
}
