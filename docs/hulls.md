# Hulls
Boats and ships: `Medium = VehicleMedium.Water` and a `Hull`, with no wheels. A hull is a shape in the water. It floats, rolls, turns and stops by its real size and weight, and rides the waves the game draws.

```csharp
static VehicleDefinition WorkBoat() => new("mycars-workboat")
{
    Name = "Work boat",
    Medium = VehicleMedium.Water,
    Size = new Vector3(30, 14, 90),                                 // 3 m wide, 9 m long
    Mass = 7000,
    DesignLoad = 800,
    CentreOfMass = new Vector3(0, -3, 0),
    Power = VehiclePower.Engine(90000),
    Hull = new WaterHull
    {
        Draft = 6,                                                  // the box's bottom floats 0.6 m deep
        SideDrag = 30,
        Class = HullClass.Medium,
        ScrewDiameter = 6,
        Form = new HullForm { Deadrise = 0.2f, Entrance = 0.35f, BowRise = 0.4f, Transom = 0.9f },
        Anchors = new AnchorGear
        {
            Places = [new AnchorPlace(new Vector3(0, 8, 46))],
            Mesh = "mycars_anchor.mesh", Size = 8, Link = "mycars_chain_link.mesh", LinkPitch = 1,
        },
    },
    Parts =
    [
        new VehiclePart("mycars_workboat_body.mesh"),
        new VehiclePart("mycars_workboat_screw.mesh") { Offset = new Vector3(0, -6, -44), Motion = new PartMotion(PartInput.Screw) { Axis = Vector3.UnitZ, Rpm = 600, Blades = 3 } },
    ],
    Boxes = [new BodyBox(new Vector3(0, 16, -10), new Vector3(20, 18, 24))],
    Seats = [new SeatDefinition(new Vector3(0, 8, -8)) { Name = "Helm", Driver = true, Exit = new Vector3(0, 8, 14) }],
    EngineSound = new EngineSoundDefinition(600, 2400) { Kind = EngineKind.DieselV6 },
};
```

## Getting the numbers right
The speed, the turning circle and the way a hull rides the waves come out of the figures you give, so give real ones and don't tune one figure to fix another.

1. Take the volume of the body box under the waterline: width by length by `Draft`, in metres.
2. Multiply it by 0.4 for a fine hull up to 0.8 for a barge. That many tonnes is what `Mass` and `DesignLoad` should add up to.
3. Give the power such a boat really has. The top speed is worked out, and the vehicle window shows it.

A heavy hull has a wall near its hull speed: more power hardly helps there. Only a light boat with a big engine gets past it and planes.

## Main fields
| Field of `WaterHull` | What it does |
|---|---|
| `Draft` | How deep the bottom of the body box floats with the `DesignLoad`. It must be less than the box's height. |
| `Form` | The hull's shape: `Deadrise` (how much of a V), `Entrance` (how pointed), `BowRise`, `Transom` (how wide the stern). |
| `SideDrag` | How hard the water holds it sideways: about 40 for flat sides, 25 to 30 for a boat. |
| `TurnRate` | How fast the helmsman tries to turn. Physics decides what the hull manages. |
| `Screw`, `ScrewDiameter`, `ScrewPitch` | Where the screw is, how big, and the speed it is made for. |
| `MoreScrews` | Further screws. One each side of the middle lets the hull turn on the spot. |
| `Thrusters` | Side thrusters: the hull can slide sideways and hold its side against a shore. |
| `Class` | Its place in a sea convoy: `Small`, `Medium`, `Large` or `Carrier`. |
| `Beaches` | It may run its bow onto a shore, as a landing craft does. |
| `Anchors` | Its anchors; none by default. |
| `RampRoughness`, `SeaKeeping` | How calm the water must be to lower a ramp, and how carefully it is driven in a rough sea. |

## Anchors
A hull drifts when nobody drives it. With `Anchors` the player can drop them from the menu, and the hull lies held on its chain.
- `Places` has one entry for each anchor: its `Hawse` is where the chain leaves the hull. Give `Stowed` when the anchor hangs elsewhere while it is up.
- The anchor's mesh has its origin at the shackle and its shank along -y. A link's mesh has its origin in the middle and its length along z; every other link is drawn turned a quarter.
- `ChainLength` is the deepest bed it holds on, `Leash` how far the hull may swing round it.
- With anchors, a [ramp](decks-and-ramps.md) opens only while the hull lies at anchor or touches the bottom.

## Pitfalls
- **A deck higher than the box** needs `Form.Sheer`, the line of its edge. Otherwise a bow driven into a wave has no buoyancy up there and goes under.
- **Leave `Drag` at 1.** It is meant for components, such as a fouled bottom or a racing skin.
- **A small screw on a big engine** only churns the water. A ship needs one of a metre or two.
- **Small open boats are risky** in waves: they roll, throw riders from open seats and can capsize. Test yours with the graphics' wave scale turned up.
- **A paddled boat** has `Power = VehiclePower.Manual()`, and there `TopSpeed` is a real limit: the paddlers' pace.
