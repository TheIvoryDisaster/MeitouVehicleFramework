using System.Numerics;
using System.Text.Json.Nodes;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// Shells in the world and what the framework gives a weapon that launches them (<see cref="VehicleShells"/>, <see cref="StationTick.Crowd(System.Numerics.Vector3, float, float)"/>),
/// through the tests' own salvo weapon (<see cref="TestSalvo"/>): hostiles and friends round a point are counted, the ammo store is its only
/// source, every shell of one tick has rolls and a mouth of its own, a weapon that claims only crowds shares its operator's target with a gun
/// without starving it; the shells are deterministic, go through a save, a shell no weapon names is dropped, and a burst hurts by distance
/// within its reach and nobody beyond.
/// </summary>
public partial class WeaponTests
{
    static readonly ShellDefinition Rocket = new("test-rocket");
    static readonly TestSalvo Salvoes = new(Rocket) { Ammo = [TestVehicles.Ammo.Id] };
    static readonly CarriageDefinition Lofted = new() { Left = 1, Right = 1, Up = 1, TurnRate = 3 };

    static WeaponStationDefinition Salvo(TestSalvo salvo, IWeaponTargeting? targeting) =>
        Mount("rockets", salvo.Weapon() with { Carriage = Lofted }, WeaponOperator.Seat(Passenger)) with { Targeting = targeting };

    static readonly WeaponStationDefinition RocketStation = Salvo(Salvoes, Nearest.Instance);

    /// <summary>
    /// Two more hostiles beside the scene's target at (0, <paramref name="z"/>): a crowd of three within the burst's reach.
    /// </summary>
    static void Crowd(Scene range, float z)
    {
        range.Hostile(-20, z);
        range.Hostile(20, z);
    }

    static WeaponState Rockets(Scene range) => range.Station("rockets").Weapons[0];

    [Fact]
    public void ALoneTargetIsNotFiredOnButTheTubesLoadOneEveryReloadTime()
    {
        using var range = new Scene([RocketStation], z: 800);
        range.Load(10);

        range.Sim.Run(31);
        Assert.Equal(2, Rockets(range).Memory[TestSalvo.Loaded]);
        Assert.Equal(8, VehicleAmmo.Count(range.V.AmmoStore, Salvoes.Ammo));

        range.Sim.RunSeconds(4);
        Assert.Equal(Salvoes.Tubes, Rockets(range).Memory[TestSalvo.Loaded]);
        Assert.Equal(10 - Salvoes.Tubes, VehicleAmmo.Count(range.V.AmmoStore, Salvoes.Ammo));
        Assert.Equal(0, Rockets(range).Shots);
        Assert.Equal(0, range.Sim.Vehicles.Shells.Count);
    }

    [Theory]
    [InlineData(4f / 30, 1)]
    [InlineData(1f / 60, 2)]
    public void ATenTubeSalvoLeavesOnePerIntervalInTheTubesOrder(float interval, int perTick)
    {
        System.Numerics.Vector3[] mouths = [.. Enumerable.Range(0, 10).Select(i => new System.Numerics.Vector3(i * 2 - 9, 0, 0))];
        var salvo = Salvoes with { Tubes = 10, Interval = interval, Mouths = mouths };
        using var range = new Scene([Salvo(salvo, Nearest.Instance)], z: 800);
        Crowd(range, 800);
        range.Load(20);
        var left = new SortedDictionary<int, (int Tick, float X)>();
        for (int tick = 0; tick < 600 && left.Count < 10; tick++)
        {
            range.Sim.Run(1);
            foreach (var s in range.Sim.Vehicles.Shells.Flying)
                left.TryAdd(s.Id, (tick, s.Position.X - s.Velocity.X * s.Age));
        }

        var ticks = left.Values.Select(l => l.Tick).ToArray();
        Assert.Equal(10, ticks.Length);
        int every = (int)MathF.Round(interval * 30);
        Assert.All(ticks.GroupBy(t => t), g => Assert.InRange(g.Count(), perTick - 1, perTick + 1));
        if (every >= 1) Assert.All(ticks.Skip(1).Zip(ticks, (b, a) => b - a), gap => Assert.InRange(gap, every - 1, every + 1));
        else Assert.InRange(ticks[^1] - ticks[0], 10 / perTick - 2, 10 / perTick);
        float[] xs = [.. left.Values.Select(l => l.X)];
        for (int k = 1; k < xs.Length; k++) Assert.True(xs[k] > xs[k - 1], $"shell {k} left from {xs[k]}, not past {xs[k - 1]}");
    }

