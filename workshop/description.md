# Meitou Vehicle Framework
**Tech preview.** Vehicles for Kenshi: cars, boats and helicopters that drive, float and fly, carry crews and cargo, break down and blow up.

**This is a code mod for Meitou, the open reimplementation of Kenshi's engine. It does nothing in the original game.**

The framework has no vehicles of its own: it is the base that vehicle mods are built on. To get something to drive, subscribe to a vehicle mod such as [Mad Beep](https://steamcommunity.com/sharedfiles/filedetails/?id=3851326964).

## What it does
- Ground, water and air vehicles, each with its own physics, motorcycles that lean and fall among them, and walking machines on legs (experimental) that crush who gets under their feet and kick or trip over other vehicles
- Move orders with pathfinding and convoys that keep together, or direct control with a held right button
- Settings of each vehicle's own, whoever drives it: how fast orders take it (all it makes, half, a quarter), how high an aircraft flies (10 to 50 m), and whether its crew fights, only keeps out of the way or does nothing when attacked
- A toolbar and a HUD for the vehicles you have selected, in the Meitou interface: one click sets speed, height, landing, combat AI, anchors, ramps and lights for all of them or stops them, and bars or, in the compact look, percentages show their health, fuel and ammunition. Both can be moved, laid out vertically or horizontally and hidden in HUD Edit Mode. In the old interface, or with the toolbar hidden, the settings are in the vehicle's right-click menu
- Ships handle by zones round the hull: click beside one with side thrusters and it slides there sideways (into a berth, against a shore for its side ramp), close astern and it backs, anywhere else and it steers there
- Ships move by forces where they act: each screw with its rudder, twin screws turning on the spot, side thrusters sliding it sideways; a ship that runs aground tries to work itself off, else stops and tells you
- Boats ride the waves the game draws: a light boat is thrown about and leaves the crests, a ship lies steady, a screw out of the water does nothing; the graphics' wave scale is the sea's strength, and boats lie calm with a ramp down, while boarded and beside piers; a ramp goes down only on calm water near a coast or on a lake, not on the open sea; a fast boat sent by an order eases off in a storm instead of flying off the crests (steered by hand, it is yours to risk); a big ship turns slowly and wide, a small boat quickly; big ships drop their anchors from the driver's right-click menu to the bed and lie on their chains, steadier on the waves, and lower their ramps only at anchor or aground; drop one at full speed and the ship sails on until the anchor bites, then the chain snatches taut: a light boat is wrenched to a stop, bow down and round and stern up, throwing those standing on deck and maybe capsizing, a big ship less so; nothing else holds a boat in place, and left alone it drifts with the sea
- Ground vehicles keep clear of each other: they keep behind, overtake, give way at crossings and steer round one standing in their way; parked close together they set off one at a time, and drivers slow for what would tip them over and keep off slopes they could roll on
- Seats for drivers, passengers and gunners; seats can be given as jobs (Shift while picking a seat)
- Weapon stations: mounts that take a gun or one of the game's turrets as a part and arms that carry several guns (turret-like, a mech's arm aiming at its elbow), worked by a gunner or the driver who has one target at a time, chosen among those its stations can reach, each weapon with two switches in the vehicle's window (armed, fire at will); an attack order to a gunner makes its target the station's; guns take their rounds from the vehicle's ammo store (first from what the gunner carries, where its seat is one it loads its weapons from), one grid that every part with weapon mounts adds room to and that takes only ammunition
- Guns aimed by the gunner's Turrets skill, Gatling guns that spin up, and shells for a mod's launchers that fly an arc and burst as small explosions, on roofs and walls too; buildings shelter whoever is inside or behind them
- Electricity: the engine's generator powers lamps, weapons and the buildings on a deck, at the cost of some drive power
- The injured and animals can be carried to a seat and driven away; closed seats keep the weather out
- Decks and ramps that carry characters, other vehicles and buildings; chests, turrets, beds, chairs and lights built on a deck work under way; ramps at the back, the front or the sides, each lowered on its own, and decks of several levels joined by slopes; cars take their turn at the ramp, turn round on the deck where there is room and drive off nose first
- Cargo, and vehicles built from parts that are real items
- A window for every vehicle: its figures, its weapons with their status and switches, its inventories (opened from any distance, items moved within 10 m of it), and a picture of it with its parts
- Fuel that runs out: refuelled with the game's fuel cans by order or the Refuelling job (Shift with Refuel), from what the worker carries, the vehicle's storage or another vehicle near, a can poured by the litre and keeping what is left; tanks that keep their fuel when moved to another vehicle; transport tanks that workers refuel other vehicles from, and switches on each tank: whether the engine uses it, whether workers may take its fuel and whether they refuel it; a helicopter that runs dry comes down
- A combat AI for crews: a vehicle attacked with no order of the player's left fights on its own and with the vehicles sent with it (a walker with working guns runs backward from its pursuers shooting them, a little faster than they come, then turns to face what is left and stands still to fire until the area is clear, and breaks out of a ring through its thinnest side; one too slow to outrun them walks over those at its feet, and one on four legs or more kicks those beside it; one with no gun or ammunition keeps out of the way), keeping off their ways and never leaving its group; the player's order always comes first
- An optional casualty counter over the vehicles' fights: start the game with the environment variable `MEITOU_VF_CASUALTIES_REPORT=1`
- The water takes whoever sits in an open seat or stands on a deck once it covers them to the chest: they float off as ragdolls with the motion they had (a swamped or capsized boat, a car driven into deep water); spray and wet feet take nobody, a cabin keeps its riders
- Crashes, damage, repairs through the Engineer job, explosions and wrecks; some of a destroyed vehicle's light cargo survives, thrown out round the wreck
- Synthesized engine, gunshot, Gatling and rocket sounds, lights and navigation lights, smoke, wakes, bow spray at speed, foam and spray from waves breaking on hulls, churn beside working side thrusters, tyre tracks and walkers' footprints

## Limitations of the preview
- Vehicles are not part of the world yet: they come from the console (`vehicle-spawn`, with a mod's templates: `vehicle-spawn <vehicle>:<template>`; `vehicle-clone` copies one, `vehicle-template` refits one) or the debug menu (F10)
- NPCs can't use vehicles and have no good weapons against them

## Feedback
Feedback is very welcome: in the comments here, in the repository's issues or on the MeitouClient Discord.

Source and documentation for mod authors: https://github.com/deseven/MeitouVehicleFramework
