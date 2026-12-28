using Godot;

namespace Foundry;

/// <summary>Presentation-only renderer for factory state. Simulation never draws directly.</summary>
public partial class FactoryRenderer : Node2D
{
    private FactorySimulation? _simulation;
    private static readonly Vector2[] Directions = { new(0, -1), new(1, 0), new(0, 1), new(-1, 0) };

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

    public override void _Draw()
    {
        if (_simulation is null) return;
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
            if (b.Type == BuildingType.Storage)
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
        }
        if (_simulation.HasPreview)
        {
            Vector2I tile = _simulation.PreviewTile;
            Vector2 p = new(tile.X * WorldRenderer.TileSize, tile.Y * WorldRenderer.TileSize);
            bool valid = _simulation.CanPlace(tile, _simulation.PreviewType, out _);
            DrawRect(new Rect2(p + new Vector2(1, 1), new Vector2(30, 30)), valid ? new Color(0.3f, 1f, 0.3f, 0.28f) : new Color(1f, 0.2f, 0.2f, 0.28f));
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
        if (b.Type == BuildingType.FluidTank) DrawCircle(c, 8, new Color("#6da7b5"));
        if (b.Type == BuildingType.OilRefinery) DrawRect(new Rect2(p + new Vector2(7, 7), new Vector2(18, 18)), new Color("#b58a5b"));
        DrawRect(new Rect2(p + new Vector2(3, 3), new Vector2(26, 26)), new Color(0, 0, 0, 0), false, 1);
    }
}
