using System.Numerics;
using VehicleFramework.Display;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Display;

public class RopeObstacleTests
{
    const float Gravity = 98.1f, Frame = 1 / 60f, Radius = 0.5f, Hole = 1;

    /// <summary>
    /// A ship with a fine, raked bow, a V bottom, a narrower transom and a forecastle.
    /// </summary>
    static readonly VehicleDefinition Ship = Simulation.TestVehicles.BoatDefinition with
    {
        Size = new Vector3(80, 50, 400), Mass = 400_000, Health = 5000, Power = VehiclePower.Engine(4_000_000),
        Hull = new WaterHull
        {
            Draft = 15,
            Form = new HullForm { Deadrise = 0.2f, Entrance = 0.5f, BowRise = 0.1f, Transom = 0.6f, Sheer = [new(-200, 25), new(140, 25), new(200, 45)] },
        },
    };

    static RopeLoft Hull()
    {
        var shape = HullShape.Of(Ship);
        return RopeLoft.Of([.. shape.Vertices.Select(v => v with { Z = v.Z - shape.Shift })], shape.Triangles);
    }

    static Rope Chain() => new(24) { Radius = Radius, Clear = Hole };

    /// <summary>
    /// A hawse in the hull's plating: <paramref name="inside"/> moved out to its surface.
    /// </summary>
    static Vector3 Hawse(RopeShape hull, Vector3 inside)
    {
        hull.Out(ref inside, 0);
        return inside;
    }

    static RopeMedium Sea(params RopeObstacle[] obstacles) => new(Gravity, (_, _) => 1000, (_, _) => -200) { Obstacles = obstacles };

    /// <summary>
    /// Whether <paramref name="point"/> lies inside <paramref name="obstacle"/> or nearer to it than <paramref name="margin"/>.
    /// </summary>
    static bool Within(RopeObstacle obstacle, Vector3 point, float margin) => obstacle.Out(ref point, margin);

    /// <summary>
    /// The points of the rope that lie in the obstacle deeper than a tenth of its radius, nodes and the pieces between them (ten points each),
    /// but on its first piece (out through the hole of its hawse).
    /// </summary>
    static List<Vector3> Inside(Rope rope, RopeObstacle obstacle)
    {
        var nodes = rope.Nodes.ToArray();
        var found = new List<Vector3>();
        for (int i = 1; i + 1 < nodes.Length; i++)
            for (int k = 0; k < 10; k++)
            {
                var p = Vector3.Lerp(nodes[i], nodes[i + 1], k / 10f);
                if (Within(obstacle, p, -Radius / 10)) found.Add(p);
            }

        return found;
    }

    [Fact]
    public void BoxPushesOutOverItsNearestFace()
    {
        var box = new RopeBox(new Vector3(0, 0, 0), new Vector3(10, 4, 20));
        var p = new Vector3(4, 1, 3);

        Assert.True(box.Out(ref p, 0.5f));
        Assert.Equal(new Vector3(5.5f, 1, 3), p);
        var outside = new Vector3(6, 0, 0);
        Assert.False(box.Out(ref outside, 0.5f));
    }

    [Fact]
    public void LoftHoldsTheHullsShape()
    {
        var shape = HullShape.Of(Ship);
        var hull = new RopeObstacle(Hull(), Vector3.Zero, Quaternion.Identity);
        int faces = 0, held = 0;
        var missed = new List<string>();
        for (int t = 0; t < shape.Triangles.Length; t += 3)
        {
            var (a, b, c) = (shape.Vertices[shape.Triangles[t]], shape.Vertices[shape.Triangles[t + 1]], shape.Vertices[shape.Triangles[t + 2]]);
            var normal = Vector3.Cross(b - a, c - a);
            if (normal.LengthSquared() < 1e-6f) continue;

            // Just inside each face's middle, and well outside it.
            var middle = (a + b + c) / 3 - new Vector3(0, 0, shape.Shift);
            normal = Vector3.Normalize(normal);
            faces++;
            if (Within(hull, middle - normal * 0.5f, 0)) held++;
            else missed.Add($"{middle} n{normal}");
            Assert.False(Within(hull, middle + normal * 6, 0), $"a point 6 out of a face at {middle} is taken for the hull");
        }

        Assert.True(held >= faces * 0.99f, $"only {held} of {faces} points inside the faces are held: " + string.Join("; ", missed.Take(30)));
    }

    [Fact]
    public void ChainAcrossUnderTheHullStaysOut()
    {
        var hull = new RopeObstacle(Hull(), new Vector3(0, 0, 0), Quaternion.Identity);
        var rope = Chain();
        // A bow hawse on the starboard side, the anchor on the bed off the port bow: the straight line runs through the hull.
        var hawse = Hawse(hull.Shape, new Vector3(10, 15, 150));
        var anchor = new Vector3(-90, -150, 120);

        for (float t = 0; t < 6; t += Frame) rope.Step(Frame, hawse, anchor, 260, Sea(hull));

        Assert.Empty(Inside(rope, hull));
    }

    [Fact]
    public void StaysOutAsTheHullSwingsOverItAndAfterATeleport()
    {
        var shape = Hull();
        var rope = Chain();
        var hawseLocal = Hawse(shape, new Vector3(10, 15, 150));
        var anchor = new Vector3(60, -150, 260);
        RopeObstacle hull = default;

        // The hull swings half round on its anchor in 8 s, its bow carried over the chain to the other side.
        for (float t = 0; t < 10; t += Frame)
        {
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI * MathF.Min(1, t / 8));
            hull = new RopeObstacle(shape, Vector3.Zero, turn);
            var hawse = Vector3.Transform(hawseLocal, turn);
            rope.Step(Frame, hawse, anchor, 240, Sea(hull));
            var nodes = rope.Nodes.ToArray();
            for (int n = 1; n + 1 < nodes.Length; n++)
            {
                var p = nodes[n];
                Assert.False(Within(hull, nodes[n], -Radius / 10), $"node {n} inside the hull at {t:0.00} s: {p}, {Vector3.Distance(p, nodes[0]):0.00} from the hawse, out to {(hull.Out(ref p, 0) ? p : default)}");
            }
        }

