using System.Numerics;
using System.Text.Json.Nodes;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// Weapon stations in the world (<see cref="VehicleWeapons"/>), with the game's combat: a station worked by its operator takes its target, turns
/// and its weapons shoot the game's bolts, using the items of the vehicle's ammo store and, where nobody loads by hand, of nowhere else; what
/// keeps it from shooting; the player's orders; which target an operator takes (one for all its stations, one they can bear on); its state through a save. The bolts' flight and hits are the engine's and not looked at here: a shot counts once the game took it.
/// </summary>
public partial class WeaponTests
{
    const string GunCar = "test-gun-car";
    const int Driver = 0, Passenger = 1;
    /// <summary>
    /// How far ahead of the car a target stands, and how far the short gun reaches (units).
    /// </summary>
    const float Ahead = 400, ShortRange = 250;

    static readonly GunDefinition Gun = new() { Range = 800, ShotSpeed = 3000, Interval = 0.5f, Tolerance = 5, Ammo = [TestVehicles.Ammo.Id] };
    static readonly CarriageDefinition Pintle = new() { Left = 1, Right = 1, Up = 0.6f, TurnRate = 3 };

    /// <summary>
    /// The gun on a pintle of its own that turns a radian each way, drawing <paramref name="draw"/>.
    /// </summary>
    static WeaponDefinition Pintled(GunDefinition gun, float draw = 0) =>
        GunWeapon.Of(gun) with { Carriage = Pintle, Draw = draw, Muzzle = new Vector3(0, 0, 3) };

    /// <summary>
    /// A mount with <paramref name="weapon"/> built in, facing ahead over the car's middle, worked by <paramref name="operator"/>.
    /// </summary>
    static WeaponStationDefinition Mount(string id, WeaponDefinition weapon, WeaponOperator @operator) =>
        new(id, new Vector3(0, 5, 0), 0) { Operator = @operator, Places = [new WeaponPlace(Vector3.Zero) { Weapon = weapon }], Targeting = Nearest.Instance };

    /// <summary>
    /// An arm on a carriage of its own carrying the gun and one that reaches less, worked by the passenger.
    /// </summary>
    static readonly WeaponStationDefinition Arm = new("arm", new Vector3(0, 5, 0), 0)
    {
        Operator = WeaponOperator.Seat(Passenger),
        Carriage = Pintle,
        Places =
        [
            new WeaponPlace(new Vector3(-1, 0, 0)) { Weapon = GunWeapon.Of(Gun) },
            new WeaponPlace(new Vector3(1, 0, 0)) { Weapon = GunWeapon.Of(Gun with { Range = ShortRange }) },
        ],
        Targeting = Nearest.Instance,
    };

    static readonly WeaponStationDefinition PassengerGun = Mount("gun", Pintled(Gun), WeaponOperator.Seat(Passenger));

    /// <summary>
    /// The nearest live character not riding a vehicle: a target choice that needs neither senses nor factions.
    /// </summary>
    sealed class Nearest : IWeaponTargeting
    {
        public static readonly Nearest Instance = new();

        public int Choose(StationTick tick)
        {
            var table = tick.World.Characters;
            int best = -1;
            float nearest = float.MaxValue;
            for (int s = 0; s < table.HighWater; s++)
            {
                if (s == tick.Slot || !table.Previous[s].Alive || table.Cold(s) is not { Riding: null }) continue;

                float d = Vector3.DistanceSquared(table.Previous[s].Position, tick.Position);
                if (d < nearest) (best, nearest) = (s, d);
            }

            return best;
        }
    }

    /// <summary>
    /// The second kind of ammunition a gun of <see cref="Belted"/> takes, after the first.
    /// </summary>
    const string Belt = "test-belt";

    static Dictionary<string, VehicleDefinition> Definitions(WeaponStationDefinition[] stations, int loads) => new(TestVehicles.All)
    {
        [GunCar] = TestVehicles.CarDefinition with
        {
            Id = GunCar, Weapons = stations, Seats = [.. TestVehicles.CarDefinition.Seats.Select((s, i) => s with { LoadsWeapons = i == loads })],
            Inventory = new InventoryDefinition(4, 4), AmmoStore = new AmmoStoreDefinition(6, 6),
        },
    };

    static CharacterCold Cold(SimWorld sim, CharacterId id)
    {
        Assert.True(sim.World.Characters.TryResolveNext(id, out int slot));
        return sim.World.Characters.Cold(slot)!;
    }

