using System.Numerics;
using Meitou.Data.World;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// Where a hull is held as it parks (<see cref="HullDynamics"/>' settle, <see cref="HullDynamics.Still"/>): at its draft on still water and
/// level, whatever the sea or a shove left it doing, and never while it still moves.
/// </summary>
public class HullParkTests(ITestOutputHelper output)
{
    static readonly VehicleDefinition Ship = TestVehicles.BoatDefinition with
    {
        Size = new Vector3(80, 50, 400), Mass = 400_000, Health = 5000, Power = VehiclePower.Engine(1_500_000),
        Hull = new WaterHull { Draft = 15, Form = new HullForm { Deadrise = 0.2f, Entrance = 0.45f, BowRise = 0.15f, Transom = 0.6f } },
    };

    /// <summary>
    /// How far over its draft on still water <paramref name="v"/> floats (units).
    /// </summary>
    static float Off(Vehicle v) => v.Position.Y - v.Definition.Size.Y / 2 - (WorldWater.Height - HullDynamics.Draft(v.Definition, v.Definition.Hull!, v.Mass));

    static float Tilt(Vehicle v) => MathF.Acos(Math.Clamp(Vector3.Transform(Vector3.UnitY, v.Rotation).Y, -1, 1)) * 180 / MathF.PI;

    /// <summary>
    /// Runs until <paramref name="v"/> is held, at most <paramref name="seconds"/>: the seconds it took, and how far off its draft and how tilted
    /// it was held.
    /// </summary>
    static (float At, float Off, float Tilt) HeldIn(SimWorld sim, Vehicle v, float seconds)
    {
        float dt = sim.World.TickSeconds;
        for (float t = 0; t < seconds; t += dt)
        {
            sim.Run(1);
            if (v.Held) return (t, Off(v), Tilt(v));
        }

        return (float.NaN, Off(v), Tilt(v));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AHullCalmedOnASeaIsHeldAtItsDraftAndLevel(bool ship)
    {
        var waves = new HullRide.Waves((8, 700, 0.4f), (5, 400, 1.3f), (3, 200, -0.7f));
        using var sim = HullRide.Sea(ship ? Ship : TestVehicles.BoatDefinition, waves);
        var v = sim.Get(sim.Spawn(TestVehicles.Boat));
        // Calmed at several moments of the swell: on a crest, in a trough, rolling.
        for (int i = 0; i < 4; i++)
        {
            sim.RunSeconds(20 + 1.3f * i);
            Assert.False(v.Held);
            v.RampDown = true;
            var (at, off, tilt) = HeldIn(sim, v, 30);
            output.WriteLine($"held after {at:0.0} s, {off / 10:0.000} m off its draft, tilted {tilt:0.00} degrees");
            Assert.False(float.IsNaN(at), "never held");
            Assert.InRange(off, -0.3f, 0.3f);
            Assert.InRange(tilt, 0, 0.3f);
            v.RampDown = false;
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    public void AShovedHullIsHeldOnlyOnceStillAndAtItsDraft(float degrees)
    {
        using var sim = HullRide.Sea(Ship);
        var v = sim.Get(sim.Spawn(TestVehicles.Boat));
        sim.RunSeconds(10);
        Assert.True(v.Held);
        float a = degrees * MathF.PI / 180;
        var way = Vector3.Normalize(Vector3.Transform(new Vector3(MathF.Sin(a), 0, MathF.Cos(a)), v.Rotation) with { Y = 0 });
        sim.Send(tick => new ShoveVehicle(v.Id, way * 20) { Tick = tick });
        sim.Run(2);
        Assert.False(v.Held);

        var (at, off, tilt) = HeldIn(sim, v, 60);
        output.WriteLine($"held after {at:0.0} s, {off / 10:0.000} m off its draft, tilted {tilt:0.00} degrees, going {v.GroundSpeed:0.00}");
        // Shoved ahead, its brake stops it at once and only its heave and pitch are left to settle.
        Assert.InRange(at, 1, 60);
        Assert.InRange(off, -0.3f, 0.3f);
        Assert.InRange(tilt, 0, 0.3f);
    }
}
