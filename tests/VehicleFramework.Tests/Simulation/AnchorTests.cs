using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using Meitou.Data.World;
using Meitou.Simulation;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// A hull's anchors (<see cref="VehicleAnchors"/>): let go at random intervals to the bed and dug in, holding the hull on their chains as a leash
/// (shoved, pushed as by its screws, swung round to the chain at its bow), steadier on the waves, the ramp's rule and the refusals, the spawn
/// rule, the save and the hash, an older save's hull loading with them stowed, and a hull whose anchors stay stowed moving exactly as one without.
/// </summary>
public class AnchorTests(ITestOutputHelper output)
{
    /// <summary>
    /// A 40 m, 400 t ship with two anchors at its bow (no ramp).
    /// </summary>
    static readonly VehicleDefinition Ship = TestVehicles.BoatDefinition with
    {
        Size = new Vector3(80, 50, 400), Mass = 400_000, Health = 5000, Power = VehiclePower.Engine(1_500_000),
        Hull = new WaterHull
        {
            Draft = 15, Form = new HullForm { Deadrise = 0.2f, Entrance = 0.45f, BowRise = 0.15f, Transom = 0.6f },
            Anchors = new AnchorGear { Places = [new AnchorPlace(new Vector3(-20, 15, 190)), new AnchorPlace(new Vector3(20, 15, 190))], Size = 20, ChainLength = 800 },
        },
    };

    /// <summary>
    /// The ship with no brake of its own: lying still, a hull's least brake stops all its way along its length, and pushed it swings its length
    /// into the push and stops; without it the chain alone holds it.
    /// </summary>
    static readonly VehicleDefinition Unbraked = Ship with { Braking = 0 };

    /// <summary>
    /// The ship with one anchor, at its stem.
    /// </summary>
    static readonly VehicleDefinition OneAnchor = Ship with
    {
        Hull = Ship.Hull! with { Anchors = Ship.Hull.Anchors! with { Places = [new AnchorPlace(new Vector3(0, 15, 195))] } },
    };

    /// <summary>
    /// The test boat with a ramp at its bow and an anchor beside it, as a landing craft has.
    /// </summary>
    static readonly VehicleDefinition Lander = TestVehicles.BoatDefinition with
    {
        Ramp = new RampDefinition(new Vector3(0, 1, 18), 8, 6) { AtFront = true, Seconds = 1 },
        Hull = new WaterHull { Draft = TestVehicles.BoatDraft, Anchors = new AnchorGear { Places = [new AnchorPlace(new Vector3(4, 2, 16))], Size = 3, ChainLength = 500 } },
    };

    /// <summary>
    /// A small boat's grapnel on a rope: a short line hauled in slowly by hand, a light anchor sinking slowly.
    /// </summary>
    static readonly VehicleDefinition Rope = TestVehicles.BoatDefinition with
    {
        Hull = new WaterHull
        {
            Draft = TestVehicles.BoatDraft,
            Anchors = new AnchorGear { Places = [new AnchorPlace(new Vector3(0, 4, 17))], Size = 3, ChainLength = 250, HaulSpeed = 5, SinkSpeed = 8 },
        },
    };

        static string Tr(string text) => global::VehicleFramework.Texts.Tr(text);

    /// <summary>
    /// Waves of two trains whose height can be changed, their lengths <paramref name="stretch"/> times 500 and 200 units (their periods the deep
    /// water's for them).
    /// </summary>
    internal sealed class Swell(float scale, float stretch = 1) : IHullWaves
    {
        public float Scale { get; set; } = scale;

        public (float Height, float Rate)? At(VehicleId hull, float x, float z, double ticks)
        {
            float Train(double t, float a, float length, float wx, float wz) =>
                a * MathF.Sin((float)(2 * Math.PI * ((x * wx + z * wz) / length - t / 30 / Math.Sqrt(2 * Math.PI * length / VehiclePhysics.Gravity))));
            float Height(double t) => WorldWater.Height + Scale * (Train(t, 6, 500 * stretch, 0.8f, 0.6f) + Train(t, 3, 200 * stretch, -0.3f, 0.95f));
            return (Height(ticks), Height(ticks + 0.5) - Height(ticks - 0.5));
        }

        public bool Covers(VehicleId hull, double ticks) => true;
    }

    /// <summary>
    /// A world of open sea 30 m deep (or over a bed at <paramref name="bed"/>'s height, read each time) with <paramref name="hull"/> as the test
    /// boat.
    /// </summary>
    static SimWorld Sea(VehicleDefinition hull, IHullWaves? waves = null, Func<float>? bed = null, byte[]? save = null)
    {
        var definitions = TestVehicles.All.ToDictionary();
        definitions[TestVehicles.Boat] = hull;
        Func<float, float, float> shape = bed is null ? HullRide.Deep : (_, _) => bed() - SimWorld.Ground;
        return new SimWorld(definitions: definitions, shape: shape, waves: waves, save: save);
    }

    static void Order(SimWorld sim, Vehicle v, bool drop, float seconds = 0.1f)
    {
        sim.Send(tick => new AnchorOrder(v.Id, drop) { Tick = tick });
        sim.RunSeconds(seconds);
    }

    static void Ramp(SimWorld sim, Vehicle v, bool lower)
    {
        sim.Send(tick => new RampOrder(v.Id, lower) { Tick = tick });
        sim.RunSeconds(2);
    }

    /// <summary>
    /// Runs until every anchor of <paramref name="v"/> is down, at most <paramref name="seconds"/>.
    /// </summary>
    static void UntilDown(SimWorld sim, Vehicle v, float seconds = 40)
    {
        for (float t = 0; t < seconds && !VehicleAnchors.Anchored(v); t += sim.World.TickSeconds) sim.Run(1);
        Assert.True(VehicleAnchors.Anchored(v), "the anchors never got down");
    }

    /// <summary>
    /// A ship spawned on the deep sea, its anchors down.
    /// </summary>
    static (SimWorld Sim, Vehicle Ship) Anchored(VehicleDefinition d, IHullWaves? waves = null)
    {
        var sim = Sea(d, waves);
        var v = sim.Get(sim.Spawn(TestVehicles.Boat));
        sim.RunSeconds(3);
        Order(sim, v, drop: true);
        UntilDown(sim, v);
        return (sim, v);
    }

    static Vector3 World(Vehicle v, Vector3 local) => v.Position + Vector3.Transform(local, v.Rotation);

    /// <summary>
    /// How far each hawse of <paramref name="v"/> lies across the water from over its anchor, the farthest (units).
    /// </summary>
    static float Stray(Vehicle v)
    {
        var gear = v.Definition.Hull!.Anchors!;
        float most = 0;
        for (int i = 0; i < v.Anchors.Length; i++)
        {
            var hawse = World(v, gear.Places[i].Hawse);
            most = MathF.Max(most, Vector2.Distance(new(hawse.X, hawse.Z), new(v.Anchors[i].Position.X, v.Anchors[i].Position.Z)));
        }

        return most;
    }