    /// <summary>
    /// <paramref name="count"/> rounds of ammunition as one item.
    /// </summary>
    static Meitou.Simulation.Items.ItemInstance Rounds(SimWorld sim, int count, string? record = null)
    {
        var item = record is null ? VehicleComponents.Item(sim.Vehicles.Factory, TestVehicles.Ammo)
            : new Meitou.Simulation.Items.ItemInstance { Record = record, Name = record, Type = Meitou.Data.Fcs.FcsRecordType.Item, Width = 1, Height = 1 };
        (item.Charges, item.MaxCharges) = (count, count);
        return item;
    }

    static int Count(Meitou.Simulation.Items.Inventory? inventory, string? record = null) =>
        Meitou.Simulation.Combat.Ammunition.Count(inventory, record ?? TestVehicles.Ammo.Id);

    /// <summary>
    /// A world with the car armed with <paramref name="stations"/> at the origin facing +z, its driver and passenger seated (both of the player's,
    /// able to be knocked out, with lasting ids) and a character standing at (<paramref name="x"/>, <paramref name="z"/>);
    /// the rider of seat <paramref name="loads"/> loads its weapons by hand (-1: nobody does).
    /// </summary>
    sealed class Scene : IDisposable
    {
        public SimWorld Sim { get; }
        public VehicleId Car { get; }
        public CharacterId Driver { get; }
        public CharacterId Gunner { get; }
        public CharacterId Target { get; }

        public Scene(WeaponStationDefinition[] stations, float x = 0, float z = Ahead, byte[]? save = null, int loads = -1)
        {
            Sim = new SimWorld(definitions: Definitions(stations, loads), combat: true, save: save);
            Driver = Person(-20, 0);
            Gunner = Person(-20, 10);
            Target = Person(x, z, player: false);
            if (save is not null)
            {
                Car = Sim.Vehicles.All[0].Id;
                return;
            }

            Car = Sim.Spawn(GunCar);
            Assert.True(Sim.Seat(Car, Driver, WeaponTests.Driver));
            Assert.True(Sim.Seat(Car, Gunner, Passenger));
        }

        /// <summary>
        /// Another character not of the player's standing at (<paramref name="x"/>, <paramref name="z"/>).
        /// </summary>
        public CharacterId Hostile(float x, float z) => Person(x, z, player: false);

        /// <summary>
        /// Puts <paramref name="who"/> at (<paramref name="x"/>, <paramref name="z"/>) at once.
        /// </summary>
        public void Move(CharacterId who, float x, float z) => Sim.InTick(world =>
        {
            Assert.True(world.Characters.TryResolveNext(who, out int slot));
            world.Characters.Next[slot].Position = new Vector3(x, Sim.Walk.GroundHeight(x, z), z);
        });

        CharacterId Person(float x, float z, bool player = true)
        {
            var id = Sim.AddCharacter(x, z, player);
            Cold(Sim, id).Medical = new MedicalState([]);
            Sim.World.LastingIds.GetOrGive(id);
            return id;
        }

        public Vehicle V => Sim.Get(Car);

        public StationState Station(string id) => Array.Find(V.Stations, s => s.Id == id)!;

        public void Arm(CharacterId who, int rounds) => Sim.InTick(_ => Assert.True(Cold(Sim, who).Inventory!.Add(Rounds(Sim, rounds))));

        public void Stock(int rounds) => Sim.InTick(_ => Assert.True(V.Inventories[0].Add(Rounds(Sim, rounds))));

        public void Load(int rounds, string? record = null) => Sim.InTick(_ => Assert.True(V.AmmoStore!.Add(Rounds(Sim, rounds, record))));

        /// <summary>
        /// Sets a switch of weapon <paramref name="weapon"/> of station <paramref name="id"/> at the next tick.
        /// </summary>
        public void Switch(string id, int weapon, WeaponSwitch of, bool on) => Sim.Send(tick => new SetWeaponSwitch(Car, id, weapon, of, on) { Tick = tick });

        /// <summary>
        /// The player's attack order to <paramref name="who"/> at the next tick.
        /// </summary>
        public void Attack(CharacterId who, CharacterId target) =>
            Sim.Send(tick => new Meitou.Simulation.Combat.AttackOrder([who], target) { Tick = tick, Picked = true });

