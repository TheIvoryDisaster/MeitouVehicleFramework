using System.Numerics;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Definitions;

/// <summary>
/// A hull's screw as an actuator disc, its inertia and the water it moves with it, as properties.
/// </summary>
public class HullScrewTests
{
    static readonly float[] Powers = [100, 2_000, 20_000, 200_000, 2_000_000];
    static readonly float[] Diameters = [2.5f, 6, 12, 20];

    [Fact]
    public void AScrewPullsFromRestAsMomentumTheorySaysUnlessItsDiscCavitates()
    {
        foreach (float diameter in Diameters)
            foreach (float watts in Powers)
            {
                double area = Math.PI * Math.Pow(diameter / 20.0, 2);
                double ideal = Math.Cbrt(2 * 1000 * area) * Math.Pow(HullScrew.Efficiency * watts, 2.0 / 3);
                double expected = Math.Min(ideal, area * HullScrew.Cavitation) * 10;
                Assert.Equal(expected, HullScrew.Thrust(diameter, watts, 0), expected * 1e-4);
            }
    }

    /// <summary>
    /// A screw's push never passes its power over the speed nor what its disc holds; one that does not cavitate pushes less the faster the
    /// water comes in (one that does bites harder as the water's own pressure adds to its disc's).
    /// </summary>
    [Fact]
    public void AScrewsPushFallsWithSpeedAndNeverPassesItsPowerOverTheSpeed()
    {
        foreach (float diameter in Diameters)
            foreach (float watts in Powers)
            {
                double area = Math.PI * Math.Pow(diameter / 20.0, 2);
                bool cavitates = Math.Cbrt(2 * 1000 * area) * Math.Pow(HullScrew.Efficiency * watts, 2.0 / 3) > area * HullScrew.Cavitation;
                float last = float.PositiveInfinity;
                for (float speed = 0; speed <= 400; speed += 5)
                {
                    float push = HullScrew.Thrust(diameter, watts, speed), metres = speed / 10;
                    Assert.True(push > 0, $"{diameter} {watts} at {speed}");
                    if (!cavitates) Assert.True(push <= last * 1.0001f, $"{diameter} {watts} at {speed}: {push} after {last}");
                    if (speed > 0) Assert.True(push <= HullScrew.Efficiency * watts * 100 / speed * 1.0001f, $"{diameter} {watts} at {speed}: {push}");
                    Assert.True(push <= area * (HullScrew.Cavitation + 500 * metres * metres) * 10 * 1.0001f, $"{diameter} {watts} at {speed}: {push}");
                    last = push;
                }
            }
    }

    /// <summary>
    /// A screw of a fixed pitch pulls from rest as any of its disc, pushes less the nearer it comes to the speed it is pitched for and none
    /// there or past it; a higher pitch keeps more of its push at speed.
    /// </summary>
    [Fact]
    public void APitchedScrewLosesItsPushTowardItsPitchSpeed()
    {
        const float diameter = 10, watts = 100_000, pitch = 100;
        Assert.Equal(HullScrew.Thrust(diameter, watts, 0), HullScrew.Thrust(diameter, watts, 0, pitch: pitch));
        float last = float.MaxValue;
        for (float speed = 10; speed < pitch; speed += 10)
        {
            float pitched = HullScrew.Thrust(diameter, watts, speed, pitch: pitch);
            Assert.True(pitched < HullScrew.Thrust(diameter, watts, speed) && pitched < last, $"at {speed}");
            Assert.True(HullScrew.Thrust(diameter, watts, speed, pitch: 2 * pitch) > pitched, $"at {speed}");
            last = pitched;
        }

        Assert.Equal(0, HullScrew.Thrust(diameter, watts, pitch, pitch: pitch));
        Assert.Equal(0, HullScrew.Thrust(diameter, watts, 2 * pitch, pitch: pitch));
    }

    [Fact]
    public void ABiggerDiscPullsHarderOnTheSamePowerAndMorePowerPullsHarder()
    {
        foreach (float watts in Powers)
            for (int i = 1; i < Diameters.Length; i++)
                Assert.True(HullScrew.Thrust(Diameters[i], watts, 0) > HullScrew.Thrust(Diameters[i - 1], watts, 0));
        foreach (float diameter in Diameters)
            for (int i = 1; i < Powers.Length; i++)
                Assert.True(HullScrew.Thrust(diameter, Powers[i], 0) >= HullScrew.Thrust(diameter, Powers[i - 1], 0));
    }

    [Fact]
    public void AScrewsWashIsFasterThanTheWaterComingInWhileItPushes()
    {
        var boat = TestVehicles.Boat();
        foreach (float speed in new[] { 0f, 20, 100 })
        {
            float push = HullScrew.Thrust(boat, boat.Power.Watts, speed);
            Assert.True(HullScrew.Wash(boat, push, speed) > speed);
            Assert.Equal(speed, HullScrew.Wash(boat, 0, speed), 0.01f);
        }
    }

    [Fact]
    public void AHullTurnsAsAShipOfItsLengthAndBeamDoes()
    {
        var size = new Vector3(50, 24, 220);
        var inertia = HullInertia.Of(size, 40_000);
        float Radius(float inverse) => MathF.Sqrt(1 / (inverse * 40_000));

        Assert.Equal(0.4f * size.X, Radius(inertia.InverseInertiaTensor.ZZ), 0.01f);
        Assert.Equal(0.25f * size.Z, Radius(inertia.InverseInertiaTensor.XX), 0.01f);
        Assert.Equal(0.25f * size.Z, Radius(inertia.InverseInertiaTensor.YY), 0.01f);
        Assert.Equal(VehiclePhysics.InertiaOf(TestVehicles.Boat() with { Size = size, Mass = 40_000 }).InverseInertiaTensor, inertia.InverseInertiaTensor);
    }

    [Fact]
    public void TheWaterAHullMovesGrowsWithItsDraftIsMostAcrossAndUpAndIsNoneOutOfTheWater()
    {
        Assert.Equal(default, HullInertia.Added(200, 50, 0, 0, 1, 1e6f));
        var (shallow, _) = HullInertia.Added(200, 50, 5, 30_000, 0.6f, 1e6f);
        var (deep, turning) = HullInertia.Added(200, 50, 12, 70_000, 0.6f, 1e6f);

        Assert.True(deep.X > shallow.X && deep.Y >= shallow.Y && deep.Z > shallow.Z);
        Assert.True(deep.X > deep.Z && deep.Y > deep.Z, $"{deep}");
        Assert.True(deep.X <= 70_000 && deep.Y <= 70_000);
        Assert.True(turning.X > 0 && turning.Y > 0 && turning.Z > 0);
    }
}