    [Fact]
    public void LetGoAnchorsFallAtRandomIntervalsTheFirstAtOnceToTheBedAndDigInByHalfTheirSize()
    {
        float[] LetGo(out SimWorld sim, out Vehicle v)
        {
            sim = Sea(Ship);
            v = sim.Get(sim.Spawn(TestVehicles.Boat));
            sim.RunSeconds(3);
            var times = new float[2];
            Order(sim, v, drop: true, seconds: 0);
            for (int t = 0; t < 40 / sim.World.TickSeconds; t++)
            {
                sim.Run(1);
                for (int i = 0; i < 2; i++)
                    if (times[i] == 0 && v.Anchors[i].Phase != AnchorPhase.Waiting) times[i] = (t + 1) * sim.World.TickSeconds;
            }

            return times;
        }

        var times = LetGo(out var first, out var ship);
        using var keep = first;
        output.WriteLine($"let go after {times[0]:0.00} s and {times[1]:0.00} s");
        Assert.NotEqual(times[0], times[1]);
        Assert.All(times, t => Assert.InRange(t, 0, Ship.Hull!.Anchors!.LetGoSpread + 0.1f));
        // The spread is between them: the first does not wait.
        Assert.Equal(first.World.TickSeconds, times.Min());
        Assert.True(VehicleAnchors.Anchored(ship));
        var gear = Ship.Hull!.Anchors!;
        for (int i = 0; i < 2; i++)
        {
            var a = ship.Anchors[i];
            float bed = first.Walk.TerrainHeight(a.Position.X, a.Position.Z);
            // Its shackle on the bed, its crown half its size into it, its shank pointing away from the hull.
            Assert.Equal(bed, a.Position.Y, 3);
            var view = VehicleAnchors.View(ship, i);
            var shank = Vector3.Transform(-Vector3.UnitY * gear.Size, view.Rotation);
            Assert.Equal(bed - gear.Size / 2, a.Position.Y + shank.Y, 3);
            var hawse = World(ship, gear.Places[i].Hawse);
            Assert.True(Vector2.Dot(new(shank.X, shank.Z), new(hawse.X - ship.Position.X, hawse.Z - ship.Position.Z)) > 0);
            // It fell straight down from its hawse; the ship lay still.
            Assert.InRange(Vector2.Distance(new(hawse.X, hawse.Z), new(a.Position.X, a.Position.Z)), 0, 10);
            // Its chain runs from the hawse down to it and across the leash's reach.
            Assert.True(a.Chain > hawse.Y - a.Position.Y);
        }

        // The same world lets them go the same way.
        var again = LetGo(out var second, out var _);
        using var __ = second;
        Assert.Equal(times, again);
        Assert.Equal(first.Hash(), second.Hash());
    }

    [Fact]
    public void AnAnchoredHullShovedAwayIsHeldNearItsReachAndNothingElseHoldsIt()
    {
        var (sim, ship) = Anchored(Unbraked);
        using var _ = sim;
        float reach = VehicleAnchors.LeashOf(Ship, Ship.Hull!.Anchors!), most = 0;
        sim.Send(tick => new ShoveVehicle(ship.Id, Vector3.Normalize(Vector3.Transform(Vector3.UnitX, ship.Rotation) with { Y = 0 }) * 80) { Tick = tick });
        for (int t = 0; t < 60 / sim.World.TickSeconds; t++)
        {
            sim.Run(1);
            most = MathF.Max(most, Stray(ship));
        }

        output.WriteLine($"reach {reach / 10:0.0} m, strayed {most / 10:0.0} m, lies {Stray(ship) / 10:0.0} m off at {ship.GroundSpeed / 10:0.00} m/s");
        Assert.InRange(most, reach, 1.5f * reach);
        Assert.InRange(Stray(ship), 0, 1.3f * reach);
        Assert.InRange(ship.GroundSpeed, 0, 2);
    }

    /// <summary>
    /// Pushed on and on with <paramref name="times"/> the push its screws give from rest, <paramref name="degrees"/> off its heading (across, the
    /// water's hold slows it more).
    /// </summary>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(180, 1)]
    [InlineData(90, 4)]
    [InlineData(45, 4)]
    public void AnAnchoredHullPushedOnIsHeldNearItsReach(float degrees, float times)
    {
        var (sim, ship) = Anchored(Unbraked);
        using var _ = sim;
        float reach = VehicleAnchors.LeashOf(Ship, Ship.Hull!.Anchors!), most = 0;
        float push = times * HullScrew.Thrust(Ship, Ship.Power.Watts, 0) / ship.Mass, a = degrees * MathF.PI / 180;
        var way = Vector3.Normalize(Vector3.Transform(new Vector3(MathF.Sin(a), 0, MathF.Cos(a)), ship.Rotation) with { Y = 0 });
        for (int t = 0; t < 90 / sim.World.TickSeconds; t++)
        {
            sim.Send(tick => new ShoveVehicle(ship.Id, way * push * sim.World.TickSeconds) { Tick = tick });
            sim.Run(1);
            most = MathF.Max(most, Stray(ship));
        }

        output.WriteLine($"push {push / 10:0.00} m/s², reach {reach / 10:0.0} m, strayed {most / 10:0.0} m, lies {Stray(ship) / 10:0.0} m off at {ship.GroundSpeed / 10:0.00} m/s");
        Assert.InRange(most, reach, 1.6f * reach);
        Assert.InRange(ship.GroundSpeed, 0, 5);
    }

    [Fact]
    public void AHullPushedAcrossSwingsRoundToTheChainAtItsBow()
    {
        var (sim, ship) = Anchored(OneAnchor);
        using var _ = sim;
        float push = 0.3f * HullScrew.Thrust(OneAnchor, OneAnchor.Power.Watts, 0) / ship.Mass;
        var across = Vector3.Normalize(Vector3.Transform(Vector3.UnitX, ship.Rotation) with { Y = 0 });
        float yaw = ship.Yaw;
        for (int t = 0; t < 180 / sim.World.TickSeconds; t++)
        {
            sim.Send(tick => new ShoveVehicle(ship.Id, across * push * sim.World.TickSeconds) { Tick = tick });
            sim.Run(1);
        }

        float turned = MathF.IEEERemainder(ship.Yaw - yaw, 2 * MathF.PI) * 180 / MathF.PI;
        var toAnchor = new Vector2(ship.Anchors[0].Position.X - ship.Position.X, ship.Anchors[0].Position.Z - ship.Position.Z);
        output.WriteLine($"turned {turned:0.0} degrees, its bow {MathF.Acos(Vector2.Dot(Vector2.Normalize(toAnchor), Vector2.Normalize(new(ship.Forward.X, ship.Forward.Z)))) * 180 / MathF.PI:0.0} degrees off the chain");
        // Pushed toward its +x, its stern goes on and its bow is held: it turns its nose toward -x, toward the anchor.
        Assert.True(Vector3.Dot(ship.Forward, across) < -0.3f, $"turned {turned:0.0}");
    }

    [Fact]
    public void AnAnchoredHullRidesTheWavesNoticeablyLessButStillRidesThem()
    {
        (float Heave, float Tilt) Ride(bool anchor)
        {
            var sea = new Swell(0, stretch: 4);
            using var sim = Sea(Ship, sea);
            var v = sim.Get(sim.Spawn(TestVehicles.Boat));
            sim.RunSeconds(3);
            if (anchor)
            {
                Order(sim, v, drop: true);
                UntilDown(sim, v);
            }

            sea.Scale = 2;
            sim.RunSeconds(20);
            var heights = new List<float>();
            var tilts = new List<float>();
            for (int t = 0; t < 40 / sim.World.TickSeconds; t++)
            {
                sim.Run(1);
                heights.Add(v.Position.Y);
                tilts.Add(MathF.Acos(Math.Clamp(Vector3.Transform(Vector3.UnitY, v.Rotation).Y, -1, 1)));
            }

            // The waves' heave: what is left of its height about its mean over the 10 s round each moment (it swings round its anchor and
            // drifts with the sea's push much more slowly).
            int window = (int)(5 / sim.World.TickSeconds);
            float squares = 0;
            int count = 0;
            for (int i = window; i < heights.Count - window; i++, count++)
            {
                float mean = heights.Skip(i - window).Take(2 * window + 1).Average();
                squares += (heights[i] - mean) * (heights[i] - mean);
            }

            return (MathF.Sqrt(squares / count), MathF.Sqrt(tilts.Average(x => x * x)));
        }

        var free = Ride(anchor: false);
        var held = Ride(anchor: true);
        output.WriteLine($"heave {free.Heave:0.00} -> {held.Heave:0.00} units, tilt {free.Tilt * 180 / MathF.PI:0.00} -> {held.Tilt * 180 / MathF.PI:0.00} degrees");
        Assert.InRange(held.Heave / free.Heave, 0.1f, 0.8f);
        Assert.InRange(held.Tilt / free.Tilt, 0.1f, 0.8f);
    }

