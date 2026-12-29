using Godot;
using System.Collections.Generic;

namespace Foundry;

public partial class WorldRenderer : Node2D
{
    public const int TileSize = GameConfig.TileSize;
    public const int ChunkSize = GameConfig.ChunkSize;
    private const int ViewRadiusChunks = GameConfig.VisibleChunkRadius;
    private readonly Dictionary<Vector2I, ChunkNode> _loaded = new();
    private Vector2I _lastCenter = new(int.MinValue, int.MinValue);
    private FactorySimulation? _simulation;

    public override void _Ready() => WorldGenerator.SeedChanged += OnSeedChanged;

    public void Bind(FactorySimulation simulation)
    {
        if (_simulation is not null) _simulation.TerrainChanged -= OnSimulationChanged;
        _simulation = simulation;
        _simulation.TerrainChanged += OnSimulationChanged;
        foreach (var chunk in _loaded.Values) chunk.SetSimulation(_simulation);
    }

    public override void _ExitTree()
    {
        WorldGenerator.SeedChanged -= OnSeedChanged;
        if (_simulation is not null) _simulation.TerrainChanged -= OnSimulationChanged;
    }

    private void OnSimulationChanged()
    {
        foreach (var chunk in _loaded.Values) chunk.QueueRedraw();
    }

    private void OnSeedChanged()
    {
        foreach (var chunk in _loaded.Values) chunk.QueueFree();
        _loaded.Clear();
        _lastCenter = new Vector2I(int.MinValue, int.MinValue);
    }

    public override void _Process(double delta)
    {
        Vector2 cameraPosition = GetViewport().GetCamera2D()?.GlobalPosition ?? Vector2.Zero;
        Vector2I centerChunk = TileToChunk(WorldToTile(cameraPosition));
        if (centerChunk != _lastCenter)
        {
            _lastCenter = centerChunk;
            UpdateChunks(centerChunk);
        }
    }

    private void UpdateChunks(Vector2I center)
    {
        var wanted = new HashSet<Vector2I>();
        for (int y = -ViewRadiusChunks; y <= ViewRadiusChunks; y++)
        for (int x = -ViewRadiusChunks; x <= ViewRadiusChunks; x++)
        {
            Vector2I key = center + new Vector2I(x, y);
            wanted.Add(key);
            if (!_loaded.ContainsKey(key))
            {
                var chunk = new ChunkNode(key, _simulation) { Name = $"Chunk_{key.X}_{key.Y}", Position = new Vector2(key.X * ChunkSize * TileSize, key.Y * ChunkSize * TileSize) };
                AddChild(chunk);
                _loaded.Add(key, chunk);
            }
        }

        var remove = new List<Vector2I>();
        foreach (var key in _loaded.Keys)
            if (!wanted.Contains(key)) remove.Add(key);
        foreach (var key in remove)
        {
            _loaded[key].QueueFree();
            _loaded.Remove(key);
        }
    }

    public static Vector2I WorldToTile(Vector2 world)
        => new(Mathf.FloorToInt(world.X / TileSize), Mathf.FloorToInt(world.Y / TileSize));

    public static Vector2I TileToChunk(Vector2I tile)
        => new(FloorDiv(tile.X, ChunkSize), FloorDiv(tile.Y, ChunkSize));

    private static int FloorDiv(int value, int divisor) => Mathf.FloorToInt((float)value / divisor);

    public static string GetTileDescription(Vector2I tile)
    {
        var (terrain, resource) = WorldGenerator.GetTile(tile.X, tile.Y);
        return resource == ResourceType.None ? terrain.ToString() : $"{terrain} / {resource}";
    }
}

public partial class ChunkNode : Node2D
{
    private readonly Vector2I _chunk;
    private FactorySimulation? _simulation;
    public ChunkNode(Vector2I chunk, FactorySimulation? simulation = null)
    {
        _chunk = chunk;
        _simulation = simulation;
    }

    public void SetSimulation(FactorySimulation? simulation)
    {
        _simulation = simulation;
        QueueRedraw();
    }

