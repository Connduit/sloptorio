using System.Collections.Generic;
using System.Linq;

namespace Foundry;

public sealed record RecipeDefinition(string Name, Dictionary<ItemType, int> Inputs, ItemType Output, int OutputCount = 1, int RequiredResearchTier = 0, bool HandCraftable = true);

/// <summary>Single source of truth for hand-crafting and assembler recipes.</summary>
public static class RecipeCatalog
{
    private static readonly List<RecipeDefinition> Recipes = new()
    {
        new("Iron plate", new() { [ItemType.IronOre] = 1 }, ItemType.IronPlate, 1, 0, false),
        new("Copper plate", new() { [ItemType.CopperOre] = 1 }, ItemType.CopperPlate, 1, 0, false),
        new("Steel plate", new() { [ItemType.IronPlate] = 5 }, ItemType.SteelPlate, 1, 1, false),
        new("Gear", new() { [ItemType.IronPlate] = 2 }, ItemType.Gear),
        new("Wire", new() { [ItemType.CopperPlate] = 1 }, ItemType.Wire),
        new("Circuit", new() { [ItemType.IronPlate] = 1, [ItemType.CopperPlate] = 1 }, ItemType.Circuit),
        new("Science pack", new() { [ItemType.Gear] = 1, [ItemType.Circuit] = 1 }, ItemType.SciencePack),
        new("Advanced circuit", new() { [ItemType.Circuit] = 2, [ItemType.Wire] = 2 }, ItemType.AdvancedCircuit, 1, 2),
        new("Engine", new() { [ItemType.SteelPlate] = 2, [ItemType.Gear] = 2 }, ItemType.Engine, 1, 3),
        new("Battery", new() { [ItemType.CopperPlate] = 1, [ItemType.IronPlate] = 1, [ItemType.Plastic] = 1 }, ItemType.Battery, 1, 3),
        new("Processing unit", new() { [ItemType.AdvancedCircuit] = 2, [ItemType.Circuit] = 5 }, ItemType.ProcessingUnit, 1, 3),
        new("Turret ammunition", new() { [ItemType.IronPlate] = 2 }, ItemType.Ammo, 5, 3),
        new("Rocket part", new() { [ItemType.SteelPlate] = 1, [ItemType.AdvancedCircuit] = 1, [ItemType.Gear] = 1 }, ItemType.RocketPart, 1, 4)
    };

    public static IReadOnlyList<RecipeDefinition> All => Recipes;
    public static RecipeDefinition? FindMachineRecipe(IReadOnlyDictionary<ItemType, int> available, int researchTier) =>
        Recipes.FirstOrDefault(r => r.RequiredResearchTier <= researchTier && r.Inputs.All(pair => available.TryGetValue(pair.Key, out int count) && count >= pair.Value));
}