    [Fact]
    public void ARampIsLoweredOnlyAtAnchorAndTheAnchorIsNotWeighedWhileItIsDown()
    {
        using var sim = Sea(Lander);
        var boat = sim.Get(sim.Spawn(TestVehicles.Boat));
        sim.RunSeconds(3);
        sim.World.TakeMessages();

        Ramp(sim, boat, lower: true);
        Assert.False(boat.RampDown);
        Assert.Contains(Tr("The ramp can only be lowered at anchor or aground."), sim.World.TakeMessages());

        Order(sim, boat, drop: true);
        UntilDown(sim, boat);
        Ramp(sim, boat, lower: true);
        Assert.True(boat.RampDown);

        Order(sim, boat, drop: false, seconds: 1);
        Assert.Contains(Tr("The anchor can't be weighed while the ramp is down."), sim.World.TakeMessages());
        Assert.True(VehicleAnchors.Anchored(boat));

        Ramp(sim, boat, lower: false);
        sim.RunSeconds(2);
        Order(sim, boat, drop: false, seconds: 0.5f);
        Assert.Equal(AnchorPhase.Hauling, boat.Anchors[0].Phase);
        sim.RunSeconds(20);
        Assert.Equal(AnchorPhase.Stowed, boat.Anchors[0].Phase);
        Assert.False(VehicleAnchors.Out(boat));
    }

    [Fact]
    public void ARampIsLoweredTouchingTheBottomWithoutAnchoring()
    {
        float bed = WorldWater.Height - 100;
        using var sim = Sea(Lander, bed: () => bed);
        var boat = sim.Get(sim.Spawn(TestVehicles.Boat));
        sim.RunSeconds(3);
        // The bed comes up under its bottom.
        bed = boat.Position.Y - Lander.Size.Y / 2;
        Ramp(sim, boat, lower: true);
        Assert.True(boat.RampDown);
        Assert.False(VehicleAnchors.Out(boat));
    }

    [Fact]
    public void TheSeasRuleStillHoldsAtAnchor()
    {
        var sea = new Swell(0);
        using var sim = Sea(Lander, sea);
        var boat = sim.Get(sim.Spawn(TestVehicles.Boat));
        sim.RunSeconds(3);
        Order(sim, boat, drop: true);
        UntilDown(sim, boat);
        sea.Scale = 0.3f;
        sim.RunSeconds(30);
        Assert.True(HullSea.TooRough(boat));
        sim.World.TakeMessages();
        Ramp(sim, boat, lower: true);
        Assert.False(boat.RampDown);
        Assert.Contains(Tr("The sea is too rough to lower the ramp: find calmer water near the coast."), sim.World.TakeMessages());
    }

    /// <summary>
    /// A skiff, the ship and a 90 m, 6,000 t ship, each with its anchors at its bow (or one at its stern), over the 30 m deep sea.
    /// </summary>
    static VehicleDefinition Sized(string size, bool stern = false)
    {
        AnchorPlace[] Bow(float x, float y, float z) => stern ? [new AnchorPlace(new Vector3(0, y, -z))] : [new AnchorPlace(new Vector3(-x, y, z)), new AnchorPlace(new Vector3(x, y, z))];
        return size switch
        {
            "skiff" => TestVehicles.BoatDefinition with
            {
                Braking = 2,
                Hull = new WaterHull { Draft = TestVehicles.BoatDraft, Anchors = new AnchorGear { Places = stern ? [new AnchorPlace(new Vector3(0, 2, -17))] : [new AnchorPlace(new Vector3(0, 2, 17))], Size = 3, ChainLength = 800 } },
            },
            // A light, fast planing hull (5.5 m, 600 kg on 250 kW), its line led over its stem high above the water.
            "racer" => TestVehicles.BoatDefinition with
            {
                Size = new Vector3(18, 6, 55), CentreOfMass = new Vector3(0, -1.5f, -3), Mass = 600, Power = VehiclePower.Engine(250_000),
                Seats = [new SeatDefinition(new Vector3(-4, 0, -13)) { Driver = true, Secured = false }, new SeatDefinition(new Vector3(4, 0, -13)) { Secured = false }],
                Hull = new WaterHull
                {
                    Draft = 1.5f, ScrewDiameter = 2, ScrewPitch = 450, Form = new HullForm { Deadrise = 0.05f, Entrance = 0.3f, BowRise = 0.5f, Transom = 1 },
                    Anchors = new AnchorGear { Places = [new AnchorPlace(new Vector3(2.4f, 5.7f, 28.7f))], Size = 4, ChainLength = 800 },
                },
            },
            "ship" => Ship with { Braking = 1, Hull = Ship.Hull! with { Anchors = Ship.Hull.Anchors! with { Places = Bow(20, 15, 190) } } },
            _ => TestVehicles.BoatDefinition with
            {
                Size = new Vector3(160, 100, 900), Mass = 6_000_000, Health = 20000, Power = VehiclePower.Engine(6_000_000), Braking = 0.3f,
                Hull = new WaterHull
                {
                    Draft = 40, Form = new HullForm { Deadrise = 0.1f, Entrance = 0.5f, BowRise = 0.1f, Transom = 0.7f },
                    Anchors = new AnchorGear { Places = Bow(40, 30, 440), Size = 40, ChainLength = 1200 },
                },
            },
        };
    }

    /// <summary>
    /// What a drop at <paramref name="share"/> of its top speed did, its captain driving it on at that share of its throttle (and its screws
    /// turning so) until the chain took hold: the speed it ran on at as the anchors came down, how far and how long
    /// after that it went on (to under 0.5 m/s), its worst jolt (g over 0.1 s, as the crashes read it), pitch and roll (degrees), how high it
    /// rose and how low it sank (units).
    /// </summary>
    sealed record Arrest(float Top, float Landed, float Ran, float Took, float Jolt, float Pitch, float Roll, float Rise, float Sink, float Dragged, float Settled);

    static Arrest Drop(SimWorld sim, Vehicle v, float share, float seconds = 40)
    {
        if (v.Riders[0].IsNone) Assert.True(sim.Seat(v.Id, sim.AddCharacter(0, 0, player: true), 0));
        sim.RunSeconds(5);
        // Driven at the throttle that holds about that share of its speed (a displacement hull's power goes with its speed's cube).
        v.Manual = new DriveInput(share * share * share, 0, 0);
        v.ScrewShare = share * share * share;
        Array.Fill(v.MoreScrewShares, v.ScrewShare);
        if (share > 0) sim.Send(tick => new ShoveVehicle(v.Id, Vector3.Normalize(v.Forward with { Y = 0 }) * v.Definition.TopSpeed * share) { Tick = tick });
        sim.Run(2);
        float level = v.Position.Y, dt = sim.World.TickSeconds;
        Order(sim, v, drop: true, seconds: 0);
        float landed = float.NaN, ran = float.NaN, took = float.NaN, jolt = 0, pitch = 0, roll = 0, rise = 0, sink = 0, from = 0, dragged = 0, settled = 0;
        var at = Vector2.Zero;
        var bed = new Vector3[v.Anchors.Length];
        var recent = new Queue<Vector3>();
        for (float t = 0; t < seconds; t += dt)
        {
            sim.Run(1);
            var (forward, right) = (v.Forward, Vector3.Transform(Vector3.UnitX, v.Rotation));
            pitch = MathF.Max(pitch, MathF.Abs(MathF.Asin(Math.Clamp(forward.Y, -1, 1))) * 180 / MathF.PI);
            roll = MathF.Max(roll, MathF.Abs(MathF.Asin(Math.Clamp(right.Y, -1, 1))) * 180 / MathF.PI);
            (rise, sink) = (MathF.Max(rise, v.Position.Y - level), MathF.Max(sink, level - v.Position.Y));
            recent.Enqueue(v.Velocity);
            if (recent.Count > 3) jolt = MathF.Max(jolt, (v.Velocity - recent.Dequeue()).Length() / (3 * dt) / VehiclePhysics.Gravity);
            if (float.IsNaN(landed) && VehicleAnchors.Holding(v))
            {
                (landed, at, from) = (v.GroundSpeed, new Vector2(v.Position.X, v.Position.Z), t);
                for (int i = 0; i < bed.Length; i++) bed[i] = v.Anchors[i].Position;
            }

            if (!float.IsNaN(landed) && float.IsNaN(took) && v.GroundSpeed < 5) (took, ran) = (t - from, Vector2.Distance(at, new Vector2(v.Position.X, v.Position.Z)));
            if (!float.IsNaN(landed))
                for (int i = 0; i < bed.Length; i++)
                    if (v.Anchors[i].Phase == AnchorPhase.Down) dragged = MathF.Max(dragged, Vector3.Distance(bed[i], v.Anchors[i].Position));
            // The last moment it pitched or rolled more than a degree: how long it wobbled.
            if (!float.IsNaN(landed) && MathF.Max(MathF.Abs(forward.Y), MathF.Abs(right.Y)) > MathF.Sin(MathF.PI / 180)) settled = t - from;
        }

        return new Arrest(v.Definition.TopSpeed, landed, ran, took, jolt, pitch, roll, rise, sink, dragged, settled);
    }

