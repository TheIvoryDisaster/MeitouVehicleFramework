using System.Numerics;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Paths;

public class FarPathTests
{
    const float Land = SyntheticWorld.Land, WallTop = SyntheticWorld.WallTop;

    /// <summary>
    /// A wall across the way, 800 thick, with a gap in it: the far searches' cells are 50 and 200 units.
    /// </summary>
    static bool InWall(float x, float z) => x is >= 3000 and <= 3800 && z is not (>= 1200 and <= 2200);

    static float WithWall(float x, float z) => InWall(x, z) ? WallTop : Land;

    static Vector3 At(float x, float z) => new(x, Land, z);

    static void AssertKeepsOutOfTheWall(IEnumerable<Vector3> points)
    {
        foreach (var p in points) Assert.False(InWall(p.X, p.Z), $"{p} is in the wall");
    }

    [Fact]
    public void TheCoarseSearchFindsTheGapAndStaysOutOfTheWall()
    {
        var map = new CoarsePaths.Map(SyntheticWorld.Terrain(WithWall));

        var found = CoarsePaths.Find(map, null, At(0, 0), At(7000, 0));

        Assert.True(found.Reached);
        Assert.Contains(SyntheticWorld.Samples(found.Points, 20), p => p.X is > 3000 and < 3800);
        AssertKeepsOutOfTheWall(SyntheticWorld.Samples(found.Points, 20));
    }

    [Fact]
    public void TheCoarsePathOnOpenGroundIsNotMuchLongerThanTheStraightLine()
    {
        var map = new CoarsePaths.Map(SyntheticWorld.Terrain((_, _) => Land));

        var found = CoarsePaths.Find(map, null, At(0, 0), At(6000, 2000));

        Assert.True(found.Reached);
        Assert.True(SyntheticWorld.Length(found.Points) <= SyntheticWorld.Flat(At(0, 0), At(6000, 2000)) * 1.05f);
    }

    [Fact]
    public void TheCoarseSearchGivesTheSameWayTwice()
    {
        var first = CoarsePaths.Find(new CoarsePaths.Map(SyntheticWorld.Terrain(WithWall)), null, At(0, 0), At(7000, 0));
        var second = CoarsePaths.Find(new CoarsePaths.Map(SyntheticWorld.Terrain(WithWall)), null, At(0, 0), At(7000, 0));

        Assert.Equal(first.Points, second.Points);
    }

    [Fact]
    public void WhatAFarSearchKeepsOfTheGroundHasNoneOfItsOwnCostsSoALaterOneCostsItTheSame()
    {
        // A bank within every map's easy slope (it costs as flat ground) but steeper than this vehicle drives up: each search makes it dearer.
        const float Grade = 0.25f, ClimbLimit = 0.15f;
        var terrain = SyntheticWorld.Terrain((_, z) => Land + 5000 + Grade * z);
        var coarse = new CoarsePaths.Map(terrain);
        var fine = new GroundMap(terrain, null);
        var check = new FarCheck.Ask(10, [], [.. SyntheticWorld.AnyClimb.Select(_ => ClimbLimit)]) { Forward = Vector2.UnitX };
        Vector3 from = new(0, Land + 5000, 0), to = new(3000, Land + 5000, 0);

        var first = CoarsePaths.Find(coarse, fine, from, to, check: check);
        var kept = fine.Far.ToDictionary();
        var second = CoarsePaths.Find(coarse, fine, from, to, check: check);

        Assert.NotEmpty(kept);
        Assert.All(kept.Values, cost => Assert.Equal(1, cost, 0.01f));
        Assert.Equal(first.Points, second.Points);
    }

    [Fact]
    public void TheTripSearchFindsTheGapAndStaysOutOfTheWall()
    {
        var map = new TripPaths.Map(SyntheticWorld.Terrain(WithWall), null, null);

        var found = TripPaths.Find(map, At(0, 0), At(7000, 0), SyntheticWorld.AnyClimb, [], () => false);

        Assert.True(found.Reached);
        Assert.Contains(SyntheticWorld.Samples(found.Points, 20), p => p.X is > 3000 and < 3800);
        AssertKeepsOutOfTheWall(found.Points);
    }

    [Fact]
    public void TheTripSearchDoesNotCrossAClosedPatchOnTheOnlyWay()
    {
        var map = new TripPaths.Map(SyntheticWorld.Terrain((_, _) => Land), null, null);
        var patch = (At: new Vector2(3000, 0), Radius: 600f);

        var found = TripPaths.Find(map, At(0, 0), At(6000, 0), SyntheticWorld.AnyClimb, [patch], () => false);

        Assert.True(found.Reached);
        foreach (var p in found.Points.Skip(1).SkipLast(1))
            Assert.True(Vector2.Distance(new(p.X, p.Z), patch.At) > patch.Radius);
    }
}
