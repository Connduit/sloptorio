using Godot;
using System;
using System.Collections.Generic;

namespace Foundry;


public sealed class BuildingState
{
    public int X { get; set; }
    public int Y { get; set; }
    public BuildingType Type { get; set; }
    public int Rotation { get; set; }
    public double Timer { get; set; }
    public int Input { get; set; }
    public int Output { get; set; }
    public int Fuel { get; set; }
    public int Energy { get; set; }
    public ItemType InputItem { get; set; }
    public ItemType OutputItem { get; set; }
    public ItemType BeltItem { get; set; }
    public double BeltProgress { get; set; }
    public bool Enabled { get; set; } = true;
    public Dictionary<ItemType, int> StoredItems { get; set; } = new();
    public Dictionary<ItemType, int> MachineItems { get; set; } = new();
    public FluidType Fluid { get; set; }
    public int FluidAmount { get; set; }
    public FluidType SecondaryFluid { get; set; }
    public int SecondaryFluidAmount { get; set; }
    public int PowerBuffer { get; set; }
    public int ProductionCount { get; set; }
    public int Health { get; set; } = 100;
    public double CombatTimer { get; set; }
    // Advances through the miner's 5x5 scan area so mixed ore patches are mined too.
    public int MiningCursor { get; set; }
    public bool SplitterAlternate { get; set; }
    public ItemType FilterItem { get; set; }
}

public sealed class DroppedStackState
{
    public int X { get; set; }
    public int Y { get; set; }
    public ItemType Item { get; set; }
    public int Count { get; set; }
}

public sealed class ResourceNodeState
{
    public int X { get; set; }
    public int Y { get; set; }
    public int Remaining { get; set; }
}

public sealed class EnemyState
{
    public float X { get; set; }
    public float Y { get; set; }
    public int Health { get; set; } = 40;
    public double AttackTimer { get; set; }
}

public sealed class TrainState
{
    public int X { get; set; }
    public int Y { get; set; }
    public int Rotation { get; set; }
    public int PreviousX { get; set; }
    public int PreviousY { get; set; }
    public double Timer { get; set; }
    public bool Active { get; set; }
    public Dictionary<ItemType, int> Cargo { get; set; } = new();
}

public sealed class FactorySaveData
{
    public List<BuildingState> Buildings { get; set; } = new();
    public List<ResourceNodeState> ResourceNodes { get; set; } = new();
    public List<DroppedStackState> DroppedItems { get; set; } = new();
    public Dictionary<ItemType, int> Inventory { get; set; } = new();
    public int ResearchPoints { get; set; }
    public int SaveVersion { get; set; } = GameConfig.SaveVersion;
    public int WorldSeed { get; set; } = GameConfig.WorldSeed;
    public int ResearchLevel { get; set; }
    public long TotalItemsProduced { get; set; }
    public List<EnemyState> Enemies { get; set; } = new();
    public TrainState Train { get; set; } = new();
    public double EnemySpawnTimer { get; set; }
}

public partial class FactorySimulation : Node
{
    private readonly Dictionary<Vector2I, BuildingState> _buildings = new();
    private readonly Dictionary<ItemType, int> _inventory = new();
    private readonly Dictionary<Vector2I, Dictionary<ItemType, int>> _droppedItems = new();
    private readonly Dictionary<Vector2I, int> _resourceAmounts = new();
    private readonly List<EnemyState> _enemies = new();
    private readonly TrainState _train = new();
    private Vector2 _playerPosition;
    private double _enemySpawnTimer;
    private double _accumulator;
    private int _rotation;
    private int _researchPoints;
    private int _researchLevel;
    private long _totalItemsProduced;
    private int _powerGenerated;
    private int _powerConsumed;
    private Vector2I _previewTile;
    private BuildingType _previewType;
    private bool _hasPreview;
    private readonly Vector2I[] _dirs = { new(0,-1), new(1,0), new(0,1), new(-1,0) };
    public IReadOnlyDictionary<ItemType,int> Inventory => _inventory;
    public int ResearchLevel => _researchLevel;
    public long TotalItemsProduced => _totalItemsProduced;
    public int PowerGenerated => _powerGenerated;
    public int PowerConsumed => _powerConsumed;
    public int BuildingCount => _buildings.Count;
    public string Status { get; private set; } = "Ready";
    public int ResearchPoints => _researchPoints;
    public IReadOnlyDictionary<Vector2I, BuildingState> Buildings => _buildings;
    public IReadOnlyDictionary<Vector2I, Dictionary<ItemType, int>> DroppedItems => _droppedItems;
    public IReadOnlyList<EnemyState> Enemies => _enemies;
    public TrainState Train => _train;
    public void SetPlayerPosition(Vector2 position) => _playerPosition = position;
    public event Action? StateChanged;
    public Vector2I PreviewTile => _previewTile;
    public BuildingType PreviewType => _previewType;
    public bool HasPreview => _hasPreview;

    public override void _Ready()
    {
        // A small starter kit makes the first factory buildable without a separate tutorial.
        Add(ItemType.IronPlate, GameConfig.StartingIronPlates);
        Add(ItemType.Stone, GameConfig.StartingStone);
        Add(ItemType.Coal, GameConfig.StartingCoal);
        Add(ItemType.Wood, GameConfig.StartingWood);
        Add(ItemType.Gear, GameConfig.StartingGears);
    }

    public void SetPreview(Vector2I tile, BuildingType type) { _previewTile = tile; _previewType = type; _hasPreview = true; StateChanged?.Invoke(); }
    public void ClearPreview() { _hasPreview = false; StateChanged?.Invoke(); }

    public int Count(ItemType item) => _inventory.TryGetValue(item, out int n) ? n : 0;
    public string InventorySummary() => string.Join("  ·  ", _inventory.Where(p => p.Value > 0).OrderBy(p => p.Key).Select(p => $"{ItemCatalog.Get(p.Key).DisplayName}: {p.Value}"));
    private int Add(ItemType item, int count = 1)
    {
        if (item == ItemType.None || count <= 0) return 0;
        if (!_inventory.ContainsKey(item) && _inventory.Count >= GameConfig.InventorySlotCount) return 0;
        int accepted = Math.Min(count, GameConfig.InventoryStackLimit - Count(item));
        if (accepted <= 0) return 0;
        _inventory[item] = Count(item) + accepted;
        return accepted;
    }
    private bool Take(ItemType item, int count = 1)
    {
        if (count <= 0) return true;
        if (Count(item) < count) return false;
        _inventory[item] -= count;
        if (_inventory[item] <= 0) _inventory.Remove(item);
        return true;
    }

    public void Simulate(double delta)
    {
        _accumulator += Math.Min(delta, GameConfig.MaximumFrameDeltaSeconds);
        bool stepped = false;
        while (_accumulator >= GameConfig.SimulationTickSeconds)
        {
            _accumulator -= GameConfig.SimulationTickSeconds;
            Step(GameConfig.SimulationTickSeconds);
            stepped = true;
        }
        if (stepped) StateChanged?.Invoke();
    }

