# Meitou Vehicle Framework
**Tech preview.** Vehicles for Kenshi: cars, boats and helicopters that drive, float and fly, carry crews and cargo, break down and blow up.

**This is a code mod for Meitou, the open reimplementation of Kenshi's engine. It does nothing in the original game.**

The framework has no vehicles of its own: it is the base that vehicle mods are built on. To get something to drive, subscribe to a vehicle mod such as [Mad Beep](https://steamcommunity.com/sharedfiles/filedetails/?id=3851326964).

## What it does
- Ground, water and air vehicles, each with its own physics, motorcycles that lean and fall among them, and walking machines on legs (experimental) that crush who gets under their feet and kick or trip over other vehicles
- Move orders with pathfinding and convoys, or direct control with a held right button
- Ground vehicles keep clear of each other: they keep behind, overtake, give way at crossings and steer round one standing in their way; parked close together they set off one at a time, and drivers slow for what would tip them over and keep off slopes they could roll on
- Seats for drivers, passengers and turret gunners; seats can be given as jobs (Shift with a seat's row)
- Turret mounts that take any turret as a part, and electricity: the engine's generator powers lamps, turrets and the buildings on a deck, at the cost of some drive power
- The injured and animals can be carried to a seat and driven away; closed seats keep the weather out
- Decks and ramps that carry characters, other vehicles and buildings; chests, turrets, beds, chairs and lights built on a deck work under way
- Cargo, and vehicles built from parts that are real items
- Fuel that runs out: refuelled with the game's fuel cans by order or the Refuelling job (Shift with Refuel), from what the worker carries, the vehicle's storage or another vehicle near, a can poured by the litre and keeping what is left; tanks that keep their fuel when moved to another vehicle; transport tanks that workers refuel other vehicles from, and switches on each tank: whether the engine uses it, whether workers may take its fuel and whether they refuel it; a helicopter that runs dry comes down
- A combat AI for crews: a vehicle attacked with no order of the player's left fights on its own and with the vehicles sent with it, keeping off their ways and never leaving its group; the player's order always comes first
- Crashes, damage, repairs through the Engineer job, explosions and wrecks; some of a destroyed vehicle's light cargo survives, thrown out round the wreck
- Synthesized engine sounds, lights, smoke, wakes, tyre tracks and walkers' footprints

## Limitations of the preview
- Vehicles are not part of the world yet: they come from the console (`vehicle-spawn`, with a mod's templates: `vehicle-spawn <vehicle>:<template>`; `vehicle-clone` copies one, `vehicle-template` refits one) or the debug menu (F10)
- NPCs can't use vehicles and have no good weapons against them

## Feedback
Feedback is very welcome: in the comments here, in the repository's issues or on the MeitouClient Discord.

Source and documentation for mod authors: https://github.com/deseven/MeitouVehicleFramework