    [Theory]
    [InlineData("skiff", false)]
    [InlineData("ship", false)]
    [InlineData("large", false)]
    [InlineData("ship", true)]
    [InlineData("skiff", true)]
    public void ADropAtSpeedStopsTheHullHardAndItsDeckRears(string size, bool stern)
    {
        var d = Sized(size, stern);
        Arrest Run(float share)
        {
            using var sim = Sea(d);
            var v = sim.Get(sim.Spawn(TestVehicles.Boat));
            var arrest = Drop(sim, v, share);
            Assert.Equal(0, v.Damage);
            Assert.True(VehicleAnchors.Anchored(v));
            // Lying to a taut chain it keeps a slight trim toward it; a light hull snatched at full speed may have gone over (Recover offered).
            bool level = Vector3.Transform(Vector3.UnitY, v.Rotation).Y > MathF.Cos(2 * MathF.PI / 180);
            output.WriteLine($"{size}{(stern ? " (stern)" : "")} at {share} of its speed: {(level ? "level" : "over")}, up {Vector3.Transform(Vector3.UnitY, v.Rotation).Y:0.00}");
            Assert.True(level || size == "skiff" && share == 1 && VehicleSystem.Recoverable(sim.World, v), "it did not come back level");
            Assert.True(Stray(v) < 1.6f * VehicleAnchors.LeashOf(v.Definition, v.Definition.Hull!.Anchors!), $"it lies {Stray(v) / 10:0.0} m off its anchors");
            return arrest;
        }

        var still = Run(0);
        foreach (float share in new[] { 1f, 0.5f })
        {
            var fast = Run(share);
            output.WriteLine($"{size}{(stern ? " (stern)" : "")} at {share * fast.Top / 10:0.0} m/s: came down at {fast.Landed / 10:0.00} m/s, stopped in {fast.Took:0.0} s over {fast.Ran / 10:0.0} m "
                + $"({fast.Ran / d.Size.Z:0.00} of its length), the anchor dragged {fast.Dragged / 10:0.0} m, jolt {fast.Jolt:0.00} g, pitch {fast.Pitch:0.0} (at rest {still.Pitch:0.0}), roll {fast.Roll:0.0}, "
                + $"rose {fast.Rise / 10:0.00} m, sank {fast.Sink / 10:0.00} m, level again {fast.Settled:0} s after it came down");
            Assert.True(fast.Took < 15, $"it took {fast.Took:0.0} s to stop");
            Assert.True(fast.Rise < 20, "it was thrown up");
            if (share == 1 && fast.Landed > 20) Assert.True(fast.Pitch > still.Pitch + 1, "it hardly pitched");
            // A light hull fast for its length is pulled up at about the most a chain pulls (1 g), not eased to a stop.
            if (size == "skiff" && share == 1) Assert.True(fast.Landed / fast.Took / VehiclePhysics.Gravity > 0.8f, $"pulled up at {fast.Landed / fast.Took / VehiclePhysics.Gravity:0.00} g");
        }

        Assert.True(still.Jolt < 0.1f, $"dropped at rest it was jolted {still.Jolt:0.00} g");
    }

    /// <summary>
    /// A light hull whose anchor bites at any speed it could have (a far faster one than it makes too) stays on its line: it may pitch over
    /// its bow and capsize, but its line is never stretched past what the anchor holds before it drags by more than a tick's way (the anchor dragged after it instead),
    /// the hull never gains way on the snatch (a model of a hull under way kept on one on its end flung it off at twice its speed, its
    /// anchor dragged after it) and it ends lying at its anchor, still (driven under by a dive, it comes up again).
    /// </summary>
    [Theory]
    [InlineData("skiff", 150)]
    [InlineData("skiff", 300)]
    [InlineData("skiff", 600)]
    [InlineData("racer", 150)]
    [InlineData("racer", 300)]
    [InlineData("racer", 600)]
    public void AHullSnatchedAtAnySpeedStaysOnItsLineAndGainsNoWay(string size, float speed)
    {
        var d = Sized(size);
        using var sim = Sea(d);
        var v = sim.Get(sim.Spawn(TestVehicles.Boat));
        for (int s = 0; s < d.Seats.Count; s++) Assert.True(sim.Seat(v.Id, sim.AddCharacter(0, 0, player: true), s));
        sim.RunSeconds(5);
        v.Manual = new DriveInput(1, 0, 0);
        Order(sim, v, drop: true, seconds: 0);
        float bite = float.NaN, fastest = 0, past = 0, deepest = 0;
        var late = Vector3.Zero;
        for (int tick = 0; tick < 30 * 70; tick++)
        {
            if (tick == 30 * 68) late = v.Position;
            if (float.IsNaN(bite))
            {
                // Held at the speed until the anchor takes hold.
                var ahead = Vector3.Normalize(v.Forward with { Y = 0 });
                var off = ahead * speed - (v.Velocity with { Y = 0 });
                sim.Send(t => new ShoveVehicle(v.Id, off) { Tick = t });
            }

            sim.Run(1);
            Assert.True(float.IsFinite(v.Position.X) && float.IsFinite(v.Velocity.X) && float.IsFinite(v.Rotation.W), "it blew up");
            if (float.IsNaN(bite) && VehicleAnchors.Holding(v)) bite = v.Velocity.Length();
            if (float.IsNaN(bite)) continue;

            fastest = MathF.Max(fastest, v.Velocity.Length());
            deepest = MathF.Max(deepest, WorldWater.Height - v.Position.Y);
            var line = VehicleAnchors.TetherOf(v, 0)!.Value;
            past = MathF.Max(past, line.Stretch(line.Point(Pose(v), d.CentreOfMass)) - line.Yield(v.Mass));
        }

        float up = Vector3.Transform(Vector3.UnitY, v.Rotation).Y;
        output.WriteLine($"bit at {bite / 10:0.0} m/s: fastest after {fastest / 10:0.0} m/s, the line at most {past / 10:0.00} m past its yield, driven {deepest / 10:0.0} m under, "
            + $"after 70 s {Stray(v) / 10:0.0} m off its anchor, "
            + $"up {up:0.00}, moved {Vector3.Distance(late, v.Position) / 10:0.00} m in its last 2 s, recoverable {VehicleSystem.Recoverable(sim.World, v)}");
        Assert.True(bite > 0.8f * speed, $"it bit at {bite / 10:0.0} m/s");
        Assert.True(fastest <= bite * 1.02f, $"it gained way: {bite / 10:0.0} m/s at the bite, then {fastest / 10:0.0}");
        // The anchor is dragged once a tick, before the physics: it lags the hull by that tick's way at most.
        Assert.True(past < bite * sim.World.TickSeconds + 1, $"its line stretched {past / 10:0.00} m past what the anchor holds");
        Assert.True(Stray(v) < VehicleAnchors.LeashOf(d, d.Hull!.Anchors!) + d.Size.Z, $"it lies {Stray(v) / 10:0.0} m off its anchor");
        Assert.True(Vector3.Distance(late, v.Position) < 10 && VehicleAnchors.Holding(v), "it did not come to rest at its anchor");
        Assert.True(up > 0.9f || VehicleSystem.Recoverable(sim.World, v), "it lies over and can't be recovered");
    }

    static BepuPhysics.RigidPose Pose(Vehicle v) => new(v.Position + Vector3.Transform(v.Definition.CentreOfMass, v.Rotation), v.Rotation);