        public string? Unarmed => MechSight.Unarmed(Sim.World, V);

        public void Dispose() => Sim.Dispose();
    }

    [Fact]
    public void ASeatsStationShootsATargetInItsArcWithTheAmmoStoresRoundsOnly()
    {
        using var range = new Scene([PassengerGun]);
        range.Arm(range.Gunner, 20);
        range.Stock(20);
        range.Load(20);

        range.Sim.RunSeconds(4);

        var station = range.Station("gun");
        int shots = station.Weapons[0].Shots;
        Assert.True(station.Worked);
        Assert.Equal(range.Gunner, station.Operator);
        Assert.Equal(range.Target, station.Target);
        Assert.InRange(shots, 2, 20);
        Assert.Equal(20 - shots, VehicleAmmo.Count(range.V.AmmoStore, Gun.Ammo));
        Assert.Equal(20, Count(Cold(range.Sim, range.Gunner).Inventory));
        Assert.Equal(20, Count(range.V.Inventories[0]));
        Assert.True(range.V.Mans(Passenger));
    }

    [Fact]
    public void WithFreeAmmoItShootsFromAnEmptyStoreAndTakesNothingFromAFullOne()
    {
        using var range = new Scene([PassengerGun]);
        var weapon = range.Station("gun").Weapons[0];
        WeaponStatus Status() => VehicleWeapons.Status(range.Sim.World, range.V, Array.IndexOf(range.V.Stations, range.Station("gun")), 0, unpowered: false);
        range.Sim.RunSeconds(2);
        Assert.Equal((0, WeaponStatus.NoAmmo), (weapon.Shots, Status()));

        range.Sim.Cheat(VehicleCheat.FreeAmmo, true);
        range.Sim.RunSeconds(4);
        int empty = weapon.Shots;
        Assert.InRange(empty, 2, 4 / Gun.Interval + 1);
        Assert.NotEqual(WeaponStatus.NoAmmo, Status());

        range.Load(20);
        range.Sim.RunSeconds(4);
        Assert.True(weapon.Shots > empty);
        Assert.Equal(20, VehicleAmmo.Count(range.V.AmmoStore, Gun.Ammo));

        range.Sim.Cheat(VehicleCheat.FreeAmmo, false);
        int before = weapon.Shots;
        range.Sim.RunSeconds(4);
        Assert.True(weapon.Shots > before);
        Assert.Equal(20 - (weapon.Shots - before), VehicleAmmo.Count(range.V.AmmoStore, Gun.Ammo));
    }

    [Fact]
    public void ADriversStationShootsWithTheAmmoStoresRoundsOnly()
    {
        using var range = new Scene([Mount("front", Pintled(Gun), WeaponOperator.Driver)]);
        range.Arm(range.Driver, 20);
        range.Stock(20);
        range.Load(20);

        range.Sim.RunSeconds(4);

        var station = range.Station("front");
        int shots = station.Weapons[0].Shots;
        Assert.Equal(range.Driver, station.Operator);
        Assert.InRange(shots, 2, 20);
        Assert.Equal(20 - shots, VehicleAmmo.Count(range.V.AmmoStore, Gun.Ammo));
        Assert.Equal(20, Count(range.V.Inventories[0]));
        Assert.Equal(20, Count(Cold(range.Sim, range.Driver).Inventory));
    }

    /// <summary>
    /// The gun taking the test rounds first and then the belts.
    /// </summary>
    static readonly GunDefinition Belted = Gun with { Ammo = [TestVehicles.Ammo.Id, Belt] };

    /// <summary>
    /// Puts <paramref name="items"/> into the scene's ammo store in one tick.
    /// </summary>
    static void Load(Scene range, params Meitou.Simulation.Items.ItemInstance[] items) =>
        range.Sim.InTick(_ => Assert.All(items, item => Assert.True(range.V.AmmoStore!.Add(item))));

    [Fact]
    public void AGunWithAListOfAmmunitionEmptiesTheFirstKindBeforeTheNext()
    {
        using var range = new Scene([Mount("gun", Pintled(Belted), WeaponOperator.Seat(Passenger))]);
        Load(range, Rounds(range.Sim, 10, Belt), Rounds(range.Sim, 3));

        range.Sim.RunSeconds(5);

        int shots = range.Station("gun").Weapons[0].Shots;
        Assert.InRange(shots, 4, 13);
        Assert.Equal(0, VehicleAmmo.Count(range.V.AmmoStore, [TestVehicles.Ammo.Id]));
        Assert.Equal(13 - shots, VehicleAmmo.Count(range.V.AmmoStore, [Belt]));
    }

