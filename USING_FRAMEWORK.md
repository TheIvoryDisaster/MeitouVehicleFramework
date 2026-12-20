# Using VehicleFramework
A quick start for mod authors: the smallest mod that adds one simple car, then an overview of what else a vehicle can have. For a complete example with multiple vehicles of every kind, see [MadBeep](https://github.com/deseven/MeitouMadBeep).

Several mods can use the framework at the same time. Each registers its own vehicles; the only thing they share is the namespace of ids and file names, so prefix yours (see [Good to know](#good-to-know)).

## What you need
- A working build setup for Meitou code mods: the [.NET 11 SDK](https://dotnet.microsoft.com/download) and a built checkout of [MeitouClient](https://github.com/VlcekM/MeitouClient). Its `docs/modding.md` describes code mods in general.
- A built checkout of this framework: your mod compiles against `VehicleFramework.dll`.
- Meshes for the body and the wheels in the game's format (Ogre `.mesh` with a `.material`). Without them the car works but is invisible.

## The mod
A code mod is a folder in `<Kenshi>/mods/`:

```
mods/MyCars/
  MyCars.mod        the data mod, may hold no records
  meitou.json       the code mod's manifest
  MyCars.dll        your code
  mycars_buggy_body.mesh, mycars_buggy_wheel.mesh, mycars_buggy.material
```

`meitou.json` names the framework as a dependency, so it is loaded first and the game refuses your mod without it:

```json
{
  "id": "MyCars",
  "apiVersion": 4,
  "version": "0.1.0",
  "assemblies": ["MyCars.dll"],
  "entry": "MyCars.MyCarsMod",
  "dependencies": ["VehicleFramework"]
}
```

The project references the engine's assemblies and the framework's, none of them copied to the output (the game supplies them):

```xml
<Reference Include="VehicleFramework">
  <HintPath>path/to/VehicleFramework.dll</HintPath>
  <Private>false</Private>
</Reference>
```

The easiest way to get all of this right is to copy MadBeep's `build.sh`, `Directory.Build.props`, `global.json` and `src/MadBeep/MadBeep.csproj`, rename, and put your mod's folder next to the framework's: `./build.sh` then builds the framework and your mod, installs both and enables them.

## A simple car
The entry class asks for the framework and registers a definition. Everything not set has a workable default.

```csharp
using System.Numerics;
using Meitou.Modding;
using VehicleFramework;
using VehicleFramework.Vehicles;

namespace MyCars;

public sealed class MyCarsMod : IMod
{
    public void Initialize(ModContext context)
    {
        var vehicles = context.Dependency<VehicleFrameworkMod>(VehicleFrameworkMod.Id)
            ?? throw new InvalidOperationException("VehicleFramework is not loaded.");
        vehicles.AddVehicle(Buggy());
    }

    static VehicleDefinition Buggy()
    {
        // Wheels: 0.63 m either side of the middle, 0.76 m ahead of and behind it, hubs 0.3 m under it, 0.3 m in radius.
        const float x = 6.3f, y = -3, z = 7.6f, radius = 3;
        const string wheel = "mycars_buggy_wheel.mesh";
        return new VehicleDefinition("mycars-buggy")
        {
            Name = "Buggy",
            Size = new Vector3(15, 6, 24),              // the physics box: 1.5 m wide, 0.6 m tall, 2.4 m long
            Mass = 500,                                 // kg, empty
            DesignLoad = 100,                           // kg the springs and brakes are set for
            Power = VehiclePower.Engine(30000),         // watts
            TopSpeed = 80 / 0.36f,                      // 80 km/h (units per second) in ideal conditions: the resistance it stands for is worked out
            Parts = [new VehiclePart("mycars_buggy_body.mesh")],
            Wheels =
            [
                new WheelDefinition(new Vector3(x, y, z), radius) { Steers = true, Mesh = wheel },
                new WheelDefinition(new Vector3(-x, y, z), radius) { Steers = true, Mesh = wheel, Mirrored = true },
                new WheelDefinition(new Vector3(x, y, -z), radius) { Driven = true, Mesh = wheel },
                new WheelDefinition(new Vector3(-x, y, -z), radius) { Driven = true, Mesh = wheel, Mirrored = true },
            ],
            Seats =
            [
                new SeatDefinition(new Vector3(-3, -4.5f, -3)) { Name = "Driver", Driver = true },
                new SeatDefinition(new Vector3(3, -4.5f, -3)) { Name = "Passenger", Side = 1 },
            ],
            EngineSound = new EngineSoundDefinition(800, 6000) { Kind = EngineKind.Inline4 },
        };
    }
}
```

`AddVehicle` throws when a definition can't be built (no driver's seat, a mass of zero, an id that is taken) and says why: the game then refuses the mod with that message.

## Trying it
Start the game, load a save and open the dev console:
- `vehicle-spawn buggy` puts one at the middle of the view (`vehicle-spawn` alone lists every registered vehicle).
- Select a character and right-click the car to board it; a move order to the driver drives it.
- `vehicles` lists every vehicle with its state, `vehicle-recover` puts the selected one back on its wheels, `vehicle-despawn` takes it out of the world for good with its parts and cargo (a wreck too, by its number from `vehicles`), `vehicle-clone` puts a copy of the selected one, with the components it has now, at the middle of the view.

There is no way yet to build or buy a vehicle in play: for now they come from the console.

## Components
The buggy above is whole as it is. A vehicle can instead be a chassis with slots, its engine and other parts being components: real items of the game with an inventory footprint and a weight, installed in the slots.

```csharp
// One engine for every vehicle with a 4 by 4 engine bay, whoever made it.
static readonly ComponentDefinition Twin = new("mycars-engine-twin")
{
    Name = "Twin 2-stroke", Kind = "engine", Width = 4, Height = 4,
    Weight = 55, Value = 1500, Mesh = "mycars_engine_twin.mesh",
    Watts = 16000,
    Sound = new EngineSoundDefinition(2200, 9500) { Kind = EngineKind.TwoStrokeTwin },
};

static readonly ComponentDefinition Paddles = new("mycars-tyres-paddles")
{
    Name = "Sand paddles", Kind = "tyres", Width = 4, Height = 4, Weight = 80, Mesh = "mycars_wheel_paddle.mesh",
    // What it does to any vehicle: less steering lock, and a fifth more of what holds it back at speed.
    Apply = d => d with { MaxSteer = d.MaxSteer * 0.85f, Resistance = d.Resistance * 1.2f },
};

// A bench for any vehicle with a 6 by 4 bay: two seats, placed by each vehicle's slot.
static readonly ComponentDefinition Bench = new("mycars-bay-bench")
{
    Name = "Bench seat", Kind = "bay", Width = 6, Height = 4, Weight = 40, Mesh = "mycars_bench.mesh",
    Seats = [new SeatDefinition(new Vector3(-3, 0, 0)), new SeatDefinition(new Vector3(3, 0, 0))],
};

static VehicleDefinition Buggy() => new("mycars-buggy")
{
    Mass = 400,                                                   // the chassis alone
    Power = VehiclePower.Engine(0),                               // its engines are components
    DesignLoad = 100,
    Resistance = 0.05f,                                           // what holds it back at speed: about 90 km/h on the twin's 16 kW; more power, more speed
    Slots =
    [
        new SlotDefinition("engine")
        {
            Name = "Engine", Kind = "engine", Width = 4, Height = 4, Required = true, Stock = Twin,
            Mount = new Vector3(0, 2, -10),                       // where the engine's mesh is drawn
        },
        new SlotDefinition("bay")
        {
            Name = "Bay", Kind = "bay", Width = 6, Height = 4,
            // A shared bench knows nothing of this car: here are its seats and its mesh on it.
            Adapt = bench => bench.Id != Bench.Id ? bench : bench with
            {
                Parts = [new VehiclePart("mycars_buggy_bench.mesh")],
                Seats = [new SeatDefinition(new Vector3(-3, -4, -8)) { Name = "Rear right" }, new SeatDefinition(new Vector3(3, -4, -8)) { Name = "Rear left" }],
            },
        },
        new SlotDefinition("tyres")
        {
            Name = "Tires", Kind = "tyres", Width = 4, Height = 4, Required = true, Stock = RoadTyres,
            Draws = false,                                        // shown as the wheels instead
            Empty = SlotDefinition.NoWheels,                      // without tyres it lies on its frame
            Fit = (d, tyres) => d with { Wheels = [.. d.Wheels.Select(w => w with { Mesh = tyres.Mesh })] },
        },
    ],
    // ...
};
```

- **What fits where.** A slot takes a component of its `Kind` and exactly its size in cells (at most 12 by 20), or one of the smaller footprints its `Smaller` lists (a bigger armour slot that takes the lighter kits too); `Refuses` adds a rule of your own (only the tyres made for this chassis). `SlotDefinition.Takes` answers both. So a component fits every vehicle with such a slot, another mod's too, and its item's tooltip lists the vehicles whose slots take it. Above that list the tooltip shows the component's figures: its power (kW and hp), seats, turrets, storage and ammo store, then its `Details`, rows of your own (`new ComponentDetail("Health", "+50%")`: the label goes through your `Translate`, the value is shown as written, a power given as `Watts` as an engine's is, and a detail with no value is a feature of one line).
- **What a vehicle needs.** A vehicle with a `Required` slot empty is inoperable: it is boarded, loaded, struck and repaired as ever, but its engine does not start and a move order is refused with what it lacks. `Empty` says what it is like meanwhile. One that has everything but whose top speed as fitted is none (`Powerless`: a component takes more power than the engine gives, or a rotor does not lift what is fitted) is refused a move order too, and its window says that it has not enough power for what is fitted.
- **What a component does.** Its `Weight` is added to the chassis' `Mass` and its `Watts` to the power (several engines add up, and the most powerful one's `Sound` is heard); `Seats` and `Inventory` are more seats after the vehicle's own and the storage; one with weapon stations adds room to the vehicle's ammo store (`AmmoStore`, see Ammunition under [Weapons](#weapons)). Anything else is `Apply` (any vehicle) and the slot's `Fit` (this vehicle only: its wheel meshes for these tyres).
- **What a slot makes of it.** A component that fits other vehicles too can't know where its seats are on yours or what it looks like there: the slot's `Adapt` returns the component as your vehicle has it (its `Parts`, its `Seats` with their places and names, as many as it has, and its weapon stations' places, `Weapons`), and the vehicle is made with that. A part whose shape depends on another's (an arm held further out over wider legs) takes `AdaptBeside` as well: after `Adapt`, it gets the component with the rest of what is installed, by slot id.
- **The top speed** is set last (`TopSpeeds.Of`) and is a figure, not a limit: what the vehicle makes in ideal conditions (flat hard ground, still air or calm water, its `DesignLoad` and full tanks, full power), which the window shows as "Top speed (ideal)". Nothing in the physics holds a vehicle to it: its power against what resists it sets how fast it goes, so it goes faster lighter, slower laden, and gravity carries it past it downhill; its driver sent at its most gives full throttle and brakes only well past what it makes. What a vehicle makes now, with the power and mass it has, is what convoys and pilots go by. The real limits stay limits: a gearbox's redline cuts the drive (a rev limiter), a puller's pace and a walker's legs hold their speed. **What resists it along its way** (a wheeled vehicle, a rotor craft) is the larger of its `Resistance` and its `Drag`, in its physics and in its figure alike: choose `Resistance` as what holds the chassis back at speed (all of it: air, its drivetrain, a rotor's own drag), and `Drag` as its body's air drag, which steadies it in the air and slows it coasting; a `Drag` over the `Resistance` is what resists it then, and lowers its figure. In units: a force of `Drag` times the speed squared, in kg per unit (10 times it is newtons per (m/s)², so about 16.7 times it is the drag area, Cd times A, in m²). An engine's figure is worked out of the installed power: on wheels against the rolling of the laden weight (`Mass` and `DesignLoad`, the tyres' rolling on dirt) and your `Resistance`, a figure of the chassis that you fit so the stock engine gives the stock speed (for a speed v in units per second: 100 times the watts, less rolling times mass times 98.1 times v, over v cubed); on water where its screw's push meets the hull's resistance, which comes from what the hull is (its design mass, waterline length and form, see [Hulls](#hulls)): nothing to fit; under a rotor from what hovering with the laden weight leaves, against `Resistance` (none when it does not take off with that weight, by the rule its pilot checks the real weight with, `FlightDefinition.TakesOff`: give a helicopter the `DesignLoad` it is meant to carry, since a fit that does not lift it stays down however little is aboard); under gas from the propeller's push against `Drag`. A ground vehicle's gearing (`Gearing`, given by a component such as a gearbox, `ComponentDefinition.Gearing`; none by default) cuts its drive at its redline (`Gearing.TopSpeed`, shown on the component's tooltip as its max speed, and the cap on the figure: the power may hold the vehicle under it, gravity may carry it past) and sets its pull from rest, the power over `Gearing.PullSpeed` (first gear's: the lower, the harder it pulls from rest and up a slope, 0.5 m/s without one); its `Gears` are heard only. A ground vehicle's `LeastClimb` (degrees, none by default) is the slope its pull from rest must take on dirt with its `Mass` and `DesignLoad` for it to move at all: under it the vehicle is powerless however slowly it would crawl on the flat (the planners don't know an engine's power, and send every vehicle up slopes to 30 degrees). The ground's grip is not counted. A heavier component makes a car, a helicopter and a hull slower, and a component gears a vehicle through those figures (`Resistance`, the hull's drag), not through `TopSpeed`. A speed worked out under 1 unit per second is none. A wheeled vehicle or a rotor craft given a `TopSpeed` and no `Resistance` gets the resistance at which its power makes that speed with its design load (never less than its `Drag`), so it shows the figure you gave and drives as any other: lighter it goes faster. Anything driven by muscle keeps the `TopSpeed` you give it as its puller's pace. The vehicle window shows under a wheeled vehicle's top speed what it is made of (`TopSpeeds.Limits`): the speed its power gives, the gearbox's cap and which of them limits it, and its `Resistance` as fitted beside the chassis' when a component changed it.
- **A component's own slots.** A component may take components itself (an engine its upgrades): its `Slots` are slots like a vehicle's, never required and without a stock component. Installed in a vehicle's slot, each becomes a slot of the vehicle with the id `<slot>/<its slot>` (`SlotDefinition.FittedId`; `VehicleDefinition.AllSlots` lists them after the vehicle's own), shown in the vehicle window in the component's slot view, in a row at the bottom under their names, while the component is installed. What is fitted there gives the vehicle nothing of its own but its `Apply` (after the component's): the component's `Tune` takes it and what is fitted to it, in its slots' order, and returns the component as the vehicle has it (its power, weight, sound; without a `Tune` the fittings' weights are added to it), and its `Refuses` says why it does not take a fitting beside the others (only one of a kind). Taking the component out puts what was fitted to it on the ground beside the vehicle; another component dropped in its place keeps what its own slots take. A fitting has no slots of its own, and its item's tooltip lists the components that take it.
- **How it looks.** The component's `Mesh` is drawn at the slot's `Mount` (or its `Parts`, in the mount's space), thrown by the blast that destroys the vehicle and gone from the wreck. A slot that `Draws` nothing (tyres shown as the wheels, a hidden tank) still has its component's own mesh thrown by the blast. The same mesh is the item's on the ground.
- **Fuel.** A component's `Fuel` is the litres its tank holds and its `Burn` the litres an hour (game time) an engine burns at full rated power; the vehicle's `FuelCapacity` and `Burn` are its chassis' own plus its components' (a `Tune` may change a tuned engine's `Burn`), and its `FuelUse` (1 by default) multiplies the burn for the whole chassis. A vehicle with an engine and some burn needs fuel (`Fuelled`); one without is as before. Each tank component keeps its fuel in its own item, as the item's charges (the framework's data phase gives its record as many charges as it holds litres, so its tooltip shows the litres and the charge bar how full it is): taken out, carried, stored or fitted to another vehicle, a tank keeps what it holds, and fitting or removing one neither adds nor loses fuel. The chassis' own `FuelCapacity` and `FuelCargoCapacity` have no item: the vehicle keeps their litres, and they take fuel, give none and have no switches. A new vehicle comes with its regular tanks full and its transport tanks empty; a tank item made anywhere else (given, traded, looted) is as the engine makes it. A tank holds either regular fuel or transport fuel, never both. An empty tank is still an item, and a part-full one never stacks or merges with another (the framework marks it); its price goes by how full it is, as a part-used kit's does (an empty one sells for nothing). Idling its engine burns a tenth of its burn, and the rest goes by the share of its rated power its drive and its electricity use. Out of fuel its engine stops and doesn't start: a move order is refused and a goal dropped, a helicopter in the air comes down as a broken one does, an airship drifts. Fuel weighs 0.8 kg a litre (`VehicleDefinition.FuelDensity`) in the load, a tank item in a vehicle's storage by its litres too; the mass a vehicle is designed for (its top speed, springs, buoyancy, take-off) has its tanks full (`DesignMass`), so a big tank makes it slower. A component's `FuelCargo` is fuel it carries as cargo (a transport tank): added to the vehicle's `FuelCargoCapacity`, never burnt by its engine, weighing in the live load but not in the design mass (so a full transport tank slows a vehicle under way, its figures stay). The tanks of a destroyed vehicle are emptied. Every tank slot has switches per vehicle, in this order: Use (regular tanks only: the engine burns its fuel), Gives (workers may take its fuel for other tanks) and Takes (workers refuel it), set on the window's Fuel tab or with the console's `vehicle tap`, saved, and starting as the component's `FuelUsed` (true by default; `FuelUsed = false` makes a regular tank a reserve the engine leaves alone until the player switches it on), `FuelGives` (false by default) and `FuelTakes` (true by default) say, again whenever the slot's component changes. The engine burns only the tanks switched to Use: gives-only first, then both, neither, takes-only, slot order within each and the chassis' own last, and it runs dry when those are empty even if other tanks hold fuel (the window and a refused order say so). The fuel shown, its range and the vehicle's `Fuel` count only those tanks. A takes-only tank is refuelled from any fuel; a gives-only one is a pure source, never refuelled; one with both is a source refuelled only with spare fuel (last, and never from another tank with both); one with neither is left alone by workers (the engine still burns an own tank's fuel). Workers draw from a vehicle's giving tanks gives-only first and pour into its taking tanks one by one, and may move fuel between two tanks of one vehicle (a stored tank's fuel into a fitted one). Characters refuel a standing vehicle from its menu (Refuel; Shift: the Refuelling job), its tanks first and then its transport tank: takes-only room from what they carry, then its storage, then another standing vehicle's storage, then the nearest standing vehicle with fuel its tanks give (a transport tank before tanks as near); both-on room only when no vehicle in range has takes-only room the worker could fill, from fuel items or a gives-only tank. The Refuel row shows when any of that room lacks a litre or more, and an order that can't do anything says why (no fuel at hand, its tanks that lack fuel don't take any, or they take only spare fuel and other vehicles still need it). One character a pool at a time unless one of the components that add to that pool is `FuelShared` (any number then, for pouring and drawing alike). Fuel is poured by the litre: an item keeps what the tanks did not take or the work left in it (its charges; its tooltip shows the litres a charge), and a part-used one is poured first. The fuel items are the game's Fuel, charged as a kit is: the framework's data phase gives its record 10 charges, one a litre, so a can's litres left are its litres times `Charges / MaxCharges`, the engine pools the parts of a stack into one partly used unit and every stock system sees an ordinary item (a part-used one counts whole in a machine or a haul). A world saved before that has its fuel items given their charges once as it loads. `vehicles.AddFuel(record, litres)` in `Initialize` registers an item of yours, which must have more than one charge (its record's `charges`; one of a single charge would lose fuel when stacks pool). A fuel item lying in a vehicle's storage weighs what its litres left do. The window's Fuel tab (its totals, then a row per tank with what it holds of what it can, and its switches: Gives and Takes in columns at the right, Use left of them) and the component's tooltip (its switches where they start other than usual) show it. With `vehicle-debug on`, `vehicle fuel <vehicle> <litres> [slot]` sets a tank's litres (without a slot, the vehicle's regular tanks hold that much between them, filled in order with the chassis' own first).
- **Electricity.** A component's `Generates` is what it adds to the vehicle's generator (`VehiclePower.Generates`), in the game's power units, made only while the engine runs. What draws on it, in this order: the lamps at night (each light's `Draw`), every weapon station somebody sits at (its weapons' `Draw`), and the powered buildings built on the vehicle's deck (their own figures; they are in no town and powered by the vehicle alone). Generators built on the deck add what the game has them make (wind, fuel), engine or no engine, are used first and cost no drive power; batteries built there give what is missing while they hold charge and charge from what is left over, the engine's spare included. What does not fit under the generator's figure is switched off whole, the last in that order first, and the vehicle's window says what is without power. Every unit in use takes `VehiclePower.UnitWatts` (1 kW) off the power that drives the vehicle; the top speed shown does not change. A worked weapon station or a deck's building in need keeps the engine running, lamps alone do not. A vehicle with no generator has lamps and weapons that work only if they draw nothing; its deck's buildings have only what is built there.
- **Weapon mounts.** A weapon is a component too (`Weapon`), and a station's place names the slot it stands in: see [Weapons](#weapons).
- **Its icon.** Ship a picture of it as `icons/<component id>.png` in your mod's folder (transparent background, 50 pixels a cell of its footprint) and that is its icon. Without one the game draws the icon from the `Mesh`: `Icon` frames it (by default the mesh's origin is the middle of the picture), with one material, the mesh's first, so a mesh of several materials or one made far from its origin is better shipped as a picture.
- **Registering.** `vehicles.AddComponent(component)` in `Initialize` for every component (a slot's `Stock` one is known without). The items' records are made in the data phase, which the engine gives only to your own entry type: implement `IModDataPhase` and call `VehicleComponents.AddRecords(context, components)` from `EditData`, with the same definitions (keep them in static fields: the entry is not initialized yet). A component's `Name` and `Description` are its item's, shown in the player's language through its `Translate` (the engine doesn't translate a record a mod adds). Its `PickerCategory` and `PickerSubCategory` are where the debug menu's item picker lists it (names of your own, shown as given, so translate them yourself): `VehicleComponents.AddPickerCategories(context, components)` in `Initialize` hands them to the game.
- **In play.** A new vehicle has each slot's `Stock` component. Components are ordinary items: carried, dropped, traded and given as any other (the dev console's `give "<component id or name>"`, the debug menu's item picker: under Items, Other, or where you list them, see Registering). They are changed in the vehicle window, opened from the vehicle's menu (Vehicle info): a slot's button there opens its view, where the slot is an item slot, so a component is dragged in and out as in any inventory, and one dropped on a taken slot swaps with what is in it. The character that moves it must sit in the vehicle or stand within 3 m of its box. A component of another kind or size is refused with a message, nothing goes in or out while the vehicle moves, and a wreck keeps what it had. The console does the same without the window: `vehicle install <vehicle> <slot> <component>` takes the item from the selected character's inventory (`ground` at the end: from the ground; what was in the slot goes to that character), `vehicle remove <vehicle> <slot>` gives it back (onto the ground beside the vehicle when it has no room), `vehicle slots <vehicle>` lists them.
- **The vehicle window.** One size for every vehicle, with tabs: a tab for each group of figures (Overview, with its mass, seats and storage; Fuel for a vehicle that needs it or carries fuel as cargo, its tanks one a row with their switches; Drive and, for a vehicle that makes or draws any, Electricity; what it can't move without under the Overview's), and last, for a vehicle with slots, Parts: the vehicle's doll, `VehicleDefinition.Picture`, a PNG of the vehicle seen from above (nose up, its right side on the right, transparent background, light lines: the panel behind it is the game's parchment), and every slot in a block of its own: a button with the slot's name and under it what is installed, or Not installed (red when the slot is `Required`). The button opens the slot's view in the doll's place: the slot at the game's cell size (smaller only when it does not fit the page), its component's own slots in a row at the bottom, and a Back button. The doll does what the definition says:
  - `SlotDefinition.Point` is the slot's install point, where its part is on the picture: 0 to 1 from the picture's left and from its top. `VehicleDefinition.OnPicture(size, x, z)` gives it for a point of the vehicle when the picture covers `size` units of its space round its origin.
  - `SlotDefinition.Box` is where the middle of the slot's block stands, measured the same way, so under 0 or over 1 it stands beside the picture. Without it the block is centred on the install point; a slot with neither goes into a row under the picture. A block that does not cover its install point gets a leader line from it toward the middle of the block, with a mark at the point.
  - The doll's room is 460 by 440 pixels of the interface at scale 1, with a margin of 10 inside: lay each vehicle out for it, its blocks in a column either side of the picture for a long vehicle, in rows over and under it for a nearly square one, or both. `VehicleDefinition.PictureSize` is the picture's long side in those pixels; without it the picture is as large as leaves room for a column of blocks either side. All of a vehicle's blocks are alike: 48 high (the button 26, what is installed under it) and 140 wide, or as wide as its longest slot name needs, so a larger picture gives them more room on it.
  - One safety net, whatever you give: no two blocks come nearer than 6 pixels and nothing leaves the doll's room. Blocks that meet are moved apart, each pair by half of what they overlap, along the direction they overlap the least; a block that reaches out is moved back in; blocks that stand clear are never moved. When that can't be done, and without a picture, all blocks are shown in rows, in the slots' order.

  ```csharp
  static readonly Vector2 Top = new(24, 50);                      // what the picture covers of the buggy: 2.4 by 5 m
  // ...
  Picture = Path.Combine(context.Folder, "mycars_buggy_top.png"),
  Slots =
  [
      // Over the engine, at the back.
      new SlotDefinition("engine") { /* ... */ Point = VehicleDefinition.OnPicture(Top, 0, -19) },
      // The part is at the rear right wheel, its box stands to the right of the picture: a leader line joins them.
      new SlotDefinition("tyres") { /* ... */ Point = VehicleDefinition.OnPicture(Top, 11, -16), Box = VehicleDefinition.OnPicture(Top, 22, -16) },
  ],
  ```

  A required slot that is empty has its name and its frame in red. A vehicle without slots has no Parts tab.
- **Templates.** A definition's `Templates` are named fits of its slots (`VehicleTemplate`: a component by slot id, an installed component's own slots by `SlotDefinition.FittedId`, an engine's upgrades or a kit's turrets). A template's `Cargo` (how many by item record id) is put into a vehicle spawned with it: ammunition into its ammo store (rounds for its guns), anything else into its storage; a refit leaves both alone. A template is the whole fit: a slot it doesn't name is empty. Every vehicle also has `stock` and, with slots, `bare` (`VehicleDefinition.TemplateNames`, `Template(name)`). `AddVehicle` refuses a template that names a slot that doesn't take its component, can't be built, or has a built-in or taken name. They are dev tools: `vehicle-spawn <vehicle>:<template>` spawns one (`vehicle-spawn <vehicle>:` lists them), `vehicle-template <template> [vehicle]` refits the selected vehicle to one (its old components are gone, the new ones' tanks full; not under way), `vehicle-template` alone lists them; `SpawnVehicle.Components` and `RefitVehicle` do the same from code.
- **For your own code.** What is installed is what lies in the vehicle's components inventory, a container (`VehicleComponents.Key`) with one section per slot named by the slot's id (so a slot can't be called `main` or `backpack_content`); the vehicle follows it at once, however an item got there, also in the paused game. `VehicleSystem.Refusal` answers whether an item may go into a slot and why not (`VehicleDefinition.Refusal(slot, component)` the same without the vehicle's state), and a `VehicleSnapshot` has the `Slots` with their contents (its components' own slots too), `Operable` and `Missing`.

## Weapons
A vehicle's guns stand on **weapon stations** (`WeaponStationDefinition`), the vehicle's own (`VehicleDefinition.Weapons`) or a component's (`ComponentDefinition.Weapons`, in its mount's space, placed by its slot as its seats are). A station is one operator, one target and one aim; what stands on it are **weapons** (`WeaponDefinition`), each built into a place (`WeaponPlace.Weapon`) or installed as a component in the slot a place names (`WeaponPlace.Slot`; a component's `Weapon`). The framework finds the operator, gives it electricity, chooses the target, turns the station and asks each weapon whether it fires; what a weapon does is its own.

```csharp
// A rack with a gunner's seat and a mount for whatever gun is installed in its slot.
public static readonly ComponentDefinition GunRack = new("mymod_gunrack")
{
    Name = "Gun rack", Kind = "rack", Width = 4, Height = 2, Weight = 50,
    Slots = [new SlotDefinition("gun") { Kind = "gun", Width = 2, Height = 2 }],
    Seats = [new SeatDefinition(new Vector3(0, -2, -9)) { Secured = false, Yaw = MathF.PI }],
    Weapons = [WeaponStationDefinition.Mount("gun", "gun", new Vector3(0, 2, -11), MathF.PI, WeaponOperator.Seat(0))],
    AmmoStore = new AmmoStoreDefinition(4, 4),                   // its room in the vehicle's ammo store (this is the default)
};

// A machine gun as a component: the framework's gun, on a pintle of its own.
public static readonly ComponentDefinition MachineGun = new("mymod_mg")
{
    Name = "Machine gun", Kind = "gun", Width = 2, Height = 2, Weight = 30,
    Weapon = GunWeapon.Of(new GunDefinition { Range = 1500, Interval = 0.2f, DamageMin = 15, DamageMax = 25, Ammo = ["mymod_rounds"] }) with
    {
        Carriage = new CarriageDefinition { Left = MathF.PI, Right = MathF.PI, Down = 0.3f, Up = 0.8f, TurnRate = 2 },
        Parts = [new VehiclePart("mymod_mg.mesh")],
        Muzzle = new Vector3(0, 0, 12),
        Sound = new ShotSoundDefinition { Calibre = 0.8f },
        Flash = "mymod_muzzle_flash",
    },
};

// A Gatling gun: 50 shots a second once spun up, its barrels turning with the spin and one continuous sound instead of a shot each.
public static readonly WeaponDefinition Gatling =
    GunWeapon.Of(new GunDefinition { Range = 1200, Interval = 0.02f, SpinUp = 1.2f, SpinDown = 2.5f, Spread = 1.5f, Ammo = ["mymod_rounds"] }) with
    {
        Carriage = new CarriageDefinition { Left = MathF.PI, Right = MathF.PI, Down = 0.3f, Up = 0.8f, TurnRate = 2 },
        Parts = [new VehiclePart("mymod_gatling_body.mesh")],
        Spinning = [new VehiclePart("mymod_gatling_barrels.mesh")], SpinAxis = new Vector3(0, 0.5f, 0), SpinRate = 40,
        Muzzle = new Vector3(0, 0.5f, 14),
        SpinSound = new SpinSoundDefinition { MotorHz = 260, Calibre = 0.5f },
        Flash = "mymod_muzzle_flash", FlashGap = 0.1f,
    };

// A weapon of your own that launches shells: a mortar, one bomb every 4 s from the ammo store, never where it would hurt its own side.
public static readonly ShellDefinition Bomb = new("mymod_bomb")
{
    Parts = [new VehiclePart("mymod_bomb.mesh")], Trail = "mymod_bomb_smoke",
    Blast = ShellDefinition.Warhead with { Reach = 40 },
};

public sealed class Mortar : IVehicleWeapon
{
    const int Wait = 0, Numbers = 1;
    const float Range = 1500, MinRange = 300, Reload = 4;

    public static readonly WeaponDefinition Weapon = new(new Mortar())
    {
        Memory = Numbers, Ammo = ["mymod_bombs"], Shells = [Bomb],
        Carriage = new CarriageDefinition { Left = MathF.PI, Right = MathF.PI, Up = 1.2f, TurnRate = 1 },   // Up past the shell's elevation
        Parts = [new VehiclePart("mymod_mortar.mesh")],
        Muzzle = new Vector3(0, 2, 6),
        Sound = new ShotSoundDefinition { Kind = ShotKind.Rocket, Calibre = 1 },
    };

    // Lofted: aimed at the shell's elevation on the target's bearing. The shot speed only leads the bearing.
    public WeaponFacts Facts(WeaponTick tick) =>
        new(Range, 1e5f) { Ready = tick.Ammo() > 0, Tolerance = 5, Elevation = Bomb.Elevation, MinRange = MinRange };

    public void Work(WeaponTick tick)
    {
        var m = tick.Memory;
        m[Wait] = MathF.Max(0, m[Wait] - tick.Seconds);
        if (m[Wait] > 0 || !tick.Bears || tick.Ammo() == 0) return;

        var point = tick.World.Characters.Previous[tick.Target].Position;
        var burst = tick.Station.Landing(Bomb, tick.Muzzle, point);   // on a roof over the point, if one is in the way
        float reach = Bomb.Blast.Reach;
        if (tick.Station.Crowd(point, burst, reach, reach, enough: 1).Friends > 0 || !tick.Launch(Bomb, point)) return;

        tick.TakeAmmo();
        m[Wait] = Reload;
    }
}
```

- **Who works it.** `Operator` is the rider of one of its definer's seats (`WeaponOperator.Seat(i)`, counted among the vehicle's own seats or the component's) or whoever drives (`WeaponOperator.Driver`). A weapon always fires in a character's name (its Turrets skill, its XP, its crimes, the target's alert), so a station nobody works does nothing; nor does one whose operator is down or an animal. `Vehicle.Mans(seat)` (inside the tick) says whether a seat's rider works a station now. A worked station keeps the engine running; one that draws more than the generator has left goes without, the last station first (see Electricity under [Components](#components)).
- **Mounts and carriages.** A station without a carriage of its own is a mount for one weapon (`WeaponStationDefinition.Mount`), which stands on the weapon's own carriage (`WeaponDefinition.Carriage`: the pintle it comes with) or is fixed. A station with a `Carriage` is an arm that carries several weapons rigidly (`Places`, each in its tilting frame) and aims them together. A `CarriageDefinition` has two joints, its first at `Pivot` and its second at `Elbow` (in the first's frame), and aims within `Left`/`Right` and `Down`/`Up` (radians from the station's facing) at `TurnRate`; its limits are its dead zones, a target outside them is not shot at. It is a turret: it turns about the up axis at the pivot (pi both ways: all round, the short way) and tilts about the axis across at the elbow. Its `Fixed` parts stand still, its `Turning` parts move with the turn and its `Tilting` parts, carried by them, with the tilt. A mech's arm is a turret at its elbow: the upper arm, as fixed parts of its component, holds the elbow where it is, and the forearm turns and tilts there. `WeaponAiming.Bears` says whether a carriage can point along an aim at all. A station with no target turns back to its rest.
- **The stock weapons.** `TurretWeapon.Of(building, draw)` is one of the game's turrets (a BUILDING record with a `gun turret`): its range, aim speed, reload by the operator's skills, steady aim, harpoon, mesh and sound are the game's; it stands only on a plain mount (on an arm it is left out), drawn and turned as the game's turret. It needs no ammunition unless you give it some with `with { Ammo = [...] }`: then each harpoon is one of those items (the game's bolts are `TurretWeapon.RegularBolts` and `TurretWeapon.HeavyBolts`). `GunWeapon.Of(GunDefinition)` is a gun made of numbers: range, shot speed, interval, damage, accuracy, tolerance, turn rate, the mesh a shot shows, its tracer's length (`TracerLength` in units, a short streak for a bullet; unset, the game's tracer of 0.2 s of flight) and the item it uses. Several on one station fire in turn, spread over the interval. Its shots are the game's bolts in the operator's name, flown and landed by the game. Give its look, carriage, sound and flash with `with`. There is no stock weapon for shells: the framework has the shells and their bursts (below), the weapon that launches them is yours.
- **A gun's accuracy and damage.** A shot leaves within a cone of `Spread` degrees (the gun's own, whoever works it) plus the operator's unsteadiness, `Deviation` degrees at Turrets 0 falling to none at 100 (`GunDefinition.Unsteady`: by the square of the levels left, so a novice is about as wild as with the game's crossbows), spread evenly over the cone's disc (`GunDefinition.Off`). Its damage is the game's bolt's: pierce only, `DamageMin` to `DamageMax`. Worn armour takes a flat amount off pierce, up to about 90 a piece for the best plate (leather about 35, chain 60), and pierce bleeds twice as a cut, so a gun that should go through armour needs a pierce well over that: the game's harpoon turrets hit for about 56 to 93, a heavy machine gun of 90 to 140 hits harder and still wounds through plate; the default 20 to 30 is stopped by most armour.
- **Fast guns and spinning barrels.** An `Interval` shorter than a tick fires every shot it owes in that tick, each its own bolt, roll and round (60 a tick at most). With `SpinUp`/`SpinDown` (seconds) the gun spins up while its station has a target it can bear on and rounds (so it winds up while the carriage still turns), fires only at full spin and runs down otherwise; the spin is in its memory, saved and hashed. Its `WeaponDefinition.Spinning` parts turn about the axis along +z through `SpinAxis` at `SpinRate` radians a second at full spin; a `SpinSound` (`SpinSoundDefinition`: the framework's synthesized motor whine and firing buzz by `MotorHz` and `Calibre`, or your own `ISpinVoice`, told its `Spin` and shot `Rate`) replaces the shot sound with one continuous loop; `FlashGap` plays the muzzle flash no more often than that (seconds). An unpowered or unworked gun neither spins up nor fires.
- **Shells.** A `ShellDefinition` is a projectile of the framework's own: it leaves at its `Elevation` at the speed that lands it on the point it was launched at, falls by `Gravity` (150, 15 m/s²: a short artillery arc), and bursts where its path first meets a building (a roof, a wall: the game's building collision of the loaded zones, as its bolts see it; it bursts on it, not on the ground under it) or the ground (or a water's surface: on a sea the waves as drawn, where the framework reads them), or after its `Lifetime`, as a `Blast` (default `ShellDefinition.Warhead`). The burst hurts and throws everyone within its reach by their distance, the shooter's own side included, pushes and damages vehicles, and blames its shooter as for a blow (a victim of its own faction not); a building between the burst and a character or a vehicle shelters it wholly (whoever is under a roof a shell burst on, or behind a wall it burst beside, takes nothing). Buildings themselves take no damage from shells, as nothing ranged hurts them in the game. A blast's profile is data (`BlastDefinition`): its `Share` at a distance is whole within its `Core` (a share of the `Reach`) and falls as a square to its `Edge` at the reach, nothing beyond; with `Engulfs` its `Cut` and `Blunt` (times 1 ± `Variation`) strike every body part, each through the armour that covers it and the character's toughness as a bolt's hit goes, else they are shared over `Parts` parts bare of armour (a vehicle's explosion, which keeps (1 - d / reach)²); a share of `KnockOutShare` or more knocks out and throws, away from the point and up at `Fling` times the share, one further out is only hurt. The warhead is felt to 3 m: within 1 m each part takes 120 cut and 200 blunt (times 0.85 to 1.15), which kills a human (100 health a part, destroyed past -100) at toughness 50 unless high-grade heavy plate covers the part (it lets through at most about 113 a part: downed, not killed); a third of it at 2 m (heavy wounds), a tenth at 3 m (light ones). Everybody it reaches is knocked off its feet for a moment and thrown away from the burst by its share: about 6 m/s from the core, 2 m/s at 2 m, at the edge only enough to fall over (`Fling` and `KnockOutShare` are the figures). It draws its `Parts` along its flight and trails its `Trail` from `TrailFrom` (a point of its own space: its tail); its burst is the vehicle explosion's fire and sound at `FireSize` and `SoundSize`. A weapon launches one with `WeaponTick.Launch(shell, point)` (or off its solution by a `LaunchError`: its speed by a share, its bearing and elevation by angles), only of those its `WeaponDefinition.Shells` names, which is how a save knows them by id: shells in flight are saved and hashed, and one whose id no weapon names any more is dropped on load.
- **A weapon that launches shells.** It is an `IVehicleWeapon` of yours (the mortar above); the framework gives it the rest. `WeaponTick.Launch(shell, point, from, error)` launches from its muzzle or from a point of its own (`ToWorld` of a tube's mouth), several in one tick if it wants, each with rolls of its own (`Roll` goes by the shot count, which a launch raises). Whom a burst there would reach is `StationTick.Crowd(point, reach, friendReach)`: the live hostiles within `reach` that no building shelters, and the operator's own side within `friendReach`, sheltered or not (its faction, its allies, the vehicle's riders and deck, the vehicle itself); the longer overload takes where the burst goes off (`StationTick.Landing(shell, from, point)`: on a roof over the point if one is in the shell's way, so a crowd under a roof counts none) and stops counting at `enough` hostiles or the first friend. A weapon that is for crowds says so in `Takes` (a lone hostile is then left to the operator's guns and is not its target). Its rounds come from the ammo store (`Ammo`, `TakeAmmo`); what it holds loaded and how far it is put away or opened are its own numbers in `Memory`, told to the display by `Look` (`WeaponLook.Loads`, `WeaponLook.Pose`). Tubes, salvoes, lead, dispersion and stowing are its own rules.
- **Lofted aim.** A weapon whose `Facts` gives an `Elevation` (its shell's, for one that launches shells) is aimed at that angle above level on its target's bearing instead of at the target (`WeaponAiming.Lofted`), so give its carriage an `Up` past it; it has no line of fire to check, and with a `MinRange` it takes no target nearer than that (level distance).
- **A pose of your own.** A weapon's `Pose` (`IWeaponPose`) is display code of yours, run for every frame its station is drawn in: it gets a number its behaviour gives (`WeaponLook.Pose`, between ticks) and the carriage's angles as drawn, and may change those angles, move everything of the carriage that moves (`WeaponPosing.Moving`, in the station's space) and draw parts of its own (`Draw`): a launcher that tilts up, sinks into its housing and shuts doors over itself, a barrel that recoils. It decides nothing of the simulation.
- **Your own weapon.** Implement `IVehicleWeapon`: `Facts` says each tick what it is like (range, shot speed, ready, its turn rate, its tolerance), `Work` does a tick after the station aimed (`WeaponTick`: whether it `Bears` (the station within its tolerance of the aim and the target within its own range), its `Muzzle` and `Forward`, the operator's `Skill`, `LineClear`, `Shoot` a bolt or count a shot of its own with `Fired`, `Ammo`/`TakeAmmo` from the ammo store, `ReloadXp`, `Launch` a shell, `CanBear` its target, `ToWorld` a point of its own space). Three more members have defaults: `Unworked` runs its memory down while nobody works its station (a spin), `Takes(tick, target)` says whether it would fire on a target (the shared choice takes only targets some weapon both bears on and takes: one that is for crowds takes only those), and `Look` tells the display its spin, its rate of fire, a number for its pose and how many rounds it holds loaded (`StationView.Looks`); with a `Mechanism` (`MechanismSoundDefinition`) a round is heard loading as that count rises and a motor hums while the pose's number moves. Name the items it uses in its `WeaponDefinition.Ammo`: only those (and the game's bolts) go into an ammo store. What it keeps between ticks goes in `Memory` (`WeaponDefinition.Memory` numbers, saved and hashed by the framework). It is simulation code: deterministic, its randomness from `WeaponTick.Roll` (the same for the same shot count), nothing of the display. One object serves every weapon of its definition.
- **Who it shoots at.** An operator has one target at a time, whatever it works: the stations it works on the default targeting (`WeaponTargeting.Game`) share one choice, made once a tick. It is the game's turret's choice in the operator's name (its senses, its squad's orders, the game's scores), taken from the hostiles at least one of those stations can bear on (in range and within its limits) with a weapon that takes them (`IVehicleWeapon.Takes`), the current target kept while one can. All of them aim at it; a station that can't bear on it turns to its stop and holds fire while the others shoot. Only when none can bear on anybody do they all follow the best hostile there is, without shooting. The player's ordered target comes first; while no station can bear on it, an operator firing at will shoots what it can meanwhile, one firing only when ordered waits. Different operators choose apart.
- **Your own choice of target.** `WeaponStationDefinition.Targeting` takes an `IWeaponTargeting` (`Choose(StationTick)`: a character's slot, -1 none) for that station alone: it chooses for itself and is left out of its operator's shared choice, which holds only among the operator's stations on the default. `StationTick.Reaches` is the game's range rule, `StationTick.CanBear` whether the station could bear on a character now (alive, in a weapon's range, within its limits and the weapon's tolerance).
- **Ammunition.** A weapon's items (`WeaponDefinition.Ammo`, a gun's `GunDefinition.Ammo`: record ids, in the order it takes them) come only from the vehicle's **ammo store**, never from what its operator carries or from the storage. Every component with weapon stations brings room to it (`ComponentDefinition.AmmoStore`, 4 by 4 cells by default; one without stations that sets it is a rack for ammunition), and so does a chassis with stations of its own (`VehicleDefinition.AmmoStore`). It is one grid however many bring room (`VehicleDefinition.AmmoGrid`): as wide as the widest, their heights added (a 4 by 4 and an 8 by 8 make 8 by 12). Taking such a component out shrinks it, and what no longer fits goes on the ground beside the vehicle; with the last one out it is gone and all of it goes there. It takes nothing but ammunition: the items a registered weapon names and the bolts the game's crossbows load; anything else the player drags in is refused, and what gets in another way is put out beside the vehicle at once. It is opened from the vehicle's menu (Ammo), weighs in the live load as storage does, is saved and hashed, and of a wreck's store only light units survive, as of its storage. Items are counted and used as the game does a crossbow's bolts: a shot is one of the item's charges (a crate of 1000 is an item whose record has 1000 `charges`), the item gone with its last, and an item without charges is one shot. A shot is taken from a started item first (an opened can is emptied before a fresh one is opened), the earliest kind of the list among them, else from the first kind of the list the store holds. A gun without its items does not shoot and is not counted as ready by the combat AI. The game's own turrets (`TurretWeapon`) need none unless given some. A component's tooltip names the items its weapons use (its own weapon's and those built into its stations).
- **Sound and flash.** A shot's `Sound` is the framework's synthesized gunshot for its `Calibre` (1 a heavy machine gun, less lighter and sharper, more a cannon's; with `Kind = ShotKind.Rocket` a rocket's whoosh), or your own voice (`ShotSoundDefinition.Voice`, an `IOneShot` made for each shot heard); `Flash` is a particle system played at the muzzle for `FlashSeconds`. One of the game's turrets has the game's own sound.
- **Recoil.** A weapon's `Recoil` (`RecoilDefinition`, null by default: none) shakes what carries it as drawn, from each shot its station's shot count shows: `Kick` (radians) throws its station's drawn aim, muzzle up and aside by up to `Shake` of it at random; `Push` (units) moves the vehicle's drawn body back along the barrel and `Tip` (radians) turns it as a push at the weapon's place would. Each kick is a swing that peaks after `KickSeconds` (the station) or `BodySeconds` (the body) and settles; a burst's or a ripple's kicks add up. Display only: neither saved nor hashed, it changes nothing of the simulation.
- **The player's say.** Each station with a weapon has a row in the vehicle's menu that switches its fire mode (`FireMode`): at will (the targets its operator would take, and the one it is ordered onto), only when ordered, or hold fire; the vehicle window's overview shows it. An attack order to an operator (a right click on somebody with the gunner selected) makes that character every station it works the target, and the operator stays in its seat; the order ends when the target is down or gone, the operator leaves, or a stop order. `SetFireMode` is the command; the console's `vehicle weapons <vehicle>` lists the stations and the ammo store (`ammo 2 items 1100 rounds in 8x8`), and with `vehicle-debug on` `vehicle stow <vehicle> <record> [count]` puts ammunition into the store (anything else into the storage).
- **Saves.** A station keeps its angles, fire mode, target, ordered target and its weapons' shots and numbers by its id (a component's: `<slot>/<station id>`). A save from before a station, or one whose station has other weapons by now, loads with that station new.

## What a vehicle can have
All of it is set on `VehicleDefinition` and the records it holds; their doc comments in `src/VehicleFramework/Vehicles/VehicleDefinition.cs` are the reference.

| What | Where | Notes |
|---|---|---|
| Components | `Slots`, `Resistance`, `Picture`, `PictureSize` | See [Components](#components): engines, tyres, bodies and other parts as items in slots, changed in the vehicle window |
| Kind of vehicle | `Medium` | `Ground` on `Wheels`, `Water` on a `Hull` (`WaterHull`), `Air` with a `Flight` definition: a helicopter's rotor, or `Flight.Gas` for an airship (level, pushed and turned by propellers, `RotorDrive`). A hull's screw and an airship's propeller push either way at once: asked to slow or go the other way, it is turned against the way it goes and stops it under power, astern `WaterHull.Astern` / `GasLift.Astern` (0.6) of its push ahead; a hull's `Braking` is only the least its brake gives (all it has with the engine stopped), and its speed astern follows from its push astern. A hull floats on the waves the game draws by its shape (`WaterHull.Form`, below): its `Size`, `Draft` and form decide how it rides them (a short, narrow, light hull rolls and leaves the crests, a long, wide one bridges them), and its screw pushes and brakes only as deep as it is in the water. See [Hulls](#hulls) |
| Handling | `Power`, `TopSpeed`, `Resistance`, `Braking`, `Drag`, `MaxSteer`, `CentreOfMass`, `Ground` | `Ground` is the tyres' grip and rolling on each kind of ground. An engine's top speed is worked out of its power (`TopSpeeds`): `TopSpeed` is a puller's pace for muscle power, and for a wheeled vehicle or a rotor craft that gives no `Resistance` it stands for the resistance its power makes it at. What resists it along its way is the larger of `Resistance` and `Drag`. Wheels that carry unequal parts of the weight say so (`WheelDefinition.Share`): their springs, brakes and drive are sized by it |
| Body | `Size`, `Boxes`, `Parts`, `MassSize` | `Boxes` are more solid boxes (a cabin, a sidecar; the ways planned keep clear of the widest); `Parts` are the meshes, and a part can move (`Motion`: steering wheel, propeller, fan). `MassSize` is the box the mass is spread over when that is not the main box |
| Two wheels | `Balance` | A vehicle on wheels in one line (a motorcycle), which needs only two: its rider keeps it upright and leans it into turns, its steering follows its lean, and pushed too far off its balance (`BalanceDefinition.Hold`) it tips; past `FallTilt` it is down, its riders thrown and hurt by its speed. It lies there until somebody takes a seat, which stands it up. Left by its rider it stays upright |
| Legs | `Walker` | A ground vehicle that walks instead of rolling (`WalkerDefinition`, experimental): no wheels, two or more legs (`LegDefinition`: a hip, a thigh and a shin with a knee that bends forward, backward or outward (`Knee`), an ankle and a sole) in groups that step in turn (`Group`: two legs in two groups walk as a biped, four in two diagonal pairs trot, four in four groups crawl one foot at a time; a leg stretched nearly straight steps out of its turn where more than two groups share the work; a foot whose step would end on a standing foot of the leg before or behind it is put down beside that one, unless that one leaves first). Legs that share a line or stand close round the body bound each other's steps: a foot goes no further ahead or behind than half the room to the next leg's foot of another group, and the walker turns no faster than its quickest steps keep its feet apart round it, so place the hips (or pick the groups) to leave room: fore and hind legs of one side in one group (a pace) never meet at all. A leg stands under its hip, or out from it by its `Splay` with its sole turned by `Toes` (a spider's stance: the body lower, the stride shorter, a knee that bends outward standing over the hip); `Lean` (1 by default) is how far the body leans into its pull and its run, less for one held level by legs fore and aft. It moves on rails, its gait procedural and graded by its speed, its body carried by its standing legs and following the ground's slope; its steps quicken with its speed so that a foot is always down, and from `RunFrom` to `RunFull` (units per second) it changes to a run, its body lower and its stride longer, each foot landing with its knee bent and pushing off far behind (an infinite `RunFrom` never runs); running, all its feet are in the air between steps for `Flight` of a step (0.2 by default; 0: a foot always down), and its steps quicken with its speed, so its legs keep up with the ground, down to `RunSeconds`, which sets its pace; running, a stepping foot is lifted higher by `RunLift` of the leg's length (0.1 by default), no higher than keeps its knee under its hip; left out, its step times (`StepSeconds`, `DoubleSeconds`, `RunSeconds`) and run speeds are those of any walker of its size, from its hips' height against gravity (a person's, scaled: a walker four times as tall steps twice as slowly and starts to run twice as fast); `Stomp` (0 to 1) is how a foot comes down, gliding in low or stomping straight down; a blow staggers it (it leans and steps to catch it) and costs it balance, as do tripping, landing a foot on rough or steep ground and a foot that finds nothing under it; its body goes no lower over a standing foot than its knees bend (`Fold`, a share of the legs' length), so a foot stepping over an edge whose ground is out of its leg's reach takes all its balance at once; down a slope it slows to what its steps reach and steps shorter, and its soles lie flat on ground up to `AnkleTilt` (30 degrees by default). With its balance gone (`KnockSpeed` is the change of speed that takes all of it, `Recovery` how much it gets back a second) it falls as physics has it: each leg becomes a thigh and a shin hinged at hip and knee, which turn only a little from where they were and never past straight, so it tumbles and comes to lie on its body and its legs without them swinging loose. Past `FallTilt` it is down; with its driver aboard, on ground level enough and not on its back it gets up by itself in `RiseSeconds` (4 by default; 0: never), else it lies until Recover stands it up. One with `Collapses` (for a low, wide stand) does not go over on level ground: its legs buckle and its body comes down on the ground between its feet; thrown over after all (off an edge), it falls as the others do. Its pace is what its stride makes running, or walking if it doesn't run (`WalkerDefinition.Pace`, a cap on the top speed its power gives, as a gearbox's on wheels), its power pays for slopes and the cost of walking first and what is left speeds it up, no harder than its `Acceleration`; the combat AI runs it backward from its pursuers at `BackShare` of its top speed (0.66 by default; its gait runs backward as it runs ahead); on four legs or more its combat AI kicks with one leg at a time while it stands (no setting); it turns on the spot, and its feet's grip and the cost of walking are its `Ground` (default `WalkerDynamics.Feet`). Each leg's `ThighMesh`, `ShinMesh` and `FootMesh` are drawn bent between the hip and the foot: the thigh's and the shin's origin at their top joint, hanging down their -y, the foot's at the ankle Its legs meet what is in their way: with `Impacts` set, a leg that swings into a character or a sole that comes down on one hurts it by its speed (a little by chance, more under the sole), knocks it out and throws it; a leg that meets another vehicle, or is driven into, pushes it off by the two masses and takes the same push against its balance, so a light vehicle is kicked aside, a heavy one trips the walker, and both take crash damage; a vehicle lighter than the weight a foot stands on it with is crushed under it. On four legs or more one leg's bad footing costs it no balance, two legs' half, three legs' is a fall. `Paced(speed)` sets its quickest step so that its gait carries it just that fast, `StepVoice` replaces the built-in footstep (heard on every step, louder and harder the faster it goes), and `WalkerDefinition.Feet` is the feet's grip to make a vehicle's own `Ground` from: its plans take slopes up to `AnkleTilt` where its feet's grip holds, it puts no foot up a face steeper than its feet hold and stops before one, and water up to its hips (only water over its whole body harms it). With its legs a component (a slot's function adding the `Walker`), a vehicle without them is one without wheels, lying on its body, and is lifted onto its legs when they go in. |
| Seats | `Seats` | Order of boarding, one driver; held in or open (`Secured`: an open seat's rider can be thrown out, struck over the side and strike back; a held one only shoots, and one who is down stays in a held seat where an open one loses it to a bump or a tilt), out of the weather (`Sheltered`, as `Secured` unless set), whether an animal may have it (`Animals`, an open seat unless set; an animal or one who is down drives nothing and works no weapon), pose (`Clip`, `MovingClip`), facing (`Yaw`), a forward lean (`Pitch`), a walking seat for carts (`Walks`). A gunner's seat is an ordinary one that a weapon station names as its operator's |
| Weapons | `Weapons` | Weapon stations, worked by a seat's rider or the driver: see [Weapons](#weapons) |
| Hand power | `VehiclePower.Manual` | Driven by the rider's strength: a kayak, a cart |
| Fuel | `FuelCapacity`, `FuelCargoCapacity`, `Burn`, `FuelUse`, `FuelShared` | See Fuel under [Components](#components): tanks and engines' burn, refuelled with fuel items, transport tanks; a component's `Fuel`, `FuelCargo`, `FuelShared`, `FuelUsed`, `FuelGives`, `FuelTakes` |
| Cargo | `Inventory`, `AmmoStore`, `DesignLoad` | Load changes how it drives and how deep a hull floats. The ammo store is apart from the storage: see Ammunition under [Weapons](#weapons). A big storage can be split into grids that each fit on a screen (`InventoryDefinition.Count`: that many grids of its width by height, each a menu row of its own, "Inventory 1", "Inventory 2"; its own container key, `VehicleInventories.Key(id, grid)`). `InventoryDefinition.Only` lists the only item records it takes (fuel cans in a tank rack): the framework puts nothing else in it, an item the player drags in that it does not take is refused, and one that gets in another way is put out on the ground beside the vehicle at once, where a component that does not belong in its slot goes. `StackMult` (1 or more) is how much more a cell holds: an item's own stack times it, or with `Stacks` off exactly that many of any item. When the vehicle is destroyed, some of its storage survives: every unit on its own, the lighter the likelier (60% for one that weighs nothing, none from 20 kg), thrown out onto the ground round the wreck |
| Skid steering | `Skid` | Steered by its sides' drive instead of turning wheels (a tracked vehicle): it turns on the spot, its driver and the planners know it, and every turn scrubs its wheels sideways (`SkidSteering.Scrub`). Keep the wheels on the ground no longer apart front to back than about twice their gauge, or it can't turn |
| Tracks | `WheelDefinition.Track` | A track unit drawn in a wheel's place: a frame that steers but does not roll, a belt of links running round its wheels. On the ground it is still a wheel. A long belt runs over several of the vehicle's wheels (`TrackWheel.Rides`) and bends with their suspension: those wheels are its physics, and need no mesh of their own |
| Decks and ramps | `Deck`, `Ramp`, `Mounts`, `WaterHull.RampRoughness` | People, vehicles and buildings carried on a vehicle; in the air the ramp stays up and the deck closed; a hull lowers its ramp only on calm water (near a coast, on a lake: `RampRoughness`, the waves' root mean square height in units, default 1) and stays calm while it is down |
| Damage | `Health`, `BreaksUnder`, `Crashes`, `Impacts`, `Blast` | When it breaks, what a crash does to it and its riders, what it does to those it hits, how it blows up |
| Lights and smoke | `Lights`, `Exhausts`, `Smoke`, `WreckFire` | Lamps lit at night with the driver in, each drawing its `Draw` units of electricity where the vehicle has a generator (0 for a lantern); smoke by the engine's kind |
| Sound | `EngineSound`, `Horn`, `Flight.Sound`, `BreakVoice`, `Blast.Voice` | An engine kind, your own tuning of the synthesizer (`Tone`), or your own sound, generated or recorded (`Voice`; `Samples`, `SampledEngine`). `DieselV6` to `DieselV12` are a truck's or a tank's V diesels (made for about 600 to 2800 rpm, not tuned by ear yet); `EngineTone.DieselV` makes one of another layout |
| Translations | `Translate` | Set it to your `context.Tr` and ship gettext catalogues; names are written in English |

Besides definitions:
- **Events.** `vehicles.AddListener(listener)` with an `IVehicleListener`: spawned, removed, boarded, left, damaged, broke, repaired, destroyed. A listener runs inside the simulation, so it must be deterministic, and your mod saves and hashes whatever it keeps.
- **Commands.** The records in `VehicleCommands.cs` (`SpawnVehicle`, `BoardOrder`, `RemoveVehicle` and others) are how anything, your mod included, acts on vehicles. `ShoveVehicle` is a blow (your mod's blast or ram): a change of the body's velocity, through its centre, or with `At` (a world point) where the blow lands, so that one under a side tips or rolls the vehicle. `FlightSteerOrder` is direct 3D steering for a crewed, flyable air vehicle (horizontal X/Z as a share of top speed, vertical Y as a share of climb or descent rate, optional `Yaw`): send an order every frame while steering (the hold is `VehicleRoute.SteerGap` of game time). While orders arrive the player flies with no terrain-clearance protection (wheels standing park it; a parked one takes off only on an upward steer); when orders stop or a zero steer arrives, the stock pilot resumes `Hover` or `Land`.
- **Blast effects.** `vehicles.AddBlastEffect(effect => ...)` is called on the display side for every vehicle explosion (`First` for its first blast, then its secondary ones) and shell burst, with its point (a burst on the water on the drawn surface, `Surface` the drawn water's height there), size and seed. Return `true` to replace the framework's fire, smoke and sparks with your own, `false` to add yours to them; the sound and the thrown debris stay. A hook that throws is logged and called no more.
- **Reading state.** The published `VehicleSnapshot`s (`VehicleViews`) on the display side, `VehicleSystem.View` inside the tick.

## Good to know
- Units are the game's: 10 to a metre, so speeds are in units per second (km/h divided by 0.36). Vehicle space is x across, y up, z forward, with the origin at the middle of the physics box. Seats are given by where the rider's feet go.
- Ids of vehicles and names of meshes, materials and textures share one namespace with the game and every other mod. Give yours a prefix of your own.
- A wheel's mesh is centred on its axle, which runs along x; `Mirrored` turns it for the other side. Give its `MeshSize` (the radius and the width it was modelled at) and it is drawn scaled to the wheel's `Radius` and `Width`, so one mesh serves wheels of every size; a track unit (not a long belt) is scaled the same way as a whole: its frame, wheels, belt and links, all modelled at the size `MeshSize` gives.
- A vehicle given bigger wheels by a component is lifted by what they add, so it does not start inside the ground. Wheels set wider than its boxes stand outside what the planners keep clear.
- The planners and the driver go by what a ground vehicle gets over, worked out of its definition: a step of most of its biggest wheel's radius, a ridge as high as its belly stands over its wheels' contact (measured over half its wheelbase), and an obstacle no lower than its tallest box. A big truck crosses rougher ground than a buggy and keeps out from under low branches; vehicles sent together plan for what all of them get over.
- Saves keep vehicles by their definition's id, with the component in each slot by its id. A vehicle whose mod is gone is dropped from the save when it loads; renaming an id loses the vehicles that had it, and a component whose id is gone leaves its slot empty.
- A component that changes the body (its boxes, its centre of mass, its wheels) changes it at once: the body is shaped again where it stands.
- Balance against what exists: MadBeep's vehicles are a reference for masses, powers and health.

## Hulls

A hull is a shape in the water, not a box on springs: the water presses on each of its faces below the surface (buoyancy where it lies
deep, more where a face drives into the water, a slam where it strikes the surface, a pull where it leaves it), and that floats it at its
draft, rights it, damps its bobbing within a few swings and lifts a raked bow driven into a wave. Water moved with it adds to its mass
(less along its length than across and up), so a big hull is slow to start, to stop and to roll. Its way along its length is resisted as
calm water resists it, and its keel holds it across.

Its speed is an outcome, not a figure you set or fit. The resistance comes from what the hull is (`HullDynamics.Resistance`): its
displacement (its mass), its waterline length and its form's `Entrance`, by two empirical laws of naval architecture, whichever needs the
less power. A displacing hull goes by the Admiralty relation (its power as its displacement to the ⅔ times its speed cubed) until near its
hull speed (2.43 √L knots, L its length in metres), where its resistance rises in a wall: more power then buys little. A light hull on a
big engine gets past the hump onto the plane, where Crouch's law takes over (its power as its weight times its speed squared). So give a
hull its real mass, what its drawn hull displaces at its `Draft` (a box's volume under the waterline times 0.4 to 0.8 by its fullness, in
tonnes of water), and its real power, and it makes what such a hull makes. Its `TopSpeed` is the outcome on calm water with its design load
and full power: it is shown and planned with, but nothing holds it there: lighter it makes more, laden less (`Vehicle.Attainable`, what
convoys and planners use), and in a sea its waves slow and throw it.

Its engine answers with a lag: its screw follows the throttle over its `Response` (by default the root of its design mass in tonnes, in
seconds: a skiff's second, a 600 t ship's 15 s), and to go astern it first comes back to idle and is shifted there. Its drivers plan its
stops for that (a heavy hull goes on for a while before its screw bites astern). With nothing driving it, a hull holds where it was left
(an anchor: a soft hold that lets it ride the waves, dragging if it is pushed far), and lets go when it is given an order.

| Field (`WaterHull`) | What to give it |
|---|---|
| `Draft` | How deep the body box's bottom floats at rest with its `DesignLoad` (units). The shape is scaled to float there with the design mass, so give the real draft, not a fudge: it sets how deep the screw lies and how the hull rides. |
| `Form` (`HullForm`) | The shape made over the body box: `Deadrise` (the bottom's rise from the keel, radians: 0 a flat skiff, barge or landing craft, 0.2 to 0.4 a deep V), `Entrance` (the share of the length over which it narrows to its stem: 0 a blunt pontoon or a ramp bow, 0.3 a boat, 0.5 a fine ship), `BowRise` (how far the bottom rises to the stem, a share of the box's height: 0.4 to 0.6 a skiff's or a landing craft's raked bow, 0.1 a ship's forefoot), `Transom` (the stern's width as a share of the beam: 1 square, 0.5 a ship's finer stern). Or a closed mesh of your own (`Vertices`, `Triangles`, counter-clockwise from outside), a few hundred triangles at most. A made hull is moved along its length so that it floats level. |
| `Screw`, `ScrewDiameter`, `ScrewPitch` | Where the screw is (the middle of the stern's bottom by default), its diameter (units; by default 0.7 of the draft, no less than 25 cm) and the speed it is pitched for (units a second; none by default: matched to any speed). A screw is a disc that throws water astern: its push from rest grows with its disc, and a small screw on a big engine wastes the power churning the water, pulls weakly from rest and reaches its speed slowly. A ship needs a screw of a metre or two. A pitched screw's push fades toward its pitch speed and is gone there: a tug's fine pitch runs out early, a racer's coarse one keeps pushing. A screw component changes these, not the hull's `Drag`. |
| `Drag` | A factor on the resistance its mass, length and form give (1 by default: an ordinary working hull of its form). Leave it at 1 for a hull; a component may scale it (a fouled bottom, a better-faired one), not a fit for a speed. |
| `Response` | Seconds its screw takes from idle to full (by default by its size, see above; a paddled hull's half a second). |
| `Astern`, `Braking` | The screw's push astern as a share of its push ahead, and the least its brake gives (all it has with its engine stopped). Its stops come from its screw turned astern and the water: a heavy hull plans them from far off. |
| `SideDrag`, `TurnRate`, `TurnLengths`, `Wash` | How hard its keel holds it across (`SideDrag`: 40 is a flat side's full drag on its length by its draft, 25 to 30 a boat's keel), and how fast it turns: by its way through the water, or by its screw's wash at low speed. Its rudder's moment and its inertia (with the water it moves) limit how fast a turn starts. |
| `SeaKeeping` | How fast its drivers take it through a rough sea (0.8 by default; 0: they never ease off for the sea). A hull driven by an order (a route, a convoy, a column) is navigated in a seaway as a ground vehicle is driven over rough ground: held under the speed at which the waves would throw it clear of the water, which goes as its waterline length times √(g/σ), σ the sea's roughness under it (`HullSea.Roughness`), times this, and eased off a step further each time it is thrown clear anyway (clear of the water for as long as a fall from a quarter of its length takes: a planing hull's hops off the crests are no throw), coming back up after a steady ride; never under 0.4 of what it makes (3 m/s at least). By default a 5 m skiff is free at the default wave scale and held to about 45 km/h in a storm (σ 1 m); a hull of 9 m or more is never held. Only the water under a hull is known, so its routes are not chosen by the sea. The player steering it by hand is never held. |

