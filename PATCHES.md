# Harmony patches

The framework patches the engine only where the engine has no mod API for what it needs. Each patch is listed here: what it patches, why, how it fails safe, and how the engine could offer the same thing as a generic mod API, so the patch can be dropped. The rules for adding one are in [CONTRIBUTING.md](CONTRIBUTING.md).

## Foliage posts

**Code:** `src/VehicleFramework/Vehicles/FoliagePosts.cs`, installed from `VehicleFrameworkMod.Initialize`.

**Why.** The vehicles' scene holds the foliage (`StaticTiles.IncludeFoliage`). A foliage object with a `navmesh cutter` and no collision file (most trees, many stones) is built there by the engine as a thin eight-sided post up to its object's top. What flies looks down for what stands under it and ahead of it, and a post is too thin for those looks to find: a pilot needs to know where the posts are and how tall, before the scene's tile is built, and for zones nobody placed yet. The engine's foliage (`FoliageWorld`) is not reachable from a mod's context, and its obstacles (`FoliageObstacles`) are internal.

**What.** A postfix on `FoliageWorld.Zone` (public, Meitou.Data) notes, once per zone, the place and the top of each object that has a cutter and no collision (the record's `collision` path empty, `navmesh cutter` positive): its mesh's bounds, read once per mesh (`OgreMeshReader.TryReadBounds`, else the whole file: its stored box or the box round its triangles, as most of the game's rock meshes stop the quick walk), their corners turned and scaled as the instance is placed, the highest over its position (at least 1 unit, as the engine's own post). The same postfix keeps the foliage it ran for, so the pilots can ask it for a zone ahead that nobody placed yet (`FoliagePosts.Scout`, one zone every 15 ticks through the public `Zone`). Nothing of the engine's is changed: its posts, its navmesh carvers and the ragdolls are its own.

**Safety.** `FoliageWorld.Zone(ZoneCoordinate)` returning a `FoliageZone` and `FoliageWorld._install` (the `GameInstall`, for the meshes' files) are looked up by name and checked before patching; Harmony's patch info is checked after. Any mismatch or exception logs `the pilots do not know the foliage's posts: <reason>` and nothing is noted: what flies then goes by the scene alone (it may come too near a thin tree). An object whose mesh is not read is left out; a fault inside the postfix or a scouting turns both off for the session (`the foliage posts patch failed and is off`). `the foliage posts patch runs.` is logged on the first zone noted. Deterministic: the tops come from the game's files and the positions, and a pilot reads only zones it asked about itself, the same in every run.

**Observed** (2026-12-07, macOS): the patch applies and runs with the engine building its own posts. A helicopter sent to land on a tree's foot refused that point for its trunk and came down 20 m off, clear of the next trunk; one flown 10 km to a point among 50 m trees climbed over them (the trees' tops in its trace), refused 23 points for trunks and landed in a clearing, unhurt.

**Engine integration (proposal).** A read-only view of the placed foliage for mods' simulation code: the solid objects of a zone (position, cutter, top, as `FoliageObstacles` already has them with `PostTop`), asked by zone or by a circle, placed on demand. Inert without a mod using it.

## Reach of a vehicle's inventories

**Code:** `src/VehicleFramework/Vehicles/StoreReachPatch.cs`, installed from `VehicleFrameworkMod.Initialize`; the rule is `Vehicles/VehicleReach.cs`.

**Why.** Items pass between a character and a vehicle within 10 m of its body, all round it, or from its seats. The engine asks a mod who reaches its container (`IContainerSource.Reaches`) when the container opens and for its sections, but not for moves in and out of its main grid: there it wants the character within 60 units (over the ground) of the container's one point, a constant. That point is a spot beside the vehicle, so at a long one's other end, or in a seat far from it, nothing could be moved.

**What.** A prefix on `ContainerAccess.ContainerFor` (internal; every move in or out of a container's grid asks it which container is meant and whether the character is near enough). For a vehicle's storage and ammo store it answers in the engine's place, by `VehicleReach` and with the engine's own "Out of trading range.". For any other container it does nothing and the engine's method runs.

**Safety.** The method's name, being the only one of it, its parameters' names and types and its result are checked before patching; a mismatch or an exception logs `the vehicles' inventories keep the engine's reach: <reason>` and the engine's distance holds (`StoreReachTests` fails too, so a build against a changed engine tells). A fault inside the prefix turns it off for the session (`the reach of the vehicles' inventories failed and is the engine's again`) and the engine's method answers. Deterministic: it reads only the world's state.

**Observed** (2026-12-22, macOS, Metal): a driver opened a parked truck's storage from its own car's seat and put an item in from about 8 m; 58 m off, and still driving, it opened it again, and an item was refused both ways with the engine's message.

**Engine integration (proposal).** `ContainerFor` taking a character its container's mod lets reach it (`ContainerSources.Reaches`), as the sections' `ContainerSections.Reached` does already. Inert without a mod's container.

## Tyre tracks

**Code:** `src/VehicleFramework/Display/TyreTracks.cs`, installed from `VehicleDisplay.Register`.

**Why.** Wheels and belts on sand should leave tracks, and a walker's feet their prints, in the game's ground trails (the `trails` switch, `docs/render-terrain.md` "Ground trails" in the engine): the host presses the characters' marks into its `TerrainTrailRenderer` each frame, but no mod API presses the ground.

**What.** A postfix on the engine's trail update, `GroundTrails.UpdateTrails()` (internal; a class of the host's own that keeps the host in a field; both the Vulkan frame and the Metal loop call it, after the host made or kept the trail renderer) hands the frame's furrows to `GameHost.Gpu.Trails.Stamp` (`TrailStamp`, `TrailKind.Drag`). The framework makes them from its frame callback (host thread) under a lock, only while `TerrainTrails.Enabled`: per new snapshot, per grounded wheel on soft ground (its own ground type's softness: sand 1, ash 0.8, dry flats 0.6, dirt 0.4) above the water, within the renderer's reach of the camera's target, a furrow from its last contact to this one, at most 128 a frame. A track unit presses as the wheel it stands for, as wide as that wheel. A long belt presses instead of the wheels under it, however many: one furrow for the front and one for the rear half of its sole (turning on the spot, the two ends sweep the ground opposite ways), as wide as the belt and wider by how much of the half lies across its way when it is dragged aside, and shallower than a tyre's by how much longer than wide it is. A wheel with neither a mesh nor a track leaves nothing. Waiting furrows are dropped when the host has no trail renderer.