    private void Step(double dt)
    {
        UpdateElectricity(dt);
        UpdateEnemies(dt);
        UpdateTrain(dt);
        foreach (var b in _buildings.Values)
        {
            b.Timer += dt;
            switch (b.Type)
            {
                case BuildingType.Miner:
                    if (b.Timer >= 1.4 && b.Output < GameConfig.MachineInventoryCapacity)
                    {
                        b.Timer = 0;
                        ItemType item = b.Fuel > 0 ? FindNextResourceInMinerArea(b) : ItemType.None;
                        if (item != ItemType.None && b.Fuel > 0)
                        {
                            b.Fuel--; b.OutputItem = item; b.Output++; b.ProductionCount++; _totalItemsProduced++;
                        }
                    }
                    break;
                case BuildingType.Furnace:
                    if (b.Timer >= 2.4 && b.Output < 8 && b.Input > 0 && b.Fuel > 0)
                    {
                        b.Timer = 0; b.Input--; b.Fuel--; b.Output++;
                        b.OutputItem = b.InputItem switch { ItemType.CopperOre => ItemType.CopperPlate, ItemType.IronPlate => ItemType.SteelPlate, _ => ItemType.IronPlate };
                        b.ProductionCount++; _totalItemsProduced++;
                    }
                    break;
                case BuildingType.Assembler:
                case BuildingType.AdvancedAssembler:
                    if (b.Timer >= (b.Type == BuildingType.AdvancedAssembler ? 1.0 : 2.0) && b.Output < 8 && TryUsePower(b, b.Type == BuildingType.AdvancedAssembler ? 3 : 2))
                    {
                        RecipeDefinition? recipe = RecipeCatalog.FindMachineRecipe(b.MachineItems, _researchLevel);
                        if (recipe != null && TryConsumeRecipeFromMachine(b, recipe))
                        {
                            b.Timer = 0; b.Output++; b.OutputItem = recipe.Output; b.ProductionCount++; _totalItemsProduced++;
                        }
                        else if (TryCraftFromInventory(b)) { b.Timer = 0; }
                    }
                    break;
                case BuildingType.Turret:
                    b.CombatTimer += dt;
                    if (b.CombatTimer >= 0.8 && b.Fuel > 0)
                    {
                        EnemyState? target = _enemies.Where(e => new Vector2(e.X, e.Y).DistanceTo(new Vector2(b.X * WorldRenderer.TileSize + 16, b.Y * WorldRenderer.TileSize + 16)) <= 8 * WorldRenderer.TileSize).OrderBy(e => new Vector2(e.X, e.Y).DistanceTo(new Vector2(b.X * WorldRenderer.TileSize + 16, b.Y * WorldRenderer.TileSize + 16))).FirstOrDefault();
                        if (target != null) { target.Health -= 20; b.Fuel--; b.CombatTimer = 0; if (target.Health <= 0) _enemies.Remove(target); }
                    }
                    break;
                case BuildingType.SolarPanel: b.Energy = 100; break;
                case BuildingType.Accumulator: break;
                case BuildingType.Lab:
                    if (b.Timer >= 5 && b.Input > 0 && _researchLevel < 5 && TryUsePower(b, 1))
                    {
                        b.Timer = 0; b.Input--; _researchPoints++;
                        if (_researchPoints >= 5) { _researchPoints = 0; _researchLevel++; Status = $"Research complete: tier {_researchLevel}"; }
                    }
                    break;
                case BuildingType.Pump:
                    if (b.Timer >= 1 && b.FluidAmount < 100 && TryUsePower(b, 1))
                    {
                        b.Timer = 0;
                        var resource = WorldGenerator.GetTile(b.X, b.Y).Resource;
                        b.Fluid = resource == ResourceType.Oil ? FluidType.CrudeOil : FluidType.Water;
                        b.FluidAmount = Math.Min(100, b.FluidAmount + 10);
                    }
                    break;
                case BuildingType.OilRefinery:
                    if (b.Timer >= 4 && b.Fluid == FluidType.CrudeOil && b.FluidAmount >= 20 && b.SecondaryFluidAmount <= 80 && TryUsePower(b, 3))
                    {
                        b.Timer = 0; b.FluidAmount -= 20; b.SecondaryFluid = FluidType.PetroleumGas; b.SecondaryFluidAmount += 10;
                    }
                    break;
                case BuildingType.ChemicalPlant:
                    bool hasGas = (b.Fluid == FluidType.PetroleumGas && b.FluidAmount >= 10) || (b.SecondaryFluid == FluidType.PetroleumGas && b.SecondaryFluidAmount >= 10);
                    bool hasWater = (b.Fluid == FluidType.Water && b.FluidAmount >= 10) || (b.SecondaryFluid == FluidType.Water && b.SecondaryFluidAmount >= 10);
                    if (b.Timer >= 3 && hasGas && hasWater && b.Output < 8 && TryUsePower(b, 2))
                    {
                        b.Timer = 0;
                        if (b.Fluid == FluidType.PetroleumGas) b.FluidAmount -= 10; else b.SecondaryFluidAmount -= 10;
                        if (b.Fluid == FluidType.Water) b.FluidAmount -= 10; else b.SecondaryFluidAmount -= 10;
                        b.Output++; b.OutputItem = ItemType.Plastic; b.ProductionCount++; _totalItemsProduced++;
                    }
                    break;
            }
        }
        MoveFluids();
        MoveBelts();
        MoveInserters();
        PushMachineOutputs();
    }

    private void UpdateEnemies(double dt)
    {
        _enemySpawnTimer += dt;
        double spawnInterval = _buildings.Values.Any(x => x.Type == BuildingType.Radar) ? 100.0 : 65.0;
        if (_enemySpawnTimer >= spawnInterval && _enemies.Count < 12 && _researchLevel >= 3)
        {
            _enemySpawnTimer = 0;
            Vector2 center = _playerPosition / WorldRenderer.TileSize;
            int side = (int)(GD.Randi() % 4);
            Vector2I offset = side switch { 0 => new Vector2I(13, 0), 1 => new Vector2I(-13, 0), 2 => new Vector2I(0, 13), _ => new Vector2I(0, -13) };
            Vector2I tile = new((int)center.X + offset.X, (int)center.Y + offset.Y);
            if (WorldGenerator.GetTile(tile.X, tile.Y).Terrain != TerrainType.Water)
                _enemies.Add(new EnemyState { X = tile.X * WorldRenderer.TileSize + 16, Y = tile.Y * WorldRenderer.TileSize + 16, Health = 50 });
        }
        foreach (var enemy in new List<EnemyState>(_enemies))
        {
            enemy.AttackTimer += dt;
            Vector2 pos = new(enemy.X, enemy.Y);
            BuildingState? target = _buildings.Values.OrderBy(b => pos.DistanceTo(new Vector2(b.X * WorldRenderer.TileSize + 16, b.Y * WorldRenderer.TileSize + 16))).FirstOrDefault();
            if (target == null) continue;
            Vector2 targetPos = new(target.X * WorldRenderer.TileSize + 16, target.Y * WorldRenderer.TileSize + 16);
            Vector2 diff = targetPos - pos;
            if (diff.Length() > 25)
            {
                Vector2 next = pos + diff.Normalized() * (float)(24 * dt);
                Vector2I tile = WorldRenderer.WorldToTile(next);
                if (WorldGenerator.GetTile(tile.X, tile.Y).Terrain != TerrainType.Water && (!_buildings.TryGetValue(tile, out var obstacle) || obstacle.Type != BuildingType.Wall)) { enemy.X = next.X; enemy.Y = next.Y; }
                else if (_buildings.TryGetValue(tile, out obstacle) && obstacle.Type == BuildingType.Wall && enemy.AttackTimer >= 1) { obstacle.Health -= 10; enemy.AttackTimer = 0; if (obstacle.Health <= 0) _buildings.Remove(tile); }
            }
            else if (enemy.AttackTimer >= 1)
            {
                target.Health -= 8; enemy.AttackTimer = 0;
                if (target.Health <= 0) _buildings.Remove(new Vector2I(target.X, target.Y));
            }
        }
    }