    /// <summary>
    /// The framework's own rules for riders, at their defaults, read the stop as it comes: let go at a crawl (2 m/s) a light hull lies back on
    /// its chain gently and those standing on its deck and sitting in its open seats stay; at full speed the chain snatches it, the deck tilts
    /// past its limit and throws those standing on it (no rule of the anchors' own). A ship and a 90 m one at a crawl stay as calm.
    /// </summary>
    [Theory]
    [InlineData("skiff", 1)]
    [InlineData("skiff", 0)]
    [InlineData("ship", 0)]
    [InlineData("large", 0)]
    public void AFastDropThrowsWhoStandsOnALightHullsDeckAndASlowOneNobody(string size, float full)
    {
        var d = Sized(size);
        float z = d.Size.Z / 4, floor = d.Size.Y / 2 - 1;
        d = d with
        {
            Seats = [new SeatDefinition(new Vector3(0, -1, -z)) { Driver = true }, new SeatDefinition(new Vector3(0, -1, z)) { Secured = false }],
            Deck = new DeckDefinition(new Vector2(-d.Size.X / 2 + 1, -d.Size.Z / 2 + 2), new Vector2(d.Size.X / 2 - 1, d.Size.Z / 2 - 2), floor),
            Ramp = new RampDefinition(new Vector3(0, floor, d.Size.Z / 2), d.Size.X / 2, d.Size.X / 2) { AtFront = true, Seconds = 1 },
        };
        using var sim = Sea(d);
        var v = sim.Get(sim.Spawn(TestVehicles.Boat));
        var rider = sim.AddCharacter(0, 0, player: true);
        Assert.True(sim.Seat(v.Id, rider, 1));
        CharacterId[] standing = [sim.AddCharacter(0, 0, player: true), sim.AddCharacter(0, 0, player: true)];
        sim.RunSeconds(2);
        sim.InTick(world =>
        {
            for (int i = 0; i < standing.Length; i++)
            {
                Assert.True(world.Characters.TryResolveNext(standing[i], out int slot));
                world.Characters.Next[slot].Position = World(v, new Vector3(0, floor, (i - 0.5f) * z));
            }
        });
        sim.Run(2);
        Assert.Equal(2, v.Aboard.Count);

        // At a crawl: a share of its top speed that makes 2 m/s.
        float share = full > 0 ? 1 : 20 / d.TopSpeed;
        var arrest = Drop(sim, v, share, seconds: 30);
        var crashes = v.Definition.Crashes ?? new CrashDefinition();
        float tilt = d.Deck!.TiltLimit * 180 / MathF.PI;
        output.WriteLine($"{size} at {arrest.Top * share / 10:0.0} m/s: came down at {arrest.Landed / 10:0.0} m/s, jolt {arrest.Jolt:0.00} g (a rider knocked down from {crashes.RiderMinG}), "
            + $"pitch {arrest.Pitch:0.0} and roll {arrest.Roll:0.0} (a deck throws from {tilt:0}), {2 - v.Aboard.Count} of 2 off their feet, the seat's rider {(v.Riders[1] == rider ? "kept" : "thrown")}");
        output.WriteLine($"  after: up {Vector3.Transform(Vector3.UnitY, v.Rotation)}, forward {v.Forward}, {(v.Position.Y - WorldWater.Height) / 10:0.00} m, speed {v.Velocity.Length() / 10:0.00} m/s, held {v.Held}, recoverable {VehicleSystem.Recoverable(sim.World, v)}");
        // Snatched hard it may go over, as the physics has it: then Recover is offered. It is never thrown out of the world or through the bed.
        bool upright = Vector3.Transform(Vector3.UnitY, v.Rotation).Y > 0.9f;
        Assert.True(float.IsFinite(v.Position.Y) && v.Position.Y > WorldWater.Height - 300 && v.Velocity.Length() < 20);
        Assert.True(upright || VehicleSystem.Recoverable(sim.World, v), "it lies over and can't be recovered");
        Assert.True(VehicleAnchors.Holding(v));
        if (full > 0)
        {
            Assert.True(MathF.Max(arrest.Pitch, arrest.Roll) > tilt, "its deck was not thrown about");
            Assert.True(v.Aboard.Count < 2, "nobody was thrown off their feet");
        }
        else
        {
            Assert.True(upright, "let go at a crawl it lay over");
            Assert.Equal(2, v.Aboard.Count);
            Assert.Equal(rider, v.Riders[1]);
            Assert.True(arrest.Jolt < 0.5f && MathF.Max(arrest.Pitch, arrest.Roll) < tilt / 2, "a drop at a crawl was not gentle");
        }
    }

    /// <summary>
    /// Until an anchor is down on the bed the hull is an ordinary one under way: its order is kept and driven, a new one taken; the moment the
    /// first takes hold its order ends silently, its screws go to idle and move orders are refused with the reason.
    /// </summary>
    [Fact]
    public void AHullGoesOnUnderItsOrderUntilAnAnchorTakesHold()
    {
        using var sim = Sea(Sized("ship"));
        var v = sim.Get(sim.Spawn(TestVehicles.Boat));
        var who = sim.AddCharacter(0, 0, player: true);
        Assert.True(sim.Seat(v.Id, who, 0));
        sim.RunSeconds(5);
        void Way(Vector3 goal)
        {
            v.Route.Set(goal);
            (v.Route.Path, v.Route.Trailing) = ([goal], true);
        }

        Way(v.Position + new Vector3(0, 0, 20000));
        sim.RunSeconds(40);
        float going = v.GroundSpeed;
        Assert.True(going > 0.5f * v.Definition.TopSpeed, $"it made only {going / 10:0.0} m/s");
        Order(sim, v, drop: true, seconds: 1);
        Assert.Contains(v.Anchors, a => a.Phase is AnchorPhase.Waiting or AnchorPhase.Falling);

        // While they fall: a new order is taken like any other (driven along a fixed way: the test sea has no chart to search).
        sim.World.TakeMessages();
        var goal = new Vector3(v.Position.X + 2000, WorldWater.Height, v.Position.Z + 20000);
        sim.Send(tick => new MoveOrder([who], goal) { Tick = tick });
        sim.RunClick();
        Assert.DoesNotContain(sim.World.TakeMessages(), m => m.Contains("lies at anchor", StringComparison.Ordinal));
        Assert.NotNull(v.Route.Goal);
        Way(v.Route.Goal!.Value);
        float least = float.MaxValue;
        while (!VehicleAnchors.Holding(v))
        {
            Assert.NotNull(v.Route.Goal);
            Assert.False(HullDynamics.Idle(v));
            least = MathF.Min(least, v.GroundSpeed);
            sim.Run(1);
        }

        output.WriteLine($"made {going / 10:0.00} m/s, at least {least / 10:0.00} m/s while the anchors fell");
        Assert.True(least > 0.9f * going, "it slowed for its falling anchors");

        // Once one holds: the order is over, silently, the screws idle, and new orders are refused.
        Assert.Null(v.Route.Goal);
        Assert.True(HullDynamics.Idle(v));
        Assert.DoesNotContain(sim.World.TakeMessages(), m => m.Contains("stuck", StringComparison.OrdinalIgnoreCase) || m.Contains("aground", StringComparison.OrdinalIgnoreCase));
        sim.Send(tick => new MoveOrder([who], goal) { Tick = tick });
        sim.RunClick();
        Assert.Null(v.Route.Goal);
        Assert.Contains(sim.World.TakeMessages(), m => m.Contains("lies at anchor", StringComparison.Ordinal));
        // Wound down to idle over its response, never put astern.
        float lowest = v.ScrewShare;
        for (float t = 0; t < HullDynamics.ResponseOf(v.Definition) + 1; t += sim.World.TickSeconds)
        {
            sim.Run(1);
            lowest = MathF.Min(lowest, v.ScrewShare);
        }

        Assert.True(lowest >= 0 && v.ScrewShare < 0.01f, $"its screw at {v.ScrewShare:0.000}, at least {lowest:0.000}, held {v.Held}, engine {v.EngineRuns}");
    }

    [Fact]
    public void AnAnchorThatComesDownOutOfItsChainsReachIsHauledBackAndTold()
    {
        // Let go over a bed in its chain's reach that falls away under it while it falls.
        float bed = WorldWater.Height - 100;
        using var sim = Sea(Sized("ship"), bed: () => bed);
        var v = sim.Get(sim.Spawn(TestVehicles.Boat));
        sim.RunSeconds(5);
        sim.Send(tick => new ShoveVehicle(v.Id, Vector3.Normalize(v.Forward with { Y = 0 }) * v.Definition.TopSpeed) { Tick = tick });
        sim.Run(2);
        sim.World.TakeMessages();
        Order(sim, v, drop: true, seconds: 0.5f);
        Assert.Contains(v.Anchors, a => a.Phase is not AnchorPhase.Stowed);
        bed = WorldWater.Height - 800;
        sim.RunSeconds(100);
        Assert.Contains(Tr("The water is too deep to anchor here."), sim.World.TakeMessages());
        Assert.False(VehicleAnchors.Holding(v));
        Assert.All(v.Anchors, a => Assert.True(a.Phase is AnchorPhase.Hauling or AnchorPhase.Stowed));
    }

