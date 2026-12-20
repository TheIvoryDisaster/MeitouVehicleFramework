using System.Numerics;
using Meitou.Data.Gameplay.Combat;
using VehicleFramework.Display;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Display;

/// <summary>
/// What is shown and heard at a hull drawn on the waves rather than where the simulation has it: its motion and its way back (picking), the
/// screw's immersion, the share of the waves it takes where it lies, its guns held on the simulated line of fire, a shell's launch from the
/// drawn hull and its engine unloaded with its screw out of the water.
/// </summary>
public class WavePoseTests
{
    static readonly HullMotion Rolled = new(new Vector3(-10850, 14, 23800), new Vector3(0, 23, 0),
        Quaternion.CreateFromYawPitchRoll(0.4f, 0.3f, -0.25f));

    [Fact]
    public void APointTakenBackFromTheDrawnHullIsWhereItWasOnTheSimulatedOne()
    {
        var at = new Vector3(-10830, 20, 23790);
        var drawn = Rolled.Moved(at);

        Assert.True(Vector3.Distance(at, drawn) > 1, "the motion moves nothing");
        Assert.True(Vector3.Distance(at, Rolled.Back(drawn)) < 1e-2f, $"{at} came back as {Rolled.Back(drawn)}");
    }

    [Fact]
    public void AHullDrawnWhereItIsMovesNothing()
    {
        var at = new Vector3(123.456f, -7.89f, 1e5f);
        var rotation = Quaternion.CreateFromYawPitchRoll(1, 0.2f, 0.1f);

        Assert.False(HullMotion.None.Moves);
        Assert.Equal(at, HullMotion.None.Moved(at));
        Assert.Equal(at, HullMotion.None.Back(at));
        Assert.Equal(rotation, HullMotion.None.Turned(rotation));
    }

    [Fact]
    public void AScrewPushesFullyDeepInTheWaterNotAtAllOutOfItAndGraduallyBetween()
    {
        const float draft = 4;
        Assert.Equal(1, HullSwell.Immersed(draft, draft));
        Assert.Equal(0, HullSwell.Immersed(0, draft));
        Assert.Equal(0, HullSwell.Immersed(-10, draft));

        float last = 0;
        for (float depth = 0; depth <= draft; depth += 0.05f)
        {
            float now = HullSwell.Immersed(depth, draft);
            Assert.True(now >= last && now - last < 0.1f, $"a jump from {last} to {now} at {depth}");
            last = now;
        }

        Assert.InRange(HullSwell.Immersed(1, draft), 0.1f, 0.9f);
    }

    [Fact]
    public void AHullTakesTheWavesInOpenWaterNotCloseToSomethingOrBoardedAndEasesBetween()
    {
        const float open = 60;
        Assert.Equal(1, HullSwell.Openness(float.PositiveInfinity, open, boarded: false));
        Assert.Equal(1, HullSwell.Openness(open, open, boarded: false));
        Assert.Equal(0, HullSwell.Openness(0, open, boarded: false));
        Assert.Equal(0, HullSwell.Openness(float.PositiveInfinity, open, boarded: true));

        float last = 0;
        for (float room = 0; room <= open; room += 0.5f)
        {
            float now = HullSwell.Openness(room, open, boarded: false);
            Assert.True(now >= last && now - last < 0.05f, $"a jump from {last} to {now} at {room}");
            last = now;
        }
    }

    static readonly CarriageDefinition Carriage = new() { Pivot = new Vector3(0, 2, 0), Elbow = new Vector3(0, 3, 1), Down = 0.35f, Up = 1 };

