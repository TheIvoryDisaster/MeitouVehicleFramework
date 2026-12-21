using System.Numerics;
using VehicleFramework.Display;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Display;

public class PartMotionTests
{
    const float Tolerance = 1e-4f;
    static readonly Vector3 Pivot = new(1, 2, 3), Offset = new(4, 2, 7);

    static VehiclePart Part(Quaternion? rotation = null) => new("mesh") { Offset = Offset, Rotation = rotation ?? Quaternion.Identity };

    static PartMotion Turning(Vector3? axis = null, float turn = MathF.PI / 2) =>
        new(PartInput.Steer) { Pivot = Pivot, Axis = axis ?? Vector3.UnitY, Turn = turn };

    static void AssertSame(Vector3 expected, Vector3 actual) => Assert.True(Vector3.Distance(expected, actual) < Tolerance, $"{actual} is not {expected}");

    static float AngleBetween(Quaternion a, Quaternion b) => 2 * MathF.Acos(Math.Min(1, MathF.Abs(Quaternion.Dot(a, b))));

    [Fact]
    public void AMotionAtInputZeroLeavesThePartWhereItsOffsetAndRotationSayItIs()
    {
        var part = Part(Quaternion.CreateFromYawPitchRoll(0.4f, 0.2f, 0.1f));
        var motion = Turning() with { Slide = new Vector3(0, 0, 5) };

        var (turn, origin) = VehicleDrawing.Moved(part, motion, 0);

        AssertSame(part.Offset, origin);
        Assert.True(AngleBetween(part.Rotation, turn) < Tolerance);
    }

    [Theory]
    [InlineData(0.25f)]
    [InlineData(1f)]
    [InlineData(-2.3f)]
    public void ATurnSwingsTheOriginRoundThePivotAtTheSameDistanceAndInTheSamePlane(float value)
    {
        var (_, origin) = VehicleDrawing.Moved(Part(), Turning(), value);

        Assert.Equal(Vector3.Distance(Offset, Pivot), Vector3.Distance(origin, Pivot), Tolerance);
        Assert.Equal(Offset.Y, origin.Y, Tolerance);
    }

    [Fact]
    public void ATurnTurnsThePartByTheInputTimesTheTurn()
    {
        var part = Part(Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.3f));

        var (turn, _) = VehicleDrawing.Moved(part, Turning(Vector3.UnitY, 0.5f), 1.2f);