    [Fact]
    public void AnArrestGoesThroughASaveInStepAndTwoWorldsAgree()
    {
        using var before = Sea(Sized("ship"));
        using var twin = Sea(Sized("ship"));
        var ship = before.Get(before.Spawn(TestVehicles.Boat));
        var other = twin.Get(twin.Spawn(TestVehicles.Boat));
        foreach (var (sim, v) in new[] { (before, ship), (twin, other) })
        {
            sim.RunSeconds(5);
            sim.Send(tick => new ShoveVehicle(v.Id, Vector3.Normalize(v.Forward with { Y = 0 }) * v.Definition.TopSpeed) { Tick = tick });
            sim.Run(2);
            Order(sim, v, drop: true, seconds: 0);
            for (float t = 0; t < 40 && !VehicleAnchors.Holding(v); t += sim.World.TickSeconds) sim.Run(1);
            sim.Run(2);
        }

        Assert.Equal(before.Hash(), twin.Hash());
        // Two worlds loaded from it: a hull loaded under way waits a tick for its scene where the one it was saved from goes on.
        var saved = before.Save();
        using var after = Sea(Sized("ship"), save: saved);
        using var again = Sea(Sized("ship"), save: saved);
        var loaded = Assert.Single(after.Vehicles.All);
        Assert.Equal(ship.Anchors.Select(a => (a.Phase, a.Position, a.Chain)), loaded.Anchors.Select(a => (a.Phase, a.Position, a.Chain)));
        for (int tick = 0; tick < 600; tick++)
        {
            before.Run(1);
            twin.Run(1);
            after.Run(1);
            again.Run(1);
            Assert.True(before.Hash() == twin.Hash(), $"the twin world parted at tick {tick}");
            Assert.True(after.Hash() == again.Hash(), $"the loaded worlds parted at tick {tick}");
        }

        Assert.True(VehicleAnchors.Anchored(loaded));
    }

    [Fact]
    public void AnchorsAreNotLetGoOverTooDeepAWater()
    {
        var shallowChain = Ship with { Hull = Ship.Hull! with { Anchors = Ship.Hull.Anchors! with { ChainLength = 200 } } };
        using (var sim = Sea(shallowChain))
        {
            var ship = sim.Get(sim.Spawn(TestVehicles.Boat));
            sim.RunSeconds(3);
            sim.World.TakeMessages();
            Order(sim, ship, drop: true);
            Assert.Contains(Tr("The water is too deep to anchor here."), sim.World.TakeMessages());
            Assert.False(VehicleAnchors.Out(ship));
        }
    }

    [Fact]
    public void AnAnchoredHullTakesNoMoveOrderAndKeepsTheOthersSentWithItWhereTheyAre()
    {
        using var sim = Sea(Lander);
        var first = sim.Get(sim.Spawn(TestVehicles.Boat, x: -100));
        var second = sim.Get(sim.Spawn(TestVehicles.Boat, x: 100));
        var a = sim.AddCharacter(-200, 0, player: true);
        var b = sim.AddCharacter(200, 0, player: true);
        Assert.True(sim.Seat(first.Id, a, 0));
        Assert.True(sim.Seat(second.Id, b, 0));
        sim.RunSeconds(3);
        Order(sim, first, drop: true);
        UntilDown(sim, first);
        sim.World.TakeMessages();

        var goal = new Vector3(0, WorldWater.Height, 800);
        sim.Send(tick => new MoveOrder([a], goal) { Tick = tick });
        sim.RunSeconds(1);
        Assert.Null(first.Route.Goal);
        Assert.Contains(sim.World.TakeMessages(), m => m.Contains("lies at anchor", StringComparison.Ordinal));
        Assert.Equal(DriveInput.Hold, first.Input);

        sim.Send(tick => new MoveOrder([a, b], goal) { Tick = tick });
        sim.RunClick();
        Assert.Null(first.Route.Goal);
        Assert.Null(second.Route.Goal);
        Assert.True(sim.Get(second.Id).Riders[0] == b, "its driver kept its seat");
        Assert.Contains(sim.World.TakeMessages(), m => m.Contains("lies at anchor", StringComparison.Ordinal));

        Order(sim, first, drop: false, seconds: 20);
        Assert.False(VehicleAnchors.Out(first));
        sim.Send(tick => new MoveOrder([a, b], goal) { Tick = tick });
        sim.RunClick();
        Assert.NotNull(first.Route.Goal ?? first.Route.Final);
        Assert.NotNull(second.Route.Goal ?? second.Route.Final);
    }

    [Fact]
    public void AHullSpawnedWithARampAndAnchorsLetsThemGoAndLowersItsRamp()
    {
        using var sim = Sea(Lander);
        sim.Send(tick => new SpawnVehicle(TestVehicles.Boat, new Vector3(0, SimWorld.Ground, 0), 0) { Tick = tick });
        sim.Run(1);
        var boat = Assert.Single(sim.Vehicles.All);
        Assert.True(VehicleAnchors.Out(boat));
        Assert.True(boat.RampDown);
        sim.RunSeconds(40);
        Assert.True(VehicleAnchors.Anchored(boat));
        Assert.True(boat.RampDown);

        var shortChain = Lander with { Hull = Lander.Hull! with { Anchors = Lander.Hull.Anchors! with { ChainLength = 100 } } };
        using var deep = Sea(shortChain);
        deep.Send(tick => new SpawnVehicle(TestVehicles.Boat, new Vector3(0, SimWorld.Ground, 0), 0) { Tick = tick });
        deep.RunSeconds(5);
        var far = Assert.Single(deep.Vehicles.All);
        Assert.False(VehicleAnchors.Out(far));
        Assert.False(far.RampDown);
    }

    [Theory]
    [InlineData(1.5f)]
    [InlineData(30)]
    public void AnAnchoredWorldGoesThroughASaveInStep(float seconds)
    {
        using var before = Sea(Ship);
        var ship = before.Get(before.Spawn(TestVehicles.Boat));
        before.RunSeconds(3);
        Order(before, ship, drop: true, seconds: seconds);
        var saved = before.Save();
        Assert.Contains("\"Anchors\"", Encoding.UTF8.GetString(saved), StringComparison.Ordinal);
        using var after = Sea(Ship, save: saved);
        var loaded = Assert.Single(after.Vehicles.All);
        for (int i = 0; i < 2; i++)
        {
            Assert.Equal(ship.Anchors[i].Phase, loaded.Anchors[i].Phase);
            Assert.Equal(ship.Anchors[i].Position, loaded.Anchors[i].Position);
        }

        for (int tick = 0; tick < 2400; tick++)
        {
            before.Run(1);
            after.Run(1);
            Assert.True(before.Hash() == after.Hash(), $"the loaded world parted at tick {tick}");
        }

        Assert.True(VehicleAnchors.Anchored(loaded));
    }

    /// <summary>
    /// <paramref name="save"/> as a save from before the anchors: no hull's anchors in it, and <paramref name="driver"/> (when given) in each
    /// one's driver's seat.
    /// </summary>
    static byte[] Older(byte[] save, string? driver = null)
    {
        var root = JsonNode.Parse(save)!;
        foreach (var entry in root["Vehicles"]!.AsArray())
        {
            entry!.AsObject().Remove("Anchors");
            if (driver is not null) entry["Riders"]![0] = driver;
        }

        return Encoding.UTF8.GetBytes(root.ToJsonString());
    }

