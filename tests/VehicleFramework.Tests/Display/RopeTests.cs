using System.Numerics;
using VehicleFramework.Display;

namespace VehicleFramework.Tests.Display;

public class RopeTests
{
    const float Gravity = 98.1f, Frame = 1 / 60f;

    static RopeMedium Air => new(Gravity, null, null);

    static RopeMedium Sea(float surface, float floor) => new(Gravity, (_, _) => surface, (_, _) => floor);

    static float Measured(Rope rope)
    {
        var nodes = rope.Nodes;
        float total = 0;
        for (int i = 1; i < nodes.Length; i++) total += Vector3.Distance(nodes[i - 1], nodes[i]);

        return total;
    }

    static void Run(Rope rope, float seconds, Vector3 from, Vector3 to, float length, RopeMedium medium, float frame = Frame)
    {
        for (float t = 0; t < seconds; t += frame) rope.Step(frame, from, to, length, medium);
    }

    /// <summary>
    /// The greatest distance of a node from the straight line between the ends.
    /// </summary>
    static float OffLine(Rope rope)
    {
        var nodes = rope.Nodes;
        var (a, b) = (nodes[0], nodes[^1]);
        var way = Vector3.Normalize(b - a);
        float most = 0;
        foreach (var p in nodes)
        {
            var d = p - a;
            most = MathF.Max(most, (d - way * Vector3.Dot(d, way)).Length());
        }

        return most;
    }

    [Fact]
    public void HangingKeepsItsLengthAndEndsAndSags()
    {
        var rope = new Rope(20);
        Vector3 from = new(0, 100, 0), to = new(100, 100, 0);

        Run(rope, 10, from, to, 150, Air);

        Assert.Equal(from, rope.Nodes[0]);
        Assert.Equal(to, rope.Nodes[^1]);
        Assert.InRange(Measured(rope), 150 * 0.98f, 150 * 1.02f);
        // A catenary of 150 over 100 sags about 46 under its ends.
        Assert.InRange(rope.Nodes[10].Y, 100 - 55, 100 - 35);
    }

    [Fact]
    public void SlackLiesOnTheFloor()
    {
        var rope = new Rope(20);
        Vector3 from = new(0, 50, 0), to = new(60, 0, 0);

        Run(rope, 15, from, to, 200, Sea(surface: 60, floor: 0));

        Assert.All(rope.Nodes.ToArray(), p => Assert.True(p.Y >= -1e-3f, $"node under the floor at {p.Y}"));
        int lying = rope.Nodes.ToArray().Count(p => p.Y < 0.5f);
        Assert.True(lying >= 5, $"only {lying} nodes lie on the floor");
        Assert.InRange(Measured(rope), 200 * 0.97f, 200 * 1.02f);
    }

    [Fact]
    public void StraightWhenTaut()
    {
        var rope = new Rope(20);
        Vector3 from = new(0, 80, 0), to = new(120, 0, 40);
        float span = Vector3.Distance(from, to);

        Run(rope, 5, from, to, span, Sea(surface: 60, floor: -10));

        Assert.True(OffLine(rope) < 0.02f * span, $"off the line by {OffLine(rope)}");
    }

    [Fact]
    public void ShorterThanItsEndsStretchesStraight()
    {
        var rope = new Rope(20);
        Vector3 from = new(0, 0, 0), to = new(100, 0, 0);

        Run(rope, 2, from, to, 50, Air);

        Assert.Equal(100, rope.Length, 3);
        Assert.True(OffLine(rope) < 2, $"off the line by {OffLine(rope)}");
    }

    [Fact]
    public void StableWithLongFrames()
    {
        var rope = new Rope(20);
        Vector3 from = new(0, 100, 0), to = new(80, 0, 0);

        Run(rope, 30, from, to, 200, Sea(surface: 60, floor: 0), frame: 2.5f);

        Assert.All(rope.Nodes.ToArray(), p => Assert.True(float.IsFinite(p.X + p.Y + p.Z)));
        Assert.InRange(Measured(rope), 200 * 0.95f, 200 * 1.05f);
    }

