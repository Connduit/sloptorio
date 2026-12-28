# Foundry — Part 2 Factory Automation Update

Godot 4.5.1 .NET / C# project. Extract this archive so `project.godot` and `Foundry.csproj` are at the project root.

## Build and run

```bash
dotnet build && godot-mono --path .
```

## Part 2 systems

### Resource extraction
- Miners extract iron, copper, coal, and stone from resource deposits.
- Miners have a finite internal output buffer and consume coal fuel.
- Oil deposits are generated separately and are extracted as crude oil by pumps.
- Machine outputs can feed belts or be collected by interacting with the machine.

### Conveyor logistics
- Directional belts transport one item at a time.
- Splitters alternate items between side outputs.
- Underground belts pair with another underground belt up to eight tiles ahead in the same direction.
- Fast belts move items faster; filter inserters can cycle through item filters by interacting with them.
- Inserters transfer items between belts and machines.
- Belts can feed furnaces, assemblers, and labs.

### Production and crafting
- Shared recipe definitions drive assembler and hand-crafting recipes.
- Assemblers accept mixed ingredients and can craft plates, gears, wire, circuits, science packs, advanced circuits, and rocket parts when recipes are available.
- Furnace recipes support iron plates, copper plates, and steel plates using coal fuel.
- Hand crafting is available from the Craft menu when ingredients are in the player's inventory.
- Production totals are tracked and saved.

### Electricity
- Burner generators consume coal and provide electrical power.
- Solar panels provide power continuously.
- Power poles extend connection range; nearby poles form connected networks.
- Assemblers, labs, refineries, and chemical plants require electricity.
- Accumulators store a small reserve and can cover short power deficits.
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
- Right mouse drag: pan camera.
- Mouse wheel: zoom.

## Notes
- This is an implementation pass on the existing project, not a finished commercial game.
- The simulation is intentionally simple: power is represented by a shared production budget with spatial connectivity checks; fluids use discrete units and adjacent-tile transfer.
- No Godot/.NET build could be run in the authoring environment. Compile and test on a machine with Godot 4.5.1 .NET and .NET 8 installed.

## Part 3 systems added

- **Research progression:** tier 3 unlocks advanced production recipes, advanced assemblers, railways, stations, turrets, radar and walls; tier 4 unlocks rocket engineering.
- **Advanced manufacturing:** engine, battery, processing-unit and turret-ammunition recipes are available through the crafting and assembler recipe catalog.
- **Rail logistics:** place a train station and connect rail tiles in front of it. Interact with the station to dispatch the train and load station storage. Trains follow connected rails, transfer cargo into station storage, and can be unloaded to the player's inventory when stopped.
- **Enemies and defenses:** after reaching research tier 3, hostile units periodically approach the factory and attack nearby buildings. Walls block the engineer and enemies; enemies can damage walls. Turrets consume crafted ammunition and automatically attack nearby enemies.
- **Saving:** train position/cargo, enemies, building health and enemy spawn timing are included in save data (save version 4).

This is the first playable implementation of Part 3. Rail routing is currently a simple connected-tile route follower rather than a full timetable/signalling system, and enemy variety/defense upgrades are not yet included.
