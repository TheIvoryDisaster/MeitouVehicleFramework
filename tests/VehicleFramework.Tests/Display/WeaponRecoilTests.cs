using System.Numerics;
using VehicleFramework.Display;

namespace VehicleFramework.Tests.Display;

/// <summary>
/// A recoil's swing (<see cref="WeaponRecoil.Swing"/>): a kick comes to its full size at its time whatever the frames it is stepped in,
/// never overshoots and settles back to rest.
/// </summary>
public class WeaponRecoilTests
{
    [Theory]
    [InlineData(1 / 30f)]
    [InlineData(1 / 144f)]
    [InlineData(0.01f)]
    public void AKickPeaksAtItsSizeAndTimeAndSettles(float frame)
    {
        const float seconds = 0.15f;
        var swing = new WeaponRecoil.Swing();
        swing.Kick(new Vector3(0, 0, -2), 1 / seconds);
        float most = 0, at = 0, t = 0;
        while (t < 2)
        {
            swing.Step(frame);
            t += frame;
            Assert.True(swing.X.Z <= 1e-6f, "it never swings past rest");
            if (-swing.X.Z > most) (most, at) = (-swing.X.Z, t);
        }

        Assert.InRange(most, 1.95f, 2.0001f);
        Assert.InRange(at, seconds - frame, seconds + frame);
        Assert.True(swing.X.Length() < 1e-3f);
    }
}
