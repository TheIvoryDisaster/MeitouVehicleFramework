using System.Numerics;
using Meitou.Modding;
using VehicleFramework.Display;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Display;

/// <summary>
/// A chain's set of meshes as <see cref="AnchorDrawing"/> hands it frame by frame over a recorded drop and haul: the engine makes a set's
/// instances again (and fades them in over half a second) when its list changes or it was not handed for a frame, so the list must stay the
/// same and be handed every frame, and a chain on the screen must show links whatever the frame's budget left.
/// </summary>
public class AnchorChainSetTests
{
    const float Pitch = 1, Fps = 60, Bed = -100;
    static readonly RopeObstacle Hull = new(new RopeBox(Vector3.Zero, new Vector3(20, 30, 200)), Vector3.Zero, Quaternion.Identity);
    static readonly Vector3 Hawse = new(10.5f, 12, 80), Inward = -Vector3.UnitX;

    /// <summary>
    /// A frame of the recording: the anchor's view, whether it is on the screen, the pixels a unit spans there and the budget left to it.
    /// </summary>
    readonly record struct Frame(AnchorView View, bool InView, float Pixels, int Left);

    /// <summary>
    /// Hanging under its hawse (a ship's anchor flat against the side) or back up its pipe (its shackle 16 units in, its back toward it).
    /// </summary>
    public static TheoryData<bool> Layouts => [true, false];

    [Theory]
    [MemberData(nameof(Layouts))]
    public void ItsSetIsTheSameAndHandedEveryFrameAndShowsLinksOnTheScreenWhateverTheBudget(bool under)
    {
        var (stowed, back) = under ? (Hawse - new Vector3(0, 1.5f, 0), Vector3.UnitY) : (Hawse + new Vector3(0, 13, -9.5f), Vector3.Normalize(new Vector3(0, 13, -9.5f)));
        var medium = new RopeMedium(VehiclePhysics.Gravity, (_, _) => 0, (_, _) => Bed);
        var drawn = new AnchorDrawing.Drawn();
        List<Vector3> line = [];
        List<LinkPose> links = [];
        List<ModMesh> meshes = [];
        string[]? first = null;
        double clock = 0;
        int frame = 0;
        foreach (var f in Recording(stowed))
        {
            clock += 1 / Fps;
            var use = AnchorDrawing.Use(f.View, f.InView, Pitch, f.Pixels);
            Assert.True(use is not null, $"frame {frame} ({f.View.Phase}, out {f.View.Out:0.00}): the chain's set was not handed");

            var c = new AnchorDrawing.Chain("chain", drawn, "link.mesh", Pitch, 1, use!.Value, Hawse, f.View.Position, f.View.Chain,
                f.View.Tension, Vector3.UnitZ, back, Inward, Hull, 60);
            var sight = new ChainSight(Hawse + new Vector3(60, 0, 0), f.Pixels * 60);
            AnchorDrawing.Lay(c, sight, medium, 1 / Fps, clock, AnchorDrawing.Share(f.Left), line, links);
            AnchorDrawing.Set(c, links, meshes);

            var names = meshes.Select(m => m.Mesh).ToArray();
            first ??= names;
            Assert.True(first.SequenceEqual(names), $"frame {frame} ({f.View.Phase}): the set changed from {first.Length} to {names.Length} meshes");
            int shown = meshes.Count(m => new Vector3(m.Transform.M11, m.Transform.M12, m.Transform.M13).Length() > 10 * AnchorDrawing.Gone);
            if (use != AnchorDrawing.ChainUse.Hidden)
                Assert.True(shown > 0, $"frame {frame} ({f.View.Phase}, out {f.View.Out:0.00}, budget {f.Left}): on the screen with no link");

            frame++;
        }
    }

    [Theory]
    [MemberData(nameof(Layouts))]
    public void StowedItsRunGoesFromTheShackleIntoTheHawseOrOnUpItsPipe(bool under)
    {
        var (stowed, back) = under ? (Hawse - new Vector3(0, 1.5f, 0), Vector3.UnitY) : (Hawse + new Vector3(0, 13, -9.5f), Vector3.Normalize(new Vector3(0, 13, -9.5f)));
        List<Vector3> line = [];
        AnchorDrawing.StowedRun(stowed, Hawse, back, Inward, Pitch, line);

        Assert.Equal(stowed, line[0]);
        if (under)
        {
            // Up to the hawse and on into the hull, not up along the plating.
            Assert.Equal(Hawse, line[1]);
            Assert.True(line[^1].X < Hawse.X - Pitch / 2 && MathF.Abs(line[^1].Y - Hawse.Y) < 1e-3f);
        }
        else
        {
            // Away from the hawse, up the pipe, a few links.
            Assert.True(Vector3.Distance(line[^1], Hawse) > Vector3.Distance(stowed, Hawse));
            Assert.InRange(Vector3.Distance(line[^1], stowed), 2 * Pitch, 4 * Pitch);
        }
    }

