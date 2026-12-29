using Godot;
using System.Collections.Generic;

namespace Foundry;

public sealed record ItemDefinition(ItemType Type, string DisplayName, Color Color, int StackLimit = GameConfig.InventoryStackLimit);

/// <summary>Shared item metadata used by inventory, machine rendering and future recipe UI.</summary>
public static class ItemCatalog
{
    private static readonly Dictionary<ItemType, ItemDefinition> Definitions = new()
    {
        [ItemType.IronOre] = new(ItemType.IronOre, "Iron ore", new Color("#cbd1d3")),
        [ItemType.CopperOre] = new(ItemType.CopperOre, "Copper ore", new Color("#df8b51")),
        [ItemType.Coal] = new(ItemType.Coal, "Coal", new Color("#24272c")),
        [ItemType.Stone] = new(ItemType.Stone, "Stone", new Color("#b3a99a")),
        [ItemType.IronPlate] = new(ItemType.IronPlate, "Iron plate", new Color("#aeb9c0")),
        [ItemType.CopperPlate] = new(ItemType.CopperPlate, "Copper plate", new Color("#d47a45")),
        [ItemType.SteelPlate] = new(ItemType.SteelPlate, "Steel plate", new Color("#87949d")),
        [ItemType.Gear] = new(ItemType.Gear, "Gear", new Color("#e2c66b")),
        [ItemType.Circuit] = new(ItemType.Circuit, "Circuit", new Color("#4ab68c")),
        [ItemType.Wire] = new(ItemType.Wire, "Wire", new Color("#d98d43")),
        [ItemType.SciencePack] = new(ItemType.SciencePack, "Science pack", new Color("#bd6de0")),
        [ItemType.AdvancedCircuit] = new(ItemType.AdvancedCircuit, "Advanced circuit", new Color("#397e78")),
        [ItemType.RocketPart] = new(ItemType.RocketPart, "Rocket part", new Color("#d8dce0")),
        [ItemType.Water] = new(ItemType.Water, "Water", new Color("#4b9bc5")),
        [ItemType.Oil] = new(ItemType.Oil, "Oil", new Color("#3b3030")),
        [ItemType.Plastic] = new(ItemType.Plastic, "Plastic", new Color("#e5e1d1")),
        [ItemType.Wood] = new(ItemType.Wood, "Wood", new Color("#9b7048")),
        [ItemType.Engine] = new(ItemType.Engine, "Engine", new Color("#71828b")),
        [ItemType.Battery] = new(ItemType.Battery, "Battery", new Color("#65a6a0")),
        [ItemType.ProcessingUnit] = new(ItemType.ProcessingUnit, "Processing unit", new Color("#397e78")),
        [ItemType.Ammo] = new(ItemType.Ammo, "Turret ammunition", new Color("#d4a64f")),
        [ItemType.LowDensityStructure] = new(ItemType.LowDensityStructure, "Low-density structure", new Color("#c3a879")),
        [ItemType.RocketFuel] = new(ItemType.RocketFuel, "Rocket fuel", new Color("#e17e45")),
        [ItemType.Satellite] = new(ItemType.Satellite, "Satellite", new Color("#d8e5ed")),
        [ItemType.SpaceScience] = new(ItemType.SpaceScience, "Space science", new Color("#8ab7e8")),
        [ItemType.UraniumOre] = new(ItemType.UraniumOre, "Uranium ore", new Color("#8fb84d")),
        [ItemType.UraniumFuel] = new(ItemType.UraniumFuel, "Uranium fuel cell", new Color("#a2cf55"))
    };

    public static ItemDefinition Get(ItemType type) => Definitions.TryGetValue(type, out var definition)
        ? definition : new ItemDefinition(type, type.ToString(), Colors.White);

    public static IEnumerable<ItemDefinition> All => Definitions.Values;
}
