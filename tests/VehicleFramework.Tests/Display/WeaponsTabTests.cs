using VehicleFramework.Display;
using VehicleFramework.Tests.Simulation;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Display;

/// <summary>
/// The vehicle window's Weapons tab: what a weapon's row says, and what its switches and all weapons' switches send.
/// </summary>
public class WeaponsTabTests
{
    const long Tick = 7;

    static WeaponsTab.Row Row(VehicleDefinition d, WeaponView weapon) => WeaponsTab.Rows(WindowScene.Snapshot(d, weapon))[0];

    [Theory]
    [InlineData(WeaponStatus.Ready, "Ready", VehicleWindowLayout.LightInk)]
    [InlineData(WeaponStatus.Reloading, "Reloading", VehicleWindowLayout.DimInk)]
    [InlineData(WeaponStatus.Disarmed, "Disarmed", VehicleWindowLayout.DimInk)]
    [InlineData(WeaponStatus.NoOperator, "No gunner", VehicleWindowLayout.BadInk)]
    [InlineData(WeaponStatus.OperatorDown, "Gunner down", VehicleWindowLayout.BadInk)]
    [InlineData(WeaponStatus.NoPower, "No power", VehicleWindowLayout.BadInk)]
    [InlineData(WeaponStatus.NoAmmo, "No ammo", VehicleWindowLayout.BadInk)]
    public void AWeaponSaysWhetherItCouldFireOrWhyNot(WeaponStatus status, string text, string ink)
    {
        var row = Row(WindowScene.Armed, WindowScene.Weapon(status));
        Assert.Equal((text, ink), (row.Status, row.Ink));
    }

    [Fact]
    public void AWeaponWorkedFromTheDriversSeatNamesWhoSteersSuchAVehicle()
    {
        (VehicleDefinition Vehicle, string None, string Down)[] wanted =
        [
            (TestVehicles.CarDefinition, "No driver", "Driver down"), (TestVehicles.BoatDefinition, "No helmsman", "Helmsman down"),
            (TestVehicles.HeliDefinition, "No pilot", "Pilot down"), (TestVehicles.WalkerDefinition, "No pilot", "Pilot down"),
        ];
        foreach (var (vehicle, none, down) in wanted)
        {
            var armed = WindowScene.BuiltIn(vehicle, "Launcher");
            Assert.Equal(none, Row(armed, WindowScene.Weapon(WeaponStatus.NoOperator)).Status);
            Assert.Equal(down, Row(armed, WindowScene.Weapon(WeaponStatus.OperatorDown)).Status);
        }
    }

    [Theory]
    [InlineData(-1, -1, "", false)]
    [InlineData(0, -1, "Ammo: 0", false)]
    [InlineData(240, -1, "Ammo: 240", false)]
    [InlineData(240, 30, "Ammo: 240 + 30 carried", true)]
    public void AWeaponsAmmunitionIsTheStoresAndItsGunnersShareApart(int stored, int carried, string text, bool shared)
    {
        var row = Row(WindowScene.Armed, WindowScene.Weapon(stored: stored, carried: carried));
        Assert.Equal((text, shared), (row.Ammo, row.Carries));
    }

    [Fact]
    public void AWeaponIsNamedByItsComponentOrItsStationAndSaysWhoWorksIt()
    {
        var gun = Row(WindowScene.Armed, WindowScene.Weapon());
        Assert.Equal(("Machine gun", "Gunner"), (gun.Name, gun.Worker));
        var launcher = Row(WindowScene.BuiltIn(TestVehicles.CarDefinition, "Launcher"), WindowScene.Weapon());
        Assert.Equal(("Launcher", "Driver"), (launcher.Name, launcher.Worker));
    }

    [Fact]
    public void WeaponsAlikeAreToldApartByTheirPlaceElseByNumber()
    {
        Assert.Equal(["Driver (Left side, Inner gun)", "Driver (Left side, Outer gun)", "Driver (Right side, Inner gun)", "Driver (Right side, Outer gun)"],
            WeaponsTab.Rows(WindowScene.Snapshot(WindowScene.TwoArmed)).Select(r => r.Worker));
        var launchers = WindowScene.BuiltIn(TestVehicles.CarDefinition, "Launcher", "Mortar", "Launcher");
        Assert.Equal(["Launcher 1", "Mortar", "Launcher 2"], WeaponsTab.Rows(WindowScene.Snapshot(launchers)).Select(r => r.Name));
    }