**Safety.** The host type, `GroundTrails`, its single parameterless `UpdateTrails` and its one field holding the host, the host's `Gpu` field and that type's `Trails` field (a `TerrainTrailRenderer`) are looked up by name and checked before patching; Harmony's patch info is checked after. Any mismatch or exception logs `the vehicles' tyre tracks are not available: <reason>` and nothing is pressed. A fault inside the postfix turns it off for the session (`the tyre tracks patch failed and is off`). `the tyre tracks patch runs.` is logged on its first call. Display only: nothing in the simulation or the save changes.

**Engine integration (proposal).** A host-thread `ModContext.PressGround(stamp)` (or a smaller public record: centre, direction, length, width, depth, kind) that queues a mark through the host's own `Press`, so it takes the engine's checks (the biome layer's `GroundSoftness`, the height over the terrain, the water line, cut rooms) and is dropped while the switch is off. Inert without a mod using it.

## Ash ground

**Code:** `src/VehicleFramework/Vehicles/AshGround.cs`, wrapped round the world's ground types in `VehicleFrameworkMod.Build`. Not a Harmony patch: a read of the engine's internals.

**Why.** The game data's BIOMES records give the Ashlands' floor (and some gravels and cracked layers elsewhere) ground type 9, past the nine `GroundType` has. The engine's ground types for mods (`HostGroundTypes`) answer it with none, which the vehicles took for dirt, so a tyre's ash grip held only on the Ashlands' slopes (type 7, `Snow`).

**What.** Where the engine answers none, the framework asks the engine's ground map (`GroundSurfaces.At`, public, the one the engine's answer reads) for the raw type, and takes 9 as `GroundType.Snow` (ash). The map is reached through `HostGroundTypes`' host and database fields, the host's `Sound` field and its `GroundSurfacesOf`. Game data only: deterministic, the same in every run and on every thread.

**Safety.** The fields and the method are looked up by type and name and checked once; any mismatch logs `the Ashlands count as dirt for the vehicles: <reason>` and the engine's ground types are used as they are. A fault in a lookup turns it off for the session. A world with other ground types (the headless check's, the tests') is not wrapped.

**Engine integration (proposal).** A `GroundType` value for the game's type 9 (named after what the game uses it for), given to mods by `IGroundTypes` like the other nine. Inert for the stock game: nothing in it reads a mod's ground types.

## Route map

**Code:** `src/VehicleFramework/Display/UiPatches.cs`, installed from `VehicleDisplay.Register`; used by `Display/RouteMap.cs`.

**Why.** While a vehicle's way is planned, the framework shows the game's map picture over the screen with the candidate routes drawn on it (pictures turned by the engine's `UiNode.ImageAngle`), and nothing else of the interface. Nothing lets a mod hide the game's interface (the F7 switch).

**What.** A prefix on `AgentChannel.PollControl` (internal, called every frame) remembers the channel object; the map then sets its `InterfaceHidden` field (what F7 toggles) while it shows and puts back the value it had. The map's own node is drawn then as `ShowWithHudHidden` allows.

**Safety.** The method and the field are looked up by name and shape and checked before patching; a mismatch or an exception logs why (`the route map does not hide the interface: ...`) and the interface stays visible under the map. A fault setting the field turns the hiding off. The game's own method always runs unchanged. If the map stops showing for any reason, the next frame puts the interface back.

**Observed** (2026-12-11, macOS, Metal, a plan across the map): the patch applies; the HUD is gone while the map shows, with the map picture and the turned route lines.

**Engine integration (proposal).** A host-thread switch on the mod's context to hide the game's interface while a mod shows a full-screen view of its own, counted per mod so two mods do not fight over it.

## Picked rows

**Code:** `src/VehicleFramework/Display/ListPicks.cs`, installed from `VehicleToolsWindow.Register`.

**Why.** The engine keeps the number of the row last clicked in a window's list and lights that row, whatever row the window binds as the picked one. The vehicles' tools show other rows in the same list (another category, another vehicle's templates), where that number is another row's: it looked picked and was not.

**What.** A prefix on `MyGuiScreenHost.Open` (public) remembers the engine's windows when the tools' window opens in them. A row clicked there is then forgotten through the engine's own `ClearSelection` (public), so the row the window binds is lit. No other window is touched.

**Safety.** The method is looked up and checked before patching; a mismatch or an exception logs `the lists of the vehicles' tools may light the wrong row: <reason>`. The game's own method always runs unchanged. Without the patch only the lit row may be wrong: what is picked is kept by its id, and its name and figures show beside the lists.