    [Fact]
    public void AStartedItemIsFinishedBeforeAFreshOneIsOpened()
    {
        using var range = new Scene([Mount("gun", Pintled(Belted), WeaponOperator.Seat(Passenger))]);
        var started = Rounds(range.Sim, 10, Belt);
        started.Charges = 4;
        Load(range, Rounds(range.Sim, 3), started);

        range.Sim.RunSeconds(5);

        int shots = range.Station("gun").Weapons[0].Shots;
        Assert.InRange(shots, 5, 7);
        Assert.Equal(0, VehicleAmmo.Count(range.V.AmmoStore, [Belt]));
        Assert.Equal(7 - shots, VehicleAmmo.Count(range.V.AmmoStore, [TestVehicles.Ammo.Id]));
    }

    [Fact]
    public void ATargetInTheDeadZoneIsNotShot()
    {
        using var range = new Scene([PassengerGun], z: -Ahead);
        range.Load(20);

        range.Sim.RunSeconds(4);

        var station = range.Station("gun");
        Assert.Equal(range.Target, station.Target);
        Assert.False(station.Bears);
        Assert.Equal(0, station.Weapons[0].Shots);
        Assert.Equal(20, VehicleAmmo.Count(range.V.AmmoStore, Gun.Ammo));
    }

    [Fact]
    public void WithoutAmmunitionInTheAmmoStoreItDoesNotShootAndIsNotReadyWhateverItsGunnerAndTheStorageHold()
    {
        using var range = new Scene([PassengerGun]);
        range.Arm(range.Gunner, 20);
        range.Stock(20);

        range.Sim.RunSeconds(4);

        var station = range.Station("gun");
        Assert.True(station.Worked);
        Assert.False(station.Ready);
        Assert.Equal(0, station.Weapons[0].Shots);
    }

    [Fact]
    public void AStationWithoutTheElectricityItDrawsIsNotWorked()
    {
        using var range = new Scene([Mount("gun", Pintled(Gun, draw: 1), WeaponOperator.Seat(Passenger))]);
        range.Load(20);

        range.Sim.RunSeconds(4);

        var station = range.Station("gun");
        Assert.True(station.Unpowered);
        Assert.False(station.Worked);
        Assert.False(range.V.Mans(Passenger));
        Assert.Equal(0, station.Weapons[0].Shots);
    }

    [Fact]
    public void AnOperatorWhoIsDownWorksNothingAndIsNoGunner()
    {
        using var range = new Scene([PassengerGun]);
        range.Load(20);
        range.Sim.RunSeconds(1);
        Assert.NotNull(Cold(range.Sim, range.Gunner).ModGun);

        range.Sim.InTick(_ => Cold(range.Sim, range.Gunner).Medical!.KnockOut(600));
        int shots = range.Station("gun").Weapons[0].Shots;
        range.Sim.RunSeconds(3);

        var station = range.Station("gun");
        Assert.False(station.Worked);
        Assert.Equal(shots, station.Weapons[0].Shots);
        Assert.Null(Cold(range.Sim, range.Gunner).ModGun);
        Assert.False(range.V.Mans(Passenger));
    }

    [Fact]
    public void AGunnerWhoLeavesIsNoGunnerAnyMore()
    {
        using var range = new Scene([PassengerGun]);
        range.Load(20);
        range.Sim.RunSeconds(1);

        range.Sim.InTick(world => Assert.True(range.Sim.Vehicles.Unseat(world, range.Gunner)));
        range.Sim.RunSeconds(1);

        Assert.Null(Cold(range.Sim, range.Gunner).ModGun);
        Assert.False(range.Station("gun").Worked);
    }

    [Fact]
    public void OfTwoWeaponsOnOneCarriageOnlyTheOneThatReachesShoots()
    {
        using var range = new Scene([Arm]);
        range.Load(40);

        range.Sim.RunSeconds(4);

        var station = range.Station("arm");
        Assert.True(station.Bears);
        Assert.True(station.Weapons[0].Shots >= 2);
        Assert.Equal(0, station.Weapons[1].Shots);
    }

