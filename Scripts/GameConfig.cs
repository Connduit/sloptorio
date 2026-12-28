namespace Foundry;

/// <summary>Single source of truth for world, simulation, inventory and persistence tuning.</summary>
public static class GameConfig
{
    public const int TileSize = 32;
    public const int ChunkSize = 32;
    public const int VisibleChunkRadius = 3;
    public const int WorldSeed = 731942;
    public const double SimulationTickSeconds = 0.2;
    public const double MaximumFrameDeltaSeconds = 0.25;
    public const int SaveVersion = 4;
    public const string SavePath = "user://factory_save.json";
    public const int InventoryStackLimit = 999;
    public const int InventorySlotCount = 24;
    public const int MachineInventoryCapacity = 16;
    public const int StorageCapacity = 100;
    public const int StartingIronPlates = 80;
    public const int StartingStone = 30;
    public const int StartingCoal = 20;
    public const int StartingWood = 20;
    public const int StartingGears = 10;
}
