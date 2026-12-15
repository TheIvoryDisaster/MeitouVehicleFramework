using System.Numerics;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Definitions;

/// <summary>
/// A vehicle's ammo store as its definition has it (<see cref="VehicleDefinition.AmmoGrid"/>): there exactly while something with weapon stations
/// (or room of its own) is fitted, one grid however many bring room, and its rule of which items are ammunition (<see cref="VehicleAmmo.Kinds"/>).
/// </summary>
public class AmmoStoreTests
{
    static readonly WeaponDefinition Gun = GunWeapon.Of(new GunDefinition { Ammo = ["test-can", "test-crate"] });

    static ComponentDefinition Mount(string id, AmmoStoreDefinition? store) => TestVehicles.Component(id, "mount") with
    {
        Seats = [TestVehicles.Passenger(id)],
        Slots = [TestVehicles.Slot("gun", "gun")],
        Weapons = [WeaponStationDefinition.Mount("gun", "gun", Vector3.Zero, 0, WeaponOperator.Seat(0))],
        AmmoStore = store,
    };

    static readonly ComponentDefinition Pedestal = Mount("pedestal", new AmmoStoreDefinition(4, 4));
    static readonly ComponentDefinition Arm = Mount("arm", new AmmoStoreDefinition(8, 8));
    static readonly ComponentDefinition Plain = Mount("plain", null);
    static readonly ComponentDefinition Bench = TestVehicles.Component("bench", "mount") with { Seats = [TestVehicles.Passenger("bench")] };
    static readonly ComponentDefinition Rack = TestVehicles.Component("rack", "mount") with { AmmoStore = new AmmoStoreDefinition(6, 2) };

    /// <summary>
    /// The test car with three mount slots and no weapons of its own.
    /// </summary>
    static VehicleDefinition Car() => TestVehicles.Car() with
    {
        Slots = [TestVehicles.Slot("a", "mount"), TestVehicles.Slot("b", "mount"), TestVehicles.Slot("c", "mount")],
    };

    static VehicleDefinition With(params (string Slot, ComponentDefinition Part)[] parts) =>
        Car().WithInstalled(parts.ToDictionary(p => p.Slot, p => p.Part));

    [Fact]
    public void TheDefinitionsHaveNoProblem()
    {
        Assert.Null(Car().Problem());
        foreach (var part in new[] { Pedestal, Arm, Plain, Bench, Rack }) Assert.Null(part.Problem());
    }

    [Fact]
    public void AVehicleHasAStoreExactlyWhileSomethingWithWeaponStationsIsFitted()
    {
        Assert.Null(Car().AmmoGrid);
        Assert.Null(With().AmmoGrid);
        Assert.Null(With(("a", Bench)).AmmoGrid);

        Assert.Equal(new AmmoStoreDefinition(4, 4), With(("a", Pedestal)).AmmoGrid);
        Assert.Equal(AmmoStoreDefinition.Default, With(("b", Plain)).AmmoGrid);
        Assert.Null(With(("a", Pedestal)).With("a", null).AmmoGrid);
    }

    [Fact]
    public void AChassisWithStationsOfItsOwnHasItsOwnStore()
    {
        var armed = Car() with { Weapons = [new WeaponStationDefinition("fixed", Vector3.Zero, 0) { Places = [new WeaponPlace(Vector3.Zero) { Weapon = Gun }] }] };
        Assert.Equal(AmmoStoreDefinition.Default, armed.AmmoGrid);
        Assert.Equal(AmmoStoreDefinition.Default, armed.Stocked.AmmoGrid);

        var sized = armed with { AmmoStore = new AmmoStoreDefinition(6, 3) };
        Assert.Equal(new AmmoStoreDefinition(6, 3), sized.Stocked.AmmoGrid);
        Assert.Equal(new AmmoStoreDefinition(8, 11), sized.WithInstalled(new Dictionary<string, ComponentDefinition> { ["a"] = Arm }).AmmoGrid);
    }

    [Fact]
    public void SeveralStoresAreOneGridAsWideAsTheWidestWithTheirHeightsAdded()
    {
        var parts = new[] { Pedestal, Arm, Plain, Rack };
        foreach (var a in parts)
            foreach (var b in parts)
            {
                var grid = With(("a", a), ("b", b)).AmmoGrid!;
                var (ra, rb) = (a.AmmoRoom!, b.AmmoRoom!);
                Assert.Equal(Math.Max(ra.Width, rb.Width), grid.Width);
                Assert.Equal(ra.Height + rb.Height, grid.Height);
                // Each one's room fits in it, and it holds at least what they hold together.
                Assert.True(grid.Width * grid.Height >= ra.Width * ra.Height + rb.Width * rb.Height);
            }

        Assert.Equal(new AmmoStoreDefinition(8, 14), With(("a", Pedestal), ("b", Arm), ("c", Rack)).AmmoGrid);
    }