    [Fact]
    public void NoTwoShellsOfASalvoShareAPath()
    {
        using var range = new Scene([Salvo(Salvoes with { Tubes = 10 }, Nearest.Instance)], z: 800);
        Crowd(range, 800);
        range.Load(20);
        var launches = new Dictionary<int, System.Numerics.Vector3>();
        for (int i = 0; i < 600 && launches.Count < 10; i++)
        {
            range.Sim.Run(1);
            foreach (var s in range.Sim.Vehicles.Shells.Flying) launches.TryAdd(s.Id, s.Velocity);
        }

        Assert.Equal(10, launches.Count);
        var ways = launches.Values.Select(v => (MathF.Atan2(v.X, v.Z), new System.Numerics.Vector2(v.X, v.Z).Length())).ToArray();
        for (int a = 0; a < ways.Length; a++)
            for (int b = a + 1; b < ways.Length; b++) Assert.NotEqual(ways[a], ways[b]);
    }

    [Theory]
    [InlineData(350, true)]
    [InlineData(1400, false)]
    public void AFriendBesideTheAimIsSafeNearButNotFar(float z, bool fires)
    {
        using var range = new Scene([RocketStation], z: z);
        Crowd(range, z);
        range.Sim.AddCharacter(60, z, player: true);
        range.Load(10);

        range.Sim.RunSeconds(5);

        Assert.Equal(fires, Rockets(range).Shots > 0);
    }

    [Fact]
    public void AFriendInTheBurstKeepsTheSalvoBack()
    {
        using var range = new Scene([RocketStation], z: 800);
        Crowd(range, 800);
        range.Sim.AddCharacter(0, 840, player: true);
        range.Load(10);

        range.Sim.RunSeconds(5);

        Assert.Equal(Salvoes.Tubes, Rockets(range).Memory[TestSalvo.Loaded]);
        Assert.Equal(0, Rockets(range).Shots);
    }

    [Fact]
    public void WithTheStoreEmptyItFiresWhatItHasAndThenStops()
    {
        using var range = new Scene([RocketStation], z: 800);
        Crowd(range, 800);
        range.Load(2);

        range.Sim.RunSeconds(6);

        Assert.Equal(2, Rockets(range).Shots);
        Assert.Equal(0, Rockets(range).Memory[TestSalvo.Loaded]);
        Assert.Equal(0, VehicleAmmo.Count(range.V.AmmoStore, Salvoes.Ammo));
    }

    [Theory]
    [InlineData(200)]
    [InlineData(250)]
    [InlineData(1700)]
    public void ACrowdNearerThanItsLeastRangeOrBeyondItsRangeIsNotFiredOn(float z)
    {
        using var range = new Scene([RocketStation], z: z);
        Crowd(range, z);
        range.Load(10);

        range.Sim.RunSeconds(5);

        Assert.Equal(0, Rockets(range).Shots);
    }

    [Fact]
    public void ALoneHostileIsTheGunsTargetAndAWeaponForCrowdsDoesNotClaimIt()
    {
        using var range = new Scene([Salvo(Salvoes, null), GameGun]);
        range.Load(20);

        range.Sim.RunSeconds(3);

        Assert.Equal(range.Target, range.Station("gun").Target);
        Assert.True(range.Station("gun").Weapons[0].Shots > 0);
        Assert.Equal(0, Rockets(range).Shots);
    }

    [Fact]
    public void ACrowdIsTheTargetOfBothTheGunAndTheWeaponForCrowds()
    {
        using var range = new Scene([Salvo(Salvoes, null), GameGun], z: 700);
        Crowd(range, 700);
        range.Load(20);

        range.Sim.RunSeconds(4);

        Assert.Equal(range.Station("gun").Target, range.Station("rockets").Target);
        Assert.True(range.Station("gun").Weapons[0].Shots > 0);
        Assert.True(Rockets(range).Shots > 0);
    }

    [Fact]
    public void ACrowdOutOfTheGunsReachIsStillTheTargetOfTheWeaponForCrowds()
    {
        using var range = new Scene([Salvo(Salvoes, null), GameGun], z: 1200);
        Crowd(range, 1200);
        range.Load(20);

        range.Sim.RunSeconds(4);

        Assert.True(Rockets(range).Shots > 0);
        Assert.Equal(0, range.Station("gun").Weapons[0].Shots);
    }