    private void UpdateTrain(double dt)
    {
        if (!_train.Active) return;
        _train.Timer += dt;
        if (_train.Timer < 1.0) return;
        _train.Timer = 0;
        Vector2I current = new(_train.X, _train.Y);
        BuildingState? stationStop = _buildings.Values.FirstOrDefault(station => station.Type == BuildingType.TrainStation && current.DistanceTo(new Vector2I(station.X, station.Y)) <= 1.5f);
        if (stationStop != null)
        {
            int cargoTotal = _train.Cargo.Values.Sum();
            if (cargoTotal > 0)
            {
                foreach (var item in new List<ItemType>(_train.Cargo.Keys))
                {
                    int moved = Math.Min(_train.Cargo[item], GameConfig.StorageCapacity - stationStop.StoredItems.Values.Sum());
                    if (moved <= 0) break;
                    stationStop.StoredItems[item] = stationStop.StoredItems.GetValueOrDefault(item) + moved;
                    _train.Cargo[item] -= moved;
                    if (_train.Cargo[item] <= 0) _train.Cargo.Remove(item);
                }
            }
            else
            {
                foreach (var item in new List<ItemType>(stationStop.StoredItems.Keys))
                {
                    int capacity = 100 - _train.Cargo.Values.Sum();
                    int moved = Math.Min(capacity, stationStop.StoredItems[item]);
                    if (moved <= 0) break;
                    _train.Cargo[item] = _train.Cargo.GetValueOrDefault(item) + moved;
                    stationStop.StoredItems[item] -= moved;
                    if (stationStop.StoredItems[item] <= 0) stationStop.StoredItems.Remove(item);
                    break;
                }
            }
        }
        Vector2I next = current + _dirs[_train.Rotation];
        if (_buildings.TryGetValue(next, out var rail) && rail.Type == BuildingType.Rail)
        { _train.PreviousX = _train.X; _train.PreviousY = _train.Y; _train.X = next.X; _train.Y = next.Y; }
        else
        {
            bool found = false;
            for (int turn = 1; turn <= 3; turn++)
            {
                int direction = (_train.Rotation + turn) % 4;
                Vector2I candidate = new Vector2I(_train.X, _train.Y) + _dirs[direction];
                if (candidate.X == _train.PreviousX && candidate.Y == _train.PreviousY) continue;
                if (_buildings.TryGetValue(candidate, out var connected) && connected.Type == BuildingType.Rail)
                { _train.PreviousX = _train.X; _train.PreviousY = _train.Y; _train.X = candidate.X; _train.Y = candidate.Y; _train.Rotation = direction; found = true; break; }
            }
            if (!found) _train.Active = false;
        }
    }

    private bool HasElectricity(BuildingState building)
    {
        Vector2I target = new(building.X, building.Y);
        var reachedPoles = new HashSet<Vector2I>();
        var queue = new Queue<Vector2I>();
        foreach (var pole in _buildings.Values.Where(x => x.Type == BuildingType.PowerPole))
            if (target.DistanceTo(new Vector2I(pole.X, pole.Y)) <= 6) { var p = new Vector2I(pole.X, pole.Y); reachedPoles.Add(p); queue.Enqueue(p); }
        while (queue.Count > 0)
        {
            Vector2I current = queue.Dequeue();
            foreach (var pole in _buildings.Values.Where(x => x.Type == BuildingType.PowerPole))
            {
                Vector2I p = new(pole.X, pole.Y);
                if (!reachedPoles.Contains(p) && current.DistanceTo(p) <= 6) { reachedPoles.Add(p); queue.Enqueue(p); }
            }
        }
        foreach (var source in _buildings.Values)
        {
            if (source.Type != BuildingType.BurnerGenerator && source.Type != BuildingType.SolarPanel && source.Type != BuildingType.Accumulator) continue;
            if ((source.Type == BuildingType.BurnerGenerator || source.Type == BuildingType.Accumulator) && source.Energy <= 0) continue;
            Vector2I sourcePosition = new(source.X, source.Y);
            if (target.DistanceTo(sourcePosition) <= 6) return true;
            if (reachedPoles.Any(p => p.DistanceTo(sourcePosition) <= 6)) return true;
        }
        return false;
    }

    private bool TryUsePower(BuildingState building, int amount)
    {
        if (!HasElectricity(building)) return false;
        int available = _powerGenerated - _powerConsumed;
        int deficit = Math.Max(0, amount - available);
        if (deficit > 0)
        {
            int stored = _buildings.Values.Where(x => x.Type == BuildingType.Accumulator).Sum(x => x.Energy);
            if (stored < deficit) return false;
            foreach (var accumulator in _buildings.Values.Where(x => x.Type == BuildingType.Accumulator))
            {
                int take = Math.Min(deficit, accumulator.Energy);
                accumulator.Energy -= take; deficit -= take;
                if (deficit == 0) break;
            }
            _powerConsumed += available;
            return true;
        }
        _powerConsumed += amount;
        return true;
    }

    private void UpdateElectricity(double dt)
    {
        _powerGenerated = 0; _powerConsumed = 0;
        foreach (var b in _buildings.Values)
        {
            if (b.Type == BuildingType.SolarPanel) { _powerGenerated += 8; continue; }
            if (b.Type != BuildingType.BurnerGenerator) continue;
            if (b.Fuel > 0 && b.Timer >= 3) { b.Timer = 0; b.Fuel--; b.Energy = Math.Min(100, b.Energy + 40); }
            if (b.Energy > 0) { _powerGenerated += 12; b.Energy = Math.Max(0, b.Energy - 1); }
        }
        foreach (var accumulator in _buildings.Values.Where(x => x.Type == BuildingType.Accumulator))
            if (_powerGenerated > 0 && accumulator.Energy < 100) accumulator.Energy = Math.Min(100, accumulator.Energy + 1);
    }

