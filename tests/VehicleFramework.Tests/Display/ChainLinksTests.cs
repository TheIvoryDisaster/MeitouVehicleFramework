using System.Numerics;
using VehicleFramework.Display;

namespace VehicleFramework.Tests.Display;

public class ChainLinksTests
{
    static Vector3 Z(Quaternion q) => Vector3.Transform(Vector3.UnitZ, q);

    static Vector3 X(Quaternion q) => Vector3.Transform(Vector3.UnitX, q);

    /// <summary>
    /// A bent line: down 60 and then along the floor 60.
    /// </summary>
    static List<Vector3> Bent()
    {
        var line = new List<Vector3>();
        for (int i = 0; i <= 30; i++) line.Add(new Vector3(0, 60 - 2 * i, 0));
        for (int i = 1; i <= 30; i++) line.Add(new Vector3(2 * i, 0, 0));

        return line;
    }

    [Fact]
    public void LinksAtThePitchAlongTheLineAlternatelyTurned()
    {
        var links = new List<LinkPose>();

        ChainLinks.Lay(Bent(), 1.6f, null, 1000, links);

        Assert.Equal((int)(120 / 1.6f), links.Count);
        Assert.All(links, l => Assert.Equal(1, l.Stands));
        for (int i = 1; i < links.Count; i++)
        {
            float apart = Vector3.Distance(links[i - 1].At, links[i].At);
            // A link across the bend is nearer its neighbours than the pitch.
            Assert.InRange(apart, 1.6f * 0.7f, 1.6f + 1e-3f);
            Assert.Equal(0, Vector3.Dot(X(links[i - 1].Turn), X(links[i].Turn)), 3);
        }

        Assert.Equal(-1, Z(links[0].Turn).Y, 3);
        Assert.Equal(1, Z(links[^1].Turn).X, 3);
        Assert.Equal(0.8f, Vector3.Distance(new Vector3(0, 60, 0), links[0].At), 3);
    }

    [Fact]
    public void RollIsKeptAlongTheChain()
    {
        var links = new List<LinkPose>();

        ChainLinks.Lay(Bent(), 1, null, 1000, links, across: Vector3.UnitZ);

        // Every other link turned a quarter: the even ones keep one roll, carried round the bend.
        for (int i = 2; i < links.Count; i += 2)
            Assert.True(Vector3.Dot(X(links[i - 2].Turn), X(links[i].Turn)) > 0.99f, $"link {i} rolled");
        Assert.Equal(1, MathF.Abs(X(links[0].Turn).Z), 3);
    }

    /// <summary>
    /// A screen's sight: a unit at 100 units' distance spans 10 pixels.
    /// </summary>
    static ChainSight Sight(Vector3 eye) => new(eye, 1000);

    static List<Vector3> Away(float length) => [new(0, 0, 0), new(0, 0, length)];

    [Fact]
    public void FewerLongerAndThickerWithDistanceAndNoneFar()
    {
        var links = new List<LinkPose>();
        var eye = new Vector3(0, 0, -10);

        ChainLinks.Lay(Away(3000), 1, Sight(eye), 100000, links);

        Assert.Equal(1, links[0].Stands);
        Assert.Contains(links, l => l.Stands > 1);
        Assert.Contains(links, l => l.Stretch.X > 1);
        Assert.All(links, l => Assert.True(l.Stretch.X <= ChainLinks.MostThicken + 1e-3f));

        ChainLinks.Lay(Away(100), 1, Sight(new Vector3(0, 1e6f, 0)), 100000, links);
        Assert.Empty(links);
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(1.6f)]
    public void EveryDrawnBarIsWideEnoughOnTheScreenFromAnySide(float pitch)
    {
        var links = new List<LinkPose>();
        var eye = new Vector3(0, 0, -10);
        var sight = Sight(eye);

        ChainLinks.Lay(Away(4000), pitch, sight, 100000, links);

        // A link's bar is round: seen from any side square to the chain its width is the bar's across that side, stretched by the link's
        // x or y, whichever the view takes, so the narrower of them bounds it.
        float bar = ChainLinks.BarShare * pitch;
        foreach (var l in links)
            for (int k = 0; k < 16; k++)
            {
                float angle = k * MathF.Tau / 16;
                float across = bar * MathF.Sqrt(MathF.Pow(l.Stretch.X * MathF.Cos(angle), 2) + MathF.Pow(l.Stretch.Y * MathF.Sin(angle), 2));
                float pixels = across * sight.PixelsAt(l.At);
                Assert.True(pixels >= ChainLinks.BarPixels * 0.999f, $"a bar {pixels:0.00} px wide at {l.At.Z}");
            }
    }

    [Fact]
    public void EveryDrawnLinksNeighbourIsTurned()
    {
        var links = new List<LinkPose>();
        foreach (var line in new[] { Away(3000), Away(3000).AsEnumerable().Reverse().ToList() })
        {
            ChainLinks.Lay(line, 1, Sight(new Vector3(0, 0, -10)), 100000, links);

            int same = 0;
            for (int i = 1; i < links.Count; i++)
                if (MathF.Abs(Vector3.Dot(X(links[i - 1].Turn), X(links[i].Turn))) > 0.01f) same++;

            // At most where the stride changes going toward the eye (single links are turned by their place in the chain).
            int changes = Enumerable.Range(1, links.Count - 1).Count(i => links[i].Stands != links[i - 1].Stands);
            Assert.True(same <= changes, $"{same} neighbours turned alike, {changes} changes of stride");
            if (line[0] == Vector3.Zero) Assert.Equal(0, same);
        }
    }