    /// <summary>
    /// A scene with a salvo of shells in the air.
    /// </summary>
    static Scene InFlight()
    {
        var range = new Scene([RocketStation], z: 1200);
        Crowd(range, 1200);
        range.Load(10);
        for (int i = 0; i < 300 && range.Sim.Vehicles.Shells.Count < 2; i++) range.Sim.Run(1);

        Assert.True(range.Sim.Vehicles.Shells.Count >= 2);
        return range;
    }

    [Fact]
    public void TwoRunsWithShellsInFlightStayInStep()
    {
        ulong[] Run()
        {
            using var range = InFlight();
            var hashes = new List<ulong>();
            for (int i = 0; i < 8; i++)
            {
                range.Sim.RunSeconds(0.5f);
                hashes.Add(range.Sim.Hash());
            }

            return [.. hashes];
        }

        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void ShellsInFlightGoThroughASaveAndFlyOnAsBefore()
    {
        byte[] save;
        Vector3[] later;
        using (var before = InFlight())
        {
            save = before.Sim.Save();
            before.Sim.Run(20);
            later = [.. before.Sim.Vehicles.Shells.Flying.Select(s => s.Position)];
        }

        using var after = new Scene([RocketStation], z: 1200, save: save);
        Crowd(after, 1200);
        after.Sim.Run(20);

        Assert.NotEmpty(later);
        Assert.Equal(later, after.Sim.Vehicles.Shells.Flying.Take(later.Length).Select(s => s.Position));
    }

    [Fact]
    public void AShellNoWeaponNamesAnyMoreIsDroppedOnLoad()
    {
        byte[] save;
        int flying;
        using (var before = InFlight())
        {
            flying = before.Sim.Vehicles.Shells.Count;
            save = before.Sim.Save();
        }

        var file = JsonNode.Parse(save)!;
        file["Shells"]![0]!["Definition"] = "gone-rocket";

        using var after = new Scene([RocketStation], z: 1200, save: System.Text.Encoding.UTF8.GetBytes(file.ToJsonString()));
        Assert.Equal(flying - 1, after.Sim.Vehicles.Shells.Count);
    }

    [Fact]
    public void ABurstHurtsEveryoneWithinItsReachLessFurtherOutAndNobodyBeyond()
    {
        using var range = new Scene([RocketStation], z: 3000);
        var point = new Vector3(500, 0, 500);
        float reach = Rocket.Blast.Reach;
        float[] distances = [reach * Rocket.Blast.Core, reach * 0.5f, reach * 0.75f, reach * 0.95f, reach * 1.2f];
        // Two of the player's own: a burst spares no side.
        var people = distances.Select((d, i) => range.Sim.AddCharacter(point.X + d, point.Z, player: i % 2 == 0)).ToArray();
        List<(int Slot, float Share)> struck = [];

        range.Sim.InTick(world => struck = range.Sim.Vehicles.Burst(world, Rocket.Blast, point with { Y = range.Sim.Walk.GroundHeight(point.X, point.Z) }, -1, 1));

        float[] shares = [.. people.Select(id =>
        {
            Assert.True(range.Sim.World.Characters.TryResolveNext(id, out int slot));
            return struck.Find(s => s.Slot == slot).Share;
        })];
        for (int k = 1; k < 4; k++) Assert.True(shares[k] < shares[k - 1], $"{shares[k]} at {distances[k]} is not under {shares[k - 1]}");
        Assert.True(shares[3] > 0);
        Assert.Equal(0, shares[4]);
    }

    [Fact]
    public void ABystanderIsThrownAwayFromTheBurstAndUpTheHarderTheNearer()
    {
        using var range = new Scene([RocketStation], z: 3000);
        var blasts = new VehicleBlasts(null, Meitou.Simulation.RngPurpose.Spawn);
        var blast = Rocket.Blast;
        var point = new Vector3(500, SimWorld.Ground, 500);
        float[] distances = [blast.Reach * 0.2f, blast.Reach * 0.5f, blast.Reach * 0.9f];

        var throws = distances.Select(d =>
        {
            var at = point + new Vector3(d * 0.6f, 0, -d * 0.8f);
            var speed = blasts.Thrown(range.Sim.World, 7, at, point, blast, blast.Share(d));
            Assert.True(Vector3.Dot(speed with { Y = 0 }, (at - point) with { Y = 0 }) > 0 && speed.Y > 0);
            return speed.Length();
        }).ToArray();

        Assert.True(throws[0] > throws[1] && throws[1] > throws[2]);
    }
}