    [Fact]
    public void TwoGunsOnOneCarriageShootInTurn()
    {
        var pair = Arm with { Places = [new WeaponPlace(new Vector3(-1, 0, 0)) { Weapon = GunWeapon.Of(Gun) }, new WeaponPlace(new Vector3(1, 0, 0)) { Weapon = GunWeapon.Of(Gun) }] };
        using var turn = new Scene([pair]);
        turn.Load(40);

        turn.Sim.RunSeconds(4);

        var (first, second) = (turn.Station("arm").Weapons[0], turn.Station("arm").Weapons[1]);
        Assert.True(first.Shots >= 2 && second.Shots >= 2);
        // Half the interval apart, to a tick.
        float apart = Math.Abs(second.FiredTick - first.FiredTick) % (Gun.Interval * 30);
        Assert.InRange(apart, Gun.Interval * 15 - 2, Gun.Interval * 15 + 2);
    }

    [Fact]
    public void AnAttackOrderToTheOperatorIsItsStationsTargetUntilThatTargetIsDown()
    {
        using var range = new Scene([PassengerGun with { Targeting = null }]);
        range.Switch("gun", 0, WeaponSwitch.AtWill, on: false);
        range.Load(20);
        range.Sim.RunSeconds(2);
        Assert.Equal(0, range.Station("gun").Weapons[0].Shots);

        range.Sim.Send(tick => new Meitou.Simulation.Combat.AttackOrder([range.Gunner], range.Target) { Tick = tick, Picked = true });
        range.Sim.RunSeconds(3);

        var station = range.Station("gun");
        Assert.Equal(range.Target, station.Ordered);
        Assert.Equal(range.Target, station.Target);
        Assert.Equal(range.Gunner, range.V.Riders[Passenger]);
        Assert.True(station.Weapons[0].Shots >= 2);

        range.Sim.InTick(_ => Cold(range.Sim, range.Target).Medical!.KnockOut(600));
        range.Sim.RunSeconds(1);

        Assert.True(station.Ordered.IsNone);
        Assert.True(station.Target.IsNone);
    }

    [Fact]
    public void AnAttackOrderToARiderWhoWorksNoStationStillGetsItOut()
    {
        using var range = new Scene([Mount("front", Pintled(Gun), WeaponOperator.Driver)]);
        range.Sim.RunSeconds(1);

        range.Sim.Send(tick => new Meitou.Simulation.Combat.AttackOrder([range.Gunner], range.Target) { Tick = tick, Picked = true });
        range.Sim.RunSeconds(3);

        Assert.True(range.V.Riders[Passenger].IsNone);
        Assert.True(range.Station("front").Ordered.IsNone, $"ordered onto {range.Station("front").Ordered} by {range.Station("front").Operator}");
    }

    /// <summary>
    /// The player's Attack Target, Attack All (which the engine marks neither as picked nor with a source or a cause) and Shoot At.
    /// </summary>
    static Meitou.Simulation.Player.OrderCommand AttackBy(string kind, CharacterId who, CharacterId target, long tick) => kind switch
    {
        "target" => new Meitou.Simulation.Combat.AttackOrder([who], target) { Tick = tick, Picked = true },
        "all" => new Meitou.Simulation.Combat.AttackOrder([who], target) { Tick = tick },
        _ => new Meitou.Simulation.Combat.ShootAtOrder([who], target) { Tick = tick },
    };

    [Theory]
    [InlineData("target")]
    [InlineData("all")]
    [InlineData("shoot")]
    public void AnAttackOrderToTheDriverIsAllItsGunnersAndNobodyGetsOut(string kind)
    {
        using var range = new Scene([PassengerGun with { Targeting = null }, Mount("front", Pintled(Gun), WeaponOperator.Driver) with { Targeting = null }]);
        foreach (string station in new[] { "gun", "front" }) range.Switch(station, 0, WeaponSwitch.AtWill, on: false);
        range.Load(40);
        range.Sim.RunSeconds(1);
        range.Sim.World.TakeMessages();

        range.Sim.Send(tick => AttackBy(kind, range.Driver, range.Target, tick));
        range.Sim.RunSeconds(3);

        Assert.Equal((range.Driver, range.Gunner), (range.V.Riders[Driver], range.V.Riders[Passenger]));
        foreach (string station in new[] { "gun", "front" })
        {
            Assert.Equal(range.Target, range.Station(station).Ordered);
            Assert.True(range.Station(station).Weapons[0].Shots >= 2, station);
        }
        Assert.Empty(range.Sim.World.TakeMessages());

        range.Sim.Send(tick => new StopCommand([range.Driver]) { Tick = tick });
        range.Sim.Run(2);
        Assert.All(range.V.Stations, s => Assert.True(s.Ordered.IsNone));
    }