    [Fact]
    public void AnEndTeleportedLaysItAgain()
    {
        var rope = new Rope(20);
        Run(rope, 3, new Vector3(0, 100, 0), new Vector3(50, 0, 0), 150, Sea(60, 0));

        Vector3 from = new(5000, 100, 5000), to = new(5050, 0, 5000);
        rope.Step(Frame, from, to, 150, Sea(60, 0));

        Assert.All(rope.Nodes.ToArray(), p => Assert.True(Vector3.Distance(p, from) <= 150 + 1, $"node left behind at {p}"));
        Run(rope, 3, from, to, 150, Sea(60, 0));
        Assert.InRange(Measured(rope), 150 * 0.97f, 150 * 1.02f);
    }

    /// <summary>
    /// A chain come into view is laid anew: from its first frame it lies as it would have by then, with no piece pressed together to spring
    /// apart (the rope flew up over its hawse and about for seconds), whatever its slack and the bed's slope.
    /// </summary>
    [Theory]
    [InlineData(20, 0, false)]
    [InlineData(100, 0, true)]
    [InlineData(200, 0, false)]
    [InlineData(280, 0, true)]
    [InlineData(100, 0.3f, true)]
    [InlineData(100, -0.3f, false)]
    [InlineData(200, 0.3f, false)]
    public void LaidWithSlackItLiesStillFromTheStart(float reach, float slope, bool hull)
    {
        const float Length = 290, Hawse = 15;
        float Bed(float x, float z) => -60 + slope * (z - reach);
        var rope = new Rope(24) { Radius = 0.5f, Clear = 2 };
        Vector3 from = new(0, Hawse, 1), to = new(10, -60, reach);
        var sea = new RopeMedium(Gravity, (_, _) => 0, Bed)
        {
            Obstacles = hull ? [new RopeObstacle(new RopeBox(new Vector3(0, 10, -200), new Vector3(160, 50, 400)), Vector3.Zero, Quaternion.Identity)] : [],
        };

        rope.Step(Frame, from, to, Length, sea);

        for (float t = 0; t < 4; t += Frame)
        {
            var was = rope.Nodes.ToArray();
            rope.Step(Frame, from, to, Length, sea);
            float speed = rope.Nodes.ToArray().Zip(was).Max(p => Vector3.Distance(p.First, p.Second)) / Frame;
            float highest = rope.Nodes.ToArray().Max(p => p.Y);
            Assert.True(speed < 60, $"{speed:0} units/s at {t:0.00} s");
            Assert.True(highest <= MathF.Max(Hawse, Bed(0, from.Z)) + 1, $"up at {highest:0} at {t:0.00} s");
        }

        Assert.InRange(Measured(rope), Length * 0.97f, Length * 1.03f);
    }

    [Theory]
    [InlineData(100, 0)]
    [InlineData(20, 0)]
    [InlineData(100, 60)]
    public void LaidHangingFreeItHangsStillFromTheStart(float apart, float drop)
    {
        var rope = new Rope(20);
        Vector3 from = new(0, 500, 0), to = new(apart, 500 - drop, 0);

        rope.Step(Frame, from, to, 150, Air);

        for (float t = 0; t < 4; t += Frame)
        {
            rope.Step(Frame, from, to, 150, Air);
            Assert.All(rope.Nodes.ToArray(), p => Assert.True(p.Y <= from.Y + 1, $"up at {p.Y - from.Y:0} over its end at {t:0.00} s"));
        }
    }

    [Fact]
    public void WaterDampsTheSwing()
    {
        float Swinging(RopeMedium medium)
        {
            var rope = new Rope(20);
            Run(rope, 0.1f, new Vector3(0, 100, 0), new Vector3(0, 100, 80), 120, medium);
            // Swung by its ends moving a long way at once, then left.
            Run(rope, 0.3f, new Vector3(25, 100, 0), new Vector3(25, 100, 80), 120, medium);
            Run(rope, 4, new Vector3(25, 100, 0), new Vector3(25, 100, 80), 120, medium);
            var was = rope.Nodes.ToArray();
            rope.Step(Frame, new Vector3(25, 100, 0), new Vector3(25, 100, 80), 120, medium);
            return rope.Nodes.ToArray().Zip(was).Max(p => Vector3.Distance(p.First, p.Second)) / Frame;
        }

        float air = Swinging(Air), water = Swinging(Sea(surface: 1000, floor: -1000));

        Assert.True(water < air / 4, $"water {water} against air {air} units/s");
    }

