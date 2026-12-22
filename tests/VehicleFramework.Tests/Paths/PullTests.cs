using System.Numerics;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Paths;

/// <summary>
/// A plan's way pulled straight (<see cref="RoutePlanner.Pull"/>): only over what the searches that found it may cross.
/// </summary>
public class PullTests
{
    const float Land = SyntheticWorld.Land + 5000, Grade = 0.3f;

    /// <summary>
    /// The points left of a way that goes round (100, 0) from (0, 0) to (200, 0), over ground rising by <paramref name="grade"/> along z.
    /// </summary>
    static int Left(float grade, float? tilt, params GroundPaths.Block[] blocks)
    {
        float Height(float x, float z) => Land + grade * z;
        Vector3 At(float x, float z) => new(x, Height(x, z), z);
        var ask = new RoutePlanner.Ask(At(0, 0), Vector2.UnitX, At(200, 0), 10, 0, SyntheticWorld.AnyClimb, null, blocks) { Tilt = tilt };
        List<Vector3> points = [At(0, 0), At(100, 100), At(200, 0)];
        List<float> costs = [1, 10, 10];

        RoutePlanner.Pull(new GroundMap(SyntheticWorld.Terrain(Height), null), ask, points, costs);

        Assert.Equal(points.Count, costs.Count);
        return points.Count;
    }

    [Fact]
    public void OpenGroundIsCutStraightAcross() => Assert.Equal(2, Left(0, null));

    [Fact]
    public void ABankLeaningMoreThanTheVehicleTakesAcrossItsWayIsNotCutAlong()
    {
        Assert.Equal(2, Left(Grade, null));
        Assert.Equal(2, Left(Grade, Grade + 0.05f));
        Assert.Equal(3, Left(Grade, Grade - 0.05f));
    }

    [Fact]
    public void AParkedVehicleTheWayGoesRoundIsNotCutThrough()
    {
        Assert.Equal(3, Left(0, null, new GroundPaths.Block(new Vector2(100, 0), 20)));
        Assert.Equal(3, Left(0, null, new GroundPaths.Block(new Vector2(100, 35), 20)));
        Assert.Equal(2, Left(0, null, new GroundPaths.Block(new Vector2(100, -60), 20)));
        // Ground only dearer, a way another is about to drive.
        Assert.Equal(3, Left(0, null, new GroundPaths.Block(new Vector2(100, 0), 20, 3)));
        Assert.Equal(2, Left(0, null, new GroundPaths.Block(new Vector2(100, 35), 20, 3)));
    }
}