    [Fact]
    public void AnAnchorInAHawsePipeRunsOutBeforeItFallsAndBackInAfterItIsHauledAndOneAtTheSternLiesAstern()
    {
        const float pipe = 11.6f;
        var place = new AnchorPlace(new Vector3(0, 15, -195)) { Stowed = new Vector3(0, 15 + pipe, -195) };
        var stern = Ship with { Hull = Ship.Hull! with { Anchors = Ship.Hull.Anchors! with { Places = [place], LetGoSpread = 0 } } };
        using var sim = Sea(stern);
        var ship = sim.Get(sim.Spawn(TestVehicles.Boat));
        sim.RunSeconds(3);
        var stowed = VehicleAnchors.View(ship, 0);
        Assert.Equal(0, stowed.Out);
        Assert.Equal(World(ship, place.Shackle), stowed.Position);

        Order(sim, ship, drop: true, seconds: 0);
        float ran = 0, seconds = 0;
        while (VehicleAnchors.View(ship, 0) is not { Phase: AnchorPhase.Falling, Out: >= 1 } && seconds < 5)
        {
            var running = VehicleAnchors.View(ship, 0);
            if (running.Phase == AnchorPhase.Falling)
            {
                ran += sim.World.TickSeconds;
                // In the pipe: no chain, the anchor between its place and the hawse, turned as stowed.
                Assert.Equal(0, running.Chain);
                var line = World(ship, place.Hawse) - World(ship, place.Shackle);
                Assert.Equal(running.Out, Vector3.Dot(running.Position - World(ship, place.Shackle), line) / line.LengthSquared(), 0.05f);
            }

            sim.Run(1);
            seconds += sim.World.TickSeconds;
        }

        output.WriteLine($"ran out in {ran:0.00} s");
        Assert.InRange(ran, pipe / stern.Hull!.Anchors!.HaulSpeed * 0.8f, pipe / stern.Hull.Anchors.HaulSpeed * 1.5f + 0.1f);
        UntilDown(sim, ship);
        var down = VehicleAnchors.View(ship, 0);
        var shank = Vector3.Transform(-Vector3.UnitY, down.Rotation);
        Assert.True(Vector3.Dot(shank, Vector3.Transform(Vector3.UnitZ, ship.Rotation)) < -0.5f, "a stern anchor lies astern of it");

        Order(sim, ship, drop: false, seconds: 0);
        bool wentIn = false;
        for (float t = 0; t < 30 && ship.Anchors[0].Phase != AnchorPhase.Stowed; t += sim.World.TickSeconds)
        {
            sim.Run(1);
            wentIn |= VehicleAnchors.View(ship, 0) is { Phase: AnchorPhase.Hauling, Out: > 0 and < 1 };
        }

        Assert.Equal(AnchorPhase.Stowed, ship.Anchors[0].Phase);
        Assert.True(wentIn, "it went back into its pipe");
        Assert.Equal(0, VehicleAnchors.View(ship, 0).Out);
    }

    /// <summary>
    /// After a load every anchor's state, its snapshot and the menu's row agree: the snapshot shows each phase as it is, and the row offers
    /// Weigh exactly when the next order weighs.
    /// </summary>
    static void Agrees(SimWorld sim, Vehicle v)
    {
        var view = sim.Vehicles.View(sim.World, v.Id)!;
        Assert.Equal(v.Anchors.Select(a => a.Phase), view.Anchors.Select(a => a.Phase));
        Assert.Equal(VehicleAnchors.Weighs(v), view.Anchors.Any(a => VehicleAnchors.Released(a.Phase)));
        for (int i = 0; i < v.Anchors.Length; i++) Assert.Equal(VehicleAnchors.View(v, i), view.Anchors[i]);
    }

    /// <summary>
    /// Weighed lying off its anchor at its leash's end over a shallow bed, a hull nothing drives is drawn over its anchor by its shortening line
    /// before the anchor breaks out.
    /// </summary>
    [Fact]
    public void WeighedAtItsLeashsEndAHullIsDrawnOverItsAnchorBeforeItBreaksOut()
    {
        float bed = WorldWater.Height - 60;
        using var sim = Sea(Ship, bed: () => bed);
        var v = sim.Get(sim.Spawn(TestVehicles.Boat));
        sim.RunSeconds(3);
        Order(sim, v, drop: true, seconds: 0);
        UntilDown(sim, v);
        // Held off at its leash's end by a steady push (a wind), which goes on while it is weighed.
        var way = -Vector3.Normalize(v.Forward with { Y = 0 });
        float push = 3 * HullScrew.Thrust(Ship, Ship.Power.Watts, 0) / v.Mass;
        void Pushed(int ticks)
        {
            for (int t = 0; t < ticks; t++)
            {
                sim.Send(tick => new ShoveVehicle(v.Id, way * push * sim.World.TickSeconds) { Tick = tick });
                sim.Run(1);
            }
        }

        Pushed((int)(15 / sim.World.TickSeconds));
        float Off() => v.Anchors.Select((a, i) => new Vector2(VehicleAnchors.View(v, i).Hawse.X - a.Position.X, VehicleAnchors.View(v, i).Hawse.Z - a.Position.Z).Length()).Max();
        float before = Off();
        Order(sim, v, drop: false, seconds: 0);
        float heaving = 0;
        while (v.Anchors.Any(a => a.Phase == AnchorPhase.Heaving) || heaving == 0)
        {
            Pushed(1);
            heaving += sim.World.TickSeconds;
            Assert.True(heaving < 60, "it never broke out");
        }

        float after = Off();
        output.WriteLine($"lay {before / 10:0.0} m off its anchor, drawn to {after / 10:0.0} m over {heaving:0.0} s before it broke out");
        Assert.True(before > VehicleAnchors.LeashOf(Ship, Ship.Hull!.Anchors!) * 0.5f, "it did not lie off its anchor");
        Assert.True(after < before * 0.6f, "it was not drawn over its anchor");
        Assert.False(VehicleAnchors.Holding(v));
    }

    /// <summary>
    /// Weighed over a shallow bed, its line long out, a hull is steered off at once: it makes way while the anchor is still on the bed, never drawn
    /// back to it, and has it home in the end. Let go again before it broke out, the anchor holds it and the player's hand is off it.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WeighedItMakesWayWhileItsAnchorComesUp(bool droppedAgain)
    {
        float bed = WorldWater.Height - 60;
        using var sim = Sea(Ship with { Hull = Ship.Hull! with { Anchors = Ship.Hull.Anchors! with { Leash = 400 } } }, bed: () => bed);
        var v = sim.Get(sim.Spawn(TestVehicles.Boat));
        var who = sim.AddCharacter(0, 0, player: true);
        Assert.True(sim.Seat(v.Id, who, 0));
        sim.RunSeconds(3);
        Order(sim, v, drop: true, seconds: 0);
        UntilDown(sim, v);
        var goal = v.Position + Vector3.Normalize(v.Forward with { Y = 0 }) * 50_000;
        void Held(float seconds, Func<bool>? until = null)
        {
            for (float t = 0; t < seconds && until?.Invoke() != true; t += sim.World.TickSeconds)
            {
                sim.Send(tick => new MoveOrder([who], goal) { Tick = tick });
                sim.Run(1);
            }
        }

        Held(1);
        Assert.False(v.Route.Steering);
        Order(sim, v, drop: false);
        sim.World.TakeMessages();
        Held(8);
        Assert.All(v.Anchors, a => Assert.Equal(AnchorPhase.Heaving, a.Phase));
        Assert.True(v.Route.Steering && v.Speed > 1, $"goes at {v.Speed}");
        Assert.Empty(sim.World.TakeMessages());
        if (droppedAgain)
        {
            Order(sim, v, drop: true);
            Assert.True(VehicleAnchors.Anchored(v));
            Assert.True(v.Route is { Steering: false, Goal: null });
            return;
        }

        var from = v.Position;
        float line = VehicleAnchors.LeashOf(v.Definition, v.Definition.Hull!.Anchors!) + 60, took = line / v.Definition.Hull.Anchors!.HaulSpeed + 5, least = v.Speed;
        Held(took, () =>
        {
            Assert.True(v.Speed >= least - 1, $"held back to {v.Speed} from {least}");
            least = MathF.Max(least, v.Speed);
            return !VehicleAnchors.Out(v);
        });
        Assert.False(VehicleAnchors.Out(v));
        Assert.True(Vector3.Distance(from, v.Position) > 100, $"only {Vector3.Distance(from, v.Position) / 10:0} m on");
    }

