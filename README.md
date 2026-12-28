# Foundry — Corrective Pass / Part 3 Update

Godot 4.8 .NET / C# project. Extract this archive so `project.godot` and `Foundry.csproj` are at the project root.

## Build and run

```bash
dotnet build && godot-mono --path .
```

## Part 2 systems

### Resource extraction
- Miners extract iron, copper, coal, and stone from resource deposits.
- Miners have a finite internal output buffer and consume coal or wood fuel.
- Oil deposits are generated separately and are extracted as crude oil by pumps.
- Machine outputs can feed belts or be collected by interacting with the machine.

### Conveyor logistics
- Directional belts transport one item at a time.
- Splitters alternate items between side outputs.
- Underground belts pair as directional entrances/exits up to eight tiles apart; exit tiles resume normal belt movement.
- Fast belts move items faster; filter inserters can cycle through item filters by interacting with them.
- Inserters transfer items between belts and machines.
- Belts can feed furnaces, assemblers, and labs.

### Production and crafting
- Shared recipe definitions drive assembler and hand-crafting recipes.
- Assemblers accept mixed ingredients and can craft catalog recipes from their own machine input inventory. They no longer consume items directly from the player's inventory.
- Recipe output quantities are respected, and machines won't overwrite a different item already waiting in their output buffer.
- Furnace recipes support iron plates, copper plates, and steel plates using coal fuel.
- Hand crafting is available from the Craft menu when ingredients are in the player's inventory.
- Production totals are tracked and saved.

### Electricity
- Burner generators consume coal and provide electrical power.
- Solar panels provide power continuously.
- Power poles extend connection range; nearby poles form connected networks.
- Power is allocated from sources connected to the consumer's local pole network; disconnected generators cannot power unrelated equipment.
- Accumulators only charge from connected generators and consume source capacity while charging. Stored power is drawn only from connected accumulators.
- The status display shows generated and consumed power.

### Fluids and chemical processing
- Pumps extract water from water tiles and crude oil from oil deposits.
- Pipes transfer fluids between adjacent buildings.
- Fluid tanks store up to 500 units.
- Oil refineries convert crude oil into petroleum gas.
- Chemical plants combine petroleum gas and water to produce plastic.
- Fluid quantities are shown on machine status and as small visual fill bars.

## Controls
- WASD / arrow keys: move the engineer.
- Left click: place selected building or interact, depending on mode.
- R: rotate selected building.
- E: inspect/interact mode.
- Q: drop an item stack.
- F5 / F9: save/load.
- Right mouse drag: pan camera (implemented).
- Mouse wheel: zoom.

## Notes
- This is an implementation pass on the existing project, not a finished commercial game.
- Fluids use discrete units and adjacent-tile transfer; full pressure simulation and robust branch balancing remain future work.
- No Godot/.NET build could be run in the authoring environment. Compile and test on a machine with Godot 4.8 .NET and .NET 10 installed.

## Part 3 systems added

- **Research progression:** tier 3 unlocks advanced production recipes, advanced assemblers, railways, stations, turrets, radar and walls; tier 4 unlocks rocket engineering.
- **Advanced manufacturing:** engine, battery, processing-unit and turret-ammunition recipes are available through the crafting and assembler recipe catalog.
- **Rail logistics:** trains use a breadth-first rail route to find another reachable station, stop there, and transfer cargo to/from station storage. The player can dispatch them again from a station. Timetables, signals, and multiple trains remain future work.
- **Enemies and defenses:** after reaching research tier 3, hostile units periodically approach the factory and attack nearby buildings. Enemies use grid pathfinding around water and walls; walls can be damaged and turrets consume ammunition to attack nearby enemies.
- **Dismantling:** removing equipment drops its stored items, machine ingredients, output, belt item, and fuel on the tile instead of deleting them.
- **Saving:** train position/cargo, last station, enemies, building fuel type/contents/health and enemy spawn timing are included in save data (save version 5).

This is the first playable implementation of Part 3. Rail routing uses a basic shortest path between reachable stations, not a full timetable/signalling system. Enemy variety and defense upgrades are not yet included.

## Corrective pass notes

- Furnace smelting now uses the correct input quantities: one iron ore to one iron plate, one copper ore to one copper plate, and five iron plates to one steel plate.
- Assembler production validates its machine ingredients and output capacity before consuming power or ingredients. It respects recipe output counts (including five rounds of turret ammunition).
- Machine interaction can load any available ingredient item into an assembler, allowing the complete recipe catalog to be supplied manually as well as by belts/inserters.
- Power generation is tracked per source and per tick; consumers draw from their connected network rather than from a global budget.
- The simulation source is divided into partial files for combat/rail, power, and logistics to reduce the size of the core simulation file.
- This is still a first-pass implementation. Fluid branching, advanced splitter lane behavior, a full train signalling/timetable system, a complete individual-technology tree, and player combat remain unfinished and require gameplay testing.


**Build requirement:** Godot 4.8 .NET uses .NET 10. Install the .NET 10 SDK before running `dotnet build`.
