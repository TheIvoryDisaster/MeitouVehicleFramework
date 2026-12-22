# VehicleFramework
A code mod for [MeitouClient](https://github.com/VlcekM/MeitouClient) (an open reimplementation of Kenshi's engine) that adds vehicle framework to the game. It has no vehicles of its own: it is the base other mods build theirs on. A vehicle mod declares `VehicleFramework` as a dependency, describes each vehicle as a `VehicleDefinition` (body, wheels or hull or rotor, seats, slots for its components) and registers it; the framework does the rest.

<p align="center"><img src="workshop/preview.png" alt="Meitou Vehicle Framework" width="320"></p>

```csharp
public void Initialize(ModContext context) =>
    context.Dependency<VehicleFrameworkMod>(VehicleFrameworkMod.Id).AddVehicle(definition);
```

Originally developed for [the MadBeep mod](https://github.com/deseven/MeitouMadBeep).

## Features
### Vehicles
- Ground vehicles: wheels with suspension and tyre grip on their own physics, ground types, slopes, tyre and belt tracks on soft ground (and a walker's footprints); tracked vehicles that steer by their tracks and turn on the spot; motorcycles that their riders balance, that lean into turns and can fall; walkers on two or more legs (experimental): walking, trotting or crawling and running procedurally and following the ground smoothly, staggered by blows and falling, their legs giving way, when hit too hard or losing their footing, their legs crushing who and what gets under them and kicking or tripping over other vehicles, wading through water up to their hips, heard at every step and getting up after a fall with their driver aboard
- Water vehicles: hulls with draft, drag and load riding the waves the game draws (a light boat thrown about, a ship steady; the graphics' wave scale is the sea's strength), wakes, a world-wide depth chart to find the way; the screw turns astern at once to stop or back, with no braking first, and does nothing out of the water; a hull's ramp goes down only on calm water (near a coast, on a lake), not on the open sea; sent by an order, a fast boat eases off in a sea rough enough to throw it clear of the water (steered by hand, it does not); a big hull turns slowly on a few of its lengths, a small boat quickly, by its rudder against the water; a hull with anchors drops and weighs them by its driver's order (each at its own moment, falling to the bed and digging in) and lies on their chains as on a short leash, steadier on the waves; dropped under way, the ship sails on as it was until the anchor bites the bed; at a crawl it then lies back gently on its chain, but faster the chain snatches taut: a light boat is stopped in a fraction of a second, its bow hauled down and round and its stern kicked up, hard enough to throw those standing on deck and even capsize it, a big ship less by its mass, its anchor dragging if it holds less than the snatch; nothing else holds a hull in place, and one nothing drives drifts with the sea; it takes no move order once an anchor holds (nor does its group), and its ramp goes down only at anchor or aground
- Air vehicles: helicopters with rotors and airships on gas, lift against weight, landing and hovering, emergency landings; a helicopter pitches back hard to stop, an airship turns its propeller astern
- Hand-pushed and pulled ones (carts, rickshaws) through walking seats

### Driving
- Move orders as for any character: the vehicle plans its way round terrain, buildings and water and follows it
- Settings of the vehicle's own, whoever drives it, saved with it: how fast orders take it (all it makes, half or a quarter; direct control is never held back), the height an air vehicle flies at (10 to 50 m over the ground, 30 m to begin with) and what its crew does when it is attacked
- A toolbar for the vehicles the selected characters drive (in the game's Meitou interface): speed limit, flying height, landing or hovering, combat AI, anchors, ramps, lights, and a stop while an order is under way. An icon shows how the first vehicle is set and is marked where the others differ; a click sets the next state on all of them, a right click the previous one. In the old interface, or with the toolbar hidden in HUD Edit Mode, the same is in the vehicle's right-click menu, and vehicles go by their drivers' speed selector instead
- Direct control with a held button; a vehicle backs to a point behind it within its own length (no less than 10 m)
- A ship's helm by zones round its hull, scaled with it, for an order and for direct control alike: a point beside it is slid to sideways with its heading kept (with side thrusters fitted), one close astern is backed to, any other is steered to (far astern it comes round); slid against a shore or a pier, it stays there with its side against it, ready to lower a side ramp
- Ships move by forces where they act: every screw pushes at its place and has its rudder, a twin-screw ship turns on the spot, side thrusters (a component) slide it sideways; a big ship gathers way, turns and stops slowly, as one does
- A ship that runs aground under an order tries to work itself off; if it can't, its order ends and you are told it ran aground
- Convoys: columns on the ground and at sea, wedges in the air. Vehicles sent by one order go together, no faster than the slowest of them at its own speed limit. Vehicles parked close together set off one at a time, and a ground column's leader waits until all are out and closed up; a column keeps the pace its least stable member holds, and one near its spot parks without waiting for the last. While a driver is on its way under an order its riders stay aboard; all the vehicles of one order stop when one of them can't go on (out of fuel, stuck, broken, its driver lost or a rider thrown off)
- Drivers slow for what would tip their vehicle over: bends, ground tilted across their way and crests, and a vehicle that tips easily is not sent along a slope it could roll on
- Ground vehicles keep clear of each other under way, on any order: they keep behind one going their way and overtake a slow one, give way at crossings, pass one coming head on, and steer or find their way round one standing in their way; several sent to one point each park on a spot of their own
- Decks and ramps: vehicles and characters carried on other vehicles, buildings on a deck; ramps at the back, the front or the sides, several on one vehicle, each lowered on its own; decks of several levels joined by slopes, walked and driven on all of them; cars ordered aboard take their turn at the ramp and park apart, turned round to face the way out where the deck has room, and drive off nose first by the ramp that leads to their goal (a car stays aboard, with the reason, where the bank past the ramp is too steep for it)

### Crew and cargo
- Seats for drivers, passengers and gunners, seats held as jobs (a seat picked with Shift held, as the game's jobs are given)
- The water takes whoever sits in an open seat or stands on a deck once it covers them to the chest or the waist (a boat swamped, capsized or sunk, a car driven into deep water): they come loose as ragdolls, moving as they were, and the water does the rest; spray and wet feet take nobody, and a cabin keeps its riders
- The injured carried out: a character carrying somebody, a person or an animal, awake or not, puts it in a seat from the vehicle's menu (Put in); one who is down stays seated (in an open seat only until a hard bump or a steep tilt) and may come to on the way
- Animals ride in the seats that take them (open ones by default) and drive nothing; a closed seat keeps the weather off its rider
- Inventory (a big one split into several grids, each opened on its own), weight and load that change how a vehicle drives
- Components: a vehicle is a chassis with slots, and its engine, tyres, bodies and other parts are real items installed in them, each with a weight and a size; a vehicle missing a part it needs does not drive, nor does one whose engine is too weak for what is fitted (it says which), and one part fits every vehicle with such a slot (a part's tooltip names them, with its figures: power, seats, storage, ammo store, the ammunition its weapons use and what it changes). A part may have slots of its own (an engine's upgrades), which go with it. A gearbox caps a ground vehicle's top speed and sets how hard it pulls from rest and up a slope. The vehicle's window shows whether its power or its gearbox limits its top speed. Parts are changed by drag and drop in the vehicle's window

### Weapons
- Weapon stations worked by a gunner's seat or by the driver: mounts that take a gun or one of the game's turrets as a part (a plain seat without one), and arms that carry several guns and aim them together (turning and tilting as a turret does); each turns only as far as its carriage lets it, and a target in its dead zone is not shot at
- One target per gunner: a gunner (or a driver) working several stations aims them all at one target, chosen among those at least one of them can reach; a station that can't reach it waits at its stop while the others fire
- Guns of the framework's that shoot the game's bolts in their gunner's name (its Turrets skill and XP, its crimes), with their own synthesized shot sound and muzzle flash, using ammunition from the vehicle's ammo store (first from what the gunner carries, where its seat is one it loads its weapons from): one grid opened from its menu (Inventory), which every part with weapon mounts adds room to (it shrinks when one is taken out, spilling what no longer fits) and which takes only ammunition (the guns' rounds and the game's crossbow bolts; the game's turrets use the bolts a mod gives them, none by default); a started can of rounds is emptied before a fresh one is opened
- Gun accuracy by the gunner's Turrets skill alone: a novice's shots scatter by the gun's deviation, a master's only by the gun's own small spread; fast guns fire every shot they owe however short their interval
- Gatling guns: they spin up while they have a target in reach and fire only at full spin, their barrels turning with the spin and one continuous synthesized whine and buzz instead of a shot each
- Shells for a mod's launchers, mortars and the like: they fly a true arc and burst on the ground or on the building in their way as small explosions that kill at the centre, wound further out and throw people, friend or foe; buildings shelter whoever is inside or behind them and take no damage; such a weapon can count the hostiles and its own side round its aim before it fires, and loads from the ammo store
- Two switches for every weapon in the vehicle's window: armed (off, it is out of use, draws nothing and its gunner is a plain passenger) and fire at will (off, it shoots only at what its gunner is ordered to attack); an attack order to a gunner makes its target the station's, and the gunner stays in its seat

### Damage
- Crashes, hitting characters, fights round and against a vehicle
- A combat AI for crews: a vehicle attacked with no order of the player's left fights on its own (a heavy, stable one runs the crowd down and backs over a pack that chases it, others keep their guns' range, a walker with working guns runs backward from its pursuers shooting them, a little faster than they come, then turns to face what is left and stands still to fire until the area is clear, and breaks out of a ring through its thinnest side; one too slow to outrun them walks over those at its feet, and one on four legs or more kicks those beside it, one without a gun, or a walker without ammunition, keeps out of the way), never leaving its group; an order given before the fight is driven to its end first, and the player's order always comes first. A vehicle can be told to only keep out of the way, or to do nothing at all: its riders then stay in their seats, and its gunners shoot on. Vehicles sent together fight together, keep off each other's ways and drive back to their places when it is over
- An optional casualty counter: started with the environment variable `MEITOU_VF_CASUALTIES_REPORT=1`, the game shows "Casualties: X" at the top of the screen while the player's vehicles fight, the enemies knocked out or killed within about 150 m of them, whoever did it; it stays a few seconds after the fight and fades out
- Health, breaking down, repairs (the game's Engineer job included, given by Repair chosen with Shift held), explosions and wrecks; a destroyed vehicle's cargo is mostly lost, but some light goods are thrown out and lie round the wreck

### Look and sound
- Synthesized engine, rotor, horn, break, explosion, gunshot, Gatling and rocket sounds, no samples needed
- Lights, navigation lights (a ship's red and green sidelights and white masthead and stern lights, each seen within its arc, lit at night while it is crewed), exhaust smoke, wakes, bow spray at speed, foam and spray where waves break on hulls, white water churned up beside working side thrusters, debris
- Fuel: tanks and engines that burn by the power they give, refuelled with the game's fuel from the vehicle's menu or by the Refuelling job (Refuel with Shift held), from what the worker carries, the vehicle's storage or another vehicle standing near, one worker a vehicle (a big vessel with several built-in tanks takes one a tank); a can is poured by the litre and keeps what is left in it, used up charge by charge as a kit is (a unit holds 40 litres in 10 charges, about what the game's small generator burns in 220 minutes, as a real one of its size would); a vehicle out of fuel doesn't start, and a helicopter that runs dry in the air comes down. Each tank keeps its fuel in its item, so a tank taken out or moved to another vehicle keeps what it holds. Transport tanks carry fuel a vehicle's engine doesn't burn, refuelled like any tank. Each tank has switches: Use (the engine burns its fuel; regular tanks only), Gives (workers may take its fuel for other tanks) and Takes (workers refuel it); a vehicle runs dry when the tanks it uses are empty; with both on, as on a fuel truck's tank, it is a source that is filled only with spare fuel once no other vehicle near needs any, and never from another such tank. Refuel covers a vehicle's tanks and then its transport tank, and says why when it can't. The vehicle's window shows how much is left, what it burns and how long that lasts, and each tank with its switches (a vessel's built-in tanks by name with their own switches, drawn together so a pair stays in trim)
- Electricity: a running engine's generator powers the lamps, the worked weapon stations and the buildings on a deck at the cost of some drive power, generators and batteries built on the deck add their own; what it can't supply is switched off, lamps last, and the vehicle's window shows it. Only the driver starts and stops the engine, and one left running stays so
- A vehicle's own menu, with a small window to pick a seat in (who sits where and whose job a seat is, by their portraits) and one to pick an inventory in, and its own window with tabs (its figures; its weapons, each with its status, its ammunition and its switches; its inventories; a picture of the vehicle with its slots), translated into the game's languages
- The state of the driven vehicles on the HUD (in the Meitou interface): name, driver, health with a mark where the vehicle breaks down, fuel and ammunition, and a button that opens the vehicle's window; compact, a line each with the driver's name and percentages
- HUD Edit Mode has options for both panels: vertical or horizontal, and for the vehicles' state also compact and frameless; the settings' Mods page has them too
- A vehicle's inventories open from any distance; items go in and out within 10 m of it or from its seats
- The routes of the vehicles under way drawn on the world map

### For mod authors
- Events for what happens to a vehicle (spawned, boarded, damaged, broken, destroyed and so on)
- Per-seat poses and facing, parts that move with the steering, the throttle, the ramp or the engine
- Your own engine tunings and your own sounds, generated or recorded
- Translations of your vehicles' names through your mod's own catalogues
- Console commands and debug menu rows to spawn, inspect and test vehicles
- Route, sea and flight traces with tools that draw them (`tools/`)
- Engine sounds rendered to WAV files without the game (`tools/EngineSound`)

## Building
You'll need the [.NET 11 SDK](https://dotnet.microsoft.com/download), a checkout of [MeitouClient](https://github.com/VlcekM/MeitouClient) next to this folder built in Release (`dotnet build -c Release`) and a Kenshi install.

- `./build.sh` - builds the mod, installs it into `$KENSHI_PATH/mods/VehicleFramework/` and enables it in `data/mods.cfg`.
- `./build.sh build` - builds only.
- `./build.sh test` - builds and runs the tests.
- `./build.sh release` - builds, runs the tests and writes a distributable zip to `dist/`.

Environment variables with their defaults are listed at the top of `build.sh` (`KENSHI_PATH`, `MEITOU_REPO`, `MEITOU_GAME_DIR`). Build the engine again after it changes: the mod compiles against its assemblies.

## Making a vehicle mod
See [USING_FRAMEWORK.md](USING_FRAMEWORK.md): a quick start with the smallest mod that adds a car, and an overview of what a vehicle can have.

## Roadmap
See [ROADMAP.md](ROADMAP.md) for what is done and what comes next.

## Contributing
See [CONTRIBUTING.md](CONTRIBUTING.md). The engine sound generator is a port of [enginesound](https://github.com/DasEtwas/enginesound) (MIT, [notices](mod/THIRD_PARTY_NOTICES.md)).
