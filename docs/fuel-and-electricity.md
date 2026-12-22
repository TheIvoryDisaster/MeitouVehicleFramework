# Fuel and electricity
Both are optional. A vehicle whose engine has no `Burn` never needs fuel, and one without a generator simply has no electricity.

```csharp
static readonly ComponentDefinition Diesel = new("mycars-engine-diesel")
{
    Name = "Diesel", Kind = "engine", Width = 4, Height = 4, Weight = 300, Value = 4000, Mesh = "mycars_engine_diesel.mesh",
    Watts = 60000,
    Burn = 14,                                                      // litres an hour of game time at full power
    Generates = 6,                                                  // the game's power units, while the engine runs
    Sound = new EngineSoundDefinition(650, 2600) { Kind = EngineKind.Diesel },
};

static readonly ComponentDefinition Tank = new("mycars-tank")
{
    Name = "Fuel tank", Kind = "tank", Width = 3, Height = 3, Weight = 15, Value = 400, Mesh = "mycars_tank.mesh",
    Fuel = 40,
};

static VehicleDefinition Fuelled(VehicleDefinition truck) => truck with
{
    Power = VehiclePower.Engine(0),
    Resistance = 0.2f,
    FuelCapacity = 60,                                              // the chassis' own tanks
    BuiltInTanks = [new BuiltInTank("Left tank", 30, new Vector3(8, -2, 0)), new BuiltInTank("Right tank", 30, new Vector3(-8, -2, 0))],
    Slots =
    [
        new SlotDefinition("engine") { Name = "Engine", Kind = "engine", Width = 4, Height = 4, Required = true, Stock = Diesel, Mount = new Vector3(0, 2, 20) },
        new SlotDefinition("tank") { Name = "Spare tank", Kind = "tank", Width = 3, Height = 3, Mount = new Vector3(0, 0, -22) },
    ],
    Lights = [new VehicleLight(new Vector3(0, 0, 25), new Vector3(0, -0.1f, 1)) { Draw = 1 }],
};
```

## Fuel
| Field | What it does |
|---|---|
| `Burn` | What an engine burns at full power, on the component or on the chassis. |
| `FuelUse` | A factor on the burn for the whole chassis. |
| `Fuel` | The litres a tank component holds. |
| `FuelCargo` | The same for a transport tank: a load to deliver, never burnt by the vehicle itself. |
| `FuelCapacity`, `FuelCargoCapacity` | The chassis' own tanks. |
| `BuiltInTanks` | Names the chassis' own tanks one by one; their litres add up to `FuelCapacity`. |
| `FuelUsed`, `FuelGives`, `FuelTakes` | How a tank's three switches in the window stand at first. |
| `FuelShared` | Lets several characters refuel at once. |

- **A tank component keeps its fuel** wherever its item goes: taken out, carried or fitted to another vehicle.
- **Characters refuel** from the game's Fuel item, 40 litres each. `VehicleFrameworkMod.AddFuel(record, litres)` makes another item count as fuel.
- **Fuel weighs** 0.8 kg a litre. The springs and the top speed already count full tanks, so leave that out of `DesignLoad`; a transport tank's fuel is ordinary load.
- **A new vehicle** comes with full tanks, its transport tanks empty.

## Electricity
One unit is the game's own power unit, the one its buildings are given in, and takes 1 kW off the engine's drive (`VehiclePower.UnitWatts`).

- **What makes it:** `Generates` on a component, or on the chassis' `Power`, while the engine runs. Generators and batteries built on a [deck](decks-and-ramps.md) help.
- **What draws on it**, first to last: the lamps at night (`VehicleLight.Draw`), the [weapons](weapons.md) somebody works (`WeaponDefinition.Draw`), the powered buildings on the deck.
- **When it runs short**, the last in that order go without. The window says which.
- **With no generator** only lamps and weapons that draw nothing work, so leave `Draw` at 0 for a lantern or a hand-worked turret.
- Worked weapons and the deck's buildings keep a parked vehicle's engine running, and so burning fuel. Lamps don't.