    /// <summary>
    /// The switches as the window draws them: each ticked as its weapon has it, all weapons' only when every one has it on, and Fire at will out
    /// of reach where nothing is armed.
    /// </summary>
    [Fact]
    public void TheSwitchesShowTheWeaponsAndAllOfThem()
    {
        var v = WindowScene.Snapshot(WindowScene.TwoArmed, WindowScene.Weapon(WeaponStatus.Disarmed, armed: false));
        var bindings = WindowScene.Draw(v, VehicleTab.Weapons).Bindings;
        bool On(WeaponSwitch which, int row) => bindings.Properties[WeaponsTab.Switch(which, row)]["Checked"] == "true";
        bool Usable(WeaponSwitch which, int row) => !bindings.Disabled.Contains(WeaponsTab.Switch(which, row));

        Assert.False(On(WeaponSwitch.Armed, 0));
        Assert.True(On(WeaponSwitch.AtWill, 0) && On(WeaponSwitch.Armed, 1));
        Assert.True(Usable(WeaponSwitch.Armed, 0) && Usable(WeaponSwitch.AtWill, 1));
        Assert.False(Usable(WeaponSwitch.AtWill, 0));

        Assert.False(On(WeaponSwitch.Armed, -1));
        Assert.True(On(WeaponSwitch.AtWill, -1) && Usable(WeaponSwitch.AtWill, -1));
    }

    [Fact]
    public void OneWeaponHasNoRowForAll()
    {
        var bindings = WindowScene.Draw(WindowScene.Snapshot(WindowScene.Armed), VehicleTab.Weapons).Bindings;
        Assert.Contains(WeaponsTab.All, bindings.Hidden);
        Assert.Contains(WeaponsTab.Switch(WeaponSwitch.Armed, -1), bindings.Hidden);
    }

    [Fact]
    public void WeaponsPastThePagesEndAreCounted()
    {
        var many = WindowScene.BuiltIn(TestVehicles.CarDefinition, [.. Enumerable.Range(0, WeaponsTab.Shown + 3).Select(i => "Gun " + i)]);
        var bindings = WindowScene.Draw(WindowScene.Snapshot(many), VehicleTab.Weapons).Bindings;
        Assert.Equal("4 more weapons", bindings.Text[WeaponsTab.More]);
        Assert.Contains(WeaponsTab.Name(WeaponsTab.Shown - 1), bindings.Hidden);
    }

    [Fact]
    public void ASwitchSendsItsWeaponTheOtherWay()
    {
        var v = WindowScene.Snapshot(WindowScene.TwoArmed, WindowScene.Weapon(), WindowScene.Weapon(atWill: false));
        string station = v.Definition.Stations[1].Id;
        string action = WindowScene.Draw(v, VehicleTab.Weapons).Bindings.Actions[WeaponsTab.Switch(WeaponSwitch.AtWill, 1)];

        Assert.Equal([new SetWeaponSwitch(v.Id, station, 1, WeaponSwitch.AtWill, true) { Tick = Tick }], WeaponsTab.Commands(v, action, Tick));
        Assert.Empty(WeaponsTab.Commands(WindowScene.Snapshot(WindowScene.Unarmed), action, Tick));
        Assert.Empty(WeaponsTab.Commands(v, "tap:Use:rack", Tick));
    }

    [Fact]
    public void AllWeaponsSwitchTurnsTheRestOnAndAllOffOnlyWhenEveryOneIsOn()
    {
        var mixed = WindowScene.Snapshot(WindowScene.TwoArmed, WindowScene.Weapon(armed: false), WindowScene.Weapon(), WindowScene.Weapon(armed: false));
        string action = WindowScene.Draw(mixed, VehicleTab.Weapons).Bindings.Actions[WeaponsTab.Switch(WeaponSwitch.Armed, -1)];

        var on = WeaponsTab.Commands(mixed, action, Tick);
        Assert.Equal(2, on.Count);
        Assert.All(on, c => Assert.True(c.On));

        var off = WeaponsTab.Commands(WindowScene.Snapshot(WindowScene.TwoArmed), action, Tick);
        Assert.Equal(4, off.Count);
        Assert.All(off, c => Assert.False(c.On));
    }
}
