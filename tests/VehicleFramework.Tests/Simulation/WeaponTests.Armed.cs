using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// Whether a vehicle is armed as a walker's combat AI reads it (<see cref="MechSight.Unarmed"/>): a station with an armed weapon that
/// works and is fed; each thing that takes that away, with its reason, and the store read before any tick worked the station (a save just loaded).
/// </summary>
public partial class WeaponTests
{
    [Fact]
    public void AWorkedFedStationArmsTheVehicleAndTheStoreSaysSoBeforeItIsWorked()
    {
        using var range = new Scene([PassengerGun]);
        range.Load(20);
        range.Sim.RunSeconds(1);
        Assert.Null(range.Unarmed);

        // As a save loads: the station's tick state is not saved.
        (range.Station("gun").Worked, range.Station("gun").Ready) = (false, false);
        Assert.Null(range.Unarmed);
    }

    [Fact]
    public void AnEmptyStoreADisarmedWeaponNoPowerOrNoOperatorLeavesItUnarmed()
    {
        using (var dry = new Scene([PassengerGun]))
        {
            dry.Arm(dry.Gunner, 20);
            dry.Stock(20);
            dry.Sim.RunSeconds(1);
            Assert.Equal("no ammunition", dry.Unarmed);
        }

        using (var held = new Scene([PassengerGun]))
        {
            held.Switch("gun", 0, WeaponSwitch.Armed, on: false);
            held.Load(20);
            held.Sim.RunSeconds(1);
            Assert.Equal("disarmed", held.Unarmed);
        }

        using (var unpowered = new Scene([Mount("gun", Pintled(Gun, draw: 1), WeaponOperator.Seat(Passenger))]))
        {
            unpowered.Load(20);
            unpowered.Sim.RunSeconds(1);
            Assert.Equal("no power", unpowered.Unarmed);
        }

        using var down = new Scene([PassengerGun]);
        down.Load(20);
        down.Sim.RunSeconds(1);
        down.Sim.InTick(_ => Cold(down.Sim, down.Gunner).Medical!.KnockOut(600));
        down.Sim.RunSeconds(1);
        Assert.Equal("no operator", down.Unarmed);
    }

    [Fact]
    public void AnArmsArcIsItsCarriagesTurnEitherSideOfTheWayItFaces()
    {
        using var range = new Scene([PassengerGun]);
        range.Load(20);
        range.Sim.RunSeconds(1);

        Span<FireArc> arcs = stackalloc FireArc[4];
        int n = MechSight.Arcs(range.Sim.World, range.V, arcs);

        Assert.Equal(1, n);
        Assert.Equal(-Pintle.Left, arcs[0].From, 3);
        Assert.Equal(Pintle.Right, arcs[0].To, 3);
        Assert.Equal(Gun.Range, arcs[0].Range, 3);
    }
}
