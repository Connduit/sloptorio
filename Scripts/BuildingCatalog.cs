using Godot;
using System.Collections.Generic;

namespace Foundry;

/// <summary>Data-driven metadata shared by placement, UI and rendering. </summary>
public sealed record BuildingDefinition(
    BuildingType Type, string DisplayName, Color Color, bool RequiresOre = false,
    bool RequiresWater = false, int RequiredResearchTier = 0, int IronPlateCost = 0, int StoneCost = 0, int GearCost = 0, int CoalCost = 0,
    bool BlocksMovement = false,
    int SteelPlateCost = 0, int ProcessingUnitCost = 0, int CircuitCost = 0, int BatteryCost = 0);

public static class BuildingCatalog
{
    private static readonly Dictionary<BuildingType, BuildingDefinition> Definitions = new()
    {
        [BuildingType.Miner] = new(BuildingType.Miner, "Miner", new Color("#65777a"), RequiresOre: true, IronPlateCost: 8, GearCost: 2),
        [BuildingType.Belt] = new(BuildingType.Belt, "Belt", new Color("#34383d"), IronPlateCost: 1),
        [BuildingType.Furnace] = new(BuildingType.Furnace, "Furnace", new Color("#a65332"), StoneCost: 5),
        [BuildingType.Assembler] = new(BuildingType.Assembler, "Assembler", new Color("#547a9b"), IronPlateCost: 8, GearCost: 4),
        [BuildingType.Inserter] = new(BuildingType.Inserter, "Inserter", new Color("#c49a45"), IronPlateCost: 2, GearCost: 1),
        [BuildingType.Splitter] = new(BuildingType.Splitter, "Splitter", new Color("#626b72"), RequiredResearchTier: 1, IronPlateCost: 4),
        [BuildingType.UndergroundBelt] = new(BuildingType.UndergroundBelt, "Underground Belt", new Color("#574a3c"), RequiredResearchTier: 2, IronPlateCost: 5),
        [BuildingType.BurnerGenerator] = new(BuildingType.BurnerGenerator, "Burner Generator", new Color("#79523a"), IronPlateCost: 6, StoneCost: 4),
        [BuildingType.PowerPole] = new(BuildingType.PowerPole, "Power Pole", new Color("#b9a36b"), IronPlateCost: 2),
        [BuildingType.Lab] = new(BuildingType.Lab, "Lab", new Color("#79559a"), IronPlateCost: 8, GearCost: 2),
        [BuildingType.SolarPanel] = new(BuildingType.SolarPanel, "Solar Panel", new Color("#315b83"), RequiredResearchTier: 1, IronPlateCost: 6),
        [BuildingType.Accumulator] = new(BuildingType.Accumulator, "Accumulator", new Color("#5a8d9b"), IronPlateCost: 5),
        [BuildingType.Pump] = new(BuildingType.Pump, "Pump", new Color("#367d9c"), RequiresWater: true, IronPlateCost: 4),
        [BuildingType.Pipe] = new(BuildingType.Pipe, "Pipe", new Color("#89999e"), IronPlateCost: 1),
        [BuildingType.ChemicalPlant] = new(BuildingType.ChemicalPlant, "Chemical Plant", new Color("#4d8a75"), RequiredResearchTier: 2, IronPlateCost: 12, GearCost: 4),
        [BuildingType.Turret] = new(BuildingType.Turret, "Turret", new Color("#8b5549"), RequiredResearchTier: 3, IronPlateCost: 8, GearCost: 2),
        [BuildingType.Radar] = new(BuildingType.Radar, "Radar", new Color("#879b55"), RequiredResearchTier: 3, IronPlateCost: 5),
        [BuildingType.TrainStation] = new(BuildingType.TrainStation, "Train Station", new Color("#777777"), RequiredResearchTier: 3, IronPlateCost: 20, GearCost: 5),
        [BuildingType.RocketSilo] = new(BuildingType.RocketSilo, "Rocket Silo", new Color("#9b6d48"), RequiredResearchTier: 4, IronPlateCost: 50, GearCost: 20),
        [BuildingType.Storage] = new(BuildingType.Storage, "Storage", new Color("#9a805b"), IronPlateCost: 4),
        [BuildingType.FluidTank] = new(BuildingType.FluidTank, "Fluid Tank", new Color("#4e8999"), IronPlateCost: 8, StoneCost: 4),
        [BuildingType.OilRefinery] = new(BuildingType.OilRefinery, "Oil Refinery", new Color("#8a6b4d"), RequiredResearchTier: 2, IronPlateCost: 18, GearCost: 6),
        [BuildingType.FastBelt] = new(BuildingType.FastBelt, "Fast Belt", new Color("#b28b45"), RequiredResearchTier: 2, IronPlateCost: 2, GearCost: 1),
        [BuildingType.FilterInserter] = new(BuildingType.FilterInserter, "Filter Inserter", new Color("#b28a42"), RequiredResearchTier: 1, IronPlateCost: 3, GearCost: 1),
        [BuildingType.Rail] = new(BuildingType.Rail, "Rail", new Color("#59636a"), RequiredResearchTier: 3, IronPlateCost: 2, StoneCost: 1),
        [BuildingType.Wall] = new(BuildingType.Wall, "Wall", new Color("#777d80"), RequiredResearchTier: 3, StoneCost: 4, BlocksMovement: true),
        [BuildingType.AdvancedAssembler] = new(BuildingType.AdvancedAssembler, "Advanced assembler", new Color("#477f86"), RequiredResearchTier: 3, IronPlateCost: 16, GearCost: 8),
        [BuildingType.NuclearReactor] = new(BuildingType.NuclearReactor, "Nuclear reactor", new Color("#4e8861"), RequiredResearchTier: 5, SteelPlateCost: 40, ProcessingUnitCost: 10, GearCost: 10),
        [BuildingType.Beacon] = new(BuildingType.Beacon, "Beacon", new Color("#8c6caf"), RequiredResearchTier: 5, SteelPlateCost: 12, ProcessingUnitCost: 8, CircuitCost: 10, BatteryCost: 4)
    };

    public static BuildingDefinition Get(BuildingType type) => Definitions[type];
    public static IEnumerable<BuildingDefinition> All => Definitions.Values;
}
