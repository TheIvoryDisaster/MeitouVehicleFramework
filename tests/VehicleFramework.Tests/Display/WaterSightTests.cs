using System.Numerics;
using VehicleFramework.Display;
using Xunit;

namespace VehicleFramework.Tests.Display;

/// <summary>
/// A wave between the camera and a point on the water hides it (<see cref="WaterSight"/>); flat water and a wave behind it don't.
/// </summary>
public class WaterSightTests
{
    static readonly Vector3 Eye = new(300, 60, 0), Point = Vector3.Zero;

    /// <summary>
    /// Flat water with a crest <paramref name="height"/> high round x = <paramref name="at"/>.
    /// </summary>
    static Func<Vector3, float> Crest(float at, float height) => p => MathF.Abs(p.X - at) < 40 ? height : 0;

    [Fact]
    public void FlatWaterHidesNothing() => Assert.False(WaterSight.Hidden(_ => 0, Eye, Point, 4));

    [Fact]
    public void ACrestInTheWayHides() => Assert.True(WaterSight.Hidden(Crest(60, 30), Eye, Point, 4));

    [Fact]
    public void ALowCrestInTheWayDoesNot() => Assert.False(WaterSight.Hidden(Crest(60, 8), Eye, Point, 4));

    [Fact]
    public void WaterThrownOverTheCrestIsSeen() => Assert.False(WaterSight.Hidden(Crest(60, 30), Eye, Point, 32));

    [Fact]
    public void TheWaveAgainstThePointDoesNotHideIt() => Assert.False(WaterSight.Hidden(p => MathF.Abs(p.X) < 20 ? 30 : 0, Eye, Point, 4));

    [Fact]
    public void ACrestBehindThePointDoesNot() => Assert.False(WaterSight.Hidden(Crest(-60, 30), Eye, Point, 4));

    [Fact]
    public void ACameraOverTheCrestSeesThePoint() => Assert.False(WaterSight.Hidden(Crest(60, 30), new Vector3(100, 300, 0), Point, 4));
}