    private void MoveFluids()
    {
        foreach (var pump in _buildings.Values)
        {
            if (pump.Type != BuildingType.Pump || pump.FluidAmount <= 0) continue;
            Vector2I origin = new(pump.X, pump.Y);
            foreach (Vector2I direction in _dirs)
            {
                Vector2I next = origin + direction;
                if (!_buildings.TryGetValue(next, out var pipe) || pipe.Type != BuildingType.Pipe) continue;
                if (pipe.Fluid != FluidType.None && pipe.Fluid != pump.Fluid) continue;
                int moved = Math.Min(5, Math.Min(pump.FluidAmount, 100 - pipe.FluidAmount));
                if (moved <= 0) continue;
                pipe.Fluid = pump.Fluid; pipe.FluidAmount += moved; pump.FluidAmount -= moved;
                break;
            }
        }
        foreach (var producer in _buildings.Values.Where(x => x.Type == BuildingType.OilRefinery && x.SecondaryFluidAmount > 0))
        {
            Vector2I origin = new(producer.X, producer.Y);
            foreach (Vector2I direction in _dirs)
            {
                if (!_buildings.TryGetValue(origin + direction, out var pipe) || pipe.Type != BuildingType.Pipe) continue;
                if (pipe.Fluid != FluidType.None && pipe.Fluid != producer.SecondaryFluid) continue;
                int moved = Math.Min(5, Math.Min(producer.SecondaryFluidAmount, 100 - pipe.FluidAmount));
                if (moved > 0) { pipe.Fluid = producer.SecondaryFluid; pipe.FluidAmount += moved; producer.SecondaryFluidAmount -= moved; }
                break;
            }
        }
        foreach (var pipe in _buildings.Values)
        {
            if (pipe.Type != BuildingType.Pipe || pipe.FluidAmount <= 0) continue;
            Vector2I origin = new(pipe.X, pipe.Y);
            foreach (Vector2I direction in _dirs)
            {
                if (!_buildings.TryGetValue(origin + direction, out var target)) continue;
                if (target.Type == BuildingType.FluidTank && (target.Fluid == FluidType.None || target.Fluid == pipe.Fluid) && target.FluidAmount < 500)
                {
                    int moved = Math.Min(5, Math.Min(pipe.FluidAmount, 500 - target.FluidAmount));
                    target.Fluid = pipe.Fluid; target.FluidAmount += moved; pipe.FluidAmount -= moved;
                    break;
                }
                if ((target.Type == BuildingType.ChemicalPlant || target.Type == BuildingType.OilRefinery) && target.FluidAmount < 100 && (target.Fluid == FluidType.None || target.Fluid == pipe.Fluid))
                {
                    int moved = Math.Min(5, Math.Min(pipe.FluidAmount, 100 - target.FluidAmount));
                    target.Fluid = pipe.Fluid; target.FluidAmount += moved; pipe.FluidAmount -= moved;
                    break;
                }
                if (target.Type == BuildingType.ChemicalPlant && target.SecondaryFluidAmount < 100 && (target.SecondaryFluid == FluidType.None || target.SecondaryFluid == pipe.Fluid))
                {
                    int moved = Math.Min(5, Math.Min(pipe.FluidAmount, 100 - target.SecondaryFluidAmount));
                    target.SecondaryFluid = pipe.Fluid; target.SecondaryFluidAmount += moved; pipe.FluidAmount -= moved;
                    break;
                }
                if (target.Type == BuildingType.Pipe && (target.Fluid == FluidType.None || target.Fluid == pipe.Fluid) && target.FluidAmount < 100)
                {
                    int moved = Math.Min(2, Math.Min(pipe.FluidAmount, 100 - target.FluidAmount));
                    target.Fluid = pipe.Fluid; target.FluidAmount += moved; pipe.FluidAmount -= moved;
                    break;
                }
            }
        }
        foreach (var tank in _buildings.Values.Where(x => x.Type == BuildingType.FluidTank && x.FluidAmount > 0))
        {
            Vector2I outputPosition = new Vector2I(tank.X, tank.Y) + _dirs[tank.Rotation];
            if (!_buildings.TryGetValue(outputPosition, out var outputPipe) || outputPipe.Type != BuildingType.Pipe) continue;
            if (outputPipe.Fluid != FluidType.None && outputPipe.Fluid != tank.Fluid) continue;
            int moved = Math.Min(5, Math.Min(tank.FluidAmount, 100 - outputPipe.FluidAmount));
            if (moved > 0) { outputPipe.Fluid = tank.Fluid; outputPipe.FluidAmount += moved; tank.FluidAmount -= moved; }
        }
    }

    private bool TryConsumeRecipeFromMachine(BuildingState building, RecipeDefinition recipe)
    {
        if (!recipe.Inputs.All(pair => building.MachineItems.GetValueOrDefault(pair.Key) >= pair.Value)) return false;
        foreach (var pair in recipe.Inputs)
        {
            building.MachineItems[pair.Key] -= pair.Value;
            if (building.MachineItems[pair.Key] <= 0) building.MachineItems.Remove(pair.Key);
            building.Input -= pair.Value;
        }
        building.InputItem = building.MachineItems.Keys.FirstOrDefault();
        return true;
    }

    private static void AddMachineItem(BuildingState building, ItemType item, int count = 1)
    {
        if (item == ItemType.None || count <= 0) return;
        building.MachineItems[item] = building.MachineItems.GetValueOrDefault(item) + count;
        building.Input += count;
        building.InputItem = building.MachineItems.Keys.First();
    }

    private bool TryCraftFromInventory(BuildingState building)
    {
        foreach (var recipe in RecipeCatalog.All)
        {
            if (recipe.RequiredResearchTier > _researchLevel) continue;
            bool canCraft = recipe.Inputs.All(pair => Count(pair.Key) >= pair.Value);
            if (!canCraft) continue;
            foreach (var pair in recipe.Inputs) Take(pair.Key, pair.Value);
            building.OutputItem = recipe.Output; building.ProductionCount++; building.Output++;
            _totalItemsProduced++;
            return true;
        }
        return false;
    }