    [Fact]
    public void AComponentWithoutStationsBringsRoomOnlyWhenItSaysSo()
    {
        Assert.Null(Bench.AmmoRoom);
        Assert.Equal(new AmmoStoreDefinition(6, 2), Rack.AmmoRoom);
        Assert.Equal(new AmmoStoreDefinition(6, 2), With(("c", Rack)).AmmoGrid);
    }

    [Theory]
    [InlineData(0, 4)]
    [InlineData(4, 0)]
    [InlineData(AmmoStoreDefinition.MostSide + 1, 4)]
    public void AStoreOfNoRoomOrPastAScreenIsAProblem(int width, int height)
    {
        Assert.NotNull((Pedestal with { AmmoStore = new AmmoStoreDefinition(width, height) }).Problem());
        Assert.NotNull((Car() with { AmmoStore = new AmmoStoreDefinition(width, height) }).Problem());
    }

    [Fact]
    public void AGunsAmmunitionIsItsWeaponsAndABlankOneIsAProblem()
    {
        Assert.Equal(["test-can", "test-crate"], Gun.Ammo);
        Assert.Empty(GunWeapon.Of(new GunDefinition()).Ammo);
        var blank = TestVehicles.Component("blank", "gun") with { Weapon = Gun with { Ammo = [""] } };
        Assert.NotNull(blank.Problem());
    }

    [Fact]
    public void AShotIsTakenAsTheGameTakesABolt()
    {
        var store = new Meitou.Simulation.Items.Inventory(4, 4);
        var bolts = new Meitou.Simulation.Items.ItemInstance
        {
            Record = "test-bolts", Name = "Bolts", Type = Meitou.Data.Fcs.FcsRecordType.Item, Width = 1, Height = 1, StackLimit = 10, Quantity = 3,
        };
        Assert.True(store.Add(bolts));
        string[] kinds = ["test-bolts"];

        Assert.Equal(3, VehicleAmmo.Count(store, kinds));
        for (int shot = 3; shot > 0; shot--)
        {
            Assert.True(VehicleAmmo.Take(store, kinds));
            Assert.Equal(shot - 1, VehicleAmmo.Count(store, kinds));
        }

        Assert.Empty(store.Items);
        Assert.False(VehicleAmmo.Take(store, kinds));
        Assert.False(VehicleAmmo.Take(null, kinds));
        Assert.Equal(0, VehicleAmmo.Count(null, kinds));
    }

    [Fact]
    public void AmmunitionIsWhatAWeaponUsesAndWhatTheGamesCrossbowsLoad()
    {
        var gunPart = TestVehicles.Component("gun-part", "gun") with { Weapon = GunWeapon.Of(new GunDefinition { Ammo = ["test-belt"] }) };
        var builtIn = Car() with
        {
            Weapons = [new WeaponStationDefinition("fixed", Vector3.Zero, 0) { Places = [new WeaponPlace(Vector3.Zero) { Weapon = Gun }] }],
        };
        // A crossbow of one kind, one that loads a list (a data mod's), and one of infinite ammunition.
        var crossbows = new[]
        {
            new Meitou.Data.Gameplay.Combat.CrossbowData { StringId = "test-bow", AmmoId = "test-bolts" },
            new Meitou.Data.Gameplay.Combat.CrossbowData
            {
                StringId = "test-bow-2", AmmoId = "test-bolts",
                Ammo = [new Meitou.Data.Gameplay.Combat.AmmoData { StringId = "test-bolts" }, new Meitou.Data.Gameplay.Combat.AmmoData { StringId = "test-quarrels" }],
            },
            new Meitou.Data.Gameplay.Combat.CrossbowData { StringId = "test-bow-magic" },
        };

        var kinds = VehicleAmmo.Kinds([builtIn], [gunPart, Bench, Rack], crossbows);

        Assert.Equal(["test-belt", "test-bolts", "test-can", "test-crate", "test-quarrels"], kinds.Order(StringComparer.Ordinal));
    }
}
