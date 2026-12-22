# Aircraft
Helicopters and airships: `Medium = VehicleMedium.Air` and a `Flight`. A pilot takes off by itself when it is ordered somewhere, flies straight there and lands, or hovers if the player chose that.

## Helicopters
```csharp
static VehicleDefinition Hopper()
{
    // Skids: short wheels without a mesh, the feet it lands on.
    static WheelDefinition Skid(float x, float z) => new(new Vector3(x, -7, z), 1) { Travel = 2, Frequency = 2.5f, Damping = 0.6f };

    return new VehicleDefinition("mycars-hopper")
    {
        Name = "Hopper",
        Medium = VehicleMedium.Air,
        Size = new Vector3(16, 14, 40),
        Mass = 420,
        DesignLoad = 160,                                           // the pilot and a passenger it must lift
        Power = VehiclePower.Engine(110000),
        Resistance = 0.11f,
        Drag = 0.11f,
        Health = 300,
        Wheels = [Skid(10, 12), Skid(-10, 12), Skid(10, -12), Skid(-10, -12)],
        Parts = [new VehiclePart("mycars_hopper_body.mesh")],
        Boxes = [new BodyBox(new Vector3(0, 15, 0), new Vector3(67, 1.2f, 67)) { Carries = false }],     // the blades, a square inside their circle
        Flight = new FlightDefinition
        {
            RotorRadius = 48,
            Hub = new Vector3(0, 15, 0),
            Rotors =
            [
                new RotorDefinition("mycars_hopper_rotor.mesh", new Vector3(0, 15, 0), Vector3.UnitY) { Rpm = 300, Blades = 2 },
                new RotorDefinition("mycars_hopper_tailrotor.mesh", new Vector3(2, 6, -44), Vector3.UnitX) { Rpm = 1400, Blades = 2 },
            ],
            Sound = new RotorSoundDefinition { Blades = 2, Rpm = 300 },
        },
        Seats =
        [
            new SeatDefinition(new Vector3(-3.5f, -5, 8)) { Name = "Pilot", Driver = true },
            new SeatDefinition(new Vector3(3.5f, -5, 8)) { Name = "Passenger", Side = 1 },
        ],
        EngineSound = new EngineSoundDefinition(900, 2700) { Kind = EngineKind.Flat4 },
    };
}
```

| Field of `FlightDefinition` | What it does |
|---|---|
| `RotorRadius`, `Efficiency` | What the rotor lifts for its power, and the room it needs. |
| `Rotors` | The rotors as drawn. |
| `Hub` | Where the lift takes hold of the body. |
| `CruiseHeight` | The height it flies at to start with; the player can change it. |
| `MaxTilt`, `TurnRate` | How far it leans and how fast it turns. |
| `MaxClimb`, `DescentRate`, `SinkRate`, `TouchRate` | Its speeds up and down, under way and at the ground. |
| `SpotSlope`, `Wade` | How uneven a landing spot may be, and how deep in water. |
| `Gusts`, `Wander`, `Steadiness` | How unsteady it is in the air. |

- **It must lift its `DesignLoad`.** A machine whose power doesn't lift `Mass`, `DesignLoad`, full tanks and all its parts has no top speed and refuses to fly. `FlightDefinition.TakesOff(watts, mass)` tells you.
- **A bigger rotor lifts more** for the same power, so reach for that before a bigger engine.
- **It breaks down in the air at half its health**, and its pilot then makes an emergency landing. Give it `Health` for that and look at `Crashes`: a hard landing is a crash.

## Airships
An airship has a `Gas` in its `Flight`: its bag carries it whatever the engine does, and the engine only pushes and turns it. It is slow, steady and may carry a [deck](decks-and-ramps.md).

```csharp
static readonly FlightDefinition Blimp = new()
{
    Gas = new GasLift(6500) { Spare = 1500, Radius = 250, PropellerRadius = 14 },   // kg it lifts, how much over its own mass, half the bag's length
    Hub = new Vector3(0, 43, 0),
    MaxClimb = 10,
    TurnRate = 0.25f,
    Gusts = 4,
    Steadiness = 0.85f,
    Rotors =
    [
        new RotorDefinition("mycars_blimp_propeller.mesh", new Vector3(0, 26, -180), Vector3.UnitZ) { Rpm = 420, Drive = RotorDrive.Thrust },
        new RotorDefinition("mycars_blimp_thruster.mesh", new Vector3(0, 20, 180), Vector3.UnitX) { Rpm = 640, Drive = RotorDrive.Turn },
    ],
};
```

- **Its speed** comes from the engine's power against `Drag`, and a bag has a lot of it: MadBeep's 50 m airship has 5.9 and makes 30 km/h.
- **It needs a wide, level place to land**, its bag's length across. Lower `SpotSlope` for a long body.

## Pitfalls for both
- **An aircraft needs at least three wheels**, or skids made of them, and no `Drivetrain`.
- **Give the bag and the blades a box** with `Carries = false`: solid for the vehicle, but nothing characters stand on.
- **Riders leaving in the air fall.** Give seats an `Exit` clear of the rotor and the skids.