        Assert.Empty(Inside(rope, hull));

        // Put somewhere else at once (laid again straight through the hull), then a moment to settle.
        var moved = new RopeObstacle(shape, new Vector3(5000, 0, 0), Quaternion.Identity);
        for (float t = 0; t < 1; t += Frame)
            rope.Step(Frame, moved.Position + hawseLocal, moved.Position + new Vector3(-90, -150, 120), 260, Sea(moved));

        Assert.Empty(Inside(rope, moved));
    }

    [Fact]
    public void TrailingAnchorRunsUnderTheHull()
    {
        var hull = new RopeObstacle(Hull(), Vector3.Zero, Quaternion.Identity);
        var rope = Chain();
        var hawse = Hawse(hull.Shape, new Vector3(10, 15, 150));
        var anchor = new Vector3(0, -80, 60);

        // A falling chain is as long as the straight way: kept out of the hull it runs round it.
        for (float t = 0; t < 4; t += Frame) rope.Step(Frame, hawse, anchor, Vector3.Distance(hawse, anchor), Sea(hull));

        Assert.Empty(Inside(rope, hull));
    }

    /// <summary>
    /// A flat-sided body, 20 wide, 40 high and 200 long, standing on its middle.
    /// </summary>
    static RopeObstacle Block => new(new RopeBox(Vector3.Zero, new Vector3(20, 40, 200)), Vector3.Zero, Quaternion.Identity);

    static RopeMedium Bed(RopeObstacle obstacle) => new(Gravity, (_, _) => 1000, (_, _) => -100) { Obstacles = [obstacle] };

    /// <summary>
    /// The angle between each piece and the next among the first <paramref name="count"/> (degrees).
    /// </summary>
    static IEnumerable<float> Bends(Rope rope, int count)
    {
        var nodes = rope.Nodes.ToArray();
        for (int i = 1; i < count && i + 1 < nodes.Length; i++)
        {
            float cos = Vector3.Dot(Vector3.Normalize(nodes[i] - nodes[i - 1]), Vector3.Normalize(nodes[i + 1] - nodes[i]));
            yield return MathF.Acos(Math.Clamp(cos, -1, 1)) * 180 / MathF.PI;
        }
    }

    [Fact]
    public void ASlackChainTurnsDownAtOnceAndHangsAlongThePlating()
    {
        var rope = Chain();
        Vector3 hawse = new(10, 15, 0), anchor = new(12, -100, 5);

        for (float t = 0; t < 6; t += Frame) rope.Step(Frame, hawse, anchor, 150, Bed(Block));

        var first = Vector3.Normalize(rope.Nodes[1] - rope.Nodes[0]);
        Assert.True(first.Y < -0.95f, $"the first piece leads {first}");
        Assert.All(Bends(rope, 4), b => Assert.True(b < 20, $"a bend of {b:0} degrees by the hawse"));
        // Along the side down to its bottom it lies against the plating, kept off it by its radius and no more than a link's width.
        foreach (var node in rope.Nodes[1..^1].ToArray().Where(n => n.Y is > -18 and < 13))
            Assert.InRange(node.X, 10 + Radius - 1e-3f, 10 + Radius + 0.9f);
    }

    [Fact]
    public void ASternChainOnTheMiddleLineHangsAlongTheTransom()
    {
        var rope = Chain();
        Vector3 hawse = new(0, 15, -100), anchor = new(0, -100, -104);

        for (float t = 0; t < 6; t += Frame) rope.Step(Frame, hawse, anchor, 140, Bed(Block));

        Assert.True(Vector3.Normalize(rope.Nodes[1] - rope.Nodes[0]).Y < -0.95f);
        foreach (var node in rope.Nodes[1..^1].ToArray().Where(n => n.Y is > -18 and < 13))
            Assert.InRange(node.Z, -100 - Radius - 0.9f, -100 - Radius + 1e-3f);
    }

    [Fact]
    public void ATautChainRunsStraightFromTheHawseTowardTheAnchor()
    {
        var rope = Chain();
        Vector3 hawse = new(10, 15, 0), anchor = new(150, -100, 0);
        var way = Vector3.Normalize(anchor - hawse);

        for (float t = 0; t < 4; t += Frame) rope.Step(Frame, hawse, anchor, Vector3.Distance(hawse, anchor), Bed(Block));

        Assert.True(Vector3.Dot(Vector3.Normalize(rope.Nodes[1] - rope.Nodes[0]), way) > 0.999f);
        Assert.All(Bends(rope, 23), b => Assert.True(b < 1, $"a bend of {b:0.0} degrees in a taut chain"));
    }

    [Fact]
    public void ATautChainUnderTheBodyBendsRoundItsEdgeAndNoMore()
    {
        var rope = Chain();
        // The anchor lies under the far side: the straight way runs through the body.
        Vector3 hawse = new(10, 15, 0), anchor = new(-40, -100, 0);

        for (float t = 0; t < 4; t += Frame) rope.Step(Frame, hawse, anchor, Vector3.Distance(hawse, anchor), Bed(Block));

        Assert.Empty(Inside(rope, Block));
        var first = Vector3.Normalize(rope.Nodes[1] - rope.Nodes[0]);
        Assert.True(first.Y < -0.9f, $"the first piece leads {first}, nodes {string.Join(" ", rope.Nodes[..4].ToArray())}");
    }
}
