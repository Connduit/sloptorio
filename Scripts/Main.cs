using Godot;
using System;
using System.Linq;
using System.Text.Json;

namespace Foundry;

public partial class Main : Node2D
{
    private WorldRenderer _world = null!;
    private FactoryRenderer _factoryRenderer = null!;
    private Camera2D _camera = null!;
    private FactorySimulation _factory = null!;
    private PlayerCharacter _player = null!;
    private Label _status = null!;
    private Control _popup = null!;
    private VBoxContainer _popupContent = null!;
    private string _openMenu = "";
    private BuildingType _selected = BuildingType.Miner;
    private bool _placing = true;
    private bool _rightDragging;
    private bool _rightMoved;
    private Vector2I _lastHoveredTile;
    private Vector2 _touchMove;
    private float _zoom = 1.5f;
    private static readonly JsonSerializerOptions JsonOptions = new() { IncludeFields = true, WriteIndented = true };
    private const float BuildRange = 8f * WorldRenderer.TileSize;

    public override void _Ready()
    {
        _world = new WorldRenderer { Name = "WorldRenderer" }; AddChild(_world);
        _factory = new FactorySimulation { Name = "FactorySimulation" }; AddChild(_factory);
        _factoryRenderer = new FactoryRenderer { Name = "FactoryRenderer" }; AddChild(_factoryRenderer); _factoryRenderer.Bind(_factory);
        // Find a guaranteed dry starting tile. The origin can fall in an ocean
        // depending on the world seed, so never assume (0, 0) is walkable.
        Vector2I spawnTile = FindSafeSpawnTile();
        _player = new PlayerCharacter
        {
            Name = "Engineer",
            Position = TileCenter(spawnTile),
            ZIndex = 20
        };
        AddChild(_player);
        _camera = new Camera2D { Name = "Camera2D", Zoom = new Vector2(_zoom, _zoom), PositionSmoothingEnabled = true, PositionSmoothingSpeed = 8f };
        _player.AddChild(_camera); _camera.MakeCurrent();
        BuildInterface();
        _factory.StateChanged += RefreshOpenMenu;
        UpdateStatus();
    }

    private void BuildInterface()
    {
        var layer = new CanvasLayer { Name = "Interface" }; AddChild(layer);
        var top = new PanelContainer { Position = new Vector2(14, 14), CustomMinimumSize = new Vector2(340, 48) };
        top.AddThemeStyleboxOverride("panel", PanelStyle("#18252be8", "#526b68", 12)); layer.AddChild(top);
        var topRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center }; topRow.AddThemeConstantOverride("separation", 14); top.AddChild(topRow);
        var logo = UiLabel("FOUNDRY", 16, "#e8c66b"); topRow.AddChild(logo);
        _status = UiLabel("0 buildings", 13, "#d9e2dc"); topRow.AddChild(_status);
        var save = UiButton("Save", SaveFactory); topRow.AddChild(save);
        var load = UiButton("Load", LoadFactory); topRow.AddChild(load);