    [Fact]
    public void PausedStaysPutHoweverManyFramesAndGoesOnAsItWas()
    {
        var rope = new Rope(20);
        var water = Sea(surface: 1000, floor: 0);
        Vector3 from = new(0, 100, 0), to = new(60, 100, 0);
        // Swinging hard as the game is paused: dropped from a straight line.
        Run(rope, 0.2f, from, to, 120, water);
        var was = rope.Nodes.ToArray();
        float length = rope.Length;

        for (int f = 0; f < 600; f++) rope.Step(0, from, to, 120, water);

        Assert.Equal(was, rope.Nodes.ToArray());
        Assert.Equal(length, rope.Length);

        // Resumed, it goes on with the speed it had: its next step is the one it would have taken.
        var unpaused = new Rope(20);
        Run(unpaused, 0.2f, from, to, 120, water);
        rope.Step(Frame, from, to, 120, water);
        unpaused.Step(Frame, from, to, 120, water);
        Assert.Equal(unpaused.Nodes.ToArray(), rope.Nodes.ToArray());
    }

    [Fact]
    public void AnEndMovedOnceAsTheGamePausesCarriesTheRopeOnceAndNoMore()
    {
        // At anchor on waves, the anchor on the bed; as the game pauses the engine shows the ticks it ran ahead at once, so the hawse is drawn
        // a little further on in that frame and then stays there while no time passes.
        var rope = new Rope(20);
        var sea = Sea(surface: 0, floor: -100);
        Vector3 anchor = new(0, -100, -40), from = new(0, 10, 0);
        for (float t = 0; t < 3; t += Frame) rope.Step(Frame, from + new Vector3(3 * MathF.Sin(2 * t), 0, 0), anchor, 140, sea);
        from += new Vector3(3 * MathF.Sin(6), 0, 0);
        var moved = from + new Vector3(1.5f, 0.3f, 0);
        var was = rope.Nodes.ToArray();

        rope.Step(0, moved, anchor, 140, sea);
        var paused = rope.Nodes.ToArray();
        Assert.Equal(moved, paused[0]);
        for (int i = 0; i < was.Length; i++)
            Assert.True(Vector3.Distance(paused[i], was[i]) <= Vector3.Distance(moved, from) + 1e-3f, $"node {i} moved {Vector3.Distance(paused[i], was[i]):0.00}");

        for (int f = 0; f < 120; f++)
        {
            rope.Step(0, moved, anchor, 140, sea);
            Assert.True(paused.AsSpan().SequenceEqual(rope.Nodes), $"the rope moved on in paused frame {f}");
        }
    }

    [Theory]
    [InlineData(1 / 30f)]
    [InlineData(0.1f)]
    [InlineData(0.2f)]
    public void AtAFasterGameItKeepsUpWithItsEnds(float frame)
    {
        // A frame's game seconds at a speed of 2 or 3: an end moving 150 units/s, the rope round nothing, its nodes within its reach.
        var rope = new Rope(24);
        var water = Sea(surface: 1000, floor: -500);
        for (float t = 0; t < 20; t += frame)
        {
            Vector3 from = new(0, 0, 150 * t), to = new(0, -100, 150 * t - 30);
            rope.Step(frame, from, to, 140, water);
            Assert.All(rope.Nodes.ToArray(), p => Assert.True(float.IsFinite(p.X + p.Y + p.Z)));
            Assert.All(rope.Nodes.ToArray(), p => Assert.True(Vector3.Distance(p, from) <= 141 && Vector3.Distance(p, to) <= 141, $"a node left behind at {p}"));
        }

        Assert.InRange(Measured(rope), 140 * 0.97f, 140 * 1.03f);
    }

    [Fact]
    public void TautnessDrawsTheChainIn()
    {
        Vector3 hawse = new(0, 50, 0), shackle = new(30, 0, 40);

        Assert.Equal(120, AnchorDrawing.Taut(hawse, shackle, 120, 0), 3);
        Assert.Equal(Vector3.Distance(hawse, shackle), AnchorDrawing.Taut(hawse, shackle, 120, 1), 3);
        Assert.Equal(Vector3.Distance(hawse, shackle), AnchorDrawing.Taut(hawse, shackle, 10, 0), 3);
    }
}