        var expected = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.6f) * part.Rotation;
        Assert.True(AngleBetween(expected, turn) < Tolerance);
    }

    [Fact]
    public void AnAxisNeedNotBeOfUnitLength()
    {
        var (turnLong, originLong) = VehicleDrawing.Moved(Part(), Turning(new Vector3(0, 5, 0)), 0.7f);
        var (turnUnit, originUnit) = VehicleDrawing.Moved(Part(), Turning(Vector3.UnitY), 0.7f);

        AssertSame(originUnit, originLong);
        Assert.True(AngleBetween(turnUnit, turnLong) < Tolerance);
    }

    [Fact]
    public void APartAtThePivotTurnsInPlace()
    {
        var part = new VehiclePart("mesh") { Offset = Pivot };

        var (_, origin) = VehicleDrawing.Moved(part, Turning(), 1.7f);

        AssertSame(Pivot, origin);
    }

    [Fact]
    public void ASlideMovesThePartAlongItByTheInputWithoutTurningIt()
    {
        var motion = new PartMotion(PartInput.Ramp) { Slide = new Vector3(0, 0, 2) };
        var part = Part(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.5f));

        var (turn, origin) = VehicleDrawing.Moved(part, motion, 1.5f);

        AssertSame(Offset + new Vector3(0, 0, 3), origin);
        Assert.True(AngleBetween(part.Rotation, turn) < Tolerance);
    }

    [Theory]
    [InlineData(0, 0.25f)]
    [InlineData(1, 0.75f)]
    [InlineData(2, 0f)]
    [InlineData(-1, 0f)]
    public void ARampsPartFollowsTheRampItNames(int ramp, float expected)
    {
        var v = new VehicleSnapshot(new VehicleId(1), Simulation.DeckLevelTests.PlatformDefinition, Vector3.Zero,
            Quaternion.Identity, [], [Meitou.Simulation.CharacterId.None])
        {
            Ramps = [new RampView(0.25f, true, 1), new RampView(0.75f, true, 1)],
        };

        Assert.Equal(expected, VehicleDrawing.RampInput(v, ramp));
    }

    [Fact]
    public void AChainedMotionCarriesThePartAsItsOwnMotionLeftIt()
    {
        // A screw turning on its shaft (along z), swung with its outboard motor about the motor's upright pivot.
        var spin = new PartMotion(PartInput.Screw) { Pivot = Offset, Axis = Vector3.UnitZ, Turn = MathF.Tau };
        var swing = new PartMotion(PartInput.Rudder) { Pivot = Pivot, Axis = Vector3.UnitY, Turn = 1 };
        var part = Part();

        var (spun, at) = VehicleDrawing.Moved(part, spin, 0.25f);
        var (turn, origin) = VehicleDrawing.Moved(part with { Offset = at, Rotation = spun }, swing, 0.4f);

        // The shaft stays on its line through the hub, swung with the motor: the hub goes round the pivot, the blades still turn about the shaft.
        Assert.Equal(Vector3.Distance(Offset, Pivot), Vector3.Distance(origin, Pivot), Tolerance);
        var shaft = Vector3.Transform(Vector3.UnitZ, turn);
        AssertSame(Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.4f)), shaft);
    }

    [Fact]
    public void ASlotPlacesAChainedMotionWholeAtItsMount()
    {
        var mount = new Vector3(5, -3, -40);
        var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);
        var slot = new SlotDefinition("screw") { Mount = mount, Rotation = turned };
        var motion = new PartMotion(PartInput.Screw) { Pivot = Vector3.UnitZ, Axis = Vector3.UnitZ }
            with { Then = new PartMotion(PartInput.Rudder) { Pivot = Vector3.UnitX, Axis = Vector3.UnitZ } };

        var placed = slot.Place(new VehiclePart("mesh") { Motion = motion }).Motion!;

        AssertSame(slot.Place(Vector3.UnitZ), placed.Pivot);
        AssertSame(slot.Place(Vector3.UnitX), placed.Then!.Pivot);
        AssertSame(Vector3.Transform(Vector3.UnitZ, turned), placed.Then.Axis);
    }

    [Theory]
    [InlineData(0.5f, false)]
    [InlineData(0f, true)]
    [InlineData(0.01f, true)]
    [InlineData(-0.01f, true)]
    public void AScrewStandsWithItsEngineStoppedOrOutOfGear(float share, bool running) =>
        Assert.Equal(0, VehicleDrawing.ScrewTurning(share, running));

    [Theory]
    [InlineData(0.05f)]
    [InlineData(0.5f)]
    [InlineData(1f)]
    public void AScrewInGearTurnsTheWayItPushesAtIdleAtLeastAndFullAtFullPush(float share)
    {
        float ahead = VehicleDrawing.ScrewTurning(share, true), astern = VehicleDrawing.ScrewTurning(-share, true);

        Assert.True(ahead > 0.15f && ahead <= 1, $"{ahead}");
        Assert.Equal(-ahead, astern);
        Assert.True(VehicleDrawing.ScrewTurning(share * 0.9f, true) <= ahead);
        Assert.Equal(1, VehicleDrawing.ScrewTurning(1, true), Tolerance);
    }

    [Theory]
    [InlineData(3, 1)]
    [InlineData(4, 1)]
    [InlineData(5, MathF.Tau)]
    public void APartWithBladesIsDrawnTurningUnderHalfABladeAFrame(int blades, float turn)
    {
        var motion = new PartMotion(PartInput.Screw) { Turn = turn, Blades = blades };

        double most = VehicleDrawing.MostStep(motion) * turn;

        Assert.True(most > 0 && most < MathF.PI / blades, $"{most}");
        Assert.True(double.IsPositiveInfinity(VehicleDrawing.MostStep(motion with { Blades = 0 })));
    }

    [Theory]
    [InlineData(0f, 1f, 0.25f, 0.25f)]
    [InlineData(0f, -1f, 0.25f, -0.25f)]
    [InlineData(0.9f, 1f, 0.25f, 1f)]
    public void AFollowingPartMovesNoFasterThanItsRate(float from, float to, float most, float expected) =>
        Assert.Equal(expected, VehicleDrawing.Toward(from, to, most), Tolerance);

    [Theory]
    [InlineData(1f)]
    [InlineData(-1f)]
    [InlineData(0.4f)]
    public void ARudderSwingsItsTrailingEdgeToTheSideItsHelmTurnsTheNoseGoingAhead(float steer)
    {
        // A positive helm turns the nose toward +x going ahead (a positive yaw): the water thrown off the blade's trailing edge that way.
        var v = new Vehicle(new VehicleId(1), Simulation.TestVehicles.CarDefinition, default) { Rudder = steer * VehicleSystem.HardOver };

        float rudder = VehicleSystem.Ruddered(v);
        var edge = Vector3.Transform(-Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitY, rudder));

        Assert.Equal(MathF.Sign(steer), MathF.Sign(edge.X));
        Assert.True(MathF.Abs(rudder) <= 35 * MathF.PI / 180 + Tolerance);
    }

    [Theory]
    [InlineData(0f, 3f)]
    [InlineData(1f, 0f)]
    public void AZeroTurnOrAZeroAxisIsHarmlessAndGivesNoNaN(float turnPerUnit, float axisLength)
    {
        var motion = Turning(Vector3.UnitY * axisLength, turnPerUnit) with { Slide = new Vector3(1, 0, 0) };

        var (turn, origin) = VehicleDrawing.Moved(Part(), motion, 2);

        AssertSame(Offset + new Vector3(2, 0, 0), origin);
        Assert.False(float.IsNaN(turn.X + turn.Y + turn.Z + turn.W));
        Assert.True(AngleBetween(Quaternion.Identity, turn) < Tolerance);
    }
}