    private void MoveBelts()
    {
        var list = new List<BuildingState>(_buildings.Values);
        foreach (var belt in list)
        {
            if (belt.Type != BuildingType.Belt && belt.Type != BuildingType.FastBelt && belt.Type != BuildingType.Splitter && belt.Type != BuildingType.UndergroundBelt) continue;
            if (belt.BeltItem == ItemType.None) continue;
            belt.BeltProgress += belt.Type == BuildingType.FastBelt ? 1.0 : 0.55;
            if (belt.BeltProgress < 1) continue;

            Vector2I position = new(belt.X, belt.Y);
            if (belt.Type == BuildingType.Splitter)
            {
                Vector2I left = position + _dirs[(belt.Rotation + 3) % 4];
                Vector2I right = position + _dirs[(belt.Rotation + 1) % 4];
                Vector2I first = belt.SplitterAlternate ? left : right;
                Vector2I second = belt.SplitterAlternate ? right : left;
                if (TrySendToBelt(first, belt.BeltItem) || TrySendToBelt(second, belt.BeltItem))
                {
                    belt.BeltItem = ItemType.None; belt.BeltProgress = 0; belt.SplitterAlternate = !belt.SplitterAlternate;
                }
                continue;
            }

            if (belt.Type == BuildingType.UndergroundBelt)
            {
                Vector2I direction = _dirs[belt.Rotation];
                var exit = _buildings.Values.FirstOrDefault(x => x.Type == BuildingType.UndergroundBelt && x.Rotation == belt.Rotation &&
                    (x.X - belt.X) * direction.X + (x.Y - belt.Y) * direction.Y > 1 &&
                    (x.X - belt.X) * direction.X + (x.Y - belt.Y) * direction.Y <= 8 &&
                    Math.Abs((x.X - belt.X) * direction.Y - (x.Y - belt.Y) * direction.X) == 0);
                if (exit != null && exit.BeltItem == ItemType.None)
                { exit.BeltItem = belt.BeltItem; exit.BeltProgress = 0; belt.BeltItem = ItemType.None; belt.BeltProgress = 0; }
                continue;
            }

            Vector2I next = position + _dirs[belt.Rotation];
            if (_buildings.TryGetValue(next, out var target))
            {
                if ((target.Type == BuildingType.Belt || target.Type == BuildingType.FastBelt || target.Type == BuildingType.Splitter || target.Type == BuildingType.UndergroundBelt) && target.BeltItem == ItemType.None)
                { target.BeltItem = belt.BeltItem; target.BeltProgress = 0; belt.BeltItem = ItemType.None; belt.BeltProgress = 0; }
                else if ((target.Type == BuildingType.Assembler || target.Type == BuildingType.AdvancedAssembler) && target.Input < GameConfig.MachineInventoryCapacity)
                { AddMachineItem(target, belt.BeltItem); belt.BeltItem = ItemType.None; belt.BeltProgress = 0; }
                else if ((target.Type == BuildingType.Furnace || target.Type == BuildingType.Lab) && target.Input < GameConfig.MachineInventoryCapacity && (target.Input == 0 || target.InputItem == belt.BeltItem) && (target.Type != BuildingType.Lab || belt.BeltItem == ItemType.SciencePack))
                { target.InputItem = belt.BeltItem; target.Input++; belt.BeltItem = ItemType.None; belt.BeltProgress = 0; }
            }
            else if (Add(belt.BeltItem) > 0) { belt.BeltItem = ItemType.None; belt.BeltProgress = 0; }
        }
    }

    private bool TrySendToBelt(Vector2I position, ItemType item)
    {
        if (!_buildings.TryGetValue(position, out var target) || (target.Type != BuildingType.Belt && target.Type != BuildingType.FastBelt) || target.BeltItem != ItemType.None) return false;
        target.BeltItem = item; target.BeltProgress = 0; return true;
    }

    private void MoveInserters()
    {
        foreach (var b in _buildings.Values) if ((b.Type == BuildingType.Inserter || b.Type == BuildingType.FilterInserter) && b.Timer >= .55)
        {
            b.Timer=0; Vector2I p=new(b.X,b.Y); Vector2I from=p-_dirs[b.Rotation], to=p+_dirs[b.Rotation];
            if (_buildings.TryGetValue(from, out var src) && (src.Type == BuildingType.Belt || src.Type == BuildingType.FastBelt) && src.BeltItem != ItemType.None &&
                _buildings.TryGetValue(to, out var dst) && (dst.Type == BuildingType.Furnace || dst.Type == BuildingType.Assembler || dst.Type == BuildingType.AdvancedAssembler || dst.Type == BuildingType.Lab) &&
                (dst.Type != BuildingType.Lab || src.BeltItem == ItemType.SciencePack) && (b.Type != BuildingType.FilterInserter || b.FilterItem == ItemType.None || b.FilterItem == src.BeltItem) && dst.Input < GameConfig.MachineInventoryCapacity && (dst.Type == BuildingType.Assembler || dst.Type == BuildingType.AdvancedAssembler || dst.Input == 0 || dst.InputItem == src.BeltItem))
            { if (dst.Type == BuildingType.Assembler || dst.Type == BuildingType.AdvancedAssembler) AddMachineItem(dst, src.BeltItem); else { dst.InputItem = src.BeltItem; dst.Input++; } src.BeltItem = ItemType.None; src.BeltProgress = 0; }
            else if (_buildings.TryGetValue(to, out dst) && dst.Output > 0 && dst.OutputItem != ItemType.None && _buildings.TryGetValue(from, out src) && (src.Type == BuildingType.Belt || src.Type == BuildingType.FastBelt) && src.BeltItem == ItemType.None && (b.Type != BuildingType.FilterInserter || b.FilterItem == ItemType.None || b.FilterItem == dst.OutputItem))
            { src.BeltItem = dst.OutputItem; dst.Output--; }
        }
    }

    private void PushMachineOutputs()
    {
        foreach(var b in _buildings.Values) if(b.Output>0 && b.OutputItem!=ItemType.None)
        {
            Vector2I next = new Vector2I(b.X, b.Y) + _dirs[b.Rotation];
            if(_buildings.TryGetValue(next,out var belt) && (belt.Type==BuildingType.Belt || belt.Type==BuildingType.FastBelt || belt.Type==BuildingType.Splitter || belt.Type==BuildingType.UndergroundBelt) && belt.BeltItem==ItemType.None)
            { belt.BeltItem=b.OutputItem; belt.BeltProgress=0; b.Output--; }
            else if (b.Type == BuildingType.Miner && !_buildings.ContainsKey(next))
            {
                // Burner miners eject each mined item onto the tile directly in
                // front of their output. The player must walk over and collect it.
                AddDroppedItem(next, b.OutputItem, 1);
                b.Output--;
            }
            else if(!_buildings.ContainsKey(next) && Add(b.OutputItem) > 0) { b.Output--; }
        }
    }


    private void AddDroppedItem(Vector2I tile, ItemType item, int count)
    {
        if (item == ItemType.None || count <= 0) return;
        if (!_droppedItems.TryGetValue(tile, out var stacks))
            _droppedItems[tile] = stacks = new Dictionary<ItemType, int>();
        stacks[item] = stacks.GetValueOrDefault(item) + count;
    }

    public const int MinerMiningRadius = 2; // 5x5 square.

    private int InitialResourceAmount(Vector2I tile)
    {
        unchecked
        {
            uint h = (uint)(tile.X * 374761393 + tile.Y * 668265263 + WorldGenerator.Seed * 1442695041);
            h ^= h >> 13; h *= 1274126177; h ^= h >> 16;
            return 1800 + (int)(h % 4201);
        }
    }

    public int ResourceRemaining(Vector2I tile)
    {
        if (WorldGenerator.GetTile(tile.X, tile.Y).Resource == ResourceType.None) return 0;
        if (!_resourceAmounts.TryGetValue(tile, out int amount))
            _resourceAmounts[tile] = amount = InitialResourceAmount(tile);
        return amount;
    }

    public bool IsResourceDepleted(Vector2I tile) =>
        WorldGenerator.GetTile(tile.X, tile.Y).Resource != ResourceType.None && ResourceRemaining(tile) <= 0;

    private bool HasResourceInMinerArea(Vector2I center)
    {
        for (int y = -MinerMiningRadius; y <= MinerMiningRadius; y++)
        for (int x = -MinerMiningRadius; x <= MinerMiningRadius; x++)
            if (ResourceRemaining(center + new Vector2I(x, y)) > 0) return true;
        return false;
    }

    private static ItemType ResourceToItem(ResourceType resource) => resource switch
    {
        ResourceType.Iron => ItemType.IronOre,
        ResourceType.Copper => ItemType.CopperOre,
        ResourceType.Coal => ItemType.Coal,
        ResourceType.Stone => ItemType.Stone,
        ResourceType.Oil => ItemType.Oil,
        _ => ItemType.None
    };