        var dock = new PanelContainer(); dock.SetAnchorsPreset(Control.LayoutPreset.BottomWide); dock.OffsetLeft = 12; dock.OffsetRight = -12; dock.OffsetTop = -76; dock.OffsetBottom = -12;
        dock.AddThemeStyleboxOverride("panel", PanelStyle("#18252bf2", "#526b68", 14)); layer.AddChild(dock);
        var dockRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center }; dockRow.AddThemeConstantOverride("separation", 8); dock.AddChild(dockRow);
        dockRow.AddChild(UiButton("BUILD", () => OpenMenu("build"), true));
        dockRow.AddChild(UiButton("INVENTORY", () => OpenMenu("inventory")));
        dockRow.AddChild(UiButton("RESEARCH", () => OpenMenu("research")));
        dockRow.AddChild(UiButton("CRAFT", () => OpenMenu("craft")));
        dockRow.AddChild(UiButton("ROTATE  R", () => _factory.RotatePreview()));
        dockRow.AddChild(UiButton("INSPECT  E", () => { _placing = false; ShowToast("Inspect mode"); }));
        dockRow.AddChild(UiButton("CLOSE  Esc", () => CloseMenu()));

        _popup = new PanelContainer { Visible = false, Position = new Vector2(14, 76), CustomMinimumSize = new Vector2(370, 420), Size = new Vector2(370, 420) };
        _popup.AddThemeStyleboxOverride("panel", PanelStyle("#172329f5", "#78918a", 14)); layer.AddChild(_popup);
        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _popup.AddChild(scroll); _popupContent = new VBoxContainer(); _popupContent.AddThemeConstantOverride("separation", 8); scroll.AddChild(_popupContent);

        // Touch-friendly directional pad. Keyboard controls remain available on desktop.
        var pad = new GridContainer { Columns = 3 }; pad.SetAnchorsPreset(Control.LayoutPreset.BottomLeft); pad.Position = new Vector2(18, -194); pad.AddThemeConstantOverride("h_separation", 4); pad.AddThemeConstantOverride("v_separation", 4); layer.AddChild(pad);
        pad.AddChild(new Control { CustomMinimumSize = new Vector2(42, 42) }); pad.AddChild(MoveButton("▲", Vector2.Up)); pad.AddChild(new Control { CustomMinimumSize = new Vector2(42, 42) });
        pad.AddChild(MoveButton("◀", Vector2.Left)); pad.AddChild(MoveButton("▼", Vector2.Down)); pad.AddChild(MoveButton("▶", Vector2.Right));
    }

    private Button MoveButton(string text, Vector2 direction)
    {
        var b = UiButton(text, () => { }); b.CustomMinimumSize = new Vector2(42, 42);
        b.ButtonDown += () => _touchMove = direction;
        b.ButtonUp += () => { if (_touchMove == direction) _touchMove = Vector2.Zero; };
        return b;
    }

    private static StyleBoxFlat PanelStyle(string bg, string border, int radius)
    {
        var s = new StyleBoxFlat { BgColor = new Color(bg), BorderColor = new Color(border), BorderWidthBottom = 1, BorderWidthTop = 1, BorderWidthLeft = 1, BorderWidthRight = 1, CornerRadiusTopLeft = radius, CornerRadiusTopRight = radius, CornerRadiusBottomLeft = radius, CornerRadiusBottomRight = radius };
        s.ContentMarginLeft = 12; s.ContentMarginRight = 12; s.ContentMarginTop = 8; s.ContentMarginBottom = 8; return s;
    }
    private static Label UiLabel(string text, int size, string color) { var l = new Label { Text = text }; l.AddThemeFontSizeOverride("font_size", size); l.AddThemeColorOverride("font_color", new Color(color)); return l; }
    private static Button UiButton(string text, Action action, bool accent = false)
    {
        var b = new Button { Text = text, CustomMinimumSize = new Vector2(92, 42), FocusMode = Control.FocusModeEnum.None };
        b.AddThemeFontSizeOverride("font_size", 12); b.AddThemeColorOverride("font_color", accent ? new Color("#172329") : new Color("#e3ebe6"));
        var normal = PanelStyle(accent ? "#e0bd62" : "#2b3d42", accent ? "#f2d98d" : "#60766f", 8); b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("hover", PanelStyle(accent ? "#f0d17b" : "#3b5358", "#d8bd79", 8));
        b.Pressed += action; return b;
    }

    private void OpenMenu(string menu)
    {
        if (_openMenu == menu) { CloseMenu(); return; }
        _openMenu = menu; _popup.Visible = true; _placing = menu == "build"; PopulateMenu();
    }
    private void CloseMenu() { _openMenu = ""; if (_popup != null) _popup.Visible = false; }
    private void RefreshOpenMenu() { if (_popup != null && _popup.Visible && (_openMenu == "inventory" || _openMenu == "research" || _openMenu == "craft")) PopulateMenu(); UpdateStatus(); }

    private void PopulateMenu()
    {
        foreach (Node child in _popupContent.GetChildren()) child.QueueFree();
        string heading = _openMenu switch { "build" => "BUILD EQUIPMENT", "inventory" => "INVENTORY", "research" => "RESEARCH & TECHNOLOGY", "craft" => "CRAFTING", _ => "" };
        _popupContent.AddChild(UiLabel(heading, 18, "#e8c66b"));
        _popupContent.AddChild(UiLabel(_factory.Status, 12, "#b8c9c0"));
        if (_openMenu == "build")
        {
            var grid = new GridContainer { Columns = 2 }; grid.AddThemeConstantOverride("h_separation", 8); grid.AddThemeConstantOverride("v_separation", 8); _popupContent.AddChild(grid);
            foreach (var d in BuildingCatalog.All.OrderBy(x => x.RequiredResearchTier).ThenBy(x => x.DisplayName))
            {
                var button = UiButton($"{d.DisplayName}\n{CostText(d)}", () => { Select(d.Type); CloseMenu(); }); button.CustomMinimumSize = new Vector2(158, 58); button.TooltipText = $"{d.DisplayName} · {CostText(d)}"; grid.AddChild(button);
            }
        }
        else if (_openMenu == "inventory")
        {
            _popupContent.AddChild(UiLabel($"{_factory.Inventory.Count} / {GameConfig.InventorySlotCount} item stacks", 13, "#c6d4cc"));
            foreach (var item in Enum.GetValues<ItemType>().Where(i => i != ItemType.None).OrderBy(i => i))
                if (_factory.Count(item) > 0) _popupContent.AddChild(UiLabel($"●  {ItemCatalog.Get(item).DisplayName}                                      {_factory.Count(item)}", 14, "#e3ebe6"));
            if (_factory.Inventory.Count == 0) _popupContent.AddChild(UiLabel("Your inventory is empty.", 13, "#a9b9b0"));
            _popupContent.AddChild(UiLabel("Q drops 10 items of the first available stack at your feet.", 11, "#91a69c"));
        }
        else if (_openMenu == "research")
        {
            _popupContent.AddChild(UiLabel($"Current technology tier: {_factory.ResearchLevel}", 15, "#e3ebe6"));
            _popupContent.AddChild(UiLabel($"Research points: {_factory.ResearchPoints} / 5", 14, "#c6d4cc"));
            var bar = new ProgressBar { MinValue = 0, MaxValue = 5, Value = _factory.ResearchPoints, ShowPercentage = false, CustomMinimumSize = new Vector2(300, 18) }; _popupContent.AddChild(bar);
            _popupContent.AddChild(UiLabel("Build a lab and supply science packs to generate research progress.", 12, "#a9b9b0"));
            string[] tiers = { "Tier 1 · Basic automation · Splitters and solar power", "Tier 2 · Chemical processing · Underground belts and oil refinery", "Tier 3 · Advanced manufacturing · Engines, batteries, processing units, railways and defenses", "Tier 4 · Rocket engineering · Rocket parts and launch systems" };
            for (int i = 0; i < tiers.Length; i++)
                _popupContent.AddChild(UiLabel($"{(i < _factory.ResearchLevel ? "✓ " : "○ ")}{tiers[i]}", 13, i < _factory.ResearchLevel ? "#8fd1a4" : "#d8c58b"));
            _popupContent.AddChild(UiLabel($"Lifetime items produced: {_factory.TotalItemsProduced}", 12, "#a9b9b0"));
        }
        else if (_openMenu == "craft")
        {
            _popupContent.AddChild(UiLabel("Hand crafting recipes", 14, "#c6d4cc"));
            foreach (var recipe in RecipeCatalog.All.Where(r => r.HandCraftable).OrderBy(r => r.RequiredResearchTier).ThenBy(r => r.Name))
            {
                string ingredients = string.Join(" + ", recipe.Inputs.Select(x => $"{x.Value} {ItemCatalog.Get(x.Key).DisplayName}"));
                bool available = recipe.RequiredResearchTier <= _factory.ResearchLevel && recipe.Inputs.All(x => _factory.Count(x.Key) >= x.Value);
                var button = UiButton($"{recipe.Name}  ←  {ingredients}", () => { _factory.CraftRecipe(recipe.Name); PopulateMenu(); });
                button.CustomMinimumSize = new Vector2(320, 48);
                button.Disabled = !available;
                _popupContent.AddChild(button);
            }
            _popupContent.AddChild(UiLabel("Machines can also craft recipes automatically when supplied with ingredients and power.", 11, "#a9b9b0"));
        }
    }

    private static string CostText(BuildingDefinition d)
    {
        var parts = new System.Collections.Generic.List<string>();
        if (d.IronPlateCost > 0) parts.Add($"{d.IronPlateCost} iron"); if (d.StoneCost > 0) parts.Add($"{d.StoneCost} stone");
        if (d.GearCost > 0) parts.Add($"{d.GearCost} gears"); if (d.CoalCost > 0) parts.Add($"{d.CoalCost} coal");
        return parts.Count == 0 ? "Free" : string.Join(" · ", parts);
    }

    public override void _Process(double delta)
    {
        Vector2 direction = _touchMove;
        if (!(_popup?.Visible ?? false))
        {
            direction += Input.GetVector("ui_left", "ui_right", "ui_up", "ui_down");
            direction.X += (Input.IsKeyPressed(Key.D) ? 1 : 0) - (Input.IsKeyPressed(Key.A) ? 1 : 0);
            direction.Y += (Input.IsKeyPressed(Key.S) ? 1 : 0) - (Input.IsKeyPressed(Key.W) ? 1 : 0);
        }
        if (direction.LengthSquared() > 1) direction = direction.Normalized();
        MovePlayer(direction, delta);
        _factory.SetPlayerPosition(_player.Position);
        _factory.Simulate(delta);
        UpdateStatus();
    }

    private void MovePlayer(Vector2 direction, double delta)
    {
        _player.SetMotion(direction, delta);
        if (direction.LengthSquared() < 0.001f) return;
        // Direct key polling makes WASD reliable even if the project input map
        // has not been customized. Movement is normalized for equal diagonal speed.
        Vector2 movement = direction * 185f * (float)delta;
        TryMoveAxis(new Vector2(movement.X, 0));
        TryMoveAxis(new Vector2(0, movement.Y));
    }

    private static Vector2 TileCenter(Vector2I tile) => new(
        (tile.X + 0.5f) * WorldRenderer.TileSize,
        (tile.Y + 0.5f) * WorldRenderer.TileSize);

    private static Vector2I FindSafeSpawnTile()
    {
        Vector2I origin = Vector2I.Zero;
        if (IsWalkableTile(origin)) return origin;

        // Search outward in rings so the player always starts on dry land,
        // close to the world's origin and the initial camera position.
        for (int radius = 1; radius <= 128; radius++)
        {
            for (int y = -radius; y <= radius; y++)
            for (int x = -radius; x <= radius; x++)
            {
                if (Math.Abs(x) != radius && Math.Abs(y) != radius) continue;
                Vector2I candidate = origin + new Vector2I(x, y);
                if (IsWalkableTile(candidate)) return candidate;
            }
        }
        // The generator always produces land in normal seeds; this fallback is
        // defensive in case generation settings are changed later.
        return new Vector2I(0, 0);
    }

    private static bool IsWalkableTile(Vector2I tile)
    {
        var (terrain, _) = WorldGenerator.GetTile(tile.X, tile.Y);
        return terrain != TerrainType.Water;
    }

    private void TryMoveAxis(Vector2 movement)
    {
        if (movement == Vector2.Zero) return;
        Vector2 next = _player.Position + movement;
        // Check the character footprint rather than only one point, preventing
        // the engineer from clipping into water or the corners of buildings.
        const float radius = 10f;
        Vector2[] samples =
        {
            next + new Vector2(-radius, -radius + 2),
            next + new Vector2(radius, -radius + 2),
            next + new Vector2(-radius, radius + 2),
            next + new Vector2(radius, radius + 2),
            next + new Vector2(0, 2)
        };
        foreach (Vector2 sample in samples)
        {
            Vector2I tile = WorldRenderer.WorldToTile(sample);
            var (terrain, _) = WorldGenerator.GetTile(tile.X, tile.Y);
            if (terrain == TerrainType.Water) return;
            // Most factory machines are walk-through, like in Factorio. Only
            // definitions explicitly marked as solid should block the engineer.
            if (_factory.Buildings.TryGetValue(tile, out BuildingState? building) &&
                BuildingCatalog.Get(building.Type).BlocksMovement) return;
        }
        _player.Position = next;
    }

    private void UpdateStatus()
    {
        if (_status == null) return;
        _status.Text = $"{_factory.BuildingCount} buildings  ·  T{_factory.ResearchLevel}  ·  Power {_factory.PowerConsumed}/{_factory.PowerGenerated}  ·  Enemies {_factory.Enemies.Count}  ·  Iron {_factory.Count(ItemType.IronPlate)}";
    }
    private void ShowToast(string message) { /* Feedback toast removed; status remains in the main HUD. */ }

    // Keyboard shortcuts are handled in _Input rather than _UnhandledInput.
    // Godot GUI Controls can mark key events as handled before they reach
    // _UnhandledInput, which made gameplay shortcuts stop working whenever
    // the interface was present or had recently received a click.
    public override void _Input(InputEvent e)
    {
        if (e is not InputEventKey k || !k.Pressed || k.Echo) return;

        // PhysicalKeycode keeps movement/build shortcuts consistent across
        // keyboard layouts; fall back to Keycode for virtual keyboards.
        Key key = k.PhysicalKeycode != Key.None ? k.PhysicalKeycode : k.Keycode;
        switch (key)
        {
            case Key.Escape:
                CloseMenu();
                _placing = true;
                break;
            case Key.R:
                _factory.RotatePreview();
                ShowToast("Rotated building preview");
                break;
            case Key.E:
                _placing = false;
                CloseMenu();
                ShowToast("Inspect mode");
                break;
            case Key.Q:
                _factory.DropInventoryAt(WorldRenderer.WorldToTile(_player.Position));
                break;
            case Key.F5:
                SaveFactory();
                break;
            case Key.F9:
                LoadFactory();
                break;
            case Key.B:
                OpenMenu("build");
                break;
            case Key.I:
                OpenMenu("inventory");
                break;
            case Key.T:
                OpenMenu("research");
                break;
            case Key.C:
                OpenMenu("craft");
                break;
            default:
                int shortcut = key switch
                {
                    Key.Key1 => 0, Key.Key2 => 1, Key.Key3 => 2, Key.Key4 => 3,
                    Key.Key5 => 4, Key.Key6 => 5, Key.Key7 => 6, Key.Key8 => 7,
                    Key.Key9 => 8, Key.Key0 => 9, _ => -1
                };
                if (shortcut >= 0)
                {
                    var types = BuildingCatalog.All.OrderBy(x => x.RequiredResearchTier)
                        .ThenBy(x => x.DisplayName).ToArray();
                    if (shortcut < types.Length) Select(types[shortcut].Type);
                }
                else return;
                break;
        }
        GetViewport().SetInputAsHandled();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseButton m)
        {
            if (m.ButtonIndex == MouseButton.WheelUp && m.Pressed) Zoom(1.12f);
            if (m.ButtonIndex == MouseButton.WheelDown && m.Pressed) Zoom(1 / 1.12f);
            if (m.ButtonIndex == MouseButton.Right) { if (m.Pressed) { _rightDragging = true; _rightMoved = false; } else { if (_rightDragging && !_rightMoved) HandleWorldClick(m.Position, false); _rightDragging = false; } }
            if (m.ButtonIndex == MouseButton.Left && m.Pressed && !(_popup?.Visible ?? false)) HandleWorldClick(m.Position, true);
        }
        if (e is InputEventMouseMotion motion)
        {
            if (!(_popup?.Visible ?? false)) { Vector2 world = GetViewport().GetCanvasTransform().AffineInverse() * motion.Position; _lastHoveredTile = WorldRenderer.WorldToTile(world); _factory.SetPreview(_lastHoveredTile, _selected); }
            if (_rightDragging && motion.Relative.Length() > 1.5f) _rightMoved = true;
        }
        if (e is InputEventMagnifyGesture magnify) Zoom(magnify.Factor);
        if (e is InputEventScreenTouch t) { if (!t.Pressed && !(_popup?.Visible ?? false)) { Vector2 w = GetViewport().GetCanvasTransform().AffineInverse() * t.Position; HandleTile(WorldRenderer.WorldToTile(w), true); } }
        if (e is InputEventScreenDrag drag && !(_popup?.Visible ?? false)) { Vector2 w = GetViewport().GetCanvasTransform().AffineInverse() * drag.Position; _lastHoveredTile = WorldRenderer.WorldToTile(w); _factory.SetPreview(_lastHoveredTile, _selected); }
    }

    private void HandleWorldClick(Vector2 screen, bool place) { Vector2 world = GetViewport().GetCanvasTransform().AffineInverse() * screen; HandleTile(WorldRenderer.WorldToTile(world), place); }
    private void HandleTile(Vector2I tile, bool place)
    {
        _lastHoveredTile = tile; _factory.SetPreview(tile, _selected);
        Vector2 tileCenter = new((tile.X + 0.5f) * WorldRenderer.TileSize, (tile.Y + 0.5f) * WorldRenderer.TileSize);
        if (_player.Position.DistanceTo(tileCenter) > BuildRange) { ShowToast("Too far away — move closer."); return; }
        if (!place) { _factory.Remove(tile); return; }
        if (_placing) _factory.Place(tile, _selected); else _factory.Interact(tile);
        ShowToast(_factory.Status);
    }
    private void Select(BuildingType type) { _selected = type; _placing = true; ShowToast($"Selected {BuildingCatalog.Get(type).DisplayName}"); }
    private void Zoom(float factor) { _zoom = Mathf.Clamp(_zoom * factor, .65f, 3.5f); _camera.Zoom = new Vector2(_zoom, _zoom); }
    private void SaveFactory() { using var f = Godot.FileAccess.Open(GameConfig.SavePath, Godot.FileAccess.ModeFlags.Write); if (f == null) return; f.StoreString(JsonSerializer.Serialize(_factory.Export(), JsonOptions)); ShowToast("Factory saved"); }
    private void LoadFactory() { if (!Godot.FileAccess.FileExists(GameConfig.SavePath)) { ShowToast("No save file found"); return; } using var f = Godot.FileAccess.Open(GameConfig.SavePath, Godot.FileAccess.ModeFlags.Read); if (f == null) return; try { var d = JsonSerializer.Deserialize<FactorySaveData>(f.GetAsText(), JsonOptions); if (d != null && !_factory.Import(d)) GD.PushWarning(_factory.Status); ShowToast(_factory.Status); } catch (Exception ex) { GD.PushWarning($"Save load failed: {ex.Message}"); ShowToast("Could not load save"); } }
}
