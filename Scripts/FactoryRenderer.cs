using Godot;

namespace Foundry;

/// <summary>Presentation-only renderer for factory state. Simulation never draws directly.</summary>
public partial class FactoryRenderer : Node2D
{
    private FactorySimulation? _simulation;
    private static readonly Vector2[] Directions = { new(0, -1), new(1, 0), new(0, 1), new(-1, 0) };
    private float _rocketAnimationTime;

    public void Bind(FactorySimulation simulation)
    {
        if (_simulation is not null) _simulation.StateChanged -= OnStateChanged;
        _simulation = simulation;
        _simulation.StateChanged += OnStateChanged;
        QueueRedraw();
    }

    public override void _ExitTree()
    {
        if (_simulation is not null) _simulation.StateChanged -= OnStateChanged;
    }

    private void OnStateChanged() => QueueRedraw();

    public override void _Process(double delta)
    {
        if (_simulation?.RocketLaunchActive == true)
        {
            _rocketAnimationTime += (float)delta;
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        if (_simulation is null) return;
        // Subtle wiring lines make electrical connectivity visible in-world.
        var poles = _simulation.Buildings.Values.Where(x => x.Type == BuildingType.PowerPole).ToArray();
        foreach (var pole in poles)
        {
            Vector2 from = new((pole.X + 0.5f) * WorldRenderer.TileSize, (pole.Y + 0.5f) * WorldRenderer.TileSize);
            foreach (var other in poles)
            {
                if (other.X < pole.X || (other.X == pole.X && other.Y <= pole.Y)) continue;
                Vector2I a = new(pole.X, pole.Y), b = new(other.X, other.Y);
                if (a.DistanceTo(b) <= 6)
                    DrawLine(from, new Vector2((other.X + 0.5f) * WorldRenderer.TileSize, (other.Y + 0.5f) * WorldRenderer.TileSize), new Color(0.55f, 0.78f, 0.82f, 0.30f), 2f);
            }
            foreach (var source in _simulation.Buildings.Values.Where(x => x.Type == BuildingType.SolarPanel || x.Type == BuildingType.BurnerGenerator))
            {
                Vector2I a = new(pole.X, pole.Y), b = new(source.X, source.Y);
                if (a.DistanceTo(b) <= 6)
                    DrawLine(from, new Vector2((source.X + 0.5f) * WorldRenderer.TileSize, (source.Y + 0.5f) * WorldRenderer.TileSize), new Color(0.82f, 0.72f, 0.42f, 0.28f), 1.5f);
            }
        }

        // Show each placed miner's full 5x5 mining footprint.
        foreach (var miner in _simulation.Buildings.Values)
            if (miner.Type == BuildingType.Miner)
                DrawMiningArea(new Vector2I(miner.X, miner.Y), false);

        foreach (var enemy in _simulation.Enemies)
        {
            Vector2 enemyPos = new(enemy.X, enemy.Y);
            DrawCircle(enemyPos, 11, new Color("#a8463e"));
            DrawCircle(enemyPos + new Vector2(-4, -2), 2, new Color("#f2d7a0"));
            DrawCircle(enemyPos + new Vector2(4, -2), 2, new Color("#f2d7a0"));
            DrawRect(new Rect2(enemyPos + new Vector2(-10, -17), new Vector2(20, 3)), new Color("#302528"));
            DrawRect(new Rect2(enemyPos + new Vector2(-10, -17), new Vector2(20 * Mathf.Clamp(enemy.Health / 50f, 0, 1), 3)), new Color("#d96b58"));
        }
        if (_simulation.Train.Active)
        {
            Vector2 trainPos = new(_simulation.Train.X * WorldRenderer.TileSize, _simulation.Train.Y * WorldRenderer.TileSize);
            DrawRect(new Rect2(trainPos + new Vector2(3, 5), new Vector2(26, 22)), new Color("#29353b"));
            DrawRect(new Rect2(trainPos + new Vector2(6, 8), new Vector2(20, 16)), new Color("#d0a34f"));
            DrawCircle(trainPos + new Vector2(8, 27), 3, new Color("#1b2024"));
            DrawCircle(trainPos + new Vector2(24, 27), 3, new Color("#1b2024"));
        }
        foreach (var drop in _simulation.DroppedItems)
        {
            Vector2 p = new(drop.Key.X * WorldRenderer.TileSize, drop.Key.Y * WorldRenderer.TileSize);
            int offset = 0;
            foreach (var stack in drop.Value)
            {
                DrawCircle(p + new Vector2(8 + offset * 7, 24), 4, ItemColor(stack.Key));
                offset++;
                if (offset >= 3) break;
            }
        }
        foreach (var b in _simulation.Buildings.Values)
        {
            Vector2 p = new(b.X * WorldRenderer.TileSize, b.Y * WorldRenderer.TileSize);
            DrawBuilding(p, b);
            if (b.Health < 100)
            {
                DrawRect(new Rect2(p + new Vector2(4, 1), new Vector2(24, 3)), new Color("#302528"));
                DrawRect(new Rect2(p + new Vector2(4, 1), new Vector2(24 * Mathf.Clamp(b.Health / 100f, 0, 1), 3)), new Color("#d96b58"));
            }
            if (b.Type == BuildingType.Storage || b.Type == BuildingType.TrainStation)
                DrawString(ThemeDB.FallbackFont, p + new Vector2(5, 25), $"{b.StoredItems.Values.Sum()}", HorizontalAlignment.Left, -1, 9, Colors.White);
            if (b.Type == BuildingType.Pipe || b.Type == BuildingType.Pump || b.Type == BuildingType.FluidTank || b.Type == BuildingType.OilRefinery || b.Type == BuildingType.ChemicalPlant)
            {
                int capacity = b.Type == BuildingType.FluidTank ? 500 : 100;
                float fill = Math.Clamp(b.FluidAmount / (float)capacity, 0f, 1f);
                if (fill > 0)
                {
                    Color fluidColor = b.Fluid == FluidType.Water ? new Color("#5aa9dc") : b.Fluid == FluidType.CrudeOil ? new Color("#29252b") : new Color("#d6b65b");
                    DrawRect(new Rect2(p + new Vector2(5, 25), new Vector2(22 * fill, 4)), fluidColor);
                }
                if (b.SecondaryFluidAmount > 0)
                {
                    Color secondaryColor = b.SecondaryFluid == FluidType.Water ? new Color("#5aa9dc") : b.SecondaryFluid == FluidType.CrudeOil ? new Color("#29252b") : new Color("#d6b65b");
                    DrawRect(new Rect2(p + new Vector2(5, 20), new Vector2(22 * Math.Clamp(b.SecondaryFluidAmount / 100f, 0f, 1f), 3)), secondaryColor);
                }
            }
            if ((b.Type == BuildingType.Belt || b.Type == BuildingType.FastBelt || b.Type == BuildingType.Splitter || b.Type == BuildingType.UndergroundBelt) && b.BeltItem != ItemType.None)
                DrawRect(new Rect2(p + new Vector2(10 + (float)b.BeltProgress * 8, 10), new Vector2(10, 10)), ItemColor(b.BeltItem));
            if (b.Output > 0) DrawCircle(p + new Vector2(25, 7), 4, ItemColor(b.OutputItem));
            if (b.Type == BuildingType.Miner)
            {
                // Small fuel meter and count make the burner's state readable.
                float fuelFill = Math.Clamp(b.Fuel / (float)GameConfig.MachineInventoryCapacity, 0f, 1f);
                DrawRect(new Rect2(p + new Vector2(5, 26), new Vector2(22, 3)), new Color("#20282a"));
                if (fuelFill > 0) DrawRect(new Rect2(p + new Vector2(5, 26), new Vector2(22 * fuelFill, 3)), new Color("#e2a64c"));
                DrawString(ThemeDB.FallbackFont, p + new Vector2(5, 9), $"F{b.Fuel}", HorizontalAlignment.Left, -1, 8, Colors.White);
            }
        }
        if (_simulation.RocketLaunchActive) DrawRocketLaunch();
        if (_simulation.HasPreview)
        {
            Vector2I tile = _simulation.PreviewTile;
            Vector2 p = new(tile.X * WorldRenderer.TileSize, tile.Y * WorldRenderer.TileSize);
            bool valid = _simulation.CanPlace(tile, _simulation.PreviewType, out _);
            if (_simulation.PreviewType == BuildingType.Miner) DrawMiningArea(tile, true);
            DrawRect(new Rect2(p + new Vector2(1, 1), new Vector2(30, 30)), valid ? new Color(0.3f, 1f, 0.3f, 0.28f) : new Color(1f, 0.2f, 0.2f, 0.28f));
        }
    }


    private void DrawRocketLaunch()
    {
        Vector2 tile = new(_simulation!.RocketLaunchTile.X * WorldRenderer.TileSize,
            _simulation.RocketLaunchTile.Y * WorldRenderer.TileSize);
        float progress = (float)_simulation.RocketLaunchProgressRatio;
        float ascent = Mathf.Clamp((progress - 0.36f) / 0.64f, 0f, 1f);
        float rise = ascent * 210f;
        float flicker = Mathf.Sin(_rocketAnimationTime * 24f) * 2.5f;
        Vector2 basePoint = tile + new Vector2(16, 5 - rise);

        // Animated exhaust remains visible during the ignition phase and grows
        // as the rocket lifts away from the silo.
        DrawColoredPolygon(new Vector2[]
        {
            basePoint + new Vector2(-5, 17), basePoint + new Vector2(5, 17),
            basePoint + new Vector2(3 + flicker, 31 + 18 * (1 - ascent)),
            basePoint + new Vector2(-3 - flicker, 31 + 18 * (1 - ascent))
        }, new Color("#ef873d"));
        DrawColoredPolygon(new Vector2[]
        {
            basePoint + new Vector2(-2, 18), basePoint + new Vector2(2, 18),
            basePoint + new Vector2(flicker * 0.35f, 30 + 13 * (1 - ascent))
        }, new Color("#ffe7a0"));

        DrawRect(new Rect2(basePoint + new Vector2(-5, -1), new Vector2(10, 20)), new Color("#d5dce0"));
        DrawColoredPolygon(new Vector2[]
        {
            basePoint + new Vector2(-5, 0), basePoint + new Vector2(5, 0), basePoint + new Vector2(0, -12)
        }, new Color("#e9edf0"));
        DrawColoredPolygon(new Vector2[]
        {
            basePoint + new Vector2(-5, 12), basePoint + new Vector2(-10, 20), basePoint + new Vector2(-5, 18)
        }, new Color("#b34f3f"));
        DrawColoredPolygon(new Vector2[]
        {
            basePoint + new Vector2(5, 12), basePoint + new Vector2(10, 20), basePoint + new Vector2(5, 18)
        }, new Color("#b34f3f"));
        DrawRect(new Rect2(tile + new Vector2(2, -16), new Vector2(28, 4)), new Color("#1e292d"));
        DrawRect(new Rect2(tile + new Vector2(2, -16), new Vector2(28 * progress, 4)), new Color("#e7c46c"));
        DrawString(ThemeDB.FallbackFont, tile + new Vector2(1, -20), $"LAUNCH {progress * 100:0}%", HorizontalAlignment.Left, -1, 8, Colors.White);
    }

    private void DrawMiningArea(Vector2I center, bool preview)
    {
        int radius = FactorySimulation.MinerMiningRadius;
        Vector2 origin = new((center.X - radius) * WorldRenderer.TileSize, (center.Y - radius) * WorldRenderer.TileSize);
        float size = (radius * 2 + 1) * WorldRenderer.TileSize;
        Color fill = preview ? new Color(0.95f, 0.78f, 0.25f, 0.13f) : new Color(0.25f, 0.82f, 0.55f, 0.09f);
        Color edge = preview ? new Color(1f, 0.83f, 0.35f, 0.85f) : new Color(0.35f, 0.9f, 0.65f, 0.55f);
        DrawRect(new Rect2(origin, new Vector2(size, size)), fill);
        DrawRect(new Rect2(origin, new Vector2(size, size)), edge, false, 2f);
        for (int y = -radius; y <= radius; y++)
        for (int x = -radius; x <= radius; x++)
        {
            Vector2I tile = center + new Vector2I(x, y);
            if (WorldGenerator.GetTile(tile.X, tile.Y).Resource == ResourceType.None) continue;
            int remaining = _simulation!.ResourceRemaining(tile);
            Vector2 tilePos = new Vector2(tile.X, tile.Y) * WorldRenderer.TileSize;
            if (remaining <= 0)
                DrawRect(new Rect2(tilePos + new Vector2(2, 2), new Vector2(28, 28)), new Color(0.12f, 0.12f, 0.12f, 0.55f));
            else
            {
                string amount = remaining >= 1000 ? $"{remaining / 1000f:0.0}k" : remaining.ToString();
                DrawRect(new Rect2(tilePos + new Vector2(3, 22), new Vector2(26, 10)), new Color(0, 0, 0, 0.62f));
                DrawString(ThemeDB.FallbackFont, tilePos + new Vector2(5, 30), amount, HorizontalAlignment.Left, -1, 8, Colors.White);
            }
        }
    }

    private static Color ItemColor(ItemType item) => ItemCatalog.Get(item).Color;

    private void DrawBuilding(Vector2 p, BuildingState b)
    {
        Color body = BuildingCatalog.Get(b.Type).Color;
        DrawRect(new Rect2(p + new Vector2(2, 2), new Vector2(28, 28)), new Color("#1c2528"));
        DrawRect(new Rect2(p + new Vector2(4, 4), new Vector2(24, 24)), body);
        Vector2 d = Directions[b.Rotation]; Vector2 c = p + new Vector2(16, 16);
        if (b.Type is BuildingType.Belt or BuildingType.FastBelt or BuildingType.Splitter or BuildingType.UndergroundBelt)
        {
            DrawRect(new Rect2(p + new Vector2(7, 7), new Vector2(18, 18)), new Color("#50575b"));
            DrawLine(c - d * 8, c + d * 9, new Color("#e2c66b"), 3);
        }
        else
        {
            DrawRect(new Rect2(p + new Vector2(11, 11), new Vector2(10, 10)), new Color("#26343a"));
            DrawCircle(c, 3, new Color("#e2c66b"));
        }
        if (b.Type == BuildingType.Inserter || b.Type == BuildingType.FilterInserter) DrawLine(c, c + d * 11, new Color("#f0d58b"), 3);
        if (b.Type == BuildingType.Rail)
        {
            DrawLine(p + new Vector2(5, 5), p + new Vector2(27, 27), new Color("#b7c0c2"), 3);
            DrawLine(p + new Vector2(27, 5), p + new Vector2(5, 27), new Color("#b7c0c2"), 3);
            DrawLine(p + new Vector2(5, 11), p + new Vector2(27, 11), new Color("#333b40"), 2);
            DrawLine(p + new Vector2(5, 21), p + new Vector2(27, 21), new Color("#333b40"), 2);
        }
        if (b.Type == BuildingType.Wall)
        {
            DrawRect(new Rect2(p + new Vector2(3, 3), new Vector2(26, 26)), new Color("#aab0b2"));
            DrawLine(p + new Vector2(5, 9), p + new Vector2(27, 9), new Color("#626c70"), 2);
            DrawLine(p + new Vector2(5, 21), p + new Vector2(27, 21), new Color("#626c70"), 2);
        }
        if (b.Type == BuildingType.FluidTank) DrawCircle(c, 8, new Color("#6da7b5"));
        if (b.Type == BuildingType.OilRefinery) DrawRect(new Rect2(p + new Vector2(7, 7), new Vector2(18, 18)), new Color("#b58a5b"));
        if (b.Type == BuildingType.RocketSilo)
        {
            DrawRect(new Rect2(p + new Vector2(5, 3), new Vector2(22, 26)), new Color("#6d777a"));
            DrawRect(new Rect2(p + new Vector2(9, 6), new Vector2(14, 20)), new Color("#aab5b8"));
            DrawLine(p + new Vector2(5, 5), p + new Vector2(27, 5), new Color("#d4b66a"), 2f);
        }
        if (b.Type == BuildingType.NuclearReactor)
        {
            DrawCircle(c, 9, new Color("#9bba67"));
            DrawCircle(c, 5, new Color("#334a3a"));
            if (b.Fuel > 0) DrawCircle(c, 2.5f, new Color("#d8e68b"));
        }
        if (b.Type == BuildingType.Beacon)
        {
            DrawCircle(c, 8, b.Enabled ? new Color("#b899e0") : new Color("#697078"));
            DrawCircle(c, 3, new Color("#e4d4f5"));
        }
        DrawRect(new Rect2(p + new Vector2(3, 3), new Vector2(26, 26)), new Color(0, 0, 0, 0), false, 1);
    }
}