    /// <summary>
    /// The way what rides the carriage points, in the world.
    /// </summary>
    static Vector3 Barrel(float yaw, float pitch, in Matrix4x4 frame) =>
        Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitZ, WeaponAiming.Riding(Carriage, yaw, pitch) * frame));

    static float Degrees(Vector3 a, Vector3 b) => MathF.Acos(Math.Clamp(Vector3.Dot(a, b), -1, 1)) * 180 / MathF.PI;

    static readonly Matrix4x4 Level = Matrix4x4.CreateRotationY(0.7f) * Matrix4x4.CreateTranslation(-10850, 14, 23800);

    [Fact]
    public void AGunOnATiltedDeckIsDrawnAlongTheSimulatedLineOfFire()
    {
        var tilted = Level * Matrix4x4.CreateTranslation(-Rolled.Pivot) * Matrix4x4.CreateFromQuaternion(Rolled.Turn)
            * Matrix4x4.CreateTranslation(Rolled.Pivot + Rolled.Offset);
        foreach (var (yaw, pitch) in new[] { (0f, 0f), (1.2f, 0.3f), (-2.5f, 0.6f), (3f, 0.1f) })
        {
            var (y, p) = WeaponStabiliser.Carriage(Carriage, yaw, pitch, Level, tilted);
            float off = Degrees(Barrel(yaw, pitch, Level), Barrel(y, p, tilted));
            Assert.True(off < 0.1f, $"drawn {off} degrees off the line of fire at ({yaw}, {pitch})");
        }
    }

    [Fact]
    public void AGunOnADeckThatIsNotMovedKeepsItsAngles()
    {
        var (yaw, pitch) = WeaponStabiliser.Carriage(Carriage, 1.2f, 0.3f, Level, Level);

        Assert.Equal(1.2f, yaw, 1e-3f);
        Assert.Equal(0.3f, pitch, 1e-3f);
    }

    [Fact]
    public void AGunTheDecksTiltWouldTakePastItsLimitsStopsAtThem()
    {
        // The deck pitched bow up by 0.5: a gun ahead aimed down to its limit would have to go 0.85 down.
        var bowUp = Matrix4x4.CreateRotationX(-0.5f) * Level;
        var (_, pitch) = WeaponStabiliser.Carriage(Carriage, 0, -Carriage.Down, Level, bowUp);

        Assert.Equal(-Carriage.Down, pitch, 1e-3f);
    }

    /// <summary>
    /// A game's turret: a part turning about its up on the building, a part tilting on it.
    /// </summary>
    static readonly TurretPart[] Parts = [new(-1, true, new Vector3(0, 5, 0)), new(0, false, new Vector3(0, 2, 1))];

    [Fact]
    public void AGameTurretDrawnTiltedIsAimedAlongItsUprightSimulatedBarrel()
    {
        float[] angles = [0.8f, -0.2f];
        var position = new Vector3(400, 30, -200);
        const float yaw = 0.5f;
        var (simulatedAt, simulatedTurn) = TurretRig.Derived(Parts, angles, position, yaw, 1, Parts.Length - 1);
        var forward = Vector3.Transform(Vector3.UnitZ, simulatedTurn);
        // On a slope: turned to its heading, then pitched and rolled.
        var drawn = Matrix4x4.CreateFromYawPitchRoll(0, 0.25f, 0.15f) * Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(position);
        Assert.True(WeaponStabiliser.Tilted(drawn));

        var into = new float[2];
        WeaponStabiliser.Turret(Parts, 1, angles, simulatedAt, forward, drawn, into);
        var (_, turn) = TurretRig.Derived(Parts, into, Vector3.Zero, 0, 1, Parts.Length - 1);
        var drawnForward = Vector3.Normalize(Vector3.TransformNormal(Vector3.Transform(Vector3.UnitZ, turn), drawn));

        Assert.True(Degrees(forward, drawnForward) < 0.1f, $"drawn {Degrees(forward, drawnForward)} degrees off");
        Assert.False(WeaponStabiliser.Tilted(Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(position)));
    }

    [Fact]
    public void AShellLeavesTheDrawnHullAndJoinsItsFlight()
    {
        var gap = new Vector3(0, 20, -6);

        Assert.Equal(gap, ShellDrawing.Joined(gap, 0));
        Assert.Equal(Vector3.Zero, ShellDrawing.Joined(gap, 150));
        Assert.Equal(Vector3.Zero, ShellDrawing.Joined(gap, 1000));
        Assert.True(ShellDrawing.Joined(gap, 75).Length() < gap.Length() && ShellDrawing.Joined(gap, 75).Length() > 0);
    }

    [Fact]
    public void AnEngineWithItsScrewInTheWaterRunsAsLoadedAndOutOfItRunsUpFree()
    {
        foreach (float share in new[] { 0f, 0.3f, 0.9f, 1 })
        foreach (float throttle in new[] { 0f, 0.5f, 1, -1 })
            Assert.Equal(share, EngineRevs.Unloaded(share, throttle, 1));

        Assert.True(EngineRevs.Unloaded(1, 1, 0) > 1, "a free engine at full throttle runs at its loaded top speed");
        Assert.Equal(0, EngineRevs.Unloaded(0.8f, 0, 0));
        float half = EngineRevs.Unloaded(0.5f, 1, 0.5f);
        Assert.True(half > 0.5f && half < EngineRevs.Unloaded(0.5f, 1, 0));
    }
}
