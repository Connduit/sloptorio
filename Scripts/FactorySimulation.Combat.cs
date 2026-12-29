using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Foundry;

public partial class FactorySimulation
{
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
            BuildingState? target = _buildings.Values
                // The active silo is protected during its launch countdown so
                // an enemy attack cannot consume a payload and invalidate victory.
                .Where(b => !(_rocketLaunchActive && b.Type == BuildingType.RocketSilo &&
                    b.X == _rocketLaunchTile.X && b.Y == _rocketLaunchTile.Y))
                .OrderBy(b => pos.DistanceTo(new Vector2(b.X * WorldRenderer.TileSize + 16, b.Y * WorldRenderer.TileSize + 16)))
                .FirstOrDefault();
            if (target == null) continue;
            Vector2 targetPos = new(target.X * WorldRenderer.TileSize + 16, target.Y * WorldRenderer.TileSize + 16);
            Vector2 diff = targetPos - pos;
            if (diff.Length() > 40)
            {
                Vector2I startTile = WorldRenderer.WorldToTile(pos);
                Vector2I targetTile = new(target.X, target.Y);
                Vector2I step = FindEnemyPathStep(startTile, targetTile);
                if (step != startTile)
                {
                    Vector2 waypoint = new((step.X + 0.5f) * WorldRenderer.TileSize, (step.Y + 0.5f) * WorldRenderer.TileSize);
                    Vector2 movement = waypoint - pos;
                    float distance = (float)(24 * dt);
                    Vector2 next = movement.Length() <= distance ? waypoint : pos + movement.Normalized() * distance;
                    enemy.X = next.X; enemy.Y = next.Y;
                }
                else if (enemy.AttackTimer >= 1)
                {
                    // If the shortest route is blocked by a wall, damage the
                    // nearest wall separating the enemy from its target.
                    BuildingState? wall = _buildings.Values.Where(x => x.Type == BuildingType.Wall &&
                        pos.DistanceTo(new Vector2(x.X * WorldRenderer.TileSize + 16, x.Y * WorldRenderer.TileSize + 16)) <= 48)
                        .OrderBy(x => pos.DistanceTo(new Vector2(x.X * WorldRenderer.TileSize + 16, x.Y * WorldRenderer.TileSize + 16))).FirstOrDefault();
                    if (wall != null) { wall.Health -= 10; enemy.AttackTimer = 0; if (wall.Health <= 0) _buildings.Remove(new Vector2I(wall.X, wall.Y)); }
                }
            }
            else if (enemy.AttackTimer >= 1)
            {
                target.Health -= 8; enemy.AttackTimer = 0;
                if (target.Health <= 0) _buildings.Remove(new Vector2I(target.X, target.Y));
            }
        }
    }

    private Vector2I FindEnemyPathStep(Vector2I start, Vector2I target)
    {
        if (start == target) return start;
        var queue = new Queue<Vector2I>();
        var previous = new Dictionary<Vector2I, Vector2I>();
        var visited = new HashSet<Vector2I> { start };
        queue.Enqueue(start);
        Vector2I goal = start;
        bool found = false;
        int minX = Math.Min(start.X, target.X) - 24, maxX = Math.Max(start.X, target.X) + 24;
        int minY = Math.Min(start.Y, target.Y) - 24, maxY = Math.Max(start.Y, target.Y) + 24;
        while (queue.Count > 0 && visited.Count < 6000)
        {
            Vector2I current = queue.Dequeue();
            if (Math.Abs(current.X - target.X) + Math.Abs(current.Y - target.Y) <= 1)
            { goal = current; found = true; break; }
            foreach (Vector2I direction in _dirs)
            {
                Vector2I next = current + direction;
                if (next.X < minX || next.X > maxX || next.Y < minY || next.Y > maxY || !visited.Add(next)) continue;
                if (WorldGenerator.GetTile(next.X, next.Y).Terrain == TerrainType.Water) continue;
                if (_buildings.TryGetValue(next, out var obstacle) && obstacle.Type == BuildingType.Wall) continue;
                previous[next] = current;
                queue.Enqueue(next);
            }
        }
        if (!found) return start;
        while (previous.TryGetValue(goal, out Vector2I parent) && parent != start) goal = parent;
        return previous.ContainsKey(goal) ? goal : start;
    }

    private void UpdateTrain(double dt)
    {
        if (!_train.Active) return;
        _train.Timer += dt;
        if (_train.Timer < 1.0) return;
        _train.Timer = 0;
        Vector2I current = new(_train.X, _train.Y);
        BuildingState? stationStop = _buildings.Values.FirstOrDefault(station => station.Type == BuildingType.TrainStation &&
            current.DistanceTo(new Vector2I(station.X, station.Y)) <= 1.5f &&
            (!_train.HasLastStation || station.X != _train.LastStationX || station.Y != _train.LastStationY));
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
            _train.LastStationX = stationStop.X;
            _train.LastStationY = stationStop.Y;
            _train.HasLastStation = true;
            _train.Active = false;
            return;
        }
        Vector2I routedNext = FindNextTrainRailStep(current);
        if (routedNext != current)
        {
            _train.PreviousX = _train.X; _train.PreviousY = _train.Y;
            _train.X = routedNext.X; _train.Y = routedNext.Y;
            Vector2I delta = routedNext - current;
            for (int i = 0; i < _dirs.Length; i++) if (_dirs[i] == delta) { _train.Rotation = i; break; }
            return;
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

    private Vector2I FindNextTrainRailStep(Vector2I start)
    {
        var queue = new Queue<Vector2I>();
        var previous = new Dictionary<Vector2I, Vector2I>();
        var visited = new HashSet<Vector2I> { start };
        queue.Enqueue(start);
        Vector2I destination = start;
        bool found = false;
        while (queue.Count > 0 && visited.Count < 10000)
        {
            Vector2I current = queue.Dequeue();
            BuildingState? station = _buildings.Values.FirstOrDefault(x => x.Type == BuildingType.TrainStation &&
                current.DistanceTo(new Vector2I(x.X, x.Y)) <= 1.5f &&
                (!_train.HasLastStation || x.X != _train.LastStationX || x.Y != _train.LastStationY));
            if (station != null) { destination = current; found = true; break; }
            foreach (Vector2I direction in _dirs)
            {
                Vector2I next = current + direction;
                if (visited.Contains(next) || !_buildings.TryGetValue(next, out var rail) || rail.Type != BuildingType.Rail) continue;
                visited.Add(next); previous[next] = current; queue.Enqueue(next);
            }
        }
        if (!found) return start;
        Vector2I step = destination;
        while (previous.TryGetValue(step, out Vector2I parent) && parent != start) step = parent;
        return previous.ContainsKey(step) ? step : start;
    }

}