    /// <summary>
    /// A frame of 0.8 s (a hitch, or a shorter one at a faster game) leaves a chain on the screen in its shape; off the screen as long, it is
    /// laid again.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALongFrameLeavesItsShape(bool shown)
    {
        const float hitch = 0.8f;
        var medium = new RopeMedium(VehiclePhysics.Gravity, (_, _) => 0, (_, _) => Bed);
        var sight = new ChainSight(Hawse + new Vector3(60, 0, 0), 18 * 60);

        // The chain on the swing as its hawse moves on, after a hitch or a while away; "forget": its shape taken from it before.
        Vector3[] After(bool? forget)
        {
            var drawn = new AnchorDrawing.Drawn();
            var chain = new AnchorDrawing.Chain("chain", drawn, "link.mesh", Pitch, 1, AnchorDrawing.ChainUse.Hanging, Hawse,
                new Vector3(60, Bed, 100), 180, 0, Vector3.UnitZ, Vector3.UnitY, Inward, Hull, 60);
            List<Vector3> line = [];
            List<LinkPose> links = [];
            double clock = 0;
            void Step(float seconds) => AnchorDrawing.Lay(chain, sight, medium, seconds, clock += seconds, AnchorDrawing.MostPerChain, line, links);

            for (int i = 0; i < 60; i++) Step(1 / Fps);
            for (int i = 0; i < 20; i++)
            {
                chain = chain with { Hawse = chain.Hawse + new Vector3(0, 0, 1.5f) };
                Step(1 / Fps);
            }

            if (!shown) clock += hitch;
            if (forget is { } gone)
            {
                if (gone) drawn.Rope.Forget();
                drawn.Stepped = clock;
            }

            Step(shown ? hitch : 1 / Fps);
            return [.. line];
        }

        Vector3[] kept = After(false), laid = After(true);
        Assert.True(kept.Zip(laid).Max(p => Vector3.Distance(p.First, p.Second)) > 1, "a chain laid again looks the same here");
        Assert.Equal(shown ? kept : laid, After(null));
    }

    /// <summary>
    /// Stowed; let go, running out of its place; falling to the bed (off the screen a while, then too far for its links to show, then the
    /// frame's budget spent on nearer chains); down; weighed, heaved and hauled up; running back into its place; stowed again.
    /// </summary>
    static IEnumerable<Frame> Recording(Vector3 stowed)
    {
        int t = 0;
        Frame At(AnchorPhase phase, Vector3 at, float chain, float tension, float out_)
        {
            bool inView = t is < 200 or > 260;
            float pixels = t is > 300 and < 340 ? 1 : 18;
            int left = t is > 400 and < 500 ? 0 : AnchorDrawing.MostPerFrame;
            t++;
            return new Frame(new AnchorView(phase, at, Quaternion.Identity, Hawse, chain, tension, out_), inView, pixels, left);
        }

        for (int i = 0; i < 30; i++) yield return At(AnchorPhase.Stowed, stowed, 0, 0, 0);
        for (int i = 0; i < 10; i++) yield return At(AnchorPhase.Waiting, stowed, 0, 0, 0);
        int run = (int)MathF.Ceiling(Vector3.Distance(stowed, Hawse) / 20 * Fps);
        for (int i = 1; i < run; i++) yield return At(AnchorPhase.Falling, Vector3.Lerp(stowed, Hawse, i / (float)run), 0, 0, i / (float)run);
        for (float y = Hawse.Y; y > Bed; y -= 12 / Fps)
            yield return At(AnchorPhase.Falling, Hawse with { Y = y }, Hawse.Y - y, 0, 1);
        var down = Hawse with { Y = Bed };
        for (int i = 0; i < 120; i++) yield return At(AnchorPhase.Down, down, 140, 0.2f, 1);
        for (int i = 0; i < 60; i++) yield return At(AnchorPhase.Heaving, down, 140 - i / Fps * 20, 0.6f, 1);
        for (float y = Bed; y < Hawse.Y; y += 20 / Fps)
            yield return At(AnchorPhase.Hauling, Hawse with { Y = y }, Hawse.Y - y, 1, 1);
        for (int i = run - 1; i > 0; i--) yield return At(AnchorPhase.Hauling, Vector3.Lerp(stowed, Hawse, i / (float)run), 0, 0, i / (float)run);
        for (int i = 0; i < 30; i++) yield return At(AnchorPhase.Stowed, stowed, 0, 0, 0);
    }
}