**Engine integration (proposal).** `UiWindowBind.SelectItem(list, index)`, as `SelectTab` is for tabs. Inert without a mod using it.

## Routes on the Meitou map

**Code:** `src/VehicleFramework/Display/MapPatch.cs`, installed from `VehicleDisplay.Register`; used by `Display/MapRoutes.cs`.

**Why.** The routes of the vehicles under way are lines on the game's world map. In the Faithful style they are screen controls anchored to the map image (`AddScreenControls("overview", "MapImage", ...)`); the Meitou style's Map tab draws no screen controls, and a map marker (`AddMapMarkers`, which both styles draw) has no angle and no length on the screen, so that map showed the goals' markers with no way to them.

**What.** A postfix on `WorldMap.BuildNativeMarkers` (internal; it makes the controls the Meitou Map tab draws each frame, and nothing else calls it) puts the lines' pieces into the returned list right after the map image, under every marker: plain `ImageBox` controls with the mod's line picture, a tint and an angle, which the tab draws as it draws a mod's marker. Nothing is taken out or changed, they take no pointer, and with no vehicle under way nothing is added. The Faithful map does not go through that method, so no style draws the lines twice.

**Safety.** The type, its single method of that name, the parameters' names and types and the returned list are checked before patching; a mismatch or an exception logs `the vehicles' routes are not drawn on the Meitou map: <reason>` and that map shows the goals' markers only (`RouteLinesTests` fails too, so a build against a changed engine tells). A fault while drawing turns the lines off for the session (`the routes on the Meitou map failed and are off`), before anything was put into the list. Display only.

**Observed** (2026-12-22, macOS, Metal, a truck sent about 2 km): the line runs from the vehicle to its goal on the whole map and zoomed in, under the towns' marks and names, and ends at the map's edge.

**Engine integration (proposal).** The Meitou Map tab drawing the mods' screen controls anchored to `MapImage` as the Faithful one does. The patch has to go then, or the lines are drawn twice.

## Vehicle marker

**Code:** `src/VehicleFramework/Display/VehicleMarker.cs` with the wheel's form in `Display/SteeringWheel.cs`, installed from `VehicleDisplay.Register`.

**Why.** A right button held on the ground steers a vehicle directly, a click sends it there by a planned way, and which of the two is under way showed nowhere. The game's movement marker is where the player looks then, but it is made for people (1.25 m tall, lost beside a truck), and no mod API changes its form, size or colour.

**What.** Two patches on `MarkerRenderer`. A postfix on `Append` (private; it puts one mesh's triangles into the list the renderer's vertex buffer is made of) adds a steering wheel after the marker's own mesh. A prefix on `Draw` (private; called for each of the marker's two passes) changes only the calls for the marker's mesh, and only where a selected character drives a vehicle: the marker grows with the vehicle and with the distance from the eye; under direct control (`VehicleSnapshot.Steered`), and after that until it has faded, the wheel is drawn in its place, in blue, facing the camera and turned as far as the point lies off the vehicle's nose. It is drawn as the marker is: it fades, and shows dimmer behind the scene. The marker of characters on foot, the red and the form of an attack move, and everything else drawn there keep as they are.

**Safety.** Both methods (each the only one of its name), their parameters' names and types and the field with the marker's mesh are checked before patching; a mismatch or an exception logs `the movement marker stays the game's own for vehicles: <reason>` and it does. A renderer made before the patch has no wheel, and direct control then shows by the blue alone. A fault inside the prefix turns it off for the session (`the vehicle marker patch failed and is off`). `the vehicle marker patch runs.` is logged on the first marker drawn. Display only.

**Observed** (2026-12-23, macOS, Metal, at night): a held button's marker is the game's, larger, for the first half second and the wheel from then on, turned left and right as the point lies, readable from near and from 150 m; a click's stays the game's, larger; one on foot has the game's own. Not seen on Vulkan.

**Engine integration (proposal).** A mesh, a size and a colour a mod may give the movement marker, asked each time it is put down. Inert without a mod using it.