    private ItemType FindNextResourceInMinerArea(BuildingState miner)
    {
        const int width = MinerMiningRadius * 2 + 1;
        const int area = width * width;
        int start = ((miner.MiningCursor % area) + area) % area;
        for (int offset = 0; offset < area; offset++)
        {
            int index = (start + offset) % area;
            int x = index % width - MinerMiningRadius;
            int y = index / width - MinerMiningRadius;
            Vector2I tile = new(miner.X + x, miner.Y + y);
            ResourceType resource = WorldGenerator.GetTile(tile.X, tile.Y).Resource;
            ItemType item = ResourceToItem(resource);
            if (item == ItemType.None || ResourceRemaining(tile) <= 0) continue;
            _resourceAmounts[tile] = ResourceRemaining(tile) - 1;
            miner.MiningCursor = (index + 1) % area;
            return item;
        }
        return ItemType.None;
    }

    public bool CanPlace(Vector2I tile, BuildingType type, out string reason)
    {
        if (_buildings.ContainsKey(tile)) { reason = "Tile occupied"; return false; }
        BuildingDefinition definition = BuildingCatalog.Get(type);
        var (terrain, resource) = WorldGenerator.GetTile(tile.X, tile.Y);
        if (terrain == TerrainType.Water && !definition.RequiresWater && type != BuildingType.Pipe) { reason = "Cannot build on water"; return false; }
        if (definition.RequiresOre && !HasResourceInMinerArea(tile)) { reason = "No remaining ore in miner's 5x5 mining area"; return false; }
        if (definition.RequiresWater && terrain != TerrainType.Water && !(type == BuildingType.Pump && resource == ResourceType.Oil)) { reason = "Pumps require water or an oil deposit"; return false; }
        if (_researchLevel < definition.RequiredResearchTier) { reason = $"{definition.DisplayName} requires tier {definition.RequiredResearchTier}"; return false; }
        if (Count(ItemType.IronPlate) < definition.IronPlateCost || Count(ItemType.Stone) < definition.StoneCost || Count(ItemType.Gear) < definition.GearCost || Count(ItemType.Coal) < definition.CoalCost)
        { reason = $"Need {definition.IronPlateCost} iron plates, {definition.StoneCost} stone, {definition.GearCost} gears and {definition.CoalCost} coal"; return false; }
        reason = "Ready to build"; return true;
    }

    public void Place(Vector2I tile, BuildingType type)
    {
        if (!CanPlace(tile, type, out string reason)) { Status = reason; StateChanged?.Invoke(); return; }
        BuildingDefinition definition = BuildingCatalog.Get(type);
        Take(ItemType.IronPlate, definition.IronPlateCost); Take(ItemType.Stone, definition.StoneCost);
        Take(ItemType.Gear, definition.GearCost); Take(ItemType.Coal, definition.CoalCost);
        _buildings[tile] = new BuildingState { X = tile.X, Y = tile.Y, Type = type, Rotation = _rotation };
        Status = $"Built {definition.DisplayName}"; StateChanged?.Invoke();
    }
    public void Remove(Vector2I tile) { if(_buildings.Remove(tile)) Status="Building removed"; StateChanged?.Invoke(); }
    public void RotatePreview()=>_rotation=(_rotation+1)%4;
    public BuildingType? BuildingAt(Vector2I p)=>_buildings.TryGetValue(p,out var b)?b.Type:null;

