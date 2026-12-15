using VehicleFramework.Audio;

namespace VehicleFramework.Tests.Audio;

/// <summary>
/// A rotary gun's continuous sound (<see cref="SpinGunSynth"/>): finite, bounded and audible through a spin-up, a burst and a run-down for every
/// calibre; silent at rest; louder firing than spinning; and deterministic.
/// </summary>
public class SpinGunSynthTests
{
    const float Motor = 220, Fire = 20, MaxPeak = 1, Silent = 1e-3f;

    /// <summary>
    /// Its spin-up, a burst at full spin and its run-down, each part's spin moving evenly and the shots on during the burst.
    /// </summary>
    static float[] Play(float calibre, int seed = 1, float fire = Fire)
    {
        var synth = new SpinGunSynth(Sound.Rate, Motor, calibre, seed);
        var all = new List<float>();
        foreach (var (seconds, spin, rate) in new[] { (1f, 0.5f, 0f), (1f, 1f, 0f), (1.5f, 1f, fire), (1.5f, 0f, 0f) })
        {
            (synth.Spin, synth.Rate) = (spin, rate);
            all.AddRange(Sound.Render(synth.Read, seconds));
        }

        return [.. all];
    }

    [Theory]
    [InlineData(0.3f)]
    [InlineData(0.6f)]
    [InlineData(1f)]
    [InlineData(5f)]
    public void ItIsFiniteBoundedAndAudibleThroughASpinUpABurstAndARunDown(float calibre)
    {
        var samples = Play(calibre);

        Assert.True(Sound.AllFinite(samples));
        Assert.InRange(Sound.Peak(samples), Silent, MaxPeak);
    }

    [Fact]
    public void AtRestItIsSilentAndFiringItIsLouderThanSpinningAlone()
    {
        var rest = new SpinGunSynth(Sound.Rate, Motor, 0.6f);
        Assert.True(Sound.Peak(Sound.Render(rest.Read, 1)) < Silent);

        var spinning = new SpinGunSynth(Sound.Rate, Motor, 0.6f) { Spin = 1 };
        Sound.Render(spinning.Read, 1);
        var firing = new SpinGunSynth(Sound.Rate, Motor, 0.6f) { Spin = 1, Rate = Fire };
        Sound.Render(firing.Read, 1);
        Assert.True(Sound.Rms(Sound.Render(firing.Read, 1)) > Sound.Rms(Sound.Render(spinning.Read, 1)));
    }

    [Fact]
    public void TheSameSeedGivesTheSameSound()
    {
        Assert.Equal(Play(0.6f, 3), Play(0.6f, 3));
    }
}
