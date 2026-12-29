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
    public ItemType FuelItem { get; set; }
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
    public bool UndergroundExit { get; set; }
    public bool UndergroundPaired { get; set; }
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

public sealed class TreeNodeState
{
    public int X { get; set; }
    public int Y { get; set; }
    public int HitsRemaining { get; set; }
    public float FallProgress { get; set; }
    public bool IsFalling { get; set; }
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
    public int LastStationX { get; set; }
    public int LastStationY { get; set; }
    public bool HasLastStation { get; set; }
    public Dictionary<ItemType, int> Cargo { get; set; } = new();
}

public sealed class FactorySaveData
{
    public List<BuildingState> Buildings { get; set; } = new();
    public List<ResourceNodeState> ResourceNodes { get; set; } = new();
    public List<TreeNodeState> TreeNodes { get; set; } = new();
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
    public bool RocketLaunchActive { get; set; }
    public double RocketLaunchProgress { get; set; }
    public int RocketLaunchX { get; set; }
    public int RocketLaunchY { get; set; }
    public int RocketsLaunched { get; set; }
}

public partial class FactorySimulation : Node
{
    private readonly Dictionary<Vector2I, BuildingState> _buildings = new();
    private readonly Dictionary<ItemType, int> _inventory = new();
    private readonly Dictionary<Vector2I, Dictionary<ItemType, int>> _droppedItems = new();
    private readonly Dictionary<Vector2I, int> _resourceAmounts = new();
    private readonly Dictionary<Vector2I, int> _treeHitsRemaining = new();
    private readonly Dictionary<Vector2I, float> _treeFallProgress = new();
    private readonly Dictionary<Vector2I, float> _treeHitFlash = new();
    private readonly List<EnemyState> _enemies = new();
    private readonly TrainState _train = new();
    private Vector2 _playerPosition;
    private double _enemySpawnTimer;
    private double _accumulator;
    private int _rotation;
    private int _researchPoints;
    private int _researchLevel;
    private long _totalItemsProduced;
    private bool _rocketLaunchActive;
    private double _rocketLaunchProgress;
    private Vector2I _rocketLaunchTile;
    private int _rocketsLaunched;
    private const double RocketLaunchDurationSeconds = 18.0;
    private int _powerGenerated;
    private int _powerConsumed;
    // Per-source allocation prevents disconnected generators from powering unrelated networks.
    private readonly Dictionary<Vector2I, int> _sourcePowerUsed = new();
    private readonly Dictionary<Vector2I, int> _sourcePowerCapacity = new();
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
    public bool RocketLaunchActive => _rocketLaunchActive;
    public double RocketLaunchProgress => _rocketLaunchActive ? _rocketLaunchProgress : 0;
    public double RocketLaunchProgressRatio => _rocketLaunchActive ? Math.Clamp(_rocketLaunchProgress / RocketLaunchDurationSeconds, 0, 1) : 0;
    public Vector2I RocketLaunchTile => _rocketLaunchTile;
    public int RocketsLaunched => _rocketsLaunched;
    public bool VictoryAchieved => _rocketsLaunched > 0;
    public void SetPlayerPosition(Vector2 position) => _playerPosition = position;
    public event Action? StateChanged;
    public event Action? TerrainChanged;
    public event Action? RocketLaunched;
    public Vector2I PreviewTile => _previewTile;
    public BuildingType PreviewType => _previewType;
    public bool HasPreview => _hasPreview;

