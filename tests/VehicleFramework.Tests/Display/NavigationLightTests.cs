using System.Numerics;
using Meitou.Simulation;
using VehicleFramework.Tests.Definitions;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Display;

/// <summary>
/// When navigation lights shine (<see cref="VehicleSnapshot.NavigationShine"/>): at night with anybody aboard, in a seat or on the deck, whatever
/// the lights row, the power or a breakdown; never by day, empty or as a wreck.
/// </summary>
public class NavigationLightTests
{
    static readonly CharacterId Someone = new(1, 1);

    static VehicleSnapshot Boat(bool seated = true, bool deck = false)
    {
        var definition = TestVehicles.Boat() with
        {
            NavigationLights = [new NavigationLight(new Vector3(5, 2, 0), NavigationLight.Port), new NavigationLight(new Vector3(-5, 2, 0), NavigationLight.Starboard)],
        };
        var riders = Enumerable.Repeat(CharacterId.None, definition.Seats.Count).ToArray();
        if (seated) riders[^1] = Someone;
        return new VehicleSnapshot(new VehicleId(1), definition, Vector3.Zero, Quaternion.Identity, [], riders)
        {
            Night = true,
            Aboard = deck ? [Someone] : [],
        };
    }

    [Fact]
    public void TheyShineAtNightWhileAnybodyIsAboard()
    {
        Assert.True(Boat().NavigationShine);
        Assert.True(Boat(seated: false, deck: true).NavigationShine);
        Assert.True((Boat() with { LightsOff = true, Broken = true, LampsDead = true }).NavigationShine);
    }

    [Fact]
    public void TheyAreDarkByDayEmptyOrAsAWreck()
    {
        Assert.False((Boat() with { Night = false }).NavigationShine);
        Assert.False(Boat(seated: false).NavigationShine);
        Assert.False((Boat() with { Destroyed = true }).NavigationShine);
        Assert.False((Boat() with { Definition = Boat().Definition with { NavigationLights = [] } }).NavigationShine);
    }

    static readonly NavigationLight PortLight = NavigationLight.PortSide(Vector3.Zero), StarboardLight = NavigationLight.StarboardSide(Vector3.Zero),
        MastLight = NavigationLight.Masthead(Vector3.Zero), SternLight = NavigationLight.Stern(Vector3.Zero);

    /// <summary>
    /// The way to an eye at <paramref name="degrees"/> off the bow toward +x (port), a little above the light.
    /// </summary>
    static Vector3 Bearing(float degrees) => new(MathF.Sin(degrees * MathF.PI / 180) * 100, 15, MathF.Cos(degrees * MathF.PI / 180) * 100);

    [Theory]
    [InlineData(0, 1, 1, 1, 0)]
    [InlineData(20, 1, 0, 1, 0)]
    [InlineData(90, 1, 0, 1, 0)]
    [InlineData(-90, 0, 1, 1, 0)]
    [InlineData(110, 1, 0, 1, 1)]
    [InlineData(135, 0, 0, 0, 1)]
    [InlineData(180, 0, 0, 0, 1)]
    [InlineData(-135, 0, 0, 0, 1)]
    [InlineData(-20, 0, 1, 1, 0)]
    public void EachLightIsSeenOnlyWithinItsArc(float degrees, float port, float starboard, float mast, float stern)
    {
        var eye = Bearing(degrees);
        Assert.Equal(port, PortLight.Seen(eye), 4);
        Assert.Equal(starboard, StarboardLight.Seen(eye), 4);
        Assert.Equal(mast, MastLight.Seen(eye), 4);
        Assert.Equal(stern, SternLight.Seen(eye), 4);
    }

    [Fact]
    public void AnArcsEdgeFadesSoftlyOverItsWidth()
    {
        Assert.Equal(0.5f, PortLight.Seen(Bearing(127.5f)), 4);
        float previous = 1;
        for (float d = 124; d <= 131; d += 0.25f)
        {
            float seen = PortLight.Seen(Bearing(d));
            Assert.True(seen <= previous + 1e-6f, "it only fades going out");
            previous = seen;
        }

        Assert.InRange(PortLight.Seen(Bearing(126.5f)), 0.6f, 0.95f);
        Assert.Equal(1, PortLight.Seen(Bearing(124.9f)), 4);
        Assert.Equal(0, PortLight.Seen(Bearing(130.1f)), 4);
    }

    [Fact]
    public void TheSidelightsAndTheSternLightLeaveNoGapAndTheMastheadCoversTheSidelights()
    {
        for (float d = -180; d < 180; d += 0.5f)
        {
            var eye = Bearing(d);
            Assert.True(MathF.Max(MathF.Max(PortLight.Seen(eye), StarboardLight.Seen(eye)), SternLight.Seen(eye)) > 0.99f);
            Assert.True(MastLight.Seen(eye) >= MathF.Max(PortLight.Seen(eye), StarboardLight.Seen(eye)) - 1e-4f);
        }
    }

    [Fact]
    public void ALightWithNoArcIsSeenAllRoundAndFromStraightAbove()
    {
        var plain = new NavigationLight(Vector3.Zero, NavigationLight.White);
        for (float d = -180; d < 180; d += 15) Assert.Equal(1, plain.Seen(Bearing(d)));
        Assert.Equal(1, SternLight.Seen(new Vector3(0, 50, 0)));
    }
}
