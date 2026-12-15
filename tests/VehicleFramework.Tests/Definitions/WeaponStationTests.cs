using System.Numerics;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Definitions;

/// <summary>
/// What weapon stations a vehicle has with its components (<see cref="VehicleDefinition.WithInstalled"/>): a mount holds the weapon installed
/// in its slot or none, a component brings its own stations and slots, and one of the game's turrets stands only on a plain mount.
/// </summary>
public class WeaponStationTests
{
    static readonly WeaponDefinition Gun = GunWeapon.Of(new GunDefinition());
    static readonly WeaponDefinition Harpoon = TurretWeapon.Of("harpoon");
    static readonly ComponentDefinition GunPart = TestVehicles.Component("gun-part", "gun") with { Weapon = Gun };
    static readonly ComponentDefinition HarpoonPart = TestVehicles.Component("harpoon-part", "gun") with { Weapon = Harpoon };
    static readonly Vector3 RackMount = new(0, 5, -10);

    /// <summary>
    /// A cab of one seat, put before the rack so that the rack's seats are counted after it.
    /// </summary>
    static readonly ComponentDefinition Cab = TestVehicles.Component("cab", "cab") with { Seats = [TestVehicles.Passenger("cab")] };

    /// <summary>
    /// A rack with two gunners' seats and two slots for guns, each seat working the mount of one, and an arm on a carriage of its own
    /// with two places worked by the driver.
    /// </summary>
    static readonly ComponentDefinition Rack = TestVehicles.Component("rack", "rack") with
    {
        Seats = [TestVehicles.Passenger("left"), TestVehicles.Passenger("right")],
        Slots = [TestVehicles.Slot("g1", "gun"), TestVehicles.Slot("g2", "gun"), TestVehicles.Slot("a1", "gun"), TestVehicles.Slot("a2", "gun")],
        Weapons =
        [
            WeaponStationDefinition.Mount("left", "g1", new Vector3(-3, 0, 0), 0, WeaponOperator.Seat(0)),
            WeaponStationDefinition.Mount("right", "g2", new Vector3(3, 0, 0), 0, WeaponOperator.Seat(1)),
            new WeaponStationDefinition("arm", new Vector3(0, 2, 0), 0)
            {
                Carriage = new CarriageDefinition(),
                Places = [new WeaponPlace(new Vector3(-1, 0, 0)) { Slot = "a1" }, new WeaponPlace(new Vector3(1, 0, 0)) { Slot = "a2" }],
            },
        ],
    };

    /// <summary>
    /// The test car with a gun slot of its own worked by its driver, a cab slot and a rack slot.
    /// </summary>
    static VehicleDefinition Armed() => TestVehicles.Car() with
    {
        Slots = [TestVehicles.Slot("gun", "gun"), TestVehicles.Slot("cab", "cab"), TestVehicles.Slot("rack", "rack") with { Mount = RackMount }],
        Weapons = [WeaponStationDefinition.Mount("main", "gun", new Vector3(0, 4, 0), 0, WeaponOperator.Driver)],
    };

    static VehicleDefinition With(params (string Slot, ComponentDefinition Part)[] parts) =>
        Armed().WithInstalled(parts.ToDictionary(p => p.Slot, p => p.Part));

    [Fact]
    public void ArmedDefinitionsHaveNoProblem()
    {
        Assert.Null(Armed().Problem());
        Assert.Null(Rack.Problem());
    }

    [Fact]
    public void AMountWithAnEmptySlotIsAStationWithNoWeapon()
    {
        var d = With();

        var main = Assert.Single(d.Stations);
        Assert.Equal("main", main.Id);
        Assert.Empty(main.Weapons);
        Assert.Equal(0, main.Draw);
    }

    [Fact]
    public void AWeaponComponentInTheMountsSlotStandsOnIt()
    {
        var main = Assert.Single(With(("gun", GunPart)).Stations);

        var weapon = Assert.Single(main.Weapons);
        Assert.Same(Gun, weapon.Weapon);
        Assert.Equal("gun", weapon.Slot);
        Assert.Equal(-1, main.Seat);
    }

    [Fact]
    public void AComponentsStationsTakeTheirPlacesFromItsOwnSlotsAndSeats()
    {
        var d = With(("cab", Cab), ("rack", Rack), ("rack/g2", GunPart), ("rack/a1", GunPart));
        var byId = d.Stations.ToDictionary(s => s.Id);

        Assert.Equal(["main", "rack/left", "rack/right", "rack/arm"], d.Stations.Select(s => s.Id));
        Assert.Empty(byId["rack/left"].Weapons);
        Assert.Equal("rack/g2", Assert.Single(byId["rack/right"].Weapons).Slot);

        // The rack's seats come after the car's two and the cab's one.
        Assert.Equal(3, byId["rack/left"].Seat);
        Assert.Equal(4, byId["rack/right"].Seat);
        Assert.Equal("right", d.Seats[byId["rack/right"].Seat].Name);

        // Placed at the rack's mount, its weapon on the arm's first place only.
        Assert.Equal(RackMount + new Vector3(3, 0, 0), byId["rack/right"].Definition.Position);
        var arm = byId["rack/arm"];
        Assert.Equal(-1, arm.Seat);
        Assert.Equal((0, "rack/a1"), (Assert.Single(arm.Weapons).Index, arm.Weapons[0].Slot));
    }

    [Fact]
    public void AGameTurretOnAStationsOwnCarriageIsLeftOut()
    {
        var d = With(("rack", Rack), ("rack/a1", HarpoonPart), ("rack/a2", GunPart), ("rack/g1", HarpoonPart));
        var byId = d.Stations.ToDictionary(s => s.Id);

        Assert.Equal("rack/a2", Assert.Single(byId["rack/arm"].Weapons).Slot);
        Assert.Null(byId["rack/arm"].Building);
        Assert.Equal("harpoon", byId["rack/left"].Building);
    }

    [Fact]
    public void AWeaponBuiltIntoAPlaceStandsThereWithNoSlot()
    {
        var d = TestVehicles.Car() with
        {
            Weapons = [new WeaponStationDefinition("fixed", Vector3.Zero, 0) { Places = [new WeaponPlace(Vector3.Zero) { Weapon = Gun }] }],
        };
        Assert.Null(d.Problem());

        var weapon = Assert.Single(Assert.Single(d.Stocked.Stations).Weapons);
        Assert.Same(Gun, weapon.Weapon);
        Assert.Equal("", weapon.Slot);
    }
}
