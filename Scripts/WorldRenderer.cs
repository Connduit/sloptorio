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

    public override void _Ready() => WorldGenerator.SeedChanged += OnSeedChanged;

    public override void _ExitTree() => WorldGenerator.SeedChanged -= OnSeedChanged;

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
                var chunk = new ChunkNode(key) { Name = $"Chunk_{key.X}_{key.Y}", Position = new Vector2(key.X * ChunkSize * TileSize, key.Y * ChunkSize * TileSize) };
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
    public ChunkNode(Vector2I chunk) => _chunk = chunk;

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
                    _ => Colors.White
                };
                DrawRect(new Rect2(rect.Position + new Vector2(6, 8), new Vector2(20, 16)), ore);
                DrawRect(new Rect2(rect.Position + new Vector2(10, 4), new Vector2(12, 4)), ore.Lightened(0.18f));
                DrawRect(new Rect2(rect.Position + new Vector2(12, 24), new Vector2(8, 4)), ore.Darkened(0.25f));
            }
            DrawRect(rect, new Color(0, 0, 0, 0.10f), false, 1f);
        }
    }
}

