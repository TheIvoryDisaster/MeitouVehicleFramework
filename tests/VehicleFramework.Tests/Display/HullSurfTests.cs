using System.Numerics;
using VehicleFramework.Display;
using VehicleFramework.Vehicles;
using Xunit;

namespace VehicleFramework.Tests.Display;

/// <summary>
/// What a wave's hit weighs by where it falls on the hull (<see cref="HullSurf.Weight"/>) and the thrown water's colour by the daylight
/// (<see cref="HullSurf.Tint"/>).
/// </summary>
public class HullSurfTests
{
    static readonly Vector3 Port = Vector3.UnitX, Starboard = -Vector3.UnitX, Ahead = Vector3.UnitZ;
    /// <summary>
    /// Waves travelling towards -x: they meet the port side, starboard is the lee.
    /// </summary>
    static readonly Vector2 Heading = new(-1, 0);

    [Fact]
    public void TheLeeOfTheWavesThrowsLittle()
    {
        Assert.Equal(1, HullSurf.Weight(Port, Ahead, 0, Heading, 0), 3);
        Assert.True(HullSurf.Weight(Starboard, Ahead, 0, Heading, 0) < 0.2f);
    }

    [Fact]
    public void AHullComingDownThrowsOnBothSidesAlike()
    {
        Assert.Equal(HullSurf.Weight(Port, Ahead, 0, Heading, 1), HullSurf.Weight(Starboard, Ahead, 0, Heading, 1), 3);
        float half = HullSurf.Weight(Starboard, Ahead, 0, Heading, 0.5f);
        Assert.InRange(half, HullSurf.Weight(Starboard, Ahead, 0, Heading, 0) + 0.3f, 0.9f);
    }

    [Fact]
    public void ThrownWaterIsWhiteByDayAndTheFoamsColourByNight()
    {
        Assert.Equal(Vector3.One, HullSurf.Tint(1));
        var night = HullSurf.Tint(0);
        Assert.True(night.X < 0.5f && night.Z > night.X);
        Assert.Equal(HullSurf.Tint(0.5f), HullSurf.Tint(0.51f));
    }

    [Fact]
    public void TheSkyIsLightThroughTheDayAndDarkOnlyWellPastSunsetAcrossMidnight()
    {
        Assert.Equal(1, VehicleSystem.SkyLight(12, 5, 23));
        Assert.Equal(1, VehicleSystem.SkyLight(23.2f, 5, 23));
        Assert.InRange(VehicleSystem.SkyLight(23.9f, 5, 23), 0.3f, 0.7f);
        Assert.InRange(VehicleSystem.SkyLight(0.1f, 5, 23), 0.2f, 0.6f);
        Assert.Equal(0, VehicleSystem.SkyLight(1, 5, 23));
        Assert.Equal(0, VehicleSystem.SkyLight(3.4f, 5, 23));
        Assert.Equal(1, VehicleSystem.SkyLight(4.8f, 5, 23));
    }
}
