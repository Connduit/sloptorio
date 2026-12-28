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

public sealed class FactorySaveData
{
    public List<BuildingState> Buildings { get; set; } = new();
    public List<DroppedStackState> DroppedItems { get; set; } = new();
    public Dictionary<ItemType, int> Inventory { get; set; } = new();
    public int ResearchPoints { get; set; }
    public int SaveVersion { get; set; } = GameConfig.SaveVersion;
    public int WorldSeed { get; set; } = GameConfig.WorldSeed;
    public int ResearchLevel { get; set; }
    public long TotalItemsProduced { get; set; }
}

public partial class FactorySimulation : Node
{
    private readonly Dictionary<Vector2I, BuildingState> _buildings = new();
    private readonly Dictionary<ItemType, int> _inventory = new();
    private readonly Dictionary<Vector2I, Dictionary<ItemType, int>> _droppedItems = new();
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
        foreach (var b in _buildings.Values)
        {
            b.Timer += dt;
            switch (b.Type)
            {
                case BuildingType.Miner:
                    if (b.Timer >= 1.4 && b.Output < GameConfig.MachineInventoryCapacity)
                    {
                        b.Timer = 0;
                        var r = WorldGenerator.GetTile(b.X, b.Y).Resource;
                        ItemType item = r switch { ResourceType.Iron => ItemType.IronOre, ResourceType.Copper => ItemType.CopperOre, ResourceType.Coal => ItemType.Coal, ResourceType.Stone => ItemType.Stone, ResourceType.Oil => ItemType.Oil, _ => ItemType.None };
                        if (item != ItemType.None && b.Fuel > 0) { b.Fuel--; b.OutputItem = item; b.Output++; b.ProductionCount++; _totalItemsProduced++; }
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
                    if (b.Timer >= 2.0 && b.Output < 8 && TryUsePower(b, 2))
                    {
                        RecipeDefinition? recipe = RecipeCatalog.FindMachineRecipe(b.MachineItems, _researchLevel);
                        if (recipe != null && TryConsumeRecipeFromMachine(b, recipe))
                        {
                            b.Timer = 0; b.Output++; b.OutputItem = recipe.Output; b.ProductionCount++; _totalItemsProduced++;
                        }
                        else if (TryCraftFromInventory(b)) { b.Timer = 0; }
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
                else if (target.Type == BuildingType.Assembler && target.Input < GameConfig.MachineInventoryCapacity)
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
                _buildings.TryGetValue(to, out var dst) && (dst.Type == BuildingType.Furnace || dst.Type == BuildingType.Assembler || dst.Type == BuildingType.Lab) &&
                (dst.Type != BuildingType.Lab || src.BeltItem == ItemType.SciencePack) && (b.Type != BuildingType.FilterInserter || b.FilterItem == ItemType.None || b.FilterItem == src.BeltItem) && dst.Input < GameConfig.MachineInventoryCapacity && (dst.Type == BuildingType.Assembler || dst.Input == 0 || dst.InputItem == src.BeltItem))
            { if (dst.Type == BuildingType.Assembler) AddMachineItem(dst, src.BeltItem); else { dst.InputItem = src.BeltItem; dst.Input++; } src.BeltItem = ItemType.None; src.BeltProgress = 0; }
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
            else if(!_buildings.ContainsKey(next) && Add(b.OutputItem) > 0) { b.Output--; }
        }
    }

    public bool CanPlace(Vector2I tile, BuildingType type, out string reason)
    {
        if (_buildings.ContainsKey(tile)) { reason = "Tile occupied"; return false; }
        BuildingDefinition definition = BuildingCatalog.Get(type);
        var (terrain, resource) = WorldGenerator.GetTile(tile.X, tile.Y);
        if (terrain == TerrainType.Water && !definition.RequiresWater && type != BuildingType.Pipe) { reason = "Cannot build on water"; return false; }
        if (definition.RequiresOre && resource == ResourceType.None) { reason = "Place miners on ore"; return false; }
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
                if (b.Fuel < GameConfig.MachineInventoryCapacity && Take(ItemType.Coal)) { b.Fuel++; Status = $"Miner fuel {b.Fuel}"; }
                else if (b.Output > 0) { int collected = Add(b.OutputItem, b.Output); b.Output -= collected; Status = $"Collected {collected} {b.OutputItem}"; }
                else Status = $"Miner fuel {b.Fuel} · output {b.Output}";
                break;
            case BuildingType.Furnace:
                if (b.Input < GameConfig.MachineInventoryCapacity && (b.Input == 0 || b.InputItem == ItemType.IronOre) && Take(ItemType.IronOre)) { b.Input++; b.InputItem=ItemType.IronOre; Status="Loaded iron ore"; }
                else if (b.Input < GameConfig.MachineInventoryCapacity && (b.Input == 0 || b.InputItem == ItemType.CopperOre) && Take(ItemType.CopperOre)) { b.Input++; b.InputItem=ItemType.CopperOre; Status="Loaded copper ore"; }
                else if (b.Input < GameConfig.MachineInventoryCapacity && (b.Input == 0 || b.InputItem == ItemType.IronPlate) && Take(ItemType.IronPlate)) { b.Input++; b.InputItem=ItemType.IronPlate; Status="Loaded iron plate for steel"; }
                else if (b.Fuel < GameConfig.MachineInventoryCapacity && Take(ItemType.Coal)) { b.Fuel++; Status="Loaded furnace coal"; }
                else Status=$"Furnace input {b.Input}, fuel {b.Fuel}, output {b.Output}"; break;
            case BuildingType.Assembler:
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
        var d=new FactorySaveData{SaveVersion=GameConfig.SaveVersion,WorldSeed=WorldGenerator.Seed,ResearchLevel=_researchLevel,ResearchPoints=_researchPoints,TotalItemsProduced=_totalItemsProduced,Inventory=new Dictionary<ItemType,int>(_inventory)};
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

        var restoredBuildings = new Dictionary<Vector2I, BuildingState>();
        foreach (BuildingState? building in d.Buildings)
        {
            if (building is null || !Enum.IsDefined(building.Type)) continue;
            building.Rotation = ((building.Rotation % 4) + 4) % 4;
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
            if (building.Type == BuildingType.Assembler && building.MachineItems.Count == 0 && building.Input > 0 && building.InputItem != ItemType.None)
                building.MachineItems[building.InputItem] = building.Input;
            foreach (var item in new List<ItemType>(building.MachineItems.Keys))
                if (!Enum.IsDefined(item) || item == ItemType.None || building.MachineItems[item] <= 0) building.MachineItems.Remove(item);
            building.Input = building.Type == BuildingType.Assembler ? building.MachineItems.Values.Sum() : building.Input;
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
        WorldGenerator.SetSeed(d.WorldSeed);
        Status = "Factory loaded";
        StateChanged?.Invoke();
        return true;
    }

}
