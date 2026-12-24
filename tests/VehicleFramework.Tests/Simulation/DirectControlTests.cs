using System.Numerics;
using Meitou.Simulation;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// What a vehicle does while the button is held on a point and once it is let go (<see cref="VehicleDriver"/>): it comes to the point and stays
/// there, and let go it stops wherever it is.
/// </summary>
public class DirectControlTests(ITestOutputHelper output)
{
    const string Ship = "ship", Plain = "ship without thrusters", Barge = "barge";

    static VehicleDefinition Hull(string kind) => kind switch
    {
        Barge => TestVehicles.BoatDefinition with
        {
            Size = new Vector3(280, 55, 906), Mass = 6_000_000, Health = 25000, Power = VehiclePower.Engine(1_800_000), Braking = 0.3f, CentreOfMass = new Vector3(0, -8, 0),
            Hull = new WaterHull
            {
                Draft = 32, SideDrag = 35, TurnRate = 0.06f, TurnLengths = 1.5f, ScrewDiameter = 35,
                Form = new HullForm { Deadrise = 0, Entrance = 0, BowRise = 0, Transom = 1 }, Thrusters = new HullThrusters(300_000),
            },
        },
        Ship or Plain => TestVehicles.BoatDefinition with
        {
            Size = new Vector3(80, 50, 400), Mass = 400_000, Health = 5000, Power = VehiclePower.Engine(1_500_000), Braking = 1,
            Hull = new WaterHull
            {
                Draft = 15, TurnRate = 0.3f, Form = new HullForm { Deadrise = 0.2f, Entrance = 0.45f, BowRise = 0.15f, Transom = 0.6f },
                Thrusters = kind == Ship ? new HullThrusters(40_000) : null,
            },
        },
        _ => TestVehicles.BoatDefinition,
    };

    static (SimWorld Sim, Vehicle V, CharacterId Driver) Manned(string kind, IHullWaves? waves = null)
    {
        bool water = kind is TestVehicles.Boat or Ship or Plain or Barge;
        var definitions = TestVehicles.All.ToDictionary();
        definitions[TestVehicles.Boat] = Hull(kind);
        var sim = new SimWorld(definitions: definitions, shape: water ? HullRide.Deep : null, waves: waves);
        var v = sim.Get(sim.Spawn(water ? TestVehicles.Boat : kind));
        var driver = sim.AddCharacter(-30, 0, player: true);
        Assert.True(sim.Seat(v.Id, driver));
        sim.RunSeconds(3);
        return (sim, v, driver);
    }

    static void Hold(SimWorld sim, CharacterId driver, Vector3 goal, float seconds, Action? each = null)
    {
        for (float time = 0; time < seconds; time += sim.World.TickSeconds)
        {
            sim.Send(tick => new MoveOrder([driver], goal) { Tick = tick });
            sim.Run(1);
            each?.Invoke();
        }
    }

    static Vector3 Ahead(Vehicle v, float distance) => v.Position + Vector3.Normalize(v.Forward with { Y = 0 }) * distance;

    static float Outside(Vehicle v, Vector3 point)
    {
        var local = Vector3.Transform(point - v.Position, Quaternion.Conjugate(v.Rotation));
        var half = v.Definition.Size / 2;
        return new Vector2(MathF.Max(0, MathF.Abs(local.X) - half.X), MathF.Max(0, MathF.Abs(local.Z) - half.Z)).Length();
    }

    /// <summary>
    /// Let go under way, far from its point, it stops within <paramref name="lengths"/> of its own and <paramref name="seconds"/>, and stays.
    /// </summary>
    [Theory]
    [InlineData(TestVehicles.Car, 10, 12, 5)]
    [InlineData(TestVehicles.Walker, 10, 6, 5)]
    [InlineData(TestVehicles.Heli, 20, 25, 15)]
    [InlineData(TestVehicles.Airship, 60, 25, 40)]
    [InlineData(TestVehicles.Boat, 15, 12, 8)]
    [InlineData(Ship, 20, 4, 60)]
    [InlineData(Plain, 20, 4, 60)]
    [InlineData(Barge, 40, 2, 100)]
    public void LetGoItStops(string kind, float held, float lengths, float seconds)
    {
        var (sim, v, driver) = Manned(kind);
        using var _ = sim;
        Hold(sim, driver, Ahead(v, 100_000), held);
        Assert.True(v.Route.Steering);
        float speed = v.GroundSpeed, length = v.Definition.Size.Z;
        Assert.True(speed > 10, $"goes at {speed}");
        var from = v.Position;
        float time = 0, still = v.Flight is null ? 1 : 5;
        while (v.GroundSpeed > still)
        {
            sim.Run(1);
            time += sim.World.TickSeconds;
            Assert.True(time < seconds, $"after {time:0} s, {Vector3.Distance(from, v.Position) / 10:0} m on, it still goes at {v.GroundSpeed}");
        }

        var stood = v.Position;
        output.WriteLine($"{kind} from {speed / 10:0.0} m/s: {Vector3.Distance(from, stood) / length:0.0} lengths ({Vector3.Distance(from, stood) / 10:0} m), {time:0.0} s");
        Assert.True(Vector3.Distance(from, stood) < lengths * length, $"it stopped {Vector3.Distance(from, stood) / length:0.0} lengths on");
        // A ship's screws are a while winding down, and it is not done before. An aircraft set to land goes to its spot after that.
        sim.RunSeconds(v.Flight is null ? seconds / 2 : 3);
        Assert.True(v.Route is { Steering: false, Stopping: false } && (v.Flight is not null || v.Route.Goal is null));
        Assert.True(Vector3.Distance(v.Position with { Y = 0 }, stood with { Y = 0 }) < MathF.Max(20, 0.1f * length), $"it went on to {Vector3.Distance(v.Position, stood)} from there");
    }