    [Theory]
    [InlineData("target")]
    [InlineData("all")]
    public void ADriverWithNobodyToShootKeepsDrivingAndThePlayerIsTold(string kind)
    {
        using var range = new Scene([PassengerGun]);
        range.Switch("gun", 0, WeaponSwitch.Armed, on: false);
        var goal = new Vector3(0, 0, 3000);
        range.Sim.Send(tick => new MoveOrder([range.Driver], goal) { Tick = tick });
        range.Sim.RunSeconds(3);
        Assert.True(VehicleOrders.Ordered(range.V));
        float before = range.V.Position.Z;
        range.Sim.World.TakeMessages();

        range.Sim.Send(tick => AttackBy(kind, range.Driver, range.Target, tick));
        range.Sim.RunSeconds(3);

        Assert.Single(range.Sim.World.TakeMessages());
        Assert.Equal(range.Driver, range.V.Riders[Driver]);
        Assert.True(VehicleOrders.Ordered(range.V), "it lost its way");
        Assert.True(range.V.Position.Z > before + 50, $"it went from {before} to {range.V.Position.Z}");
    }

    [Fact]
    public void AttackAllKeepsAGunnerAtItsGun()
    {
        using var range = new Scene([PassengerGun with { Targeting = null }]);
        range.Load(20);
        range.Sim.RunSeconds(1);

        range.Sim.Send(tick => AttackBy("all", range.Gunner, range.Target, tick));
        range.Sim.RunSeconds(2);

        Assert.Equal(range.Gunner, range.V.Riders[Passenger]);
        Assert.Equal(range.Target, range.Station("gun").Ordered);
    }