    /// <summary>
    /// A weighed anchor always ends stowed within the time its line takes to come in, never further from its hawse than the line out, whatever
    /// the hull does meanwhile: lying still, riding waves, shoved about, driven off and turning at once; weighed on the bed, mid-fall or coming
    /// down out of reach. As long as it is down the hull stays at anchor (move orders refused); weighed, it is free.
    /// </summary>
    [Theory]
    [InlineData("still", "down")]
    [InlineData("waves", "down")]
    [InlineData("shoved", "down")]
    [InlineData("driven", "down")]
    [InlineData("shoved", "shallow")]
    [InlineData("waves", "shallow")]
    [InlineData("waves", "falling")]
    [InlineData("driven", "falling")]
    [InlineData("waves", "out of reach")]
    [InlineData("shoved", "out of reach")]
    public void AWeighedAnchorComesHomeWhateverTheHullDoes(string hull, string from)
    {
        // Over a shallow bed the hull lies off its anchor by up to its leash, and is drawn over it before it breaks out.
        float bed = WorldWater.Height - (from == "shallow" ? 30 : 120);
        bool shallow = from == "shallow";
        if (shallow) from = "down";
        using var sim = Sea(Rope, hull == "waves" ? new Swell(1) : null, bed: () => bed);
        var v = sim.Get(sim.Spawn(TestVehicles.Boat));
        var who = sim.AddCharacter(0, 0, player: true);
        Assert.True(sim.Seat(v.Id, who, 0));
        sim.RunSeconds(3);
        var gear = Rope.Hull!.Anchors!;
        Order(sim, v, drop: true, seconds: 0);
        if (from == "down") UntilDown(sim, v);
        else
        {
            while (v.Anchors[0] is not { Phase: AnchorPhase.Falling, Out: >= 1 }) sim.Run(1);
            sim.RunSeconds(0.5f);
            if (from == "out of reach") bed = WorldWater.Height - 300;
        }

        if (from != "out of reach") Order(sim, v, drop: false, seconds: 0);
        bool refused = false;
        if (from == "down")
        {
            // At anchor until the weigh is carried out: an order given with it is refused.
            Assert.True(VehicleAnchors.Holding(v));
            sim.World.TakeMessages();
            sim.Send(tick => new MoveOrder([who], new Vector3(v.Position.X, WorldWater.Height, v.Position.Z + 5000)) { Tick = tick });
            sim.Run(1);
            refused = sim.World.TakeMessages().Any(m => m.Contains("lies at anchor", StringComparison.Ordinal));
        }
        // An out-of-reach one's fall to the end of its line, then the line's time to come in.
        float bound = gear.ChainLength / gear.SinkSpeed + (gear.ChainLength + VehicleAnchors.LeashOf(Rope, gear)) / (0.25f * gear.HaulSpeed) + 5, took = 0, worst = 0, side = 1;
        bool free = false;
        float heaved = 0;
        while (v.Anchors[0].Phase != AnchorPhase.Stowed)
        {
            Assert.True(took < bound, $"not home after {took:0} s: {v.Anchors[0].Phase}, {VehicleAnchors.View(v, 0).Position} from its hawse at {VehicleAnchors.View(v, 0).Hawse}");
            var a = v.Anchors[0];
            if (a.Phase is AnchorPhase.Heaving or AnchorPhase.Hauling && a.Out >= 1)
            {
                float away = Vector3.Distance(VehicleAnchors.View(v, 0).Hawse, a.Position);
                worst = MathF.Max(worst, away - a.Chain);
                // As the last step left it (the hull has gone on since by a step).
                Assert.True(away <= a.Chain + v.GroundSpeed * sim.World.TickSeconds + 1, $"{away / 10:0.0} m from its hawse on {a.Chain / 10:0.0} m of line");
            }

            if (a.Phase == AnchorPhase.Heaving) heaved += sim.World.TickSeconds;
            if (hull == "shoved" && (int)(took / sim.World.TickSeconds) % 60 == 0)
            {
                sim.Send(tick => new ShoveVehicle(v.Id, new Vector3(side * 30, 0, 10)) { Tick = tick });
                side = -side;
            }

            // Driven off, turning away to its side, as soon as the hull is free (along a fixed way: the test sea has no chart to search).
            if (hull == "driven" && !VehicleAnchors.Holding(v) && !free)
            {
                free = true;
                var goal = v.Position + new Vector3(3000, 0, 0);
                v.Route.Set(goal);
                (v.Route.Path, v.Route.Trailing) = ([goal], true);
            }

            sim.Run(1);
            took += sim.World.TickSeconds;
        }

        output.WriteLine($"{hull}, {(shallow ? "shallow" : from)}: home in {took:0.0} s (bound {bound:0} s), hove in {heaved:0.0} s, at worst {worst / 10:0.00} m past its line, ran {v.GroundSpeed / 10:0.0} m/s");
        Assert.Equal(0, v.Anchors[0].Out);
        if (from == "down") Assert.True(refused, "a move order was taken while it was on the bed");
        if (hull == "driven") Assert.True(free);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void AnOlderSavesHullLoadsWithItsAnchorsStowedAndDropsAndWeighsThemAsEver(bool helmed, bool rampDown)
    {
        float bed = WorldWater.Height - 100;
        using var before = Sea(Lander, bed: () => bed);
        var boat = before.Get(before.Spawn(TestVehicles.Boat));
        before.RunSeconds(3);
        if (rampDown)
        {
            bed = boat.Position.Y - Lander.Size.Y / 2;
            Ramp(before, boat, lower: true);
            Assert.True(boat.RampDown);
            bed = WorldWater.Height - 100;
        }

        using var after = Sea(Lander, bed: () => bed, save: Older(before.Save(), driver: helmed ? "00000000000000ab" : null));
        var loaded = Assert.Single(after.Vehicles.All);
        Agrees(after, loaded);
        after.RunSeconds(2);
        Assert.False(VehicleAnchors.Out(loaded));
        Assert.Equal(rampDown, loaded.RampDown);
        Agrees(after, loaded);

        // Dropped and weighed as ever (a ramp already down stays down meanwhile).
        Order(after, loaded, drop: true, seconds: 0);
        UntilDown(after, loaded);
        Agrees(after, loaded);
        if (rampDown)
        {
            Order(after, loaded, drop: false);
            Assert.True(VehicleAnchors.Anchored(loaded));
            Ramp(after, loaded, lower: false);
        }

        Order(after, loaded, drop: false, seconds: 0);
        for (float t = 0; t < 60 && VehicleAnchors.Out(loaded); t += after.World.TickSeconds) after.Run(1);
        Assert.False(VehicleAnchors.Out(loaded));
        Agrees(after, loaded);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(120)]
    [InlineData(260)]
    [InlineData(600)]
    public void AnySavedAnchorLoadsWithItsStateItsSnapshotAndTheMenuAgreeing(float depth)
    {
        float bed = WorldWater.Height - 120;
        var sea = new Swell(1);
        using var before = Sea(Rope, sea, bed: () => bed);
        var boat = before.Get(before.Spawn(TestVehicles.Boat));
        before.RunSeconds(3);
        Order(before, boat, drop: true, seconds: 0);
        // Saved in each phase it goes through, over a bed in reach or out of it.
        for (int phase = 0; phase < 6; phase++)
        {
            before.RunSeconds(1.5f);
            if (phase == 1) bed = WorldWater.Height - depth;
            if (phase == 3) Order(before, boat, drop: false, seconds: 0);
            using var after = Sea(Rope, sea, bed: () => bed, save: before.Save());
            var loaded = Assert.Single(after.Vehicles.All);
            Agrees(after, loaded);
            after.Run(5);
            Agrees(after, loaded);
        }
    }

    [Fact]
    public void AHullWhoseAnchorsStayStowedMovesExactlyAsOneWithoutThem()
    {
        var bare = Ship with { Hull = Ship.Hull! with { Anchors = null } };
        (Vector3 At, Quaternion Turn, string Save) Run(VehicleDefinition d)
        {
            var sea = new Swell(0.5f);
            using var sim = Sea(d, sea);
            var v = sim.Get(sim.Spawn(TestVehicles.Boat));
            sim.RunSeconds(5);
            sim.Send(tick => new ShoveVehicle(v.Id, v.Forward * 20 + Vector3.Transform(Vector3.UnitX, v.Rotation) * 10) { Tick = tick });
            sim.RunSeconds(20);
            return (v.Position, v.Rotation, Encoding.UTF8.GetString(sim.Save()));
        }

        var with = Run(Ship);
        var without = Run(bare);
        Assert.Equal(without.At, with.At);
        Assert.Equal(without.Turn, with.Turn);
        Assert.DoesNotContain("\"Anchors\"", without.Save, StringComparison.Ordinal);
    }
}