    public void Interact(Vector2I tile)
    {
        if(!_buildings.TryGetValue(tile,out var b))
        {
            if (_droppedItems.TryGetValue(tile, out var stacks))
            {
                bool pickedUp = false;
                foreach (var item in new List<ItemType>(stacks.Keys))
                {
                    int collected = Add(item, stacks[item]);
                    stacks[item] -= collected;
                    if (stacks[item] <= 0) stacks.Remove(item);
                    if (collected > 0) { Status = $"Picked up {collected} {ItemCatalog.Get(item).DisplayName}"; pickedUp = true; break; }
                }
                if (stacks.Count == 0) _droppedItems.Remove(tile);
                if (pickedUp) { StateChanged?.Invoke(); return; }
            }
            Status=$"{WorldRenderer.GetTileDescription(tile)} at {tile}"; return;
        }
        if (b.Output > 0 && b.OutputItem != ItemType.None)
        {
            int collected = Add(b.OutputItem, b.Output);
            b.Output -= collected;
            Status = collected > 0 ? $"Collected {collected} {ItemCatalog.Get(b.OutputItem).DisplayName}" : "Inventory full";
            StateChanged?.Invoke();
            return;
        }
        switch(b.Type)
        {
            case BuildingType.Miner:
                if (b.Fuel < GameConfig.MachineInventoryCapacity && Take(ItemType.Coal))
                { b.Fuel++; Status = $"Loaded coal · miner fuel {b.Fuel}/{GameConfig.MachineInventoryCapacity}"; }
                else if (b.Fuel < GameConfig.MachineInventoryCapacity && Take(ItemType.Wood))
                { b.Fuel++; Status = $"Loaded wood · miner fuel {b.Fuel}/{GameConfig.MachineInventoryCapacity}"; }
                else Status = $"Miner fuel {b.Fuel}/{GameConfig.MachineInventoryCapacity} · output tile: facing direction";
                break;
            case BuildingType.Furnace:
                if (b.Input < GameConfig.MachineInventoryCapacity && (b.Input == 0 || b.InputItem == ItemType.IronOre) && Take(ItemType.IronOre)) { b.Input++; b.InputItem=ItemType.IronOre; Status="Loaded iron ore"; }
                else if (b.Input < GameConfig.MachineInventoryCapacity && (b.Input == 0 || b.InputItem == ItemType.CopperOre) && Take(ItemType.CopperOre)) { b.Input++; b.InputItem=ItemType.CopperOre; Status="Loaded copper ore"; }
                else if (b.Input < GameConfig.MachineInventoryCapacity && (b.Input == 0 || b.InputItem == ItemType.IronPlate) && Take(ItemType.IronPlate)) { b.Input++; b.InputItem=ItemType.IronPlate; Status="Loaded iron plate for steel"; }
                else if (b.Fuel < GameConfig.MachineInventoryCapacity && Take(ItemType.Coal)) { b.Fuel++; Status="Loaded furnace coal"; }
                else Status=$"Furnace input {b.Input}, fuel {b.Fuel}, output {b.Output}"; break;
            case BuildingType.Assembler:
            case BuildingType.AdvancedAssembler:
                if (b.Input <= GameConfig.MachineInventoryCapacity - 2 && Take(ItemType.IronPlate, 2)) { AddMachineItem(b, ItemType.IronPlate, 2); Status = "Loaded 2 iron plates"; }
                else if (b.Input < GameConfig.MachineInventoryCapacity && Take(ItemType.CopperPlate)) { AddMachineItem(b, ItemType.CopperPlate); Status = "Loaded copper plate"; }
                else Status = $"Assembler input {b.Input}/16 · output {b.Output}";
                break;
            case BuildingType.FilterInserter:
                var filterItems = Enum.GetValues<ItemType>().Where(x => x != ItemType.None).ToArray();
                int filterIndex = Array.IndexOf(filterItems, b.FilterItem);
                b.FilterItem = filterItems[(filterIndex + 1) % filterItems.Length];
                Status = $"Inserter filter: {ItemCatalog.Get(b.FilterItem).DisplayName}";
                break;
            case BuildingType.BurnerGenerator: if(b.Fuel<GameConfig.MachineInventoryCapacity && Take(ItemType.Coal)) { b.Fuel++; Status="Generator fueled"; } else Status=$"Generator fuel {b.Fuel}"; break;
            case BuildingType.Lab: if(b.Input<GameConfig.MachineInventoryCapacity && Take(ItemType.SciencePack)) { b.Input++; Status="Science pack inserted"; } else Status=$"Lab science {b.Input}/5"; break;
            case BuildingType.Turret: if (b.Fuel < GameConfig.MachineInventoryCapacity && Take(ItemType.Ammo, 1)) { b.Fuel++; Status = $"Turret ammunition {b.Fuel}"; } else Status = $"Turret ammunition {b.Fuel}/{GameConfig.MachineInventoryCapacity}"; break;
            case BuildingType.TrainStation:
                if (!_train.Active && _train.Cargo.Count > 0)
                {
                    foreach (var item in new List<ItemType>(_train.Cargo.Keys))
                    {
                        int moved = Add(item, Math.Min(20, _train.Cargo[item]));
                        if (moved > 0) { _train.Cargo[item] -= moved; if (_train.Cargo[item] <= 0) _train.Cargo.Remove(item); Status = $"Unloaded train: {moved} {item}"; break; }
                    }
                }
                else if (!_train.Active)
                {
                    Vector2I station = new(b.X, b.Y); Vector2I railTile = station + _dirs[b.Rotation];
                    if (_buildings.TryGetValue(railTile, out var rail) && rail.Type == BuildingType.Rail) { _train.X = railTile.X; _train.Y = railTile.Y; _train.PreviousX = b.X; _train.PreviousY = b.Y; _train.Rotation = b.Rotation; _train.Active = true; Status = "Train dispatched"; }
                    else Status = "Place rail directly in front of the station first";
                }
                else
                {
                    foreach (var item in new List<ItemType>(_inventory.Keys))
                    {
                        int moved = Math.Min(20, Count(item));
                        moved = Math.Min(moved, GameConfig.StorageCapacity - b.StoredItems.Values.Sum());
                        if (moved > 0) { Take(item, moved); b.StoredItems[item] = b.StoredItems.GetValueOrDefault(item) + moved; Status = $"Station cargo loaded: {moved} {item}"; break; }
                    }
                    if (Status == "Ready") Status = $"Station storage: {b.StoredItems.Values.Sum()}/{GameConfig.StorageCapacity}";
                }
                break;
            case BuildingType.ChemicalPlant: Status = $"Chemical plant · {b.Fluid} {b.FluidAmount} · {b.SecondaryFluid} {b.SecondaryFluidAmount} · output {b.Output}"; break;
            case BuildingType.OilRefinery: Status = $"Oil refinery · crude {b.FluidAmount}/100 · gas {b.SecondaryFluidAmount}/100"; break;
            case BuildingType.FluidTank: Status = $"Fluid tank · {b.Fluid} {b.FluidAmount}/500"; break;
            case BuildingType.Pump: Status = $"Pump · {b.Fluid} {b.FluidAmount}/100"; break;
            case BuildingType.Pipe: Status = $"Pipe · {b.Fluid} {b.FluidAmount}/100"; break;
            case BuildingType.Storage:
                if (_inventory.Count > 0 && b.StoredItems.Values.Sum() < GameConfig.StorageCapacity)
                {
                    foreach (var item in new List<ItemType>(_inventory.Keys)) { int moved = Math.Min(10, Count(item)); if (moved > 0) { moved = Math.Min(moved, GameConfig.StorageCapacity - b.StoredItems.Values.Sum()); if (moved <= 0) { Status = "Storage is full"; break; } Take(item, moved); b.StoredItems[item] = b.StoredItems.GetValueOrDefault(item) + moved; Status = $"Stored {moved} {item}"; break; } }
                }
                else if (b.StoredItems.Count > 0)
                {
                    foreach (var item in new List<ItemType>(b.StoredItems.Keys)) { int moved = Add(item, Math.Min(10, b.StoredItems[item])); if (moved <= 0) { Status = "Inventory full"; break; } b.StoredItems[item] -= moved; if (b.StoredItems[item] <= 0) b.StoredItems.Remove(item); Status = $"Retrieved {moved} {item}"; break; }
                }
                else Status = "Storage is empty";
                break;
            case BuildingType.RocketSilo: if(Take(ItemType.RocketPart,100)) { Status="ROCKET LAUNCHED! You completed Foundry."; } else Status="Rocket needs 100 rocket parts"; break;
            default:
                if (b.Output > 0)
                {
                    int collected = Add(b.OutputItem, b.Output);
                    b.Output -= collected;
                    Status = collected > 0 ? $"Collected {collected} {b.OutputItem}" : "Inventory full";
                }
                else Status=$"{b.Type} · output {b.Output}";
                break;
        }
        StateChanged?.Invoke();
    }

    public bool CraftRecipe(string recipeName)
    {
        RecipeDefinition? recipe = RecipeCatalog.All.FirstOrDefault(r => r.Name == recipeName && r.HandCraftable);
        if (recipe == null) { Status = "Recipe is not available for hand crafting"; return false; }
        if (_researchLevel < recipe.RequiredResearchTier) { Status = $"Requires research tier {recipe.RequiredResearchTier}"; return false; }
        if (!recipe.Inputs.All(pair => Count(pair.Key) >= pair.Value)) { Status = "Not enough ingredients"; return false; }
        if (Count(recipe.Output) + recipe.OutputCount > GameConfig.InventoryStackLimit || (Count(recipe.Output) == 0 && _inventory.Count >= GameConfig.InventorySlotCount)) { Status = "Inventory is full"; return false; }
        foreach (var pair in recipe.Inputs) Take(pair.Key, pair.Value);
        Add(recipe.Output, recipe.OutputCount);
        _totalItemsProduced += recipe.OutputCount;
        Status = $"Crafted {recipe.OutputCount} {ItemCatalog.Get(recipe.Output).DisplayName}";
        StateChanged?.Invoke();
        return true;
    }

    public void DropInventoryAt(Vector2I tile, int amount = 10)
    {
        foreach (var item in new List<ItemType>(_inventory.Keys))
        {
            int dropped = Math.Min(amount, Count(item));
            if (dropped <= 0) continue;
            Take(item, dropped);
            if (!_droppedItems.TryGetValue(tile, out var stacks)) _droppedItems[tile] = stacks = new Dictionary<ItemType, int>();
            stacks[item] = stacks.GetValueOrDefault(item) + dropped;
            Status = $"Dropped {dropped} {ItemCatalog.Get(item).DisplayName}";
            StateChanged?.Invoke();
            return;
        }
        Status = "No items to drop";
    }

