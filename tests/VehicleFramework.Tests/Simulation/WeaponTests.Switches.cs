using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// The player's two switches of a weapon (<see cref="WeaponSwitch"/>), where its ammunition comes from and what the display is told of it
/// (<see cref="WeaponView"/>): a disarmed weapon does nothing and its gunner is a passenger, the weapons of one mount go by their own switches,
/// off at will only the ordered target is shot, a gunner's own rounds go before the ammo store's only where its seat says so, and each
/// reason not to fire, in the paused game and before a loaded vehicle's first tick too; all of it saved, hashed and the same on every run.
/// </summary>
public partial class WeaponTests
{
    /// <summary>
    /// The passenger's gun with <see cref="Belted"/>'s two kinds of ammunition.
    /// </summary>
    static readonly WeaponStationDefinition BeltedGun = Mount("gun", Pintled(Belted), WeaponOperator.Seat(Passenger));

    /// <summary>
    /// An arm of two guns that both reach, on the game's choice of target, drawing 2 and 3.
    /// </summary>
    static readonly WeaponStationDefinition Pair = Arm with
    {
        Places =
        [
            new WeaponPlace(new Vector3(-1, 0, 0)) { Weapon = GunWeapon.Of(Gun) with { Draw = 2 } },
            new WeaponPlace(new Vector3(1, 0, 0)) { Weapon = GunWeapon.Of(Gun) with { Draw = 3 } },
        ],
        Targeting = null,
    };

    static readonly WeaponStationDefinition FreePair = Pair with { Places = [.. Pair.Places.Select(p => p with { Weapon = p.Weapon! with { Draw = 0 } })] };

    static StationView Shown(SimWorld sim, VehicleId car, int station = 0) => sim.Vehicles.View(sim.World, car)!.Stations[station];

    static WeaponView Shown(Scene range, int weapon = 0) => Shown(range.Sim, range.Car).Weapons[weapon];

    static int Shots(Scene range, string station, int weapon = 0) => range.Station(station).Weapons[weapon].Shots;

    [Fact]
    public void ADisarmedWeaponRestsAndItsGunnerIsAnOrdinaryRiderUntilItIsArmedAgain()
    {
        using var range = new Scene([GameGun], x: 200, z: 500);
        range.Load(20);
        range.Sim.RunSeconds(1);
        var station = range.Station("gun");
        Assert.True(Shots(range, "gun") > 0);
        Assert.False(station.Alerted.IsNone);
        Assert.NotEqual(0, station.Angles[0]);

        range.Switch("gun", 0, WeaponSwitch.Armed, on: false);
        range.Sim.Run(1);
        int shots = Shots(range, "gun");
        range.Sim.RunSeconds(3);

        Assert.Equal(shots, Shots(range, "gun"));
        Assert.True(station is { Worked: false, Bears: false, Target.IsNone: true, Alerted.IsNone: true });
        Assert.All(station.Angles, a => Assert.Equal(0, a, 3));
        Assert.Null(Cold(range.Sim, range.Gunner).ModGun);
        Assert.False(range.V.Mans(Passenger));
        Assert.False(CombatChoice.CanAttack(range.V));

        range.Switch("gun", 0, WeaponSwitch.Armed, on: true);
        range.Sim.RunSeconds(2);

        Assert.True(Shots(range, "gun") > shots);
        Assert.True(range.V.Mans(Passenger));
    }

    [Fact]
    public void OnlyArmedWeaponsDraw()
    {
        using var range = new Scene([Pair]);
        range.Sim.Run(1);
        Assert.Equal(5, range.V.ElectricAsked);

        range.Switch("arm", 1, WeaponSwitch.Armed, on: false);
        range.Sim.Run(1);
        Assert.Equal(2, range.V.ElectricAsked);

        range.Switch("arm", 0, WeaponSwitch.Armed, on: false);
        range.Sim.Run(1);
        Assert.Equal(0, range.V.ElectricAsked);
        Assert.False(range.Station("arm").Unpowered);
    }

