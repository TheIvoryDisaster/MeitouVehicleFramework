# Roadmap
Where the framework is and where it is going. The phases are an order of work, not dates.

## Phase I: the vehicles themselves (completed)
- Three physics models: ground vehicles on wheels or tracks (steered by their wheels or by their sides' drive, turning on the spot; on two wheels, balanced by their riders), water vehicles on hulls, air vehicles on rotors or gas
- Direct control (including 3D flight steering, `FlightSteerOrder`), move orders with global pathfinding, formations (columns on the ground and at sea, wedges in the air) and obstacle avoidance
- Two means of propulsion: combustion engines and muscle power (paddled, pushed and pulled vehicles, driven by their crew's strength)
- Seats and crew: drivers, passengers, gunners, walking seats for those who push or pull; animals and those who are down as passengers, put in by whoever carries them; seats out of the weather
- Vehicle jobs for the characters: a seat held as a job, repairs through the Engineer job
- Carrier decks and ramps: characters, other vehicles and buildable objects carried on a vehicle
- Cargo: inventories (one grid or several), and weight that changes how a vehicle drives, floats and flies; some of a destroyed vehicle's cargo thrown out round its wreck
- Damage: crashes, running characters over, fights round and against a vehicle, broken and destroyed states, repairs, explosions and wrecks
- Sound and effects: synthesized engines, rotors, horns, breakdowns and explosions; lights and navigation lights, exhaust smoke, wakes, bow spray at speed, foam and spray from waves breaking on hulls, tyre tracks and walkers' footprints; hulls riding the waves (calmer near the shore, piers and other hulls), their engines racing with the screw out of the water
- Interface: a vehicle's menu and window, translated into nine languages; the routes of the vehicles under way on the world map
- Saving and loading
- For mod authors: definitions for everything above, events, moving parts, own engine tunings and own sounds, translations of a mod's texts, console and debug tools, traces with plots (see [USING_FRAMEWORK.md](USING_FRAMEWORK.md))
- A test suite that runs without the game

## Phase II: what makes them run and fight (in progress)
- More vehicle types and driving models: walkers on legs, an experimental hybrid model (done)
- Electricity and fuel systems (done)
- More engine types and energy sources beyond combustion and muscle
- Combat AI: crews that use their vehicle in a fight on their own once it has no order (running the crowd down, backing over a pack on its tail, keeping range, bringing turrets to bear, a walker keeping its pursuers in front (running backward from them while it fires, paced a little faster than they come, standing until the area is clear, breaking out of a ring through its thinnest side, trampling those at its feet when too slow to outrun them and kicking those beside it on four legs or more; next: a group's walkers), keeping out of the way when it can't fight; pulling out stays the player's order)
- Groups on the move: setting off from a cluster one at a time, ground columns that form up before they go and keep the pace of their least stable member, vehicles keeping clear of each other (done); a convoy that fights as one (in progress: one group in and out of the fight, kept together by a soft leash and back to its places after it); next: a tipped vehicle righted by its crew, a tippy vehicle braking before a steep slope rather than on it
- Modular vehicles built from in-game items (done)
- Bigger carriers: several ramps on one vehicle (back, front and sides, each lowered on its own) and decks of several levels joined by slopes (in progress: needs testing in the game)
- Top speeds as figures, not limits (done): what a vehicle makes in ideal conditions, shown as such; on the ground and in the air its power against what resists it sets its speed (faster light, slower laden, past it downhill), only real limits hold it (a gearbox's redline, a puller's pace, a walker's legs), and groups and pilots go by what each makes now
- Hulls on real waves: they float in the simulation on the water the game draws (heave, pitch and roll of their own, a screw out of the water neither pushes nor brakes), calm with a ramp down (lowered only on calm water: near a coast, on a lake), while boarded and beside piers and other hulls (in progress: tuning in play)
- A hull's water model (in progress): its shape clipped at the water (Kerner's), added mass, a screw by its disc, calm-water resistance from its mass, length and form (Admiralty and Crouch), its top speed an outcome nothing enforces, a screw that follows the throttle over its response and reverses through idle; its stops planned for that so its bow stops at its goal; its navigation in a seaway (held under the speed its sea would throw it clear at, by its length, and easing off when thrown; tuning in play); its motion in the water's plane as one body under forces at their places (every screw at its own place, a rudder behind each in its way and race, side thrusters from a component, the water's hold across and on the turn by Clarke and cross-flow: a big hull gathers way, turns and stops slowly on a few of its lengths, two screws or thrusters turn it on the spot, thrusters slide it sideways); a hull aground under an order worked off for a bounded time, else its order ended with the reason (in progress: needs testing on a rough sea in the game); parked at its draft and level; a helmsman by zones round the hull for orders and direct control (slid sideways on its thrusters to a point beside it, backed to one close astern, steered to any other; in progress: needs testing in the game). Open: tuning in play
- Vehicle weapons: weapon stations worked by a gunner or the driver (mounts and arms with carriages and dead zones; an operator's stations share one target they can bear on), the game's turrets and the framework's own guns as parts, weapons of a mod's own, ammunition from the vehicle's ammo store (one grid that the weapon parts add room to, ammunition only; the game's turrets use the bolts a mod gives them, one a harpoon, and a part's tooltip names its ammunition), fire modes and attack orders, synthesized shots, guns' accuracy by Turrets skill, Gatling guns (spin-up, rates past the tick, spinning barrels, a continuous sound), recoil as drawn (a station's aim kicked, the body pushed and tipped), shells that fly an arc and burst (on buildings too, which shelter people) for a mod's own launching weapons on a lofted aim, with the count of hostiles and friends round a point (in progress: needs testing in the game); next: a job that restocks the store as the refuelling one fills the tanks, the combat AI using several stations of a vehicle together, more kinds of fire (bursts)

## Phase III: a place in the world
- Integration with the game world: vehicles as a part of it, not only something spawned from the console
- Ways to get a vehicle and to refit it: building or buying, and parts for upgrades as things to find, make or pay for
- Vehicles of the world's factions: NPC crews, patrols and convoys
- General polishing

## Later, not planned yet
- More kinds of vehicles: amphibious, fixed-wing. Each needs clean transitions between media or a physics model of its own.
- Poses of a mod's own for those who walk with a vehicle (hands on a cart's bar): needs support from the engine.
- Particle effects of a mod's own for exhaust and wakes (explosions already take a mod's own, `AddBlastEffect`).
