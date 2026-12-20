using System.Numerics;
using Meitou.Data.World;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// A boat on the test lake.
/// </summary>
public class HullTests
{
    /// <summary>
    /// The lake's bed: 5 m under the water.
    /// </summary>
    const float LakeBed = WorldWater.Height - 50;

    /// <summary>
    /// How near its draft an empty boat floats (units: 3 cm).
    /// </summary>
    const float DraftTolerance = 0.3f;

    [Fact]
    public void ABoatFloatsAtItsDraftEmptyAndDeeperWithItsCrewAboard()
    {
        const float apart = 500;
        using var sim = new SimWorld(lakeBed: LakeBed);
        var (x, z) = (FlatGround.LakeCentre.X, FlatGround.LakeCentre.Y);
        var empty = sim.Get(sim.Spawn(TestVehicles.Boat, x, z));
        var crewed = sim.Get(sim.Spawn(TestVehicles.Boat, x + apart, z));
        for (int seat = 0; seat < crewed.Definition.Seats.Count; seat++)
            Assert.True(sim.Seat(crewed.Id, sim.AddCharacter(x + apart + 10 * seat, z), seat));

        sim.RunSeconds(4);

        static float Draft(Vehicle v) => WorldWater.Height - (v.Position.Y - v.Definition.Size.Y / 2);
        Assert.Equal(TestVehicles.BoatDraft, Draft(empty), DraftTolerance);
        Assert.True(crewed.Load > 0);
        Assert.True(Draft(crewed) > Draft(empty) + DraftTolerance, $"a crewed boat floats at {Draft(crewed)}, an empty one at {Draft(empty)}");
        Assert.True(Draft(crewed) < crewed.Definition.Size.Y, "the crewed boat sank");
    }

    /// <summary>
    /// The boat with a brake that gives little of itself (as the mods' boats have it): what stops it is its screw.
    /// </summary>
    static readonly VehicleDefinition Slow = TestVehicles.BoatDefinition with { Braking = 10 };

    /// <summary>
    /// A world with <see cref="Slow"/> crewed on the lake, at <paramref name="z"/> off its middle, its engine started.
    /// </summary>
    static (SimWorld Sim, Vehicle Boat) Crewed(float z)
    {
        var definitions = TestVehicles.All.ToDictionary();
        definitions[TestVehicles.Boat] = Slow;
        var sim = new SimWorld(definitions: definitions, lakeBed: LakeBed);
        var (x, at) = (FlatGround.LakeCentre.X, FlatGround.LakeCentre.Y + z);
        var id = sim.Spawn(TestVehicles.Boat, x, at);
        Assert.True(sim.Seat(id, sim.AddCharacter(x, at)));
        sim.RunSeconds(2);
        return (sim, sim.Get(id));
    }

    /// <summary>
    /// One tick with the driver steering at <paramref name="goal"/> (as a held button gives orders).
    /// </summary>
    static void Steer(SimWorld sim, Vehicle boat, Vector3 goal) => sim.InTick(_ =>
    {
        if (boat.Route.Goal != goal) boat.Route.Set(goal);
        (boat.Route.Steering, boat.Route.SinceOrder) = (true, 0);
    });

    [Fact]
    public void ABoatAtSpeedAskedAsternBrakesAtOnceWithItsScrewAndGoesOnAstern()
    {
        var (sim, boat) = Crewed(-1000);
        using var _ = sim;
        float dt = sim.World.TickSeconds;
        var ahead = boat.Position + Vector3.UnitZ * 1500;
        for (int tick = 0; tick < 3 / dt; tick++) Steer(sim, boat, ahead);
        float fast = boat.Speed;
        Assert.True(fast > 0.8f * boat.Definition.TopSpeed, $"only {fast} of {boat.Definition.TopSpeed}");

        // A point held just astern: the driver backs to it, the screw turned astern at once.
        var heading = boat.Forward;
        Vector3 Astern() => boat.Position - heading * (boat.Definition.Size.Z / 2 + 50);
        Steer(sim, boat, Astern());
        float slowed = (fast - boat.Speed) / dt;
        float expected = (Slow.Hull!.Drag * fast * fast + Slow.Hull.Astern * Slow.Power.Watts * 100 / fast) / boat.Mass;
        Assert.Equal(expected, slowed, expected * 0.15f);
        Assert.True(boat.Input.Throttle < 0 && boat.Input.Brake == 0, $"throttle {boat.Input.Throttle} brake {boat.Input.Brake}");

        // On through a stop with no coasting: slower every tick until it makes way astern.
        float last = boat.Speed;
        for (int tick = 0; tick < 2 / dt && boat.Speed > -20; tick++)
        {
            Steer(sim, boat, Astern());
            Assert.True(boat.Speed < last - 1, $"tick {tick}: {last} then {boat.Speed}");
            last = boat.Speed;
        }

        Assert.True(boat.Speed <= -20, $"only {boat.Speed} astern");
    }

    [Fact]
    public void ABoatSentToAPointStopsThereWithoutOvershooting()
    {
        var (sim, boat) = Crewed(-1000);
        using var _ = sim;
        var goal = boat.Position + Vector3.UnitZ * 1600;
        sim.Vehicles.DriveTo(boat.Id, goal);
        float fastest = 0, farthest = float.MinValue;
        for (int second = 0; second < 40 && boat.Route.Goal is not null; second++)
        {
            for (int tick = 0; tick < 1 / sim.World.TickSeconds; tick++)
            {
                sim.Run(1);
                (fastest, farthest) = (MathF.Max(fastest, boat.Speed), MathF.Max(farthest, boat.Position.Z + boat.Definition.Size.Z / 2 - goal.Z));
            }
        }

        Assert.Null(boat.Route.Goal);
        Assert.True(fastest > 0.8f * boat.Definition.TopSpeed, $"only {fastest}");
        float off = MathF.Abs(boat.Position.Z - goal.Z);
        Assert.True(off < 1.5f * boat.Definition.Size.Z, $"stopped {off} from its goal");
        Assert.True(farthest < boat.Definition.Size.Z / 2, $"its bow went {farthest} past its goal");
        sim.RunSeconds(3);
        Assert.True(MathF.Abs(boat.Speed) < 3, $"still at {boat.Speed}");
    }
}