    [Fact]
    public void RollIsCarriedFromFrameToFrame()
    {
        var links = new List<LinkPose>();
        // A chain hanging straight down, then leaning a little each frame through the vertical and on: its first link keeps its roll.
        Vector3? roll = ChainLinks.Lay([Vector3.Zero, new Vector3(-0.22f, -1, -0.11f) * 50], 1, null, 1000, links, Vector3.UnitX);
        for (int f = -10; f <= 10; f++)
        {
            var lean = new Vector3(f * 0.02f, -1, 0.01f * f);
            var line = new List<Vector3> { Vector3.Zero, lean * 50 };
            var was = roll;
            roll = ChainLinks.Lay(line, 1, null, 1000, links, roll);
            Assert.True(Vector3.Dot(was!.Value, roll!.Value) > 0.99f, $"the roll jumped at frame {f}");
        }
    }

    [Fact]
    public void NearLinksKeepTheirPlacesWhateverTheFarOnes()
    {
        var links = new List<LinkPose>();

        ChainLinks.Lay(Away(900), 1, Sight(new Vector3(0, 0, -10)), 100000, links);

        foreach (var l in links.Where(l => l.Stands == 1)) Assert.Equal(0.5f, l.At.Z % 1, 3);
        foreach (var l in links) Assert.Equal(0, (l.At.Z - l.Stands / 2f) % l.Stands, 3);
    }

    [Fact]
    public void HeldToTheBudget()
    {
        var links = new List<LinkPose>();

        ChainLinks.Lay(Away(500), 1, Sight(new Vector3(0, 0, -10)), 64, links);

        Assert.InRange(links.Count, 1, 64);
        // The strides were doubled to fit rather than the chain cut short.
        Assert.True(links[^1].At.Z > 400, $"the chain ends at {links[^1].At.Z}");
    }

    /// <summary>
    /// A line from its fixed end (an anchor) straight up to where it runs out (a hawse) <paramref name="length"/> over it.
    /// </summary>
    static List<Vector3> Up(float length) => [Vector3.Zero, new(0, length, 0)];

    [Fact]
    public void PaidOutALinkTravelsOnePitchFromTheHawseAndKeepsItsTurn()
    {
        List<LinkPose> before = [], after = [];
        const float pitch = 0.6f, length = 10.3f;

        ChainLinks.Lay(Up(length), pitch, null, 1000, before, Vector3.UnitX);
        ChainLinks.Lay(Up(length + pitch), pitch, null, 1000, after, Vector3.UnitX);

        Assert.Equal(before.Count + 1, after.Count);
        for (int k = 0; k < before.Count; k++)
        {
            // The same link, where it was against the anchor and turned as it was: one pitch further from the hawse.
            Assert.Equal(before[k], after[k]);
            float wasFromHawse = length - before[k].At.Y, nowFromHawse = length + pitch - after[k].At.Y;
            Assert.Equal(wasFromHawse + pitch, nowFromHawse, 3);
        }
    }

    [Theory]
    [InlineData(0.05f)]
    [InlineData(-0.05f)]
    public void PaidOutOrHauledInNothingJumpsAndLinksComeAndGoInsideTheHawse(float step)
    {
        const float pitch = 0.6f;
        List<LinkPose> was = [], now = [];
        float length = step > 0 ? 10 : 14;
        ChainLinks.Lay(Up(length), pitch, null, 1000, was, Vector3.UnitX);
        for (int n = 0; n < 80; n++)
        {
            float next = length + step;
            ChainLinks.Lay(Up(next), pitch, null, 1000, now, Vector3.UnitX);

            Assert.InRange(now.Count - was.Count, -1, 1);
            for (int k = 0; k < Math.Min(was.Count, now.Count); k++) Assert.Equal(was[k], now[k]);
            // A link comes out of the hawse (its near end where the line ends) and goes back into it whole.
            if (now.Count > was.Count) Assert.InRange(now[^1].At.Y - pitch / 2, length - 1e-3f, next + 1e-3f);
            if (now.Count < was.Count) Assert.InRange(was[^1].At.Y - pitch / 2, next - 1e-3f, length + 1e-3f);
            // The last reaches on past the hawse by less than a pitch.
            Assert.InRange(now[^1].At.Y + pitch / 2, next - 1e-3f, next + pitch + 1e-3f);

            (was, now, length) = (now, was, next);
        }
    }

    [Fact]
    public void FarLinksStayPutAsTheChainRunsOut()
    {
        List<LinkPose> was = [], now = [];
        var sight = Sight(new Vector3(0, 0, -10));
        // The anchor far off, the line running out toward the eye.
        static List<Vector3> Toward(float length) => [new(0, 0, 1500), new(0, 0, 1500 - length)];
        ChainLinks.Lay(Toward(1000), 1, sight, 100000, was);
        for (float length = 1000.25f; length < 1040; length += 0.25f)
        {
            ChainLinks.Lay(Toward(length), 1, sight, 100000, now);

            Assert.Contains(was, l => l.Stands > 1);
            for (int k = 0; k < was.Count; k++) Assert.Equal(was[k], now[k]);
            (was, now) = (now, was);
        }
    }

    [Theory]
    [InlineData(100, 1, 1)]
    [InlineData(5, 1, 1.5f)]
    [InlineData(2, 2, 3.75f)]
    [InlineData(1.25f, 4, 6)]
    [InlineData(0.1f, 0, 75)]
    public void LookByPixels(float pixels, int stride, float thicken)
    {
        var (s, t) = ChainLinks.Look(1, pixels);

        Assert.Equal(stride, s);
        Assert.Equal(thicken, t, 3);
    }
}
