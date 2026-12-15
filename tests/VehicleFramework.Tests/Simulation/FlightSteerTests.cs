using System.Numerics;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// Direct 3D steering (<see cref="FlightSteerOrder"/>) on an air vehicle.
/// </summary>
public class FlightSteerTests
{
    static (SimWorld Sim, VehicleId Id, Vehicle Heli) Hovering()
    {
        var sim = new SimWorld();
        var id = sim.Spawn(TestVehicles.Heli);
        Assert.True(sim.Seat(id, sim.AddCharacter(-20, 0)));
        sim.Send(tick => new FlightModeOrder(id, FlightMode.Hover) { Tick = tick });
        sim.RunSeconds(1);
        sim.Vehicles.DriveTo(id, new Vector3(0, SimWorld.Ground, 5));
        var heli = sim.Get(id);
        for (int i = 0; i < 20 && heli.Flight?.Phase != FlightPhase.Hover; i++) sim.RunSeconds(1);
        Assert.Equal(FlightPhase.Hover, heli.Flight?.Phase);
        return (sim, id, heli);
    }

    static void SteerFor(SimWorld sim, VehicleId id, Vector3 steer, float seconds, float? yaw = null)
    {
        int steps = (int)MathF.Ceiling(seconds / 0.1f);
        for (int i = 0; i < steps; i++)
        {
            sim.Send(tick => new FlightSteerOrder(id, steer) { Tick = tick, Yaw = yaw });
            sim.RunSeconds(0.1f);
        }
    }

    [Fact]
    public void DirectSteerMovesHorizontallyAndRespectsTopSpeed()
    {
        var (sim, id, heli) = Hovering();
        using var _ = sim;
        float startX = heli.Position.X;

        SteerFor(sim, id, new Vector3(2, 0, 0), 4);

        Assert.True(heli.Position.X > startX + 80, $"only moved to X={heli.Position.X:0.0} from {startX:0.0}");
        Assert.True(heli.GroundSpeed <= heli.Definition.TopSpeed * 1.15f, $"exceeded top speed: {heli.GroundSpeed:0.0} vs {heli.Definition.TopSpeed:0.0}");
    }

    [Fact]
    public void DirectSteerOptionalYawTurnsNoseWithoutMoving()
    {
        var (sim, id, heli) = Hovering();
        using var _ = sim;
        float targetYaw = MathF.PI / 2;

        SteerFor(sim, id, Vector3.Zero, 3, yaw: targetYaw);

        float diff = MathF.Abs(MathF.Atan2(MathF.Sin(heli.Yaw - targetYaw), MathF.Cos(heli.Yaw - targetYaw)));
        Assert.True(diff < 0.25f, $"yaw did not turn toward target: {heli.Yaw:0.00} vs {targetYaw:0.00}");
    }

    [Fact]
    public void DirectSteerClimbsAndRespectsGroundClearanceOnDescent()
    {
        var (sim, id, heli) = Hovering();
        using var _ = sim;
        float hoverY = heli.Position.Y;

        SteerFor(sim, id, new Vector3(0, 1, 0), 2.5f);
        float highY = heli.Position.Y;
        Assert.True(highY > hoverY + 40, $"did not climb: {highY:0.0} vs {hoverY:0.0}");

        SteerFor(sim, id, new Vector3(0, -1, 0), 6);
        float clearance = heli.Definition.Flight!.Clearance;
        Assert.True(heli.Position.Y < highY - 40, $"did not descend: {heli.Position.Y:0.0} vs {highY:0.0}");
        Assert.True(heli.Flight!.Above >= clearance - 15, $"dropped below clearance: above={heli.Flight.Above:0.0}, clearance={clearance:0.0}");
    }

    [Fact]
    public void ZeroSteerOrTimeoutReleasesBackToHover()
    {
        var (sim, id, heli) = Hovering();
        using var _ = sim;

        SteerFor(sim, id, new Vector3(0, 0, 1), 2);
        Assert.True(heli.GroundSpeed > 20, $"expected speed while steering, got {heli.GroundSpeed:0.0}");

        sim.Send(tick => new FlightSteerOrder(id, Vector3.Zero) { Tick = tick });
        sim.RunSeconds(4);

        Assert.Equal(FlightPhase.Hover, heli.Flight?.Phase);
        Assert.True(heli.GroundSpeed < 15, $"did not settle back to hover: speed={heli.GroundSpeed:0.0}");
    }

    [Fact]
    public void ParkedHelicopterWithPilotTakesOffOnDirectSteer()
    {
        using var sim = new SimWorld();
        var id = sim.Spawn(TestVehicles.Heli);
        Assert.True(sim.Seat(id, sim.AddCharacter(-20, 0)));
        sim.RunSeconds(1);
        var heli = sim.Get(id);
        float startY = heli.Position.Y;
        Assert.Equal(FlightPhase.Parked, heli.Flight?.Phase);

        SteerFor(sim, id, new Vector3(0, 1, 0), 6);

        Assert.True(heli.Position.Y > startY + 40, $"did not take off: Y={heli.Position.Y:0.0} vs {startY:0.0}");
        Assert.True(heli.Flight!.Airborne);
    }

    [Fact]
    public void UncrewedHelicopterIgnoresDirectSteer()
    {
        using var sim = new SimWorld();
        var id = sim.Spawn(TestVehicles.Heli);
        sim.RunSeconds(1);
        var heli = sim.Get(id);
        float startY = heli.Position.Y;

        SteerFor(sim, id, new Vector3(0, 1, 0), 3);

        Assert.Equal(FlightPhase.Parked, heli.Flight?.Phase);
        Assert.Equal(startY, heli.Position.Y, 0.5f);
    }
}