    [Fact]
    public void ADisarmedWeaponKeepsWhatItHasLoaded()
    {
        using var range = new Scene([RocketStation], z: 3000);
        range.Load(2);
        range.Sim.RunSeconds(3);
        Assert.Equal(2, Rockets(range).Memory[TestSalvo.Loaded]);

        range.Switch("rockets", 0, WeaponSwitch.Armed, on: false);
        range.Load(5);
        range.Sim.RunSeconds(3);

        Assert.Equal(2, Rockets(range).Memory[TestSalvo.Loaded]);
        Assert.Equal(5, VehicleAmmo.Count(range.V.AmmoStore, Salvoes.Ammo));
    }

    [Fact]
    public void ADisarmedWeaponRestsWhileTheOtherOnItsMountShoots()
    {
        using var range = new Scene([FreePair]);
        range.Switch("arm", 0, WeaponSwitch.Armed, on: false);
        range.Load(40);

        range.Sim.RunSeconds(2);

        Assert.Equal(0, Shots(range, "arm", 0));
        Assert.True(Shots(range, "arm", 1) >= 2);
        Assert.True(range.V.Mans(Passenger));
    }

    [Fact]
    public void GunsArmedAgainTogetherShootInTurnAsBefore()
    {
        using var range = new Scene([FreePair]);
        range.Load(60);
        range.Sim.RunSeconds(1);
        for (int k = 0; k < 2; k++) range.Switch("arm", k, WeaponSwitch.Armed, on: false);
        range.Sim.RunSeconds(2);
        for (int k = 0; k < 2; k++) range.Switch("arm", k, WeaponSwitch.Armed, on: true);
        range.Sim.RunSeconds(2);

        var guns = range.Station("arm").Weapons;
        Assert.NotEqual(guns[0].FiredTick, guns[1].FiredTick);
    }

