using System.Numerics;
using VehicleFramework.Display;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Display;

public class HullSwellTests
{
    const float Step = 1f / 60, Height = 15, Turn = 6;

    static readonly VehicleDefinition Skiff = new("skiff")
    {
        Medium = VehicleMedium.Water, Size = new Vector3(18, 6, 55), Mass = 320, Hull = new WaterHull { Draft = 1.5f },
    };

    static readonly VehicleDefinition Ship = new("ship")
    {
        Medium = VehicleMedium.Water, Size = new Vector3(120, 32, 400), Mass = 120000, Hull = new WaterHull { Draft = 16 },
    };

    /// <summary>
    /// The hull's clearance over a swell of <see cref="Height"/> units met <see cref="Turn"/> radians a second (its crests fall away
    /// faster than gravity), and its highest heave, over 30 seconds.
    /// </summary>
    static (float Clear, float Top) Ridden(VehicleDefinition d, float speed)
    {
        var ride = new HullSwell.Ride();
        float clear = float.MinValue, top = float.MinValue;
        for (int i = 1; i <= 1800; i++)
        {
            float surface = Height * MathF.Sin(Turn * i * Step);
            ride = HullSwell.Moved(ride, d, 0, speed, surface, 0, 0, Step);
            clear = MathF.Max(clear, ride.Heave - surface);
            top = MathF.Max(top, ride.Heave);
        }

        return (clear, top);
    }

    [Fact]
    public void ALightHullAtSpeedIsThrownOffTheCrestsAndAHeavyOneMovesLessThanTheSea()
    {
        var (skiff, _) = Ridden(Skiff, 80);
        var (_, ship) = Ridden(Ship, 40);

        Assert.True(skiff > Skiff.Hull!.Draft, $"the skiff rose {skiff} over the water, its draft is {Skiff.Hull.Draft}");
        Assert.True(ship < Height, $"the ship rose to {ship} on a swell of {Height}");
    }

    [Fact]
    public void OnFlatWaterAHullComesToRest()
    {
        var ride = new HullSwell.Ride(Heave: 8, HeaveRate: 20, Pitch: 0.2f, PitchRate: 0.5f, Roll: -0.2f, RollRate: 0.3f, Surface: 0);
        for (int i = 0; i < 1800; i++) ride = HullSwell.Moved(ride, Skiff, 0, 0, 0, 0, 0, Step);

        Assert.True(HullSwell.AtRest(ride), ride.ToString());
    }
}
