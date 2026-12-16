using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// A carriage in the world turns no faster than its turn rate, tick by tick, on its way to a target off its rest; a weapon's recoil is
/// drawing only: a world whose guns have it runs exactly as one whose guns don't.
/// </summary>
public partial class WeaponTests
{
    [Fact]
    public void AnArmsCarriageTurnsOntoATargetNoFasterThanItsTurnRate()
    {
        const float rate = 0.5f;
        var slow = Arm with { Id = "slow", Carriage = Pintle with { TurnRate = rate } };
        using var range = new Scene([slow], x: 300, z: 300);
        range.Load(100);
        float step = rate * range.Sim.World.TickSeconds;
        range.Sim.Run(1);
        var (yaw, pitch) = (range.Station("slow").Angles[0], range.Station("slow").Angles[1]);
        int ticks = 1;
        while (!range.Station("slow").Bears && ticks < 300)
        {
            range.Sim.Run(1);
            ticks++;
            var angles = range.Station("slow").Angles;
            Assert.True(MathF.Abs(angles[0] - yaw) <= step * 1.001f, $"turned {angles[0] - yaw} in a tick");
            Assert.True(MathF.Abs(angles[1] - pitch) <= step * 1.001f, $"tilted {angles[1] - pitch} in a tick");
            (yaw, pitch) = (angles[0], angles[1]);
        }

        // The target stands 45 degrees off the rest: a quarter turn at the rate, less the gun's tolerance.
        Assert.True(range.Station("slow").Bears);
        Assert.InRange(ticks / 30f, (MathF.PI / 4 - Gun.Tolerance * MathF.PI / 180) / rate - 0.2f, MathF.PI / 4 / rate + 0.5f);
    }

    [Fact]
    public void AWeaponsRecoilIsOffUnlessGiven()
    {
        Assert.Null(GunWeapon.Of(Gun).Recoil);
        Assert.Null(new RecoilDefinition().Problem());
        Assert.NotNull(new RecoilDefinition { Kick = -1 }.Problem());
        Assert.NotNull(new RecoilDefinition { BodySeconds = 0 }.Problem());
        Assert.NotNull((GunWeapon.Of(Gun) with { Recoil = new RecoilDefinition { Push = float.NaN } }).Problem());
    }

    [Fact]
    public void AWorldWhoseGunsRecoilRunsAsOneWhoseGunsDoNot()
    {
        var recoil = new RecoilDefinition { Kick = 0.05f, Push = 2, Tip = 0.05f };
        ulong[] Run(RecoilDefinition? given)
        {
            var gun = Mount("gun", Pintled(Gun with { Interval = 0.05f }) with { Recoil = given }, WeaponOperator.Seat(Passenger));
            using var range = new Scene([gun]);
            range.Load(200);
            var hashes = new List<ulong>();
            for (int i = 0; i < 8; i++)
            {
                range.Sim.RunSeconds(0.5f);
                hashes.Add(range.Sim.Hash());
            }

            Assert.True(range.Station("gun").Weapons[0].Shots > 20);
            return [.. hashes];
        }

        Assert.Equal(Run(null), Run(recoil));
    }
}