    /// <summary>
    /// On low waves too a hull let go is stopped, sliding or going ahead: it goes on hardly faster than they drift it lying still.
    /// </summary>
    [Theory]
    [InlineData(TestVehicles.Boat, false)]
    [InlineData(Ship, false)]
    [InlineData(Ship, true)]
    [InlineData(Barge, false)]
    [InlineData(Barge, true)]
    public void LetGoOnWavesItStops(string kind, bool sideways)
    {
        float Drift(bool steered)
        {
            var (sim, v, driver) = Manned(kind, new AnchorTests.Swell(0.15f));
            using var _ = sim;
            var size = v.Definition.Size;
            float held = kind == TestVehicles.Boat ? 10 : 25, going = 0;
            var from = v.Position;
            if (steered)
            {
                for (float time = 0; time < held; time += 0.1f)
                    Hold(sim, driver, v.Position + Vector3.Transform(sideways ? new Vector3(1.8f * size.X, 0, 0) : new Vector3(0, 0, 20 * size.Z), v.Rotation), 0.1f);
                going = Vector3.Distance(from, v.Position) / held;
            }
            else sim.RunSeconds(held);

            sim.RunSeconds(kind == TestVehicles.Boat ? 8 : 60);
            from = v.Position;
            sim.RunSeconds(20);
            float on = Vector3.Distance(from, v.Position) / 20;
            output.WriteLine($"{kind}{(sideways ? " sideways" : "")}: {(steered ? $"steered at {going / 10:0.00}, then" : "lying still")} {on / 10:0.000} m/s");
            return on;
        }

        float lying = Drift(false), after = Drift(true);
        Assert.True(after < lying + 0.8f, $"goes on at {after}, where the waves drift it at {lying}");
    }

    /// <summary>
    /// With its screws dead nothing holds a hull let go: it is no more driven than one without a captain.
    /// </summary>
    [Fact]
    public void AHullLetGoWithADeadEngineRunsOn()
    {
        var (sim, v, driver) = Manned(Ship);
        using var _ = sim;
        Hold(sim, driver, Ahead(v, 100_000), 15);
        sim.RunSeconds(0.3f);
        Assert.True(v.Route.Stopping && !HullDynamics.Idle(v));
        v.EngineRuns = false;
        Assert.True(HullDynamics.Idle(v));
    }

    /// <summary>
    /// A new order takes a hull that is still stopping.
    /// </summary>
    [Fact]
    public void AHullStillStoppingIsSteeredOnAtOnce()
    {
        var (sim, v, driver) = Manned(Ship);
        using var _ = sim;
        Hold(sim, driver, Ahead(v, 100_000), 15);
        sim.RunSeconds(0.3f);
        Assert.True(v.Route.Stopping && v.Input.Throttle < 0);
        Hold(sim, driver, Ahead(v, 100_000), 0.1f);
        Assert.True(v.Route is { Steering: true, Stopping: false } && v.Input.Throttle > 0);
    }

    /// <summary>
    /// A hull held on a point comes to it whatever side of it that lies on, and does not leave it again: on full throttle to the last metres one
    /// ran far past, and a point beside it was circled for good.
    /// </summary>
    [Theory]
    [InlineData(TestVehicles.Boat, 0, 3.5f, 60)]
    [InlineData(TestVehicles.Boat, 2.5f, 1.2f, 60)]
    [InlineData(TestVehicles.Boat, 2.3f, 0, 60)]
    [InlineData(TestVehicles.Boat, -4.5f, 0, 60)]
    [InlineData(TestVehicles.Boat, 0, -4.5f, 60)]
    [InlineData(Ship, 0, 3.5f, 150)]
    [InlineData(Ship, 2.3f, 0, 150)]
    [InlineData(Ship, -4.5f, 0, 150)]
    [InlineData(Ship, 0, -2, 150)]
    [InlineData(Plain, 0, 1.5f, 150)]
    [InlineData(Plain, 2.3f, 0, 180)]
    [InlineData(Plain, -4.5f, 0, 180)]
    [InlineData(Barge, 0, 1.5f, 200)]
    [InlineData(Barge, 2.3f, 0, 200)]
    [InlineData(Barge, 0, -2, 200)]
    public void AHullComesToTheHeldPointAndStaysThere(string kind, float widths, float lengths, float seconds)
    {
        const float There = 15;
        var (sim, v, driver) = Manned(kind);
        using var _ = sim;
        var size = v.Definition.Size;
        var goal = v.Position + Vector3.Transform(new Vector3(widths * size.X, 0, lengths * size.Z), v.Rotation);
        float time = 0, came = -1, off = 0;
        Hold(sim, driver, goal, seconds, () =>
        {
            time += sim.World.TickSeconds;
            float far = Outside(v, goal);
            if (came < 0 && far < There) came = time;
            if (came >= 0) off = MathF.Max(off, far);
        });
        output.WriteLine($"{kind} at {widths} widths, {lengths} lengths: there in {came:0} s, then at most {off / 10:0.0} m off");
        Assert.True(came >= 0, $"it never came nearer than {Outside(v, goal)}");
        Assert.True(off < There + 0.1f * size.Z, $"it left the point by {off}");
    }
}
