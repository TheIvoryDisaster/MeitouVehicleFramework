using System.Numerics;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Definitions;

/// <summary>
/// A ramp at each side of the deck: its plate, free edge and gate are a back ramp's turned about its hinge, a front ramp's as they were, and a
/// sliding plate's telescoping sections as drawn.
/// </summary>
public class RampSideTests
{
    const float Tolerance = 1e-3f;
    static readonly Vector3 Hinge = new(30, 5, 4);

    static void Near(Vector3 expected, Vector3 actual) => Assert.True(Vector3.Distance(expected, actual) < Tolerance, $"{expected} vs {actual}");

    static RampDefinition Sliding(RampSide side) =>
        new(Hinge, 40, 60) { Side = side, Slides = true, Lowered = 0.35f, Gate = new RampGate(8) { Sink = 9, Thickness = 2 } };

    static RampDefinition Tilting(RampSide side) => new(Hinge, 40, 60) { Side = side, Lowered = 0.5f };

    /// <summary>
    /// A point of a back ramp's frame (relative to its hinge) turned about the hinge by <paramref name="yaw"/>.
    /// </summary>
    static Vector3 Turned(Vector3 back, float yaw) => Hinge + Vector3.Transform(back - Hinge, Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw));

    public static TheoryData<RampSide> Sides => [RampSide.Back, RampSide.Front, RampSide.Port, RampSide.Starboard];

    [Theory]
    [MemberData(nameof(Sides))]
    public void EverySidesPlateEdgeAndGateAreTheBackRampsTurnedAboutTheHinge(RampSide side)
    {
        foreach (var make in new Func<RampSide, RampDefinition>[] { Sliding, Tilting })
        {
            var back = make(RampSide.Back);
            var ramp = make(side);
            foreach (float lowered in (ReadOnlySpan<float>)[0, 0.1f, 0.3f, 0.6f, 0.8f, 1])
            {
                Near(Turned(back.Edge(lowered, 0.2f), ramp.Yaw), ramp.Edge(lowered, 0.2f));
                Near(Turned(back.Plate(lowered, 0.2f).Origin, ramp.Yaw), ramp.Plate(lowered, 0.2f).Origin);
                if (back.GateAt(lowered) is { } gate) Near(Turned(gate, ramp.Yaw), ramp.GateAt(lowered)!.Value);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Sides))]
    public void ItsWayOutAndHingeLineAreAtRightAnglesWithUpBetweenThem(RampSide side)
    {
        var ramp = Tilting(side);

        Near(Vector3.UnitY, Vector3.Cross(ramp.Across, ramp.Outward));
        Near(Vector3.Normalize((ramp.Edge(1, 1) - Hinge) with { Y = 0 }), ramp.Outward);
    }

    [Fact]
    public void APortRampLowersOutwardsToPlusXAndAStarboardOneToMinusX()
    {
        Assert.True(Tilting(RampSide.Port).Edge(1, 1).X > Hinge.X + 40);
        Assert.True(Tilting(RampSide.Starboard).Edge(1, 1).X < Hinge.X - 40);
        Near(Vector3.UnitX, Tilting(RampSide.Port).Outward);
        Near(-Vector3.UnitX, Tilting(RampSide.Starboard).Outward);
    }

    [Fact]
    public void AFrontRampIsWhereItWasBeforeSides()
    {
        // Worked out from the plate's rule by hand: a 20 long plate lowered 0.5 rad from (0, 5, 18), forward.
        var tilting = new RampDefinition(new Vector3(0, 5, 18), 10, 20) { AtFront = true };
        Near(new Vector3(0, 5 - 20 * MathF.Sin(0.5f), 18 + 20 * MathF.Cos(0.5f)), tilting.Edge(1, 1));

        // A bow ramp sliding out a third of its way after its gate (no tilt yet) and its gate at the hinge.
        var sliding = new RampDefinition(new Vector3(0, 15.2f, 200), 90, 140) { AtFront = true, Slides = true, Lowered = 0.45f,
            Gate = new RampGate(11.8f) { Sink = 16 } };
        Near(new Vector3(0, 15.2f, 200 - 140 * 2 / 3f), sliding.Plate(0.15f + 0.45f / 3, 0.3f).Origin);
        Near(new Vector3(0, 15.2f, 200 + 140 / 3f), sliding.Edge(0.15f + 0.45f / 3, 0.3f));
        Near(new Vector3(0, 15.2f, 201), sliding.GateAt(0)!.Value);
        Assert.Equal(RampSide.Front, sliding.Side);
        Assert.Equal(1, sliding.Out);
        Assert.Equal("front", sliding.Id);
    }

    [Fact]
    public void ARampsIdIsItsSidesUnlessGivenAndAtFrontSetsTheSide()
    {
        Assert.Equal("back", new RampDefinition(Hinge, 1, 1).Id);
        Assert.Equal("starboard", Tilting(RampSide.Starboard).Id);
        Assert.Equal("left", (Tilting(RampSide.Port) with { Id = "left" }).Id);
        Assert.Equal(RampSide.Port, (Tilting(RampSide.Port) with { AtFront = false }).Side);
        Assert.Equal(RampSide.Front, (Tilting(RampSide.Port) with { AtFront = true }).Side);
    }

    [Fact]
    public void OneRampIsTheVehiclesOnlyRampAndItsFirst()
    {
        var one = Tilting(RampSide.Back);
        var car = TestVehicles.Car() with { Ramp = one };

        Assert.Equal([one], car.Ramps);
        Assert.Same(one, (car with { Ramps = [one, Tilting(RampSide.Port)] }).Ramp);
        Assert.Empty((car with { Ramp = null }).Ramps);
    }

    static readonly RampExtension Telescope = new("inner.mesh", 88);
    const float Length = 160;

    [Fact]
    public void StowedBothSectionsLieInTheSlotEndingAtTheHinge()
    {
        var (outer, inner) = Telescope.Sections(0, Length);

        Assert.Equal((-88f, 0f), outer);
        Assert.Equal((-80f, 0f), inner);
    }

    [Fact]
    public void FullyOutTheSectionsReachTheRampsLengthOverlappingByTheirOverlap()
    {
        var (outer, inner) = Telescope.Sections(Length, Length);

        Assert.Equal((72f, 160f), outer);
        Assert.Equal((0f, 80f), inner);
        Assert.Equal(Telescope.Overlap, inner.To - outer.From, 3);
    }

    [Fact]
    public void AsTheyExtendTheOuterTipIsTheExtensionAndOnceTheInnerIsOutTheyCoverThePlateWithNoGap()
    {
        for (float e = 0; e <= Length; e += 0.5f)
        {
            var (outer, inner) = Telescope.Sections(e, Length);

            Assert.Equal(e, outer.To, 3);
            Assert.True(inner.To <= outer.To + 1e-4f);
            Assert.InRange(inner.From, -80 - 1e-4f, 1e-4f);
            Assert.Equal(88, outer.To - outer.From, 3);
            Assert.Equal(80, inner.To - inner.From, 3);
            if (e >= 80) Assert.True(inner.From <= 1e-4f && inner.To >= outer.From, $"a gap at {e}");
        }
    }

    [Fact]
    public void ASlidingPlateExtendsOverItsSlideAndAPlateThatOnlyTiltsIsAlwaysOut()
    {
        var ramp = Sliding(RampSide.Port);

        Assert.Equal(0, ramp.Extended(ramp.GateEnd), 3);
        Assert.Equal(60, ramp.Extended(ramp.TiltStart), 3);
        Assert.Equal(60, ramp.Extended(1), 3);
        Assert.Equal(60, Tilting(RampSide.Port).Extended(0), 3);
    }

    /// <summary>
    /// A car with a deck 40 wide and 100 long at 3 and a ramp at each side.
    /// </summary>
    static VehicleDefinition Decked() => TestVehicles.Car() with
    {
        Size = new Vector3(44, 6, 104),
        Deck = new DeckDefinition(new Vector2(-20, -50), new Vector2(20, 50), 3),
        Ramps =
        [
            new RampDefinition(new Vector3(21, 2.5f, 0), 40, 30) { Side = RampSide.Port, Slides = true, Lowered = 0.3f },
            new RampDefinition(new Vector3(-21, 2.5f, 0), 40, 30) { Side = RampSide.Starboard, Slides = true, Lowered = 0.3f },
        ],
    };

    [Fact]
    public void AVehicleWithARampAtEachSideHasNoProblem() => Assert.Null(Decked().Problem());

    public static TheoryData<string, Func<VehicleDefinition, VehicleDefinition>> BrokenRamps => new()
    {
        { "two ramps of one id", d => d with { Ramps = [d.Ramps[0], d.Ramps[1] with { Id = "port" }] } },
        { "a side ramp off its edge", d => d with { Ramps = [d.Ramps[0] with { Hinge = new Vector3(10, 2.5f, 0) }, d.Ramps[1]] } },
        { "a side ramp wider than the deck is long", d => d with { Ramps = [d.Ramps[0] with { Width = 140 }, d.Ramps[1]] } },
        { "a side ramp and no deck", d => d with { Deck = null } },
        { "sections on a ramp that does not slide", d => d with { Ramps = [d.Ramps[0] with { Slides = false, Extension = new RampExtension("m", 20) }, d.Ramps[1]] } },
        { "an outer section as long as the ramp", d => d with { Ramps = [d.Ramps[0] with { Extension = new RampExtension("m", 30) }, d.Ramps[1]] } },
        { "an outer section no longer than the overlap", d => d with { Ramps = [d.Ramps[0] with { Extension = new RampExtension("m", 8) }, d.Ramps[1]] } },
        { "a negative overlap", d => d with { Ramps = [d.Ramps[0] with { Extension = new RampExtension("m", 20) { Overlap = -1 } }, d.Ramps[1]] } },
        { "a second ramp of no width", d => d with { Ramps = [d.Ramps[0], d.Ramps[1] with { Width = 0 }] } },
    };

    [Theory]
    [MemberData(nameof(BrokenRamps))]
    public void AWronglyMadeRampIsRefusedWithAMessage(string wrong, Func<VehicleDefinition, VehicleDefinition> spoil)
    {
        Assert.False(string.IsNullOrWhiteSpace(spoil(Decked()).Problem()), wrong);
    }

    [Fact]
    public void AnEndRampNeedsNoDeckAsBefore()
    {
        Assert.Null((TestVehicles.Boat() with { Ramp = new RampDefinition(new Vector3(0, 1, 30), 8, 6) { AtFront = true } }).Problem());
    }
}
