using Godot;

namespace Foundry;

public enum TerrainType { Grass, DarkGrass, Sand, Water }
public enum ResourceType { None, Iron, Copper, Coal, Stone, Oil, Uranium }

public static class WorldGenerator
{
    public static int Seed { get; private set; } = GameConfig.WorldSeed;
    public static event System.Action? SeedChanged;
    public static void SetSeed(int seed)
    {
        if (Seed == seed) return;
        Seed = seed;
        SeedChanged?.Invoke();
    }

    public static (TerrainType Terrain, ResourceType Resource) GetTile(int x, int y) => GetTile(x, y, Seed);

    public static (TerrainType Terrain, ResourceType Resource) GetTile(int x, int y, int seed)
    {
        // Continental-scale noise creates broad landmasses and large bodies of water.
        // Keeping this frequency low prevents the old noisy, archipelago-like pattern.
        float continent = Noise(x, y, 0.0038f, seed);
        float detail = Noise(x, y, 0.075f, seed + 31);

        // Water is deliberately uncommon and forms broad ocean regions. The narrow
        // transition band provides beaches without producing lots of tiny islands.
        TerrainType terrain = continent < -0.67f ? TerrainType.Water
            : continent < -0.50f ? TerrainType.Sand
            : detail > 0.58f ? TerrainType.DarkGrass
            : TerrainType.Grass;
        if (terrain == TerrainType.Water) return (terrain, ResourceType.None);

        float iron = Noise(x, y, 0.035f, seed + 100);
        float copper = Noise(x, y, 0.032f, seed + 200);
        float coal = Noise(x, y, 0.028f, seed + 300);
        float stone = Noise(x, y, 0.04f, seed + 400);
        float oil = Noise(x, y, 0.018f, seed + 500);
        float uranium = Noise(x, y, 0.022f, seed + 600);
        // Uranium is deliberately rarer than the starter deposits and appears
        // only in small late-game patches.
        ResourceType resource = uranium > 0.91f ? ResourceType.Uranium
            : iron > 0.69f ? ResourceType.Iron
            : copper > 0.72f ? ResourceType.Copper
            : coal > 0.74f ? ResourceType.Coal
            : stone > 0.77f ? ResourceType.Stone
            : oil > 0.82f ? ResourceType.Oil
            : ResourceType.None;
        return (terrain, resource);
    }

    public static bool HasTreeAt(int x, int y)
    {
        var (terrain, resource) = GetTile(x, y);
        return HasTreeAt(x, y, terrain, resource);
    }

    public static bool HasTreeAt(int x, int y, TerrainType terrain, ResourceType resource)
    {
        if (terrain is not (TerrainType.Grass or TerrainType.DarkGrass) || resource != ResourceType.None)
            return false;

        // Broad forest patches with deterministic per-tile spacing. Trees are
        // world-seed based, so chunks regenerate identically after loading.
        float forestDensity = Noise(x, y, 0.016f, Seed + 901);
        float spacing = Noise(x, y, 0.085f, Seed + 902);
        return forestDensity > -0.18f && spacing > 0.67f;
    }

    private static float Noise(int x, int y, float scale, int seed)
    {
        float fx = x * scale, fy = y * scale;
        int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
        float tx = Smooth(fx - x0), ty = Smooth(fy - y0);
        float a = Hash(x0, y0, seed), b = Hash(x0 + 1, y0, seed);
        float c = Hash(x0, y0 + 1, seed), d = Hash(x0 + 1, y0 + 1, seed);
        return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
    }

    private static float Smooth(float t) => t * t * (3f - 2f * t);
    private static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177;
            h ^= h >> 16;
            return (h & 0x00FFFFFF) / 8388607.5f - 1f;
        }
    }
}
