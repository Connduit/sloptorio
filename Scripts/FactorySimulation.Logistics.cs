using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Foundry;

public partial class FactorySimulation
{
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
            }
            // Balance into the least-filled compatible adjacent pipe rather
            // than always favoring the first direction in the fixed array.
            if (pipe.FluidAmount > 0)
            {
                BuildingState? nextPipe = _dirs
                    .Select(direction => _buildings.GetValueOrDefault(origin + direction))
                    .Where(candidate => candidate != null && candidate.Type == BuildingType.Pipe &&
                        (candidate.Fluid == FluidType.None || candidate.Fluid == pipe.Fluid) && candidate.FluidAmount < 100)
                    .OrderBy(candidate => candidate!.FluidAmount)
                    .FirstOrDefault();
                if (nextPipe != null)
                {
                    int moved = Math.Min(2, Math.Min(pipe.FluidAmount, 100 - nextPipe.FluidAmount));
                    if (moved > 0) { nextPipe.Fluid = pipe.Fluid; nextPipe.FluidAmount += moved; pipe.FluidAmount -= moved; }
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
        if (!HasRecipeIngredients(building, recipe)) return false;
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

    private static bool TryGetFurnaceRecipe(ItemType input, out ItemType output, out int inputCount, out int outputCount)
    {
        (output, inputCount, outputCount) = input switch
        {
            ItemType.IronOre => (ItemType.IronPlate, 1, 1),
            ItemType.CopperOre => (ItemType.CopperPlate, 1, 1),
            ItemType.IronPlate => (ItemType.SteelPlate, 5, 1),
            _ => (ItemType.None, 0, 0)
        };
        return output != ItemType.None;
    }

    private static bool CanAcceptOutput(BuildingState building, ItemType item, int count)
    {
        if (item == ItemType.None || count <= 0) return false;
        return building.Output == 0 || (building.OutputItem == item && building.Output <= 8 - count);
    }

    private void AddMachineOutput(BuildingState building, ItemType item, int count)
    {
        building.OutputItem = item;
        building.Output += count;
        building.ProductionCount += count;
        _totalItemsProduced += count;
    }

    private static bool HasRecipeIngredients(BuildingState building, RecipeDefinition recipe) =>
        recipe.Inputs.All(pair => building.MachineItems.GetValueOrDefault(pair.Key) >= pair.Value);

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

            if (belt.Type == BuildingType.UndergroundBelt && !belt.UndergroundExit)
            {
                Vector2I direction = _dirs[belt.Rotation];
                var exit = _buildings.Values.FirstOrDefault(x => x.Type == BuildingType.UndergroundBelt && x.UndergroundExit && x.Rotation == belt.Rotation &&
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
                else if ((target.Type == BuildingType.Furnace || target.Type == BuildingType.Lab) && target.Input < GameConfig.MachineInventoryCapacity && (target.Input == 0 || target.InputItem == belt.BeltItem) && (target.Type != BuildingType.Lab || belt.BeltItem == (_researchLevel >= 4 ? ItemType.SpaceScience : ItemType.SciencePack)))
                { target.InputItem = belt.BeltItem; target.Input++; belt.BeltItem = ItemType.None; belt.BeltProgress = 0; }
            }
            else if (Add(belt.BeltItem) > 0) { belt.BeltItem = ItemType.None; belt.BeltProgress = 0; }
        }
    }

    private bool TrySendToBelt(Vector2I position, ItemType item)
    {
        if (!_buildings.TryGetValue(position, out var target) ||
            (target.Type != BuildingType.Belt && target.Type != BuildingType.FastBelt && target.Type != BuildingType.Splitter && target.Type != BuildingType.UndergroundBelt) ||
            target.BeltItem != ItemType.None) return false;
        target.BeltItem = item; target.BeltProgress = 0; return true;
    }

    private void MoveInserters()
    {
        foreach (var b in _buildings.Values) if ((b.Type == BuildingType.Inserter || b.Type == BuildingType.FilterInserter) && b.Timer >= .55)
        {
            b.Timer=0; Vector2I p=new(b.X,b.Y); Vector2I from=p-_dirs[b.Rotation], to=p+_dirs[b.Rotation];
            if (_buildings.TryGetValue(from, out var src) && (src.Type == BuildingType.Belt || src.Type == BuildingType.FastBelt) && src.BeltItem != ItemType.None &&
                _buildings.TryGetValue(to, out var dst) && (dst.Type == BuildingType.Furnace || dst.Type == BuildingType.Assembler || dst.Type == BuildingType.AdvancedAssembler || dst.Type == BuildingType.Lab) &&
                (dst.Type != BuildingType.Lab || src.BeltItem == (_researchLevel >= 4 ? ItemType.SpaceScience : ItemType.SciencePack)) && (b.Type != BuildingType.FilterInserter || b.FilterItem == ItemType.None || b.FilterItem == src.BeltItem) && dst.Input < GameConfig.MachineInventoryCapacity && (dst.Type == BuildingType.Assembler || dst.Type == BuildingType.AdvancedAssembler || dst.Input == 0 || dst.InputItem == src.BeltItem))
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
            else if (b.Type == BuildingType.Miner)
            {
                // Ground drops can coexist with walk-through factory equipment.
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

}
