using System.Numerics;
using Meitou.Data.World;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// A hull's turn as it scales with the hull (<see cref="HullDynamics"/>: the rudder against the water's hold on the turn and the hull's
/// inertia): a boat, a 40 m ship and a 90 m barge on a deep sea, as properties. Each comes round on an arc a few of its lengths wide, a
/// bigger one slower; a big one sent astern comes round and gets there, off a coast on the side away from it.
/// </summary>
public class HullTurnTests(ITestOutputHelper output)
{
    static readonly VehicleDefinition Boat = TestVehicles.BoatDefinition;

    static readonly VehicleDefinition Ship = TestVehicles.BoatDefinition with
    {
        Size = new Vector3(80, 50, 400), Mass = 400_000, Health = 5000, Power = VehiclePower.Engine(1_500_000), Braking = 1,
        Hull = new WaterHull { Draft = 15, TurnRate = 0.3f, Form = new HullForm { Deadrise = 0.2f, Entrance = 0.45f, BowRise = 0.15f, Transom = 0.6f } },
    };

    /// <summary>
    /// A 90 m, 6,000 t barge on two diesels, as slow to turn as a hull of its size can be described.
    /// </summary>
    static readonly VehicleDefinition Barge = TestVehicles.BoatDefinition with
    {
        Size = new Vector3(280, 55, 906), Mass = 6_000_000, Health = 25000, Power = VehiclePower.Engine(1_800_000), Braking = 0.3f,
        CentreOfMass = new Vector3(0, -8, 0),
        Hull = new WaterHull
        {
            Draft = 32, SideDrag = 35, TurnRate = 0.06f, TurnLengths = 1.5f, ScrewDiameter = 35,
            Form = new HullForm { Deadrise = 0, Entrance = 0, BowRise = 0, Transom = 1 },
        },
    };

    static (SimWorld Sim, Vehicle Hull) Crewed(VehicleDefinition hull, Func<float, float, float>? shape = null)
    {
        var definitions = TestVehicles.All.ToDictionary();
        definitions[TestVehicles.Boat] = hull;
        var sim = new SimWorld(definitions: definitions, shape: shape ?? HullRide.Deep);
        var id = sim.Spawn(TestVehicles.Boat);
        Assert.True(sim.Seat(id, sim.AddCharacter(0, 0)));
        sim.RunSeconds(3);
        return (sim, sim.Get(id));
    }

    /// <summary>
    /// One tick steered at <paramref name="goal"/> by hand (a held button: full helm and throttle toward a point far off).
    /// </summary>
    static void Steer(SimWorld sim, Vehicle v, Vector3 goal) => sim.InTick(_ =>
    {
        if (v.Route.Goal != goal) v.Route.Set(goal);
        (v.Route.Steering, v.Route.SinceOrder) = (true, 0);
    });

    static Vector3 Flat(Vector3 v) => Vector3.Normalize(v with { Y = 0 });

    /// <summary>
    /// <paramref name="hull"/> brought to its speed straight ahead, then steered hard over: the seconds it takes to come round a half turn, its
    /// tactical diameter (how far to the side its middle has gone then, in its lengths) and its turn rate (radians a second) on the second
    /// half of a full turn.
    /// </summary>
    (float Half, float Diameter, float Rate) Turn(VehicleDefinition hull)
    {
        var (sim, v) = Crewed(hull);
        using var _ = sim;
        float dt = sim.World.TickSeconds;
        for (float t = 0; t < 600 && v.Speed < 0.95f * v.Definition.TopSpeed; t += dt) Steer(sim, v, v.Position + Flat(v.Forward) * 5000);

        var start = v.Position;
        var ahead = Flat(v.Forward);
        var side = new Vector3(ahead.Z, 0, -ahead.X);
        float turned = 0, time = 0, half = float.NaN, diameter = float.NaN, rate = float.NaN, at = 0;
        var was = ahead;
        for (; time < 900 && turned < 2 * MathF.PI; time += dt)
        {
            Steer(sim, v, v.Position + Flat(v.Forward) * 200 + new Vector3(v.Forward.Z, 0, -v.Forward.X) * 5000);
            var now = Flat(v.Forward);
            turned += MathF.Acos(Math.Clamp(Vector3.Dot(was, now), -1, 1));
            was = now;
            if (float.IsNaN(half) && turned >= MathF.PI) (half, diameter, at) = (time, MathF.Abs(Vector3.Dot(v.Position - start, side)) / hull.Size.Z, time);
        }

        if (turned >= 2 * MathF.PI) rate = MathF.PI / (time - at);
        output.WriteLine($"{hull.Size.Z / 10} m: top {v.Definition.TopSpeed * 0.36f:0.0} km/h, half turn {half:0.0} s, tactical diameter {diameter:0.00} L, {rate * 180 / MathF.PI:0.00} deg/s");
        return (half, diameter, rate);
    }