    public FactorySaveData Export()
    {
        var d=new FactorySaveData{SaveVersion=GameConfig.SaveVersion,WorldSeed=WorldGenerator.Seed,ResearchLevel=_researchLevel,ResearchPoints=_researchPoints,TotalItemsProduced=_totalItemsProduced,Inventory=new Dictionary<ItemType,int>(_inventory), Train=new TrainState { X=_train.X, Y=_train.Y, Rotation=_train.Rotation, PreviousX=_train.PreviousX, PreviousY=_train.PreviousY, Timer=_train.Timer, Active=_train.Active, Cargo=new Dictionary<ItemType,int>(_train.Cargo) }, EnemySpawnTimer=_enemySpawnTimer};
        foreach (var enemy in _enemies) d.Enemies.Add(new EnemyState { X=enemy.X, Y=enemy.Y, Health=enemy.Health, AttackTimer=enemy.AttackTimer });
        foreach (var node in _resourceAmounts) d.ResourceNodes.Add(new ResourceNodeState { X = node.Key.X, Y = node.Key.Y, Remaining = node.Value });
        foreach(var b in _buildings.Values) d.Buildings.Add(b);
        foreach (var cell in _droppedItems)
            foreach (var stack in cell.Value)
                d.DroppedItems.Add(new DroppedStackState { X = cell.Key.X, Y = cell.Key.Y, Item = stack.Key, Count = stack.Value });
        return d;
    }
    public bool Import(FactorySaveData d)
    {
        if (d.SaveVersion > GameConfig.SaveVersion)
        {
            Status = $"Save version {d.SaveVersion} is newer than this game supports";
            return false;
        }
        if (d.Buildings is null || d.Inventory is null)
        {
            Status = "Save file is missing required data";
            return false;
        }

        WorldGenerator.SetSeed(d.WorldSeed);
        var restoredBuildings = new Dictionary<Vector2I, BuildingState>();
        foreach (BuildingState? building in d.Buildings)
        {
            if (building is null || !Enum.IsDefined(building.Type)) continue;
            building.Rotation = ((building.Rotation % 4) + 4) % 4;
            building.Health = Math.Clamp(building.Health, 1, 100);
            building.CombatTimer = Math.Max(0, building.CombatTimer);
            building.Input = Math.Clamp(building.Input, 0, GameConfig.MachineInventoryCapacity);
            building.Output = Math.Clamp(building.Output, 0, GameConfig.MachineInventoryCapacity);
            building.Fuel = Math.Clamp(building.Fuel, 0, GameConfig.MachineInventoryCapacity);
            building.FluidAmount = Math.Clamp(building.FluidAmount, 0, building.Type == BuildingType.FluidTank ? 500 : 100);
            building.SecondaryFluidAmount = Math.Clamp(building.SecondaryFluidAmount, 0, 100);
            if (!Enum.IsDefined(building.Fluid)) building.Fluid = FluidType.None;
            if (!Enum.IsDefined(building.SecondaryFluid)) building.SecondaryFluid = FluidType.None;
            if (!Enum.IsDefined(building.FilterItem)) building.FilterItem = ItemType.None;
            building.StoredItems ??= new Dictionary<ItemType, int>();
            building.MachineItems ??= new Dictionary<ItemType, int>();
            if ((building.Type == BuildingType.Assembler || building.Type == BuildingType.AdvancedAssembler) && building.MachineItems.Count == 0 && building.Input > 0 && building.InputItem != ItemType.None)
                building.MachineItems[building.InputItem] = building.Input;
            foreach (var item in new List<ItemType>(building.MachineItems.Keys))
                if (!Enum.IsDefined(item) || item == ItemType.None || building.MachineItems[item] <= 0) building.MachineItems.Remove(item);
            building.Input = (building.Type == BuildingType.Assembler || building.Type == BuildingType.AdvancedAssembler) ? building.MachineItems.Values.Sum() : building.Input;
            foreach (var item in new List<ItemType>(building.StoredItems.Keys))
            {
                if (!Enum.IsDefined(item) || building.StoredItems[item] <= 0) building.StoredItems.Remove(item);
                else building.StoredItems[item] = Math.Min(building.StoredItems[item], GameConfig.StorageCapacity);
            }
            if (building.StoredItems.Values.Sum() > GameConfig.StorageCapacity)
            {
                int remaining = GameConfig.StorageCapacity;
                foreach (var item in new List<ItemType>(building.StoredItems.Keys))
                {
                    int keep = Math.Min(remaining, building.StoredItems[item]);
                    if (keep <= 0) building.StoredItems.Remove(item); else building.StoredItems[item] = keep;
                    remaining -= keep;
                }
            }
            restoredBuildings[new Vector2I(building.X, building.Y)] = building;
        }
        _buildings.Clear();
        foreach (var pair in restoredBuildings) _buildings.Add(pair.Key, pair.Value);
        _resourceAmounts.Clear();
        if (d.ResourceNodes is not null)
            foreach (var node in d.ResourceNodes)
                if (node is not null && WorldGenerator.GetTile(node.X, node.Y).Resource != ResourceType.None)
                    _resourceAmounts[new Vector2I(node.X, node.Y)] = Math.Clamp(node.Remaining, 0, 100000);
        _droppedItems.Clear();
        if (d.DroppedItems is not null)
            foreach (var stack in d.DroppedItems)
            {
                if (stack is null || !Enum.IsDefined(stack.Item) || stack.Item == ItemType.None || stack.Count <= 0) continue;
                var tile = new Vector2I(stack.X, stack.Y);
                if (!_droppedItems.TryGetValue(tile, out var stacks)) _droppedItems[tile] = stacks = new Dictionary<ItemType, int>();
                stacks[stack.Item] = Math.Min(GameConfig.InventoryStackLimit, stacks.GetValueOrDefault(stack.Item) + stack.Count);
            }
        _inventory.Clear();
        foreach (var pair in d.Inventory)
            if (Enum.IsDefined(pair.Key) && pair.Key != ItemType.None && pair.Value > 0 && _inventory.Count < GameConfig.InventorySlotCount)
                _inventory[pair.Key] = Math.Min(pair.Value, GameConfig.InventoryStackLimit);
        _totalItemsProduced = Math.Max(0, d.TotalItemsProduced);
        _researchLevel = Math.Clamp(d.ResearchLevel, 0, 5);
        _researchPoints = Math.Clamp(d.ResearchPoints, 0, 4);
        _enemies.Clear(); if (d.Enemies is not null) _enemies.AddRange(d.Enemies.Where(e => e is not null && e.Health > 0).Take(32));
        if (d.Train is not null) { _train.X=d.Train.X; _train.Y=d.Train.Y; _train.Rotation=Math.Clamp(d.Train.Rotation,0,3); _train.PreviousX=d.Train.PreviousX; _train.PreviousY=d.Train.PreviousY; _train.Timer=Math.Max(0,d.Train.Timer); _train.Active=d.Train.Active; _train.Cargo=d.Train.Cargo ?? new Dictionary<ItemType,int>(); } else { _train.Active=false; _train.Cargo.Clear(); }
        _enemySpawnTimer = Math.Max(0, d.EnemySpawnTimer);
        WorldGenerator.SetSeed(d.WorldSeed);
        Status = "Factory loaded";
        StateChanged?.Invoke();
        return true;
    }

}