    public override void _Draw()
    {
        int startX = _chunk.X * WorldRenderer.ChunkSize;
        int startY = _chunk.Y * WorldRenderer.ChunkSize;
        for (int y = 0; y < WorldRenderer.ChunkSize; y++)
        for (int x = 0; x < WorldRenderer.ChunkSize; x++)
        {
            int wx = startX + x, wy = startY + y;
            var (terrain, resource) = WorldGenerator.GetTile(wx, wy);
            Color color = terrain switch
            {
                TerrainType.Grass => ((wx + wy) & 1) == 0 ? new Color("#527d45") : new Color("#4e7742"),
                TerrainType.DarkGrass => new Color("#42683d"),
                TerrainType.Sand => new Color("#b8a16a"),
                TerrainType.Water => new Color("#376f91"),
                _ => Colors.Magenta
            };
            Rect2 rect = new(new Vector2(x * WorldRenderer.TileSize, y * WorldRenderer.TileSize),
                new Vector2(WorldRenderer.TileSize, WorldRenderer.TileSize));
            DrawRect(rect, color);
            if (resource != ResourceType.None)
            {
                Color ore = resource switch
                {
                    ResourceType.Iron => new Color("#c2c8ca"),
                    ResourceType.Copper => new Color("#d88750"),
                    ResourceType.Coal => new Color("#282b30"),
                    ResourceType.Stone => new Color("#b3a99a"),
                    ResourceType.Oil => new Color("#39343a"),
                    ResourceType.Uranium => new Color("#8ab84c"),
                    _ => Colors.White
                };
                DrawRect(new Rect2(rect.Position + new Vector2(6, 8), new Vector2(20, 16)), ore);
                DrawRect(new Rect2(rect.Position + new Vector2(10, 4), new Vector2(12, 4)), ore.Lightened(0.18f));
                DrawRect(new Rect2(rect.Position + new Vector2(12, 24), new Vector2(8, 4)), ore.Darkened(0.25f));
            }
            else if (WorldGenerator.HasTreeAt(wx, wy, terrain, resource))
            {
                Vector2I treeTile = new(wx, wy);
                if (_simulation?.IsTreePresent(treeTile) ?? true)
                {
                    int hits = _simulation?.TreeHitsRemaining(treeTile) ?? 3;
                    float fall = _simulation?.TreeFallProgress(treeTile) ?? 0f;
                    bool hitFlash = _simulation?.TreeHitFlash(treeTile) ?? false;
                    DrawTree(rect, hits, fall, hitFlash);
                }
                else if (_simulation?.WasTreeChopped(treeTile) ?? false)
                {
                    DrawStump(rect);
                }
            }
            DrawRect(rect, new Color(0, 0, 0, 0.10f), false, 1f);
        }
    }

    private static Vector2 TreePoint(Vector2 local, Vector2 anchor, float angle, float scale)
    {
        Vector2 v = local * scale;
        float c = Mathf.Cos(angle), sn = Mathf.Sin(angle);
        return anchor + new Vector2(v.X * c - v.Y * sn, v.X * sn + v.Y * c);
    }

    private void DrawTree(Rect2 tile, int hitsRemaining, float fallProgress, bool hitFlash)
    {
        // Each axe hit reduces the canopy's size. On the final hit the tree
        // pivots from its base and falls over the following 0.85 seconds.
        float damageScale = hitsRemaining >= 3 ? 1f : hitsRemaining == 2 ? 0.82f : 0.66f;
        float scale = damageScale * Mathf.Lerp(1f, 0.86f, fallProgress);
        float damageLean = hitsRemaining == 2 ? 0.04f : hitsRemaining == 1 ? 0.10f : 0f;
        float angle = damageLean + fallProgress * 1.42f;
        Vector2 anchor = tile.Position + new Vector2(16, 28);

        DrawCircle(anchor + new Vector2(2, 1), 8 * scale, new Color(0, 0, 0, 0.22f));
        Vector2[] trunk =
        {
            TreePoint(new Vector2(-3, -18), anchor, angle, scale),
            TreePoint(new Vector2(3, -18), anchor, angle, scale),
            TreePoint(new Vector2(4, 0), anchor, angle, scale),
            TreePoint(new Vector2(-4, 0), anchor, angle, scale)
        };
        DrawColoredPolygon(trunk, new Color("#68472e"));
        DrawLine(TreePoint(new Vector2(-1, -15), anchor, angle, scale), TreePoint(new Vector2(-1, -2), anchor, angle, scale), new Color("#9a7045"), 2f * scale);

        DrawCircle(TreePoint(new Vector2(0, -23), anchor, angle, scale), 12 * scale, new Color("#244d32"));
        DrawCircle(TreePoint(new Vector2(-6, -25), anchor, angle, scale), 7 * scale, new Color("#356d3e"));
        DrawCircle(TreePoint(new Vector2(6, -27), anchor, angle, scale), 7 * scale, new Color("#407a43"));
        DrawCircle(TreePoint(new Vector2(0, -31), anchor, angle, scale), 5 * scale, new Color("#568b4a"));
        DrawCircle(TreePoint(new Vector2(-4, -29), anchor, angle, scale), 2 * scale, new Color("#76a85b"));

        if (hitFlash)
        {
            Vector2 impact = TreePoint(new Vector2(5, -12), anchor, angle, scale);
            DrawLine(impact + new Vector2(-5, -3), impact + new Vector2(5, 3), new Color("#f2d28b"), 2f);
            DrawLine(impact + new Vector2(-3, 5), impact + new Vector2(4, -5), new Color("#d7b675"), 1.5f);
            DrawCircle(impact + new Vector2(8, -5), 1.6f, new Color("#c79c62"));
            DrawCircle(impact + new Vector2(-8, 3), 1.4f, new Color("#c79c62"));
        }
    }

    private void DrawStump(Rect2 tile)
    {
        Vector2 p = tile.Position + new Vector2(16, 25);
        DrawCircle(p + new Vector2(1, 2), 6, new Color(0, 0, 0, 0.18f));
        DrawRect(new Rect2(p + new Vector2(-5, -4), new Vector2(10, 7)), new Color("#68472e"));
        DrawCircle(p, 4, new Color("#a77a4e"));
        DrawCircle(p, 2.2f, new Color("#d0a06a"));
    }

}