    [Fact]
    public void TwoRunsWithAStationShootingStayInStep()
    {
        ulong[] Run()
        {
            using var range = new Scene([PassengerGun, Arm]);
            range.Load(40);
            var hashes = new List<ulong>();
            for (int i = 0; i < 8; i++)
            {
                range.Sim.RunSeconds(0.5f);
                hashes.Add(range.Sim.Hash());
            }

            Assert.True(range.Station("gun").Weapons[0].Shots > 0);
            return [.. hashes];
        }

        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void ASaveKeepsTheStationsAnglesSwitchesNumbersShotsAndTargets()
    {
        byte[] save;
        float[] angles;
        float[] memory;
        int shots;
        using (var before = new Scene([PassengerGun with { Targeting = null }]))
        {
            before.Load(20);
            before.Switch("gun", 0, WeaponSwitch.AtWill, on: false);
            before.Sim.Send(tick => new Meitou.Simulation.Combat.AttackOrder([before.Gunner], before.Target) { Tick = tick, Picked = true });
            before.Sim.RunSeconds(3);
            var station = before.Station("gun");
            (angles, memory, shots) = ([.. station.Angles], [.. station.Weapons[0].Memory], station.Weapons[0].Shots);
            Assert.True(shots > 0);
            Assert.Contains(angles, a => a != 0);
            save = before.Sim.Save();
        }

        using var after = new Scene([PassengerGun with { Targeting = null }], save: save);
        var loaded = after.Station("gun");
        Assert.True(loaded.Weapons[0].Armed);
        Assert.False(loaded.Weapons[0].AtWill);
        Assert.Equal(angles, loaded.Angles);
        Assert.Equal(memory, loaded.Weapons[0].Memory);
        Assert.Equal(shots, loaded.Weapons[0].Shots);

        after.Sim.Run(1);

        Assert.Equal(after.Target, loaded.Ordered);
        Assert.Equal(after.Gunner, after.V.Riders[Passenger]);
    }

    [Fact]
    public void AGunTakenOffWhileItShootsLeavesItsGunnerAPlainRider()
    {
        var definitions = new Dictionary<string, VehicleDefinition>(TestVehicles.All) { [TestVehicles.Powered] = TestVehicles.PoweredDefinition };
        using var sim = new SimWorld(definitions: definitions, combat: true);
        var gunner = sim.AddCharacter(-20, 10, player: true);
        var target = sim.AddCharacter(0, -Ahead);
        var car = sim.Spawn(TestVehicles.Powered);
        sim.Fit(car, TestVehicles.RackSlot, TestVehicles.GunRack);
        sim.Fit(car, TestVehicles.GunSlot1, TestVehicles.Rifle);
        Assert.True(sim.Seat(car, gunner, TestVehicles.Gunner1));
        sim.Send(tick => new Meitou.Simulation.Combat.AttackOrder([gunner], target) { Tick = tick, Picked = true });
        sim.RunSeconds(3);
        var station = sim.Get(car).Stations[TestVehicles.Mount1];
        Assert.True(station.Weapons[0].Shots > 0);
        Assert.NotNull(Cold(sim, gunner).ModGun);

        sim.Fit(car, TestVehicles.GunSlot1, null);
        sim.RunSeconds(1);

        Assert.False(sim.Get(car).Stations[TestVehicles.Mount1].Worked);
        Assert.Null(Cold(sim, gunner).ModGun);

        sim.Fit(car, TestVehicles.GunSlot1, TestVehicles.Rifle);
        sim.RunSeconds(1);
        Assert.NotNull(Cold(sim, gunner).ModGun);

        // The rack goes, and its stations and its gunner's seat with it.
        sim.Fit(car, TestVehicles.RackSlot, null);
        sim.RunSeconds(1);

        Assert.Empty(sim.Get(car).Stations);
        Assert.Empty(sim.Get(car).Unalerted);
        Assert.Null(Cold(sim, gunner).ModGun);
    }

    public static TheoryData<string> OldWeapons() => new()
    {
        "null",
        "{}",
        """{"gun":[]}""",
        """{"gun":[7,2,0.1,0.2,1,0,0]}""",
        """{"gun":[0,2,0.1,0.2]}""",
        """{"gun":[1,99,0.1]}""",
        """{"gun":[0,-3,0.1]}""",
        """{"gun":[0,2,0.1,0.2,4,5,1,2,3,4],"gone":[1,0]}""",
        """{"gun":[1,2,0.1,0.2,4,5,1,2,3,4]}""",
        """{"gun":[1,2,0.1,0.2,4,5,7,1,2,3,4]}""",
        """{"gun":[1,2,0.1,0.2,4,5,0,1,2,3]}""",
    };

    [Theory]
    [MemberData(nameof(OldWeapons))]
    public void ASaveWithoutOrWithOtherStationsLoads(string weapons)
    {
        byte[] save;
        using (var before = new Scene([PassengerGun]))
        {
            before.Sim.RunSeconds(1);
            save = before.Sim.Save();
        }

        var file = JsonNode.Parse(save)!;
        var entry = file["Vehicles"]![0]!.AsObject();
        entry.Remove("Weapons");
        entry.Remove("WeaponTargets");
        if (weapons != "null") entry["Weapons"] = JsonNode.Parse(weapons);
        if (weapons == "{}") entry["WeaponTargets"] = JsonNode.Parse("""{"gun":[1],"gone":[1,2]}""");

        using var after = new Scene([PassengerGun], save: System.Text.Encoding.UTF8.GetBytes(file.ToJsonString()));
        after.Sim.RunSeconds(1);

        var station = after.Station("gun");
        Assert.Single(station.Weapons);
        Assert.Equal(GunWeapon.Of(Gun).Memory, station.Weapons[0].Memory.Length);
        Assert.True(station.Weapons[0] is { Armed: true, AtWill: true, Shots: 0 });
    }

    // The game's own choice of target (no targeting of the station's own): it takes only what the operator's stations can bear on.

    /// <summary>
    /// <see cref="PassengerGun"/> on the game's choice of target.
    /// </summary>
    static readonly WeaponStationDefinition GameGun = PassengerGun with { Targeting = null };

    [Fact]
    public void OfAHostileInTheDeadZoneAndOneInTheArcTheOneInTheArcIsShotWithinASecond()
    {
        // The one behind is nearer and seen first: the game's turret would take it and keep it.
        using var range = new Scene([GameGun], z: -100);
        var ahead = range.Hostile(0, 700);
        range.Load(20);

        range.Sim.RunSeconds(1);

        var station = range.Station("gun");
        Assert.Equal(ahead, station.Target);
        Assert.True(station.Weapons[0].Shots > 0);
    }

    [Fact]
    public void ATargetThatLeavesTheArcIsDroppedAtOnceForOneInIt()
    {
        using var range = new Scene([GameGun]);
        var other = range.Hostile(300, 500);
        range.Load(40);
        range.Sim.RunSeconds(1);
        Assert.Equal(range.Target, range.Station("gun").Target);

        range.Move(range.Target, 0, -300);
        range.Sim.Run(2);

        var station = range.Station("gun");
        Assert.Equal(other, station.Target);
        int shots = station.Weapons[0].Shots;
        range.Sim.RunSeconds(1.5f);
        Assert.True(station.Bears);
        Assert.True(station.Weapons[0].Shots > shots);
    }

    [Fact]
    public void WithOnlyATargetItCannotBearOnItTurnsToItsStopAndDoesNotShoot()
    {
        using var range = new Scene([GameGun], x: -300, z: -300);
        range.Load(20);

        range.Sim.RunSeconds(3);

        var station = range.Station("gun");
        Assert.Equal(range.Target, station.Target);
        Assert.Equal(-Pintle.Left, station.Angles[0], 3);
        Assert.False(station.Bears);
        Assert.Equal(0, station.Weapons[0].Shots);
    }

    [Fact]
    public void TheOrderedTargetComesFirstAndWhileItCannotBeBorneOnTheStationShootsWhatItCan()
    {
        using (var range = new Scene([GameGun], x: 200, z: 600))
        {
            range.Hostile(0, 300);
            range.Load(20);
            range.Sim.Send(tick => new Meitou.Simulation.Combat.AttackOrder([range.Gunner], range.Target) { Tick = tick, Picked = true });

            range.Sim.RunSeconds(1.5f);

            Assert.Equal(range.Target, range.Station("gun").Target);
            Assert.True(range.Station("gun").Weapons[0].Shots > 0);
        }

        using var behind = new Scene([GameGun], z: -300);
        var ahead = behind.Hostile(0, 600);
        behind.Load(20);
        behind.Sim.Send(tick => new Meitou.Simulation.Combat.AttackOrder([behind.Gunner], behind.Target) { Tick = tick, Picked = true });

        behind.Sim.RunSeconds(1.5f);

        var station = behind.Station("gun");
        Assert.Equal(behind.Target, station.Ordered);
        Assert.Equal(ahead, station.Target);
        Assert.True(station.Weapons[0].Shots > 0);
    }

    /// <summary>
    /// A carriage that turns 0.6 each way: two of them facing either side have arcs apart.
    /// </summary>
    static readonly CarriageDefinition Narrow = new() { Left = 0.6f, Right = 0.6f, Up = 0.6f, TurnRate = 3 };

    /// <summary>
    /// A station of the passenger's on the game's choice, facing <paramref name="yaw"/> on <see cref="Narrow"/>.
    /// </summary>
    static WeaponStationDefinition Side(string id, float x, float yaw) => new(id, new Vector3(x, 5, 0), yaw)
    {
        Operator = WeaponOperator.Seat(Passenger), Carriage = Narrow, Places = [new WeaponPlace(Vector3.Zero) { Weapon = GunWeapon.Of(Gun) }],
    };

    [Fact]
    public void AnOperatorsStationsShareOneTargetAndOnlyTheOneThatBearsOnItShoots()
    {
        using var range = new Scene([Side("left", -5, -MathF.PI / 2), Side("right", 5, MathF.PI / 2)], x: -400, z: 0);
        var right = range.Hostile(600, 0);
        range.Load(40);
        for (int i = 0; i < 12; i++)
        {
            range.Sim.RunSeconds(0.25f);
            Assert.Equal(range.Station("left").Target, range.Station("right").Target);
        }

        Assert.Equal(range.Target, range.Station("left").Target);
        Assert.True(range.Station("left").Weapons[0].Shots > 0);
        Assert.False(range.Station("right").Bears);
        Assert.Equal(0, range.Station("right").Weapons[0].Shots);

        range.Move(range.Target, 0, -500);
        range.Sim.Run(2);

        Assert.Equal(right, range.Station("left").Target);
        Assert.Equal(right, range.Station("right").Target);
        range.Sim.RunSeconds(1.5f);
        Assert.True(range.Station("right").Weapons[0].Shots > 0);
        Assert.Equal(range.Station("left").Target, range.Station("right").Target);
    }
}
