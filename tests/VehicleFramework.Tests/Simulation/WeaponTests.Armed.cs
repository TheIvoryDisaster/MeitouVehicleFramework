using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// Whether a vehicle is armed as a walker's combat AI reads it (<see cref="MechSight.Unarmed"/>): a station that works, holds no fire and is
/// fed; each thing that takes that away, with its reason, and the store read before any tick worked the station (a save just loaded).
/// </summary>
public partial class WeaponTests
{
    [Fact]
    public void AWorkedFedStationArmsTheVehicleAndTheStoreSaysSoBeforeItIsWorked()
    {
        using var range = new Scene([PassengerGun]);
        range.Load(20);
        range.Sim.RunSeconds(1);
        Assert.Null(MechSight.Unarmed(range.V));

        // As a save loads: the station's tick state is not saved.
        (range.Station("gun").Worked, range.Station("gun").Ready) = (false, false);
        Assert.Null(MechSight.Unarmed(range.V));
    }

    [Fact]
    public void AnEmptyStoreHoldingFireNoPowerOrNoOperatorLeavesItUnarmed()
    {
        using (var dry = new Scene([PassengerGun]))
        {
            dry.Arm(dry.Gunner, 20);
            dry.Stock(20);
            dry.Sim.RunSeconds(1);
            Assert.Equal("no ammunition", MechSight.Unarmed(dry.V));
        }

        using (var held = new Scene([PassengerGun]))
        {
            held.Sim.Send(tick => new SetFireMode(held.Car, "gun", FireMode.Hold) { Tick = tick });
            held.Load(20);
            held.Sim.RunSeconds(1);
            Assert.Equal("holding fire", MechSight.Unarmed(held.V));
        }

        using (var unpowered = new Scene([Mount("gun", Pintled(Gun, draw: 1), WeaponOperator.Seat(Passenger))]))
        {
            unpowered.Load(20);
            unpowered.Sim.RunSeconds(1);
            Assert.Equal("no power", MechSight.Unarmed(unpowered.V));
        }

        using var down = new Scene([PassengerGun]);
        down.Load(20);
        down.Sim.RunSeconds(1);
        down.Sim.InTick(_ => Cold(down.Sim, down.Gunner).Medical!.KnockOut(600));
        down.Sim.RunSeconds(1);
        Assert.Equal("no operator", MechSight.Unarmed(down.V));
    }

    [Fact]
    public void AnArmsArcIsItsCarriagesTurnEitherSideOfTheWayItFaces()
    {
        using var range = new Scene([PassengerGun]);
        range.Load(20);
        range.Sim.RunSeconds(1);

        Span<FireArc> arcs = stackalloc FireArc[4];
        int n = MechSight.Arcs(range.V, arcs);

        Assert.Equal(1, n);
        Assert.Equal(-Pintle.Left, arcs[0].From, 3);
        Assert.Equal(Pintle.Right, arcs[0].To, 3);
        Assert.Equal(Gun.Range, arcs[0].Range, 3);
    }
}