    public override void _Ready()
    {
        // New games begin with no raw materials or crafted components.
        // The axe and pickaxe are permanent hand tools controlled by the HUD.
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
        // Tree reactions are presentation-time animations, so they update at
        // frame rate rather than the slower factory simulation tick.
        if (UpdateTreeAnimations(Math.Clamp(delta, 0, 0.1))) TerrainChanged?.Invoke();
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
        UpdateRocketLaunch(dt);
        UpdateElectricity(dt);
        UpdateEnemies(dt);
        UpdateTrain(dt);
        foreach (var b in _buildings.Values)
        {
            b.Timer += dt;
            switch (b.Type)
            {
                case BuildingType.Miner:
                    if (b.Timer >= 1.4 / MachineSpeedMultiplier(b) && b.Output < GameConfig.MachineInventoryCapacity)
                    {
                        b.Timer = 0;
                        ItemType item = b.Fuel > 0 ? FindNextResourceInMinerArea(b, b.Output > 0 ? b.OutputItem : ItemType.None) : ItemType.None;
                        if (item != ItemType.None && b.Fuel > 0)
                        {
                            b.Fuel--; if (b.Fuel == 0) b.FuelItem = ItemType.None; b.OutputItem = item; b.Output++; b.ProductionCount++; _totalItemsProduced++;
                        }
                    }
                    break;
                case BuildingType.Furnace:
                    if (b.Timer >= 2.4 / MachineSpeedMultiplier(b) && b.Fuel > 0 && TryGetFurnaceRecipe(b.InputItem, out ItemType furnaceOutput, out int furnaceInput, out int furnaceOutputCount) &&
                        b.Input >= furnaceInput && CanAcceptOutput(b, furnaceOutput, furnaceOutputCount))
                    {
                        b.Timer = 0;
                        b.Input -= furnaceInput;
                        b.Fuel--; if (b.Fuel == 0) b.FuelItem = ItemType.None;
                        AddMachineOutput(b, furnaceOutput, furnaceOutputCount);
                    }
                    break;
                case BuildingType.Assembler:
                case BuildingType.AdvancedAssembler:
                    if (b.Timer >= (b.Type == BuildingType.AdvancedAssembler ? 1.0 : 2.0) / MachineSpeedMultiplier(b))
                    {
                        RecipeDefinition? recipe = RecipeCatalog.FindMachineRecipe(b.MachineItems, _researchLevel);
                        int powerCost = b.Type == BuildingType.AdvancedAssembler ? 3 : 2;
                        if (recipe != null && CanAcceptOutput(b, recipe.Output, recipe.OutputCount) &&
                            HasRecipeIngredients(b, recipe) && TryUsePower(b, powerCost) && TryConsumeRecipeFromMachine(b, recipe))
                        {
                            b.Timer = 0;
                            AddMachineOutput(b, recipe.Output, recipe.OutputCount);
                        }
                    }
                    break;
                case BuildingType.Turret:
                    b.CombatTimer += dt;
                    if (b.CombatTimer >= 0.8 && b.Fuel > 0)
                    {
                        EnemyState? target = _enemies.Where(e => new Vector2(e.X, e.Y).DistanceTo(new Vector2(b.X * WorldRenderer.TileSize + 16, b.Y * WorldRenderer.TileSize + 16)) <= 8 * WorldRenderer.TileSize).OrderBy(e => new Vector2(e.X, e.Y).DistanceTo(new Vector2(b.X * WorldRenderer.TileSize + 16, b.Y * WorldRenderer.TileSize + 16))).FirstOrDefault();
                        if (target != null) { target.Health -= 20; b.Fuel--; if (b.Fuel == 0) b.FuelItem = ItemType.None; b.CombatTimer = 0; if (target.Health <= 0) _enemies.Remove(target); }
                    }
                    break;
                case BuildingType.SolarPanel: b.Energy = 100; break;
                case BuildingType.Accumulator: break;
                case BuildingType.Lab:
                    ItemType expectedScience = _researchLevel >= 4 ? ItemType.SpaceScience : ItemType.SciencePack;
                    if (b.Timer >= 5 && b.Input > 0 && _researchLevel < 5 && b.InputItem == expectedScience && TryUsePower(b, 1))
                    {
                        b.Timer = 0;
                        b.Input--;
                        _researchPoints++;
                        if (b.Input <= 0) b.InputItem = ItemType.None;
                        if (_researchPoints >= 5)
                        {
                            _researchPoints = 0;
                            _researchLevel++;
                            Status = _researchLevel == 5
                                ? "Research complete: tier 5 · nuclear power and beacons unlocked"
                                : $"Research complete: tier {_researchLevel}";
                        }
                    }
                    break;
                case BuildingType.NuclearReactor:
                    if (b.Fuel > 0 && b.Timer >= 45)
                    {
                        b.Timer = 0;
                        b.Fuel--;
                        if (b.Fuel == 0) b.FuelItem = ItemType.None;
                    }
                    break;
                case BuildingType.Beacon:
                    b.Enabled = TryUsePower(b, 2);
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
                    if (b.Timer >= 4 / MachineSpeedMultiplier(b) && b.Fluid == FluidType.CrudeOil && b.FluidAmount >= 20 && b.SecondaryFluidAmount <= 80 && TryUsePower(b, 3))
                    {
                        b.Timer = 0; b.FluidAmount -= 20; b.SecondaryFluid = FluidType.PetroleumGas; b.SecondaryFluidAmount += 10;
                    }
                    break;
                case BuildingType.ChemicalPlant:
                    bool hasGas = (b.Fluid == FluidType.PetroleumGas && b.FluidAmount >= 10) || (b.SecondaryFluid == FluidType.PetroleumGas && b.SecondaryFluidAmount >= 10);
                    bool hasWater = (b.Fluid == FluidType.Water && b.FluidAmount >= 10) || (b.SecondaryFluid == FluidType.Water && b.SecondaryFluidAmount >= 10);
                    if (b.Timer >= 3 / MachineSpeedMultiplier(b) && hasGas && hasWater && b.Output < 8 && TryUsePower(b, 2))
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

    private const int TreeHitsToChop = 3;
    private const int WoodPerAxeHit = 2;
    private const int ManualMiningYield = 2;

    public bool IsTreePresent(Vector2I tile)
    {
        if (!WorldGenerator.HasTreeAt(tile.X, tile.Y)) return false;
        if (_treeFallProgress.TryGetValue(tile, out float progress)) return progress < 1f;
        return !_treeHitsRemaining.TryGetValue(tile, out int hits) || hits > 0;
    }

    public int TreeHitsRemaining(Vector2I tile) =>
        _treeHitsRemaining.TryGetValue(tile, out int hits) ? Math.Clamp(hits, 0, TreeHitsToChop) : TreeHitsToChop;

    public float TreeFallProgress(Vector2I tile) =>
        _treeFallProgress.TryGetValue(tile, out float progress) ? Mathf.Clamp(progress, 0, 1) : 0f;

    public bool TreeHitFlash(Vector2I tile) =>
        _treeHitFlash.TryGetValue(tile, out float remaining) && remaining > 0;

    public bool WasTreeChopped(Vector2I tile) =>
        WorldGenerator.HasTreeAt(tile.X, tile.Y) && _treeHitsRemaining.TryGetValue(tile, out int hits) && hits <= 0 && !_treeFallProgress.ContainsKey(tile);

    private int TreeHits(Vector2I tile) => TreeHitsRemaining(tile);

    private bool UpdateTreeAnimations(double delta)
    {
        bool changed = false;
        foreach (Vector2I tile in _treeHitFlash.Keys.ToArray())
        {
            float remaining = _treeHitFlash[tile] - (float)delta;
            if (remaining <= 0) _treeHitFlash.Remove(tile); else _treeHitFlash[tile] = remaining;
            changed = true;
        }
        foreach (Vector2I tile in _treeFallProgress.Keys.ToArray())
        {
            float progress = Math.Clamp(_treeFallProgress[tile] + (float)(delta / 0.85), 0f, 1f);
            if (progress >= 1f)
            {
                _treeFallProgress.Remove(tile);
                _treeHitsRemaining[tile] = 0;
            }
            else _treeFallProgress[tile] = progress;
            changed = true;
        }
        return changed;
    }

    private float MachineSpeedMultiplier(BuildingState machine)
    {
        Vector2I position = new(machine.X, machine.Y);
        bool boosted = _buildings.Values.Any(beacon => beacon.Type == BuildingType.Beacon && beacon.Enabled &&
            position.DistanceTo(new Vector2I(beacon.X, beacon.Y)) <= 6);
        return boosted ? 1.5f : 1f;
    }

    private void UpdateRocketLaunch(double delta)
    {
        if (!_rocketLaunchActive) return;
        if (!_buildings.TryGetValue(_rocketLaunchTile, out var launchSilo) || launchSilo.Type != BuildingType.RocketSilo)
        {
            _rocketLaunchActive = false;
            _rocketLaunchProgress = 0;
            Status = "Rocket launch aborted · rocket silo is unavailable";
            return;
        }
        _rocketLaunchProgress = Math.Min(RocketLaunchDurationSeconds, _rocketLaunchProgress + delta);
        if (_rocketLaunchProgress < RocketLaunchDurationSeconds) return;

        _rocketLaunchActive = false;
        _rocketsLaunched++;
        AddDroppedItem(_rocketLaunchTile, ItemType.SpaceScience, 10);
        Status = _rocketsLaunched == 1
            ? "ROCKET LAUNCHED! Victory achieved · 10 space science delivered beside the silo"
            : $"Rocket launched · {_rocketsLaunched} total launches · 10 space science delivered";
        RocketLaunched?.Invoke();
    }

    private void StartRocketLaunch(Vector2I siloTile)
    {
        _rocketLaunchTile = siloTile;
        _rocketLaunchProgress = 0;
        _rocketLaunchActive = true;
        Status = "Rocket sequence started · keep the silo clear and wait for launch";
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
        ResourceType.Uranium => ItemType.UraniumOre,
        _ => ItemType.None
    };

    private ItemType FindNextResourceInMinerArea(BuildingState miner, ItemType allowedOutput = ItemType.None)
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
            if (item == ItemType.None || (allowedOutput != ItemType.None && item != allowedOutput) || ResourceRemaining(tile) <= 0) continue;
            _resourceAmounts[tile] = ResourceRemaining(tile) - 1;
            miner.MiningCursor = (index + 1) % area;
            return item;
        }
        return ItemType.None;
    }

    public static string BuildingCostDescription(BuildingDefinition d)
    {
        var parts = new List<string>();
        if (d.IronPlateCost > 0) parts.Add($"{d.IronPlateCost} iron plates");
        if (d.StoneCost > 0) parts.Add($"{d.StoneCost} stone");
        if (d.GearCost > 0) parts.Add($"{d.GearCost} gears");
        if (d.CoalCost > 0) parts.Add($"{d.CoalCost} coal");
        if (d.SteelPlateCost > 0) parts.Add($"{d.SteelPlateCost} steel plates");
        if (d.ProcessingUnitCost > 0) parts.Add($"{d.ProcessingUnitCost} processing units");
        if (d.CircuitCost > 0) parts.Add($"{d.CircuitCost} circuits");
        if (d.BatteryCost > 0) parts.Add($"{d.BatteryCost} batteries");
        return parts.Count == 0 ? "Free" : string.Join(" · ", parts);
    }

    public bool CanPlace(Vector2I tile, BuildingType type, out string reason)
    {
        if (_buildings.ContainsKey(tile)) { reason = "Tile occupied"; return false; }
        if (IsTreePresent(tile)) { reason = "Clear this tree with your axe before building here"; return false; }
        BuildingDefinition definition = BuildingCatalog.Get(type);
        var (terrain, resource) = WorldGenerator.GetTile(tile.X, tile.Y);
        if (terrain == TerrainType.Water && !definition.RequiresWater && type != BuildingType.Pipe) { reason = "Cannot build on water"; return false; }
        if (definition.RequiresOre && !HasResourceInMinerArea(tile)) { reason = "No remaining ore in miner's 5x5 mining area"; return false; }
        if (definition.RequiresWater && terrain != TerrainType.Water && !(type == BuildingType.Pump && resource == ResourceType.Oil)) { reason = "Pumps require water or an oil deposit"; return false; }
        if (_researchLevel < definition.RequiredResearchTier) { reason = $"{definition.DisplayName} requires tier {definition.RequiredResearchTier}"; return false; }
        if (Count(ItemType.IronPlate) < definition.IronPlateCost || Count(ItemType.Stone) < definition.StoneCost ||
            Count(ItemType.Gear) < definition.GearCost || Count(ItemType.Coal) < definition.CoalCost ||
            Count(ItemType.SteelPlate) < definition.SteelPlateCost || Count(ItemType.ProcessingUnit) < definition.ProcessingUnitCost ||
            Count(ItemType.Circuit) < definition.CircuitCost || Count(ItemType.Battery) < definition.BatteryCost)
        { reason = $"Insufficient construction materials for {definition.DisplayName}: {BuildingCostDescription(definition)}"; return false; }
        reason = "Ready to build"; return true;
    }

    public void Place(Vector2I tile, BuildingType type)
    {
        if (!CanPlace(tile, type, out string reason)) { Status = reason; StateChanged?.Invoke(); return; }
        BuildingDefinition definition = BuildingCatalog.Get(type);
        Take(ItemType.IronPlate, definition.IronPlateCost); Take(ItemType.Stone, definition.StoneCost);
        Take(ItemType.Gear, definition.GearCost); Take(ItemType.Coal, definition.CoalCost);
        Take(ItemType.SteelPlate, definition.SteelPlateCost); Take(ItemType.ProcessingUnit, definition.ProcessingUnitCost);
        Take(ItemType.Circuit, definition.CircuitCost); Take(ItemType.Battery, definition.BatteryCost);
        var building = new BuildingState { X = tile.X, Y = tile.Y, Type = type, Rotation = _rotation };
        if (type == BuildingType.UndergroundBelt)
        {
            Vector2I direction = _dirs[_rotation];
            bool paired = false;
            // Prefer an existing unpaired entrance behind this tile.
            for (int distance = 2; distance <= 8; distance++)
            {
                Vector2I candidate = tile - direction * distance;
                if (_buildings.TryGetValue(candidate, out var existing) && existing.Type == BuildingType.UndergroundBelt && existing.Rotation == _rotation && !existing.UndergroundPaired)
                { building.UndergroundExit = true; building.UndergroundPaired = true; existing.UndergroundPaired = true; paired = true; break; }
            }
            // If an exit was placed first, this new tile becomes its entrance.
            if (!paired)
                for (int distance = 2; distance <= 8; distance++)
                {
                    Vector2I candidate = tile + direction * distance;
                    if (_buildings.TryGetValue(candidate, out var existing) && existing.Type == BuildingType.UndergroundBelt && existing.Rotation == _rotation && !existing.UndergroundPaired)
                    { existing.UndergroundExit = true; existing.UndergroundPaired = true; building.UndergroundPaired = true; paired = true; break; }
                }
        }
        _buildings[tile] = building;
        Status = $"Built {definition.DisplayName}"; StateChanged?.Invoke();
    }
    public void Remove(Vector2I tile)
    {
        if (_rocketLaunchActive && tile == _rocketLaunchTile)
        {
            Status = "Cannot dismantle the rocket silo during a launch sequence";
            StateChanged?.Invoke();
            return;
        }
        if (!_buildings.TryGetValue(tile, out var building)) return;
        _buildings.Remove(tile);
        // Never silently destroy machine contents when dismantling equipment.
        foreach (var pair in building.StoredItems) AddDroppedItem(tile, pair.Key, pair.Value);
        foreach (var pair in building.MachineItems) AddDroppedItem(tile, pair.Key, pair.Value);
        if (building.Input > 0 && building.InputItem != ItemType.None && building.MachineItems.Count == 0)
            AddDroppedItem(tile, building.InputItem, building.Input);
        if (building.Output > 0 && building.OutputItem != ItemType.None) AddDroppedItem(tile, building.OutputItem, building.Output);
        if (building.BeltItem != ItemType.None) AddDroppedItem(tile, building.BeltItem, 1);
        if (building.Fuel > 0)
        {
            ItemType fuelItem = building.FuelItem != ItemType.None ? building.FuelItem :
                (building.Type == BuildingType.Turret ? ItemType.Ammo : ItemType.Coal);
            AddDroppedItem(tile, fuelItem, building.Fuel);
        }
        Status = "Building removed; contents dropped on the ground";
        StateChanged?.Invoke();
    }
    public void RotatePreview()=>_rotation=(_rotation+1)%4;
    public BuildingType? BuildingAt(Vector2I p)=>_buildings.TryGetValue(p,out var b)?b.Type:null;

    public bool LoadFurnaceInput(Vector2I tile, ItemType item, int amount)
    {
        if (!_buildings.TryGetValue(tile, out var b) || b.Type != BuildingType.Furnace || amount <= 0 ||
            (item != ItemType.IronOre && item != ItemType.CopperOre && item != ItemType.IronPlate)) return false;
        int room = GameConfig.MachineInventoryCapacity - b.Input;
        int load = Math.Min(Math.Min(amount, room), Count(item));
        if (load <= 0 || (b.Input > 0 && b.InputItem != item))
        { Status = b.Input > 0 && b.InputItem != item ? "Empty the furnace input before changing material" : "No room or not enough material"; return false; }
        Take(item, load); b.InputItem = item; b.Input += load;
        Status = $"Loaded {load} {ItemCatalog.Get(item).DisplayName}";
        StateChanged?.Invoke(); return true;
    }

    public bool LoadFurnaceFuel(Vector2I tile, ItemType item, int amount)
    {
        if (!_buildings.TryGetValue(tile, out var b) || b.Type != BuildingType.Furnace || amount <= 0 ||
            (item != ItemType.Coal && item != ItemType.Wood && item != ItemType.RocketFuel)) return false;
        int room = GameConfig.MachineInventoryCapacity - b.Fuel;
        int load = Math.Min(Math.Min(amount, room), Count(item));
        if (load <= 0 || (b.Fuel > 0 && b.FuelItem != item))
        { Status = b.Fuel > 0 && b.FuelItem != item ? "Empty the fuel slot before changing fuel type" : "No room or not enough fuel"; return false; }
        Take(item, load); b.FuelItem = item; b.Fuel += load;
        Status = $"Loaded {load} {ItemCatalog.Get(item).DisplayName} as fuel";
        StateChanged?.Invoke(); return true;
    }

    public bool CollectFurnaceOutput(Vector2I tile)
    {
        if (!_buildings.TryGetValue(tile, out var b) || b.Type != BuildingType.Furnace || b.Output <= 0 || b.OutputItem == ItemType.None) return false;
        int collected = Add(b.OutputItem, b.Output);
        if (collected <= 0) { Status = "Inventory full"; return false; }
        b.Output -= collected; Status = $"Collected {collected} {ItemCatalog.Get(b.OutputItem).DisplayName}";
        StateChanged?.Invoke(); return true;
    }

    public bool RemoveFurnaceInput(Vector2I tile)
    {
        if (!_buildings.TryGetValue(tile, out var b) || b.Type != BuildingType.Furnace || b.Input <= 0 || b.InputItem == ItemType.None) return false;
        int moved = Add(b.InputItem, b.Input);
        if (moved <= 0) { Status = "Inventory full"; return false; }
        b.Input -= moved; if (b.Input == 0) b.InputItem = ItemType.None;
        Status = $"Returned {moved} input items"; StateChanged?.Invoke(); return true;
    }

    public bool RemoveFurnaceFuel(Vector2I tile)
    {
        if (!_buildings.TryGetValue(tile, out var b) || b.Type != BuildingType.Furnace || b.Fuel <= 0 || b.FuelItem == ItemType.None) return false;
        int moved = Add(b.FuelItem, b.Fuel);
        if (moved <= 0) { Status = "Inventory full"; return false; }
        b.Fuel -= moved; if (b.Fuel == 0) b.FuelItem = ItemType.None;
        Status = $"Returned {moved} fuel items"; StateChanged?.Invoke(); return true;
    }

    private ItemType SelectNextAssemblerIngredient(BuildingState building)
    {
        // Prefer ingredients that complete a recipe already supportable by the
        // combination of machine contents and player inventory. This avoids
        // filling the machine with unrelated items and blocking the desired craft.
        foreach (RecipeDefinition recipe in RecipeCatalog.All.Where(r => r.RequiredResearchTier <= _researchLevel))
        {
            bool canComplete = recipe.Inputs.All(pair =>
                building.MachineItems.GetValueOrDefault(pair.Key) + Count(pair.Key) >= pair.Value);
            if (!canComplete) continue;
            foreach (var pair in recipe.Inputs)
                if (building.MachineItems.GetValueOrDefault(pair.Key) < pair.Value && Count(pair.Key) > 0)
                    return pair.Key;
        }
        return _inventory.Where(pair => pair.Value > 0).Select(pair => pair.Key).FirstOrDefault();
    }

    private bool TryGatherByHand(Vector2I tile, HandTool tool)
    {
        Vector2 center = new((tile.X + 0.5f) * WorldRenderer.TileSize, (tile.Y + 0.5f) * WorldRenderer.TileSize);
        if (_playerPosition.DistanceTo(center) > WorldRenderer.TileSize * 1.75f)
        {
            Status = "Move closer to gather resources by hand";
            return true;
        }

        if (IsTreePresent(tile))
        {
            if (_treeFallProgress.ContainsKey(tile))
            {
                Status = "Tree is falling — wait for it to hit the ground";
                return true;
            }
            if (tool != HandTool.Axe)
            {
                Status = "Select your axe (X) to chop trees";
                return true;
            }

            int acceptedWood = Add(ItemType.Wood, WoodPerAxeHit);
            if (acceptedWood <= 0)
            {
                Status = "Inventory full — make room before chopping";
                return true;
            }

            int hits = Math.Max(0, TreeHits(tile) - 1);
            _treeHitsRemaining[tile] = hits;
            if (hits > 0) _treeHitFlash[tile] = 0.18f;
            else
            {
                _treeHitFlash.Remove(tile);
                _treeFallProgress[tile] = 0f;
            }
            Status = hits > 0
                ? $"Axe hit · +{acceptedWood} wood · tree weakened ({hits} hits left)"
                : $"Tree felled · +{acceptedWood} wood · falling";
            TerrainChanged?.Invoke();
            StateChanged?.Invoke();
            return true;
        }

        ResourceType resource = WorldGenerator.GetTile(tile.X, tile.Y).Resource;
        if (resource == ResourceType.None) return false;
        if (tool != HandTool.Pickaxe)
        {
            Status = "Select your pickaxe (V) to mine resource deposits";
            return true;
        }
        if (resource == ResourceType.Oil)
        {
            Status = "Oil deposits must be extracted with a pump";
            return true;
        }

        ItemType item = ResourceToItem(resource);
        int available = ResourceRemaining(tile);
        if (available <= 0)
        {
            Status = $"This {resource.ToString().ToLowerInvariant()} deposit is depleted";
            return true;
        }

        int requested = Math.Min(ManualMiningYield, available);
        int collected = Add(item, requested);
        if (collected <= 0)
        {
            Status = "Inventory full — make room before mining";
            return true;
        }
        _resourceAmounts[tile] = available - collected;
        Status = $"Mined {collected} {ItemCatalog.Get(item).DisplayName} · {available - collected} left in this deposit";
        StateChanged?.Invoke();
        return true;
    }

    public void Interact(Vector2I tile, HandTool tool)
    {
        if (_droppedItems.TryGetValue(tile, out var groundStacks))
        {
            bool pickedUp = false;
            foreach (var item in new List<ItemType>(groundStacks.Keys))
            {
                int collected = Add(item, groundStacks[item]);
                groundStacks[item] -= collected;
                if (groundStacks[item] <= 0) groundStacks.Remove(item);
                if (collected > 0) { Status = $"Picked up {collected} {ItemCatalog.Get(item).DisplayName}"; pickedUp = true; break; }
            }
            if (groundStacks.Count == 0) _droppedItems.Remove(tile);
            if (pickedUp) { StateChanged?.Invoke(); return; }
        }
        if (!_buildings.TryGetValue(tile, out var b))
        {
            if (TryGatherByHand(tile, tool)) return;
            Status = $"{WorldRenderer.GetTileDescription(tile)} at {tile}";
            return;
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
                ItemType minerFuel = b.FuelItem == ItemType.None ? (Count(ItemType.Coal) > 0 ? ItemType.Coal : ItemType.Wood) : b.FuelItem;
                if (b.Fuel < GameConfig.MachineInventoryCapacity && Take(minerFuel))
                { b.Fuel++; b.FuelItem = minerFuel; Status = $"Loaded {minerFuel} · miner fuel {b.Fuel}/{GameConfig.MachineInventoryCapacity}"; }
                else Status = $"Miner fuel {b.Fuel}/{GameConfig.MachineInventoryCapacity} · output tile: facing direction";
                break;
            case BuildingType.Furnace:
                if (b.Input < GameConfig.MachineInventoryCapacity && (b.Input == 0 || b.InputItem == ItemType.IronOre) && Take(ItemType.IronOre)) { b.Input++; b.InputItem=ItemType.IronOre; Status="Loaded iron ore"; }
                else if (b.Input < GameConfig.MachineInventoryCapacity && (b.Input == 0 || b.InputItem == ItemType.CopperOre) && Take(ItemType.CopperOre)) { b.Input++; b.InputItem=ItemType.CopperOre; Status="Loaded copper ore"; }
                else if (b.Input < GameConfig.MachineInventoryCapacity && (b.Input == 0 || b.InputItem == ItemType.IronPlate) && Take(ItemType.IronPlate)) { b.Input++; b.InputItem=ItemType.IronPlate; Status="Loaded iron plate for steel"; }
                else if (b.Fuel < GameConfig.MachineInventoryCapacity)
                {
                    ItemType furnaceFuel = b.FuelItem != ItemType.None
                        ? b.FuelItem
                        : (Count(ItemType.Coal) > 0 ? ItemType.Coal : ItemType.Wood);
                    if ((furnaceFuel == ItemType.Coal || furnaceFuel == ItemType.Wood) && Take(furnaceFuel))
                    {
                        b.Fuel++;
                        b.FuelItem = furnaceFuel;
                        Status = $"Loaded furnace {furnaceFuel}";
                    }
                    else Status = $"Furnace input {b.Input}, fuel {b.Fuel}, output {b.Output}";
                }
                else Status=$"Furnace input {b.Input}, fuel {b.Fuel}, output {b.Output}";
                break;
            case BuildingType.Assembler:
            case BuildingType.AdvancedAssembler:
                if (b.Input < GameConfig.MachineInventoryCapacity)
                {
                    ItemType ingredient = SelectNextAssemblerIngredient(b);
                    if (ingredient != ItemType.None && Take(ingredient))
                    { AddMachineItem(b, ingredient); Status = $"Loaded {ItemCatalog.Get(ingredient).DisplayName}"; }
                    else Status = $"Assembler input {b.Input}/{GameConfig.MachineInventoryCapacity} · output {b.Output}";
                }
                else Status = $"Assembler input {b.Input}/{GameConfig.MachineInventoryCapacity} · output {b.Output}";
                break;
            case BuildingType.FilterInserter:
                var filterItems = Enum.GetValues<ItemType>().Where(x => x != ItemType.None).ToArray();
                int filterIndex = Array.IndexOf(filterItems, b.FilterItem);
                b.FilterItem = filterItems[(filterIndex + 1) % filterItems.Length];
                Status = $"Inserter filter: {ItemCatalog.Get(b.FilterItem).DisplayName}";
                break;
            case BuildingType.BurnerGenerator: if(b.Fuel<GameConfig.MachineInventoryCapacity && (b.FuelItem == ItemType.None || b.FuelItem == ItemType.Coal) && Take(ItemType.Coal)) { b.Fuel++; b.FuelItem = ItemType.Coal; Status="Generator fueled"; } else Status=$"Generator fuel {b.Fuel}"; break;
            case BuildingType.Lab:
                ItemType requiredScience = _researchLevel >= 4 ? ItemType.SpaceScience : ItemType.SciencePack;
                // Return stale science when the required tier changes, and
                // let the player reclaim any leftover space science after T5.
                if (b.Input > 0 && (_researchLevel >= 5 || b.InputItem != requiredScience))
                {
                    ItemType storedScience = b.InputItem;
                    int returned = Add(storedScience, b.Input);
                    b.Input -= returned;
                    if (b.Input == 0) b.InputItem = ItemType.None;
                    Status = returned > 0
                        ? $"Returned {returned} {ItemCatalog.Get(storedScience).DisplayName} from lab"
                        : "Inventory full — cannot unload lab input";
                }
                else if (_researchLevel >= 5)
                    Status = "All research complete · this lab no longer needs science";
                else if (b.Input < GameConfig.MachineInventoryCapacity && (b.Input == 0 || b.InputItem == requiredScience) && Take(requiredScience))
                {
                    b.Input++;
                    b.InputItem = requiredScience;
                    Status = $"Inserted {ItemCatalog.Get(requiredScience).DisplayName} · lab input {b.Input}";
                }
                else Status = _researchLevel >= 4
                    ? $"Tier 5 requires space science · lab input {b.Input}"
                    : $"Lab needs science packs · input {b.Input}";
                break;
            case BuildingType.Turret: if (b.Fuel < GameConfig.MachineInventoryCapacity && Take(ItemType.Ammo, 1)) { b.Fuel++; b.FuelItem = ItemType.Ammo; Status = $"Turret ammunition {b.Fuel}"; } else Status = $"Turret ammunition {b.Fuel}/{GameConfig.MachineInventoryCapacity}"; break;
            case BuildingType.NuclearReactor:
                if (b.Fuel < GameConfig.MachineInventoryCapacity && (b.FuelItem == ItemType.None || b.FuelItem == ItemType.UraniumFuel) && Take(ItemType.UraniumFuel))
                {
                    b.Fuel++;
                    b.FuelItem = ItemType.UraniumFuel;
                    Status = $"Uranium fuel cell loaded · reactor fuel {b.Fuel}";
                }
                else Status = b.Fuel > 0 ? $"Nuclear reactor online · {b.Fuel} fuel cells" : "Nuclear reactor needs uranium fuel cells";
                break;
            case BuildingType.Beacon:
                Status = b.Enabled ? "Beacon active · nearby machines run 50% faster" : "Beacon needs a powered electrical network";
                break;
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
                    if (_buildings.TryGetValue(railTile, out var rail) && rail.Type == BuildingType.Rail) { _train.X = railTile.X; _train.Y = railTile.Y; _train.PreviousX = b.X; _train.PreviousY = b.Y; _train.Rotation = b.Rotation; _train.LastStationX = b.X; _train.LastStationY = b.Y; _train.HasLastStation = true; _train.Active = true; Status = "Train dispatched"; }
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
            case BuildingType.RocketSilo:
                if (_rocketLaunchActive)
                    Status = $"Rocket launch in progress · {_rocketLaunchProgress:0}/{RocketLaunchDurationSeconds:0} seconds";
                else if (Count(ItemType.RocketPart) < 100 || Count(ItemType.Satellite) < 1)
                    Status = $"Rocket silo needs 100 rocket parts and 1 satellite · parts {Count(ItemType.RocketPart)}/100 · satellites {Count(ItemType.Satellite)}/1";
                else if (Take(ItemType.RocketPart, 100) && Take(ItemType.Satellite, 1))
                    StartRocketLaunch(new Vector2I(b.X, b.Y));
                else Status = "Could not load the rocket payload";
                break;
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
        var d=new FactorySaveData{SaveVersion=GameConfig.SaveVersion,WorldSeed=WorldGenerator.Seed,ResearchLevel=_researchLevel,ResearchPoints=_researchPoints,TotalItemsProduced=_totalItemsProduced,Inventory=new Dictionary<ItemType,int>(_inventory), Train=new TrainState { X=_train.X, Y=_train.Y, Rotation=_train.Rotation, PreviousX=_train.PreviousX, PreviousY=_train.PreviousY, Timer=_train.Timer, Active=_train.Active, LastStationX=_train.LastStationX, LastStationY=_train.LastStationY, HasLastStation=_train.HasLastStation, Cargo=new Dictionary<ItemType,int>(_train.Cargo) }, EnemySpawnTimer=_enemySpawnTimer, RocketLaunchActive=_rocketLaunchActive, RocketLaunchProgress=_rocketLaunchProgress, RocketLaunchX=_rocketLaunchTile.X, RocketLaunchY=_rocketLaunchTile.Y, RocketsLaunched=_rocketsLaunched};
        foreach (var enemy in _enemies) d.Enemies.Add(new EnemyState { X=enemy.X, Y=enemy.Y, Health=enemy.Health, AttackTimer=enemy.AttackTimer });
        foreach (var node in _resourceAmounts) d.ResourceNodes.Add(new ResourceNodeState { X = node.Key.X, Y = node.Key.Y, Remaining = node.Value });
        foreach (var tree in _treeHitsRemaining)
            d.TreeNodes.Add(new TreeNodeState { X = tree.Key.X, Y = tree.Key.Y, HitsRemaining = tree.Value, FallProgress = _treeFallProgress.GetValueOrDefault(tree.Key), IsFalling = _treeFallProgress.ContainsKey(tree.Key) });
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
            building.Timer = double.IsFinite(building.Timer) ? Math.Clamp(building.Timer, 0, 3600) : 0;
            building.CombatTimer = double.IsFinite(building.CombatTimer) ? Math.Clamp(building.CombatTimer, 0, 60) : 0;
            building.BeltProgress = double.IsFinite(building.BeltProgress) ? Math.Clamp(building.BeltProgress, 0, 1) : 0;
            building.Energy = Math.Clamp(building.Energy, 0, 100);
            building.Input = Math.Clamp(building.Input, 0, GameConfig.MachineInventoryCapacity);
            building.Output = Math.Clamp(building.Output, 0, GameConfig.MachineInventoryCapacity);
            building.Fuel = Math.Clamp(building.Fuel, 0, GameConfig.MachineInventoryCapacity);
            building.FluidAmount = Math.Clamp(building.FluidAmount, 0, building.Type == BuildingType.FluidTank ? 500 : 100);
            building.SecondaryFluidAmount = Math.Clamp(building.SecondaryFluidAmount, 0, 100);
            if (!Enum.IsDefined(building.Fluid)) building.Fluid = FluidType.None;
            if (!Enum.IsDefined(building.SecondaryFluid)) building.SecondaryFluid = FluidType.None;
            if (!Enum.IsDefined(building.FilterItem)) building.FilterItem = ItemType.None;
            if (!Enum.IsDefined(building.FuelItem)) building.FuelItem = ItemType.None;
            if (!Enum.IsDefined(building.InputItem)) building.InputItem = ItemType.None;
            // Pre-Part-4 saves stored lab science as a count without recording
            // its item type. Treat that buffered input as basic science packs.
            if (d.SaveVersion < 7 && building.Type == BuildingType.Lab &&
                building.Input > 0 && building.InputItem == ItemType.None)
                building.InputItem = ItemType.SciencePack;
            if (!Enum.IsDefined(building.OutputItem)) building.OutputItem = ItemType.None;
            if (!Enum.IsDefined(building.BeltItem)) building.BeltItem = ItemType.None;
            if (building.Fuel == 0) building.FuelItem = ItemType.None;
            building.StoredItems ??= new Dictionary<ItemType, int>();
            building.MachineItems ??= new Dictionary<ItemType, int>();
            if ((building.Type == BuildingType.Assembler || building.Type == BuildingType.AdvancedAssembler) && building.MachineItems.Count == 0 && building.Input > 0 && building.InputItem != ItemType.None)
                building.MachineItems[building.InputItem] = building.Input;
            int machineCapacityLeft = GameConfig.MachineInventoryCapacity;
            foreach (var item in new List<ItemType>(building.MachineItems.Keys))
            {
                int count = building.MachineItems[item];
                if (!Enum.IsDefined(item) || item == ItemType.None || count <= 0 || machineCapacityLeft <= 0)
                { building.MachineItems.Remove(item); continue; }
                int keep = Math.Min(count, machineCapacityLeft);
                building.MachineItems[item] = keep;
                machineCapacityLeft -= keep;
            }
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
        // Reconstruct directional underground pairs when loading older saves
        // that predate explicit entrance/exit metadata.
        foreach (var entrance in restoredBuildings.Values.Where(x => x.Type == BuildingType.UndergroundBelt && !x.UndergroundPaired).ToList())
        {
            Vector2I direction = _dirs[entrance.Rotation];
            for (int distance = 2; distance <= 8; distance++)
            {
                Vector2I candidate = new Vector2I(entrance.X, entrance.Y) + direction * distance;
                if (!restoredBuildings.TryGetValue(candidate, out var exit) || exit.Type != BuildingType.UndergroundBelt || exit.Rotation != entrance.Rotation || exit.UndergroundPaired) continue;
                entrance.UndergroundExit = false; entrance.UndergroundPaired = true;
                exit.UndergroundExit = true; exit.UndergroundPaired = true;
                break;
            }
        }
        _buildings.Clear();
        foreach (var pair in restoredBuildings) _buildings.Add(pair.Key, pair.Value);
        _resourceAmounts.Clear();
        if (d.ResourceNodes is not null)
            foreach (var node in d.ResourceNodes)
                if (node is not null && WorldGenerator.GetTile(node.X, node.Y).Resource != ResourceType.None)
                    _resourceAmounts[new Vector2I(node.X, node.Y)] = Math.Clamp(node.Remaining, 0, 100000);
        _treeHitsRemaining.Clear();
        _treeFallProgress.Clear();
        _treeHitFlash.Clear();
        if (d.TreeNodes is not null)
            foreach (var tree in d.TreeNodes)
            {
                if (tree is null) continue;
                var tile = new Vector2I(tree.X, tree.Y);
                if (!WorldGenerator.HasTreeAt(tree.X, tree.Y)) continue;
                int hits = Math.Clamp(tree.HitsRemaining, 0, TreeHitsToChop);
                _treeHitsRemaining[tile] = hits;
                float fall = float.IsFinite(tree.FallProgress) ? Math.Clamp(tree.FallProgress, 0f, 0.999f) : 0f;
                if (d.SaveVersion >= 7 && tree.IsFalling && hits == 0) _treeFallProgress[tile] = fall;
            }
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
        _enemies.Clear();
        if (d.Enemies is not null)
            foreach (var enemy in d.Enemies.Where(e => e is not null && e.Health > 0 && float.IsFinite(e.X) && float.IsFinite(e.Y)).Take(32))
                _enemies.Add(new EnemyState { X = Math.Clamp(enemy.X, -100000, 100000), Y = Math.Clamp(enemy.Y, -100000, 100000), Health = Math.Clamp(enemy.Health, 1, 500), AttackTimer = double.IsFinite(enemy.AttackTimer) ? Math.Clamp(enemy.AttackTimer, 0, 60) : 0 });
        _train.Cargo.Clear();
        if (d.Train is not null)
        {
            _train.X=d.Train.X; _train.Y=d.Train.Y; _train.Rotation=Math.Clamp(d.Train.Rotation,0,3);
            _train.PreviousX=d.Train.PreviousX; _train.PreviousY=d.Train.PreviousY;
            _train.Timer=double.IsFinite(d.Train.Timer) ? Math.Clamp(d.Train.Timer,0,60) : 0; _train.Active=d.Train.Active;
            _train.LastStationX=d.Train.LastStationX; _train.LastStationY=d.Train.LastStationY; _train.HasLastStation=d.Train.HasLastStation;
            if (d.Train.Cargo is not null)
            {
                int cargoCapacityLeft = GameConfig.StorageCapacity;
                foreach (var pair in d.Train.Cargo)
                {
                    if (!Enum.IsDefined(pair.Key) || pair.Key == ItemType.None || pair.Value <= 0 || cargoCapacityLeft <= 0) continue;
                    int keep = Math.Min(cargoCapacityLeft, pair.Value);
                    _train.Cargo[pair.Key] = keep;
                    cargoCapacityLeft -= keep;
                }
            }
            if (_train.Active && (!_buildings.TryGetValue(new Vector2I(_train.X, _train.Y), out var trainRail) || trainRail.Type != BuildingType.Rail))
                _train.Active = false;
        } else _train.Active=false;
        _enemySpawnTimer = double.IsFinite(d.EnemySpawnTimer) ? Math.Clamp(d.EnemySpawnTimer, 0, 100000) : 0;
        _rocketLaunchActive = d.RocketLaunchActive && double.IsFinite(d.RocketLaunchProgress) && d.RocketLaunchProgress >= 0 && d.RocketLaunchProgress < RocketLaunchDurationSeconds;
        _rocketLaunchProgress = _rocketLaunchActive ? Math.Clamp(d.RocketLaunchProgress, 0, RocketLaunchDurationSeconds - 0.01) : 0;
        _rocketLaunchTile = new Vector2I(d.RocketLaunchX, d.RocketLaunchY);
        _rocketsLaunched = Math.Clamp(d.RocketsLaunched, 0, 1000000);
        if (_rocketLaunchActive && (!_buildings.TryGetValue(_rocketLaunchTile, out var silo) || silo.Type != BuildingType.RocketSilo)) _rocketLaunchActive = false;
        WorldGenerator.SetSeed(d.WorldSeed);
        Status = "Factory loaded";
        TerrainChanged?.Invoke();
        StateChanged?.Invoke();
        return true;
    }

}