    [Fact]
    public void AWeaponOffAtWillShootsWithTheOtherOnItsMountOnlyAtTheOrderedTarget()
    {
        using var range = new Scene([FreePair]);
        var behind = range.Hostile(0, -300);
        range.Load(60);
        range.Switch("arm", 1, WeaponSwitch.AtWill, on: false);
        range.Sim.RunSeconds(2);
        Assert.True(Shots(range, "arm", 0) >= 2);
        Assert.Equal(0, Shots(range, "arm", 1));

        // The ordered one is out of the arc: the gun at will goes on with the other target, which the second still leaves alone.
        range.Attack(range.Gunner, behind);
        range.Sim.RunSeconds(2);
        Assert.Equal(range.Target, range.Station("arm").Target);
        Assert.Equal(0, Shots(range, "arm", 1));

        range.Attack(range.Gunner, range.Target);
        range.Sim.RunSeconds(2);
        Assert.True(Shots(range, "arm", 1) >= 2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OffAtWillOnlyTheOrderedTargetIsAimedAtWhateverTheStationsTargeting(bool own)
    {
        using var range = new Scene([own ? PassengerGun : GameGun]);
        var second = range.Hostile(100, 600);
        range.Load(40);
        range.Switch("gun", 0, WeaponSwitch.AtWill, on: false);
        range.Sim.RunSeconds(1);
        Assert.True(range.Station("gun") is { Worked: true, Target.IsNone: true });

        range.Attack(range.Gunner, second);
        range.Sim.RunSeconds(2);

        Assert.Equal(second, range.Station("gun").Target);
        Assert.True(Shots(range, "gun") >= 2);
    }

    [Fact]
    public void AnAttackOrderToAGunnerWithNothingArmedGetsItOut()
    {
        using var range = new Scene([GameGun]);
        range.Load(20);
        range.Switch("gun", 0, WeaponSwitch.Armed, on: false);
        range.Sim.RunSeconds(1);

        range.Attack(range.Gunner, range.Target);
        range.Sim.RunSeconds(3);

        Assert.True(range.V.Riders[Passenger].IsNone);
        Assert.True(range.Station("gun").Ordered.IsNone);
    }

    [Fact]
    public void AGunnerWhoLoadsByHandEmptiesItsOwnItemsThenItsBackpackThenTheAmmoStore()
    {
        using var range = new Scene([BeltedGun], loads: Passenger);
        var bag = new ItemInstance
        {
            Record = "test-bag", Name = "Bag", Type = FcsRecordType.Container, Section = "backpack_attach", Width = 1, Height = 1, Contents = new Inventory(4, 4),
        };
        Assert.True(bag.Contents!.Add(Rounds(range.Sim, 2)));
        var own = Cold(range.Sim, range.Gunner).Inventory!;
        range.Sim.InTick(_ =>
        {
            own.Items.Add(bag);
            Assert.True(own.Add(Rounds(range.Sim, 2)) && range.V.AmmoStore!.Add(Rounds(range.Sim, 20)));
        });
        Assert.Equal((20, 4 - Shots(range, "gun")), (Shown(range).Stored, Shown(range).Carried));

        while (Shots(range, "gun") < 2) range.Sim.Run(1);
        Assert.Equal((0, 2, 20), (own.Items.Count(i => i.Record == TestVehicles.Ammo.Id), VehicleAmmo.Count(bag.Contents, Gun.Ammo), VehicleAmmo.Count(range.V.AmmoStore, Gun.Ammo)));

        while (Shots(range, "gun") < 6) range.Sim.Run(1);
        Assert.Empty(bag.Contents.Items);
        Assert.Equal((18, 0), (Shown(range).Stored, Shown(range).Carried));
    }

    [Fact]
    public void WithAnEmptyStoreTheGunnersOwnRoundsMakeItReadyAndAnotherSeatsDoNot()
    {
        using var range = new Scene([BeltedGun], loads: Passenger);
        range.Arm(range.Driver, 20);
        range.Sim.RunSeconds(1);
        Assert.False(range.Station("gun").Ready);
        Assert.Equal((WeaponStatus.NoAmmo, 0, 0), (Shown(range).Status, Shown(range).Stored, Shown(range).Carried));
        Assert.Equal("no ammunition", range.Unarmed);

        range.Arm(range.Gunner, 20);
        range.Sim.RunSeconds(1);

        Assert.True(range.Station("gun").Ready);
        Assert.True(Shots(range, "gun") > 0);
        Assert.Equal(WeaponStatus.Ready, Shown(range).Status);
        Assert.Null(range.Unarmed);
        Assert.Equal(20, Count(Cold(range.Sim, range.Driver).Inventory));
    }

    [Fact]
    public void TheSeatSaysWhetherItsRidersRoundsAreUsedWhicheverWeaponItWorks()
    {
        using var range = new Scene([PassengerGun, Arm, Mount("front", Pintled(Gun), WeaponOperator.Driver)], z: 3000, loads: Passenger);
        range.Arm(range.Gunner, 20);
        range.Arm(range.Driver, 20);
        range.Sim.Run(1);
        Assert.Equal([20, 20, 20, -1], Carried());
        Assert.Equal((WeaponStatus.Ready, WeaponStatus.Ready, WeaponStatus.NoAmmo), (Status(0), Status(1), Status(2)));

        range.Move(range.Target, 0, 200);
        range.Sim.RunSeconds(3);
        int[] shots = [Shots(range, "gun"), Shots(range, "arm"), Shots(range, "arm", 1), Shots(range, "front")];
        Assert.All(shots[..3], s => Assert.True(s > 0));
        Assert.Equal(0, shots[3]);
        Assert.Equal((20 - shots.Sum(), 20), (Count(Cold(range.Sim, range.Gunner).Inventory), Count(Cold(range.Sim, range.Driver).Inventory)));

        WeaponStatus Status(int station) => Shown(range.Sim, range.Car, station).Weapons[0].Status;
        int[] Carried() => [.. range.Sim.Vehicles.View(range.Sim.World, range.Car)!.Stations.SelectMany(s => s.Weapons).Select(w => w.Carried)];
    }

    [Fact]
    public void WhatAGunnerCarriesIsNotShownForAStationItDoesNotLoad()
    {
        using var range = new Scene([PassengerGun]);
        range.Arm(range.Gunner, 20);
        range.Sim.Run(1);

        Assert.Equal((WeaponStatus.NoAmmo, 0, -1), (Shown(range).Status, Shown(range).Stored, Shown(range).Carried));
    }

    /// <summary>
    /// The powered car with the gun rack and a harpoon that draws and needs bolts: every reason not to fire can be taken away one by one.
    /// </summary>
    static (SimWorld Sim, VehicleId Car) Rack(ComponentDefinition first, ComponentDefinition? second = null, byte[]? save = null)
    {
        var definitions = new Dictionary<string, VehicleDefinition>(TestVehicles.All)
        {
            [TestVehicles.Powered] = TestVehicles.PoweredDefinition with { AmmoStore = new AmmoStoreDefinition(6, 6) },
        };
        var sim = new SimWorld(definitions: definitions, save: save, components: [Bolter]);
        if (save is not null) return (sim, sim.Vehicles.All[0].Id);

        var car = sim.Spawn(TestVehicles.Powered);
        sim.Fit(car, TestVehicles.RackSlot, TestVehicles.GunRack);
        sim.Fit(car, TestVehicles.GunSlot1, first);
        sim.Fit(car, TestVehicles.GunSlot2, second);
        return (sim, car);
    }

    static readonly ComponentDefinition Bolter = TestVehicles.Harpoon with
    {
        Id = "test-bolter", Weapon = TurretWeapon.Of("harpoon", TestVehicles.HarpoonDraw) with { Ammo = [TestVehicles.Ammo.Id] },
    };

    [Fact]
    public void TheStatusIsTheFirstThingThatKeepsItFromFiring()
    {
        var (sim, car) = Rack(Bolter);
        using var _ = sim;
        WeaponStatus Status() => Shown(sim, car).Weapons[0].Status;
        void Switch(bool on) => sim.Send(tick => new SetWeaponSwitch(car, sim.Get(car).Stations[0].Id, 0, WeaponSwitch.Armed, on) { Tick = tick });
        Switch(false);
        sim.Run(1);
        Assert.Equal(WeaponStatus.Disarmed, Status());

        Switch(true);
        sim.Run(1);
        Assert.Equal(WeaponStatus.NoOperator, Status());

        var gunner = sim.AddCharacter(-20, 10, player: true);
        Cold(sim, gunner).Medical = new Meitou.Simulation.Bodies.MedicalState([]);
        Assert.True(sim.Seat(car, gunner, TestVehicles.Gunner1));
        sim.InTick(_ => Cold(sim, gunner).Medical!.KnockOut(600));
        sim.Run(1);
        Assert.Equal(WeaponStatus.OperatorDown, Status());

        // It comes to.
        sim.InTick(_ => Cold(sim, gunner).Medical = new Meitou.Simulation.Bodies.MedicalState([]));
        sim.Run(1);
        Assert.Equal(WeaponStatus.NoPower, Status());

        Assert.True(sim.Seat(car, sim.AddCharacter(-20, 0, player: true), 0));
        sim.RunSeconds(3);
        Assert.Equal(WeaponStatus.NoAmmo, Status());

        sim.InTick(_ => Assert.True(sim.Get(car).AmmoStore!.Add(Rounds(sim, 5))));
        Assert.Equal((WeaponStatus.Ready, 5, -1), (Status(), Shown(sim, car).Weapons[0].Stored, Shown(sim, car).Weapons[0].Carried));

        // The game's turret while its own reload runs.
        (sim.Get(car).Stations[0].Weapons[0].Memory[4], sim.Get(car).Stations[0].Weapons[0].Memory[2]) = (1, 1);
        Assert.Equal(WeaponStatus.Reloading, Status());
    }

    [Fact]
    public void ALauncherIsReloadingUntilItIsFullAndReadyWithWhatItHasOnceTheStoreIsEmpty()
    {
        using var range = new Scene([RocketStation], z: 3000);
        range.Load(Salvoes.Tubes + 2);
        range.Sim.RunSeconds(0.7f);
        Assert.Equal(WeaponStatus.Reloading, Shown(range).Status);

        range.Sim.RunSeconds(3);
        Assert.Equal((WeaponStatus.Ready, 2), (Shown(range).Status, Shown(range).Stored));

        using var few = new Scene([RocketStation], z: 3000);
        few.Load(1);
        few.Sim.RunSeconds(2);
        Assert.Equal((WeaponStatus.Ready, 0), (Shown(few).Status, Shown(few).Stored));
    }

    [Fact]
    public void AWeaponThatNeedsNoAmmunitionShowsNone()
    {
        var (sim, car) = Rack(TestVehicles.Rifle);
        using var _ = sim;
        Assert.True(sim.Seat(car, sim.AddCharacter(-20, 10, player: true), TestVehicles.Gunner1));

        Assert.Equal(new WeaponView(true, true, WeaponStatus.Ready, -1, -1), Shown(sim, car).Weapons[0]);
    }

    [Fact]
    public void ADriversStationIsShownByWhoeverDrives()
    {
        using var range = new Scene([Mount("front", Pintled(Gun), WeaponOperator.Driver)], z: 3000, loads: Driver);
        range.Arm(range.Driver, 7);
        range.Arm(range.Gunner, 9);
        Assert.Equal((WeaponStatus.Ready, 7), (Shown(range).Status, Shown(range).Carried));
        Assert.Equal(range.Driver, Shown(range.Sim, range.Car).Operator);

        range.Sim.InTick(_ => Cold(range.Sim, range.Driver).Medical!.KnockOut(600));
        range.Sim.Run(1);
        Assert.Equal(WeaponStatus.OperatorDown, Shown(range).Status);

        range.Sim.InTick(world => Assert.True(range.Sim.Vehicles.Unseat(world, range.Driver)));
        Assert.Equal((WeaponStatus.NoOperator, -1), (Shown(range).Status, Shown(range).Carried));
    }

    [Fact]
    public void ASwitchShowsAtOnceInThePausedGameWithThePowerItLeavesToTheNextStation()
    {
        var (sim, car) = Rack(TestVehicles.Harpoon, TestVehicles.Harpoon);
        using var _ = sim;
        foreach (int seat in new[] { 0, TestVehicles.Gunner1, TestVehicles.Gunner2 }) Assert.True(sim.Seat(car, sim.AddCharacter(-20, seat, player: true), seat));
        sim.RunSeconds(3);
        Assert.Equal((WeaponStatus.Ready, WeaponStatus.NoPower), (Shown(sim, car).Weapons[0].Status, Shown(sim, car, 1).Weapons[0].Status));
        long now = sim.Tick;

        void Switch(bool on)
        {
            sim.World.Commands.Enqueue(new SetWeaponSwitch(car, sim.Get(car).Stations[0].Id, 0, WeaponSwitch.Armed, on) { Tick = sim.Tick });
            sim.World.ApplyPausedInterfaceCommands();
        }

        Switch(false);
        var (first, second) = (Shown(sim, car), Shown(sim, car, 1));
        Assert.Equal(new WeaponView(false, true, WeaponStatus.Disarmed, -1, -1), first.Weapons[0]);
        Assert.True(first is { Worked: false, Operator.IsNone: true });
        Assert.Equal((WeaponStatus.Ready, false, true), (second.Weapons[0].Status, second.Unpowered, second.Worked));

        Switch(true);
        Assert.Equal((WeaponStatus.Ready, WeaponStatus.NoPower), (Shown(sim, car).Weapons[0].Status, Shown(sim, car, 1).Weapons[0].Status));
        Assert.Equal(now, sim.Tick);
    }

    [Fact]
    public void ALoadedVehicleShowsItsWeaponsBeforeItsFirstTickAsAfterIt()
    {
        byte[] save;
        WeaponView[] saved;
        using (var before = new Scene([BeltedGun, Pair], loads: Passenger))
        {
            before.Load(20);
            before.Switch("arm", 0, WeaponSwitch.Armed, on: false);
            before.Sim.RunSeconds(1);
            saved = Views(before);
            save = before.Sim.Save();
        }

        using var after = new Scene([BeltedGun, Pair], save: save, loads: Passenger);
        Assert.Equal([WeaponStatus.Ready, WeaponStatus.Disarmed, WeaponStatus.NoPower], saved.Select(w => w.Status));
        Assert.Equal(saved, Views(after));

        static WeaponView[] Views(Scene range) => [.. range.Sim.Vehicles.View(range.Sim.World, range.Car)!.Stations.SelectMany(s => s.Weapons)];
    }

    [Fact]
    public void EachWeaponsSwitchesAreHashedAndSaved()
    {
        using var before = new Scene([FreePair]);
        before.Sim.Run(1);
        var seen = new HashSet<ulong> { before.Sim.Hash() };
        foreach (var weapon in before.Station("arm").Weapons)
        {
            weapon.Armed = false;
            Assert.True(seen.Add(before.Sim.Hash()));
            (weapon.Armed, weapon.AtWill) = (true, false);
            Assert.True(seen.Add(before.Sim.Hash()));
            weapon.AtWill = true;
        }

        (before.Station("arm").Weapons[0].Armed, before.Station("arm").Weapons[1].AtWill) = (false, false);
        using var after = new Scene([FreePair], save: before.Sim.Save());

        var loaded = after.Station("arm").Weapons;
        Assert.Equal((false, true, true, false), (loaded[0].Armed, loaded[0].AtWill, loaded[1].Armed, loaded[1].AtWill));
    }

    [Fact]
    public void ARefitKeepsAKeptWeaponsSwitchesAndANewOneStartsWithBothOn()
    {
        var (sim, car) = Rack(TestVehicles.Harpoon);
        using var _ = sim;
        WeaponState First() => Assert.Single(sim.Get(car).Stations[TestVehicles.Mount1].Weapons);
        (First().Armed, First().AtWill) = (false, false);

        sim.Fit(car, TestVehicles.GunSlot2, TestVehicles.Rifle);
        Assert.True(First() is { Armed: false, AtWill: false });
        Assert.True(Assert.Single(sim.Get(car).Stations[TestVehicles.Mount2].Weapons) is { Armed: true, AtWill: true });

        // Another of the game's turrets in its place is another weapon, though they share one behaviour.
        sim.Fit(car, TestVehicles.GunSlot1, TestVehicles.Crossbow);
        Assert.True(First() is { Armed: true, AtWill: true });
    }

    [Fact]
    public void TwoRunsWithSwitchesAndAGunnersOwnRoundsStayInStep()
    {
        ulong[] Run()
        {
            using var range = new Scene([BeltedGun with { Targeting = null }, FreePair], loads: Passenger);
            range.Arm(range.Gunner, 4);
            range.Load(40);
            var hashes = new List<ulong>();
            void Go()
            {
                range.Sim.RunSeconds(1);
                hashes.Add(range.Sim.Hash());
            }

            Go();
            range.Switch("arm", 0, WeaponSwitch.Armed, on: false);
            range.Switch("arm", 1, WeaponSwitch.AtWill, on: false);
            Go();
            range.Attack(range.Gunner, range.Target);
            Go();
            range.Switch("arm", 0, WeaponSwitch.Armed, on: true);
            Go();
            Assert.Equal(0, Count(Cold(range.Sim, range.Gunner).Inventory));
            Assert.True(Shots(range, "arm", 1) > 0);
            return [.. hashes];
        }

        Assert.Equal(Run(), Run());
    }
}
