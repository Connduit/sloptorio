using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Foundry;

public partial class FactorySimulation
{
    private HashSet<Vector2I> GetConnectedPowerPoles(BuildingState building)
    {
        var reached = new HashSet<Vector2I>();
        var queue = new Queue<Vector2I>();
        Vector2I target = new(building.X, building.Y);
        foreach (var pole in _buildings.Values.Where(x => x.Type == BuildingType.PowerPole))
        {
            Vector2I p = new(pole.X, pole.Y);
            if (target.DistanceTo(p) <= 6 && reached.Add(p)) queue.Enqueue(p);
        }
        while (queue.Count > 0)
        {
            Vector2I current = queue.Dequeue();
            foreach (var pole in _buildings.Values.Where(x => x.Type == BuildingType.PowerPole))
            {
                Vector2I p = new(pole.X, pole.Y);
                if (!reached.Contains(p) && current.DistanceTo(p) <= 6)
                { reached.Add(p); queue.Enqueue(p); }
            }
        }
        return reached;
    }

    private List<BuildingState> GetConnectedPowerSources(BuildingState building)
    {
        var poles = GetConnectedPowerPoles(building);
        Vector2I target = new(building.X, building.Y);
        return _buildings.Values.Where(source =>
        {
            if (source.Type != BuildingType.BurnerGenerator && source.Type != BuildingType.SolarPanel && source.Type != BuildingType.NuclearReactor) return false;
            Vector2I p = new(source.X, source.Y);
            return target.DistanceTo(p) <= 6 || poles.Any(pole => pole.DistanceTo(p) <= 6);
        }).ToList();
    }

    private bool HasElectricity(BuildingState building) => GetConnectedPowerSources(building).Count > 0 ||
        GetConnectedPowerPoles(building).Any(pole => _buildings.Values.Any(a => a.Type == BuildingType.Accumulator && new Vector2I(a.X, a.Y).DistanceTo(pole) <= 6));

    private bool TryUsePower(BuildingState building, int amount)
    {
        if (amount <= 0) return true;
        List<BuildingState> sources = GetConnectedPowerSources(building);
        var networkPoles = GetConnectedPowerPoles(building);
        var accumulators = _buildings.Values.Where(a => a.Type == BuildingType.Accumulator &&
            (new Vector2I(a.X, a.Y).DistanceTo(new Vector2I(building.X, building.Y)) <= 6 ||
             networkPoles.Any(p => new Vector2I(a.X, a.Y).DistanceTo(p) <= 6))).ToList();
        int generatedAvailable = sources.Sum(source =>
        {
            int capacity = _sourcePowerCapacity.GetValueOrDefault(new Vector2I(source.X, source.Y));
            return Math.Max(0, capacity - _sourcePowerUsed.GetValueOrDefault(new Vector2I(source.X, source.Y)));
        });
        int storedAvailable = accumulators.Sum(a => a.Energy);
        if (generatedAvailable + storedAvailable < amount) return false;

        int remaining = amount;
        foreach (var source in sources)
        {
            int capacity = _sourcePowerCapacity.GetValueOrDefault(new Vector2I(source.X, source.Y));
            Vector2I key = new(source.X, source.Y);
            int used = _sourcePowerUsed.GetValueOrDefault(key);
            int take = Math.Min(remaining, Math.Max(0, capacity - used));
            if (take > 0) { _sourcePowerUsed[key] = used + take; remaining -= take; }
            if (remaining == 0) break;
        }
        foreach (var accumulator in accumulators)
        {
            if (remaining <= 0) break;
            int take = Math.Min(remaining, accumulator.Energy);
            accumulator.Energy -= take;
            remaining -= take;
        }
        _powerConsumed += amount;
        return true;
    }

    private void UpdateElectricity(double dt)
    {
        _powerGenerated = 0;
        _powerConsumed = 0;
        _sourcePowerUsed.Clear();
        _sourcePowerCapacity.Clear();
        foreach (var b in _buildings.Values)
        {
            Vector2I sourcePosition = new(b.X, b.Y);
            if (b.Type == BuildingType.SolarPanel)
            {
                _powerGenerated += 8;
                _sourcePowerCapacity[sourcePosition] = 8;
                continue;
            }
            if (b.Type == BuildingType.NuclearReactor)
            {
                if (b.Fuel > 0)
                {
                    _powerGenerated += 100;
                    _sourcePowerCapacity[sourcePosition] = 100;
                }
                continue;
            }
            if (b.Type != BuildingType.BurnerGenerator) continue;
            if (b.Fuel > 0 && b.Timer >= 3) { b.Timer = 0; b.Fuel--; if (b.Fuel == 0) b.FuelItem = ItemType.None; b.Energy = Math.Min(100, b.Energy + 40); }
            if (b.Energy > 0)
            {
                _powerGenerated += 12;
                _sourcePowerCapacity[sourcePosition] = 12;
                b.Energy = Math.Max(0, b.Energy - 1);
            }
        }
        // Accumulator charging consumes one unit from a connected source's
        // per-tick budget, so storage cannot create energy from nothing.
        foreach (var accumulator in _buildings.Values.Where(x => x.Type == BuildingType.Accumulator))
        {
            if (accumulator.Energy >= 100) continue;
            foreach (var source in GetConnectedPowerSources(accumulator))
            {
                int capacity = _sourcePowerCapacity.GetValueOrDefault(new Vector2I(source.X, source.Y));
                Vector2I key = new(source.X, source.Y);
                int used = _sourcePowerUsed.GetValueOrDefault(key);
                if (used >= capacity) continue;
                _sourcePowerUsed[key] = used + 1;
                accumulator.Energy++;
                break;
            }
        }
    }

}