    [Fact]
    public void EachHullComesRoundOnAFewOfItsLengthsTheBiggerOneSlower()
    {
        var boat = Turn(Boat);
        var ship = Turn(Ship);
        var barge = Turn(Barge);
        Assert.True(boat.Rate > 0, "the boat never came round");
        // The displacement hulls on a few of their lengths (the 3.6 m skiff at 59 km/h is held to its described rate and goes round wider).
        foreach (var (half, diameter, rate) in new[] { ship, barge })
        {
            Assert.True(rate > 0, "it never came round");
            Assert.InRange(diameter, 1, 6);
        }

        Assert.True(boat.Rate > ship.Rate && ship.Rate > barge.Rate, $"rates {boat.Rate}, {ship.Rate}, {barge.Rate}");
        // A 90 m barge at its speed: a half turn in a minute or two (held to a twentieth of that by the scene's own damping, it took five).
        Assert.InRange(barge.Half, 45, 180);
    }

    [Fact]
    public void ABigHullLyingStillTurnsOnlyByItsScrewsRaceOverItsRudder()
    {
        var (sim, v) = Crewed(Barge);
        using var _ = sim;
        float dt = sim.World.TickSeconds;
        var heading = Flat(v.Forward);
        // Hard over with the engine idle: nothing passes its rudder.
        for (float t = 0; t < 20; t += dt) sim.InTick(_ => v.Input = v.Input with { Steer = 1, Throttle = 0, Brake = 0 });
        float idle = MathF.Acos(Math.Clamp(Vector3.Dot(heading, Flat(v.Forward)), -1, 1));
        Assert.True(idle < 0.01f, $"turned {idle} lying still");

        // Steered by hand toward a point abeam: a kick ahead turns it while it gathers way, slowly.
        for (float t = 0; t < 60; t += dt) Steer(sim, v, v.Position + new Vector3(heading.Z, 0, -heading.X) * 5000);
        float kicked = MathF.Acos(Math.Clamp(Vector3.Dot(heading, Flat(v.Forward)), -1, 1));
        output.WriteLine($"turned {kicked * 180 / MathF.PI:0} degrees in a minute from rest");
        Assert.InRange(kicked, 0.3f, MathF.PI / 2 + 0.1f);
    }

    [Fact]
    public void ABigHullSentAsternComesRoundAndGetsThere()
    {
        var (sim, v) = Crewed(Barge);
        using var _ = sim;
        // Past the lengths it would back up to: it comes round.
        var goal = v.Position - Flat(v.Forward) * 6 * Barge.Size.Z;
        sim.Vehicles.DriveTo(v.Id, goal);
        float time = 0, dt = sim.World.TickSeconds;
        for (; time < 900 && v.Route.Goal is not null; time += dt) sim.Run(1);

        output.WriteLine($"done in {time:0} s, {Vector3.Distance(v.Position, goal) / Barge.Size.Z:0.00} L off");
        Assert.Null(v.Route.Goal);
        Assert.Equal(RouteFailure.None, v.Route.Failure);
        Assert.True(Vector3.Distance(v.Position with { Y = 0 }, goal with { Y = 0 }) < Barge.Size.Z, $"ended {Vector3.Distance(v.Position, goal)} off");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void ABigHullSentAsternOffACoastComesRoundOnTheOpenSide(float shore)
    {
        // Land from a length and a half off its middle line on one side: its turning circle toward it runs ashore.
        float off = 1.5f * Barge.Size.Z;
        var (sim, v) = Crewed(Barge, (x, z) => (x * shore > off ? WorldWater.Height + 50 : WorldWater.Height - 400) - SimWorld.Ground);
        using var _ = sim;
        var goal = v.Position - Flat(v.Forward) * 6 * Barge.Size.Z;
        sim.Vehicles.DriveTo(v.Id, goal);
        float time = 0, dt = sim.World.TickSeconds;
        bool aground = false;
        float nearest = float.MaxValue;
        for (; time < 900 && v.Route.Goal is not null; time += dt)
        {
            sim.Run(1);
            aground |= v.Aground;
            nearest = MathF.Min(nearest, off - v.Position.X * shore);
        }

        output.WriteLine($"done in {time:0} s, {Vector3.Distance(v.Position, goal) / Barge.Size.Z:0.00} L off, aground {aground}, its middle {nearest / 10:0} m from the shore at the nearest");
        Assert.False(aground);
        // Its bow sweeps half a length past its middle: on the shore's side its middle came within 20 m of it.
        Assert.True(nearest > Barge.Size.Z / 2, $"its middle came within {nearest / 10:0} m of the shore");
        Assert.Null(v.Route.Goal);
        Assert.Equal(RouteFailure.None, v.Route.Failure);
    }
}
