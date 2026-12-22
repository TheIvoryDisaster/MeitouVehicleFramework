# Walkers
Machines on legs, experimental. A walker is a ground vehicle with a `Walker` instead of wheels: the framework steps its legs, balances it and lets it fall when it is hit too hard.

```csharp
static VehicleDefinition Strider()
{
    const float hipX = 11, hipY = -16;
    var leg = new LegDefinition(new Vector3(hipX, hipY, 0))
    {
        Thigh = 24, Shin = 26, Ankle = 4, Sole = new Vector2(11, 20), SoleAhead = 3,
        ThighMesh = "mycars_strider_thigh.mesh", ShinMesh = "mycars_strider_shin.mesh", FootMesh = "mycars_strider_foot.mesh",
    };
    return new VehicleDefinition("mycars-strider")
    {
        Name = "Strider",
        Size = new Vector3(36, 24, 30),                             // the body alone, without its legs
        MassSize = new Vector3(36, 50, 30),
        Mass = 10000,
        DesignLoad = 100,
        CentreOfMass = new Vector3(0, -6, 0),
        Power = VehiclePower.Engine(400000),
        Drag = 0.6f,
        Resistance = 4.7f,
        Health = 6000,
        Impacts = new CharacterImpacts { Blunt = 160 },
        Parts = [new VehiclePart("mycars_strider_body.mesh")],
        Walker = new WalkerDefinition
        {
            Legs = [leg, leg with { Hip = new Vector3(-hipX, hipY, 0), Group = 1 }],
            StepHeight = 8,
        },
        Seats = [new SeatDefinition(new Vector3(0, -4, 7)) { Name = "Pilot", Driver = true }],
        EngineSound = new EngineSoundDefinition(600, 2500) { Kind = EngineKind.DieselV12 },
    };
}
```

## Legs
| Field of `LegDefinition` | What it does |
|---|---|
| `Hip` | Where the leg is hinged to the body. |
| `Thigh`, `Shin`, `Ankle` | The lengths of its parts, down to the ground. |
| `Sole`, `SoleAhead` | The foot's width and length, and how far ahead of the ankle its middle is. |
| `Group` | Which legs step together. |
| `Knee` | Bends `Forward`, `Backward` or `Outward`. |
| `Splay`, `Toes` | Puts the foot out from under the hip and turns it: a spider's stance. |
| `ThighMesh`, `ShinMesh`, `FootMesh` | The parts, drawn by the framework between hip and ground. |

Groups are numbered from 0 without gaps, and there must be at least two:
- **Two legs:** one group each.
- **Four legs that trot:** two groups, each a front leg and the hind leg diagonal to it.
- **Four legs that crawl:** four groups, one foot at a time. Slower and steadier.

## The walk
| Field of `WalkerDefinition` | What it does |
|---|---|
| `Stand` | How straight the legs are when it stands, as a share of their length. |
| `StepHeight` | How high a foot is lifted: what it can step over. |
| `TurnRate`, `Acceleration` | How fast it turns and gathers speed. |
| `AnkleTilt` | The steepest slope its feet stand on. |
| `RunFrom` | The speed it starts to run at. An infinite one never runs. |
| `KnockSpeed`, `Recovery` | How hard a blow must be to upset it, and how soon it steadies again. |
| `FallTilt`, `RiseSeconds` | When it is down, and how long it takes to get up by itself (0: never). |
| `Collapses` | For a low, wide machine: its legs give way under it instead of it falling over. |
| `Lean` | How much the body leans and nods with its steps. |

Leave the step times and running speeds unset at first. They follow from the length of the legs, and figures set by hand easily look twice too quick for a big machine.

## Pitfalls
- **The physics box is the body only.** The origin stands high over the ground: with the example's legs about 6 m.
- **No wheels**, `Drivetrain`, `Skid` or `Balance` beside a `Walker`.
- **Leave room between the feet.** Legs behind one another in different groups shorten each other's steps, so a cramped machine walks and turns slowly.
- **`MassSize` counts the legs.** Without it the machine is as easy to turn over as its body alone.
- **Legs as a [component](components.md):** give their slot `Draws = false` and add the `Walker` in its `Fit`. With the slot empty the machine is no walker and lies on its body.
- **Two legs fall more easily.** Each bad step costs them balance; with four legs or more, one leg's bad footing doesn't count.
