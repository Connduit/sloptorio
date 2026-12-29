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
    private Button _axeButton = null!;
    private Button _pickaxeButton = null!;
    private HandTool _activeTool = HandTool.Pickaxe;
    private PanelContainer _toastPanel = null!;
    private Label _toastLabel = null!;
    private float _toastRemaining;
    private Control _popup = null!;
    private VBoxContainer _popupContent = null!;
    private string _openMenu = "";
    private Vector2I _furnaceMenuTile;
    private BuildingType _selected = BuildingType.Miner;
    private bool _placing = false;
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
        _world.Bind(_factory);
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
        _factory.RocketLaunched += OnRocketLaunched;
        UpdateStatus();
        ShowToast("Axe (X): chop trees. Pickaxe (V): mine stone, iron and coal.", 6f);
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

        // Compact temporary feedback area in the upper-right corner.
        _toastPanel = new PanelContainer
        {
            Visible = false,
            AnchorLeft = 1,
            AnchorRight = 1,
            OffsetLeft = -326,
            OffsetRight = -14,
            OffsetTop = 14,
            OffsetBottom = 78,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _toastPanel.AddThemeStyleboxOverride("panel", PanelStyle("#18252be8", "#78918a", 10));
        layer.AddChild(_toastPanel);
        _toastLabel = UiLabel("", 12, "#e3ebe6");
        _toastLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _toastPanel.AddChild(_toastLabel);

        var dock = new PanelContainer(); dock.SetAnchorsPreset(Control.LayoutPreset.BottomWide); dock.OffsetLeft = 12; dock.OffsetRight = -12; dock.OffsetTop = -76; dock.OffsetBottom = -12;
        dock.AddThemeStyleboxOverride("panel", PanelStyle("#18252bf2", "#526b68", 14)); layer.AddChild(dock);
        var dockRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center }; dockRow.AddThemeConstantOverride("separation", 8); dock.AddChild(dockRow);
        dockRow.AddChild(UiButton("BUILD", () => OpenMenu("build"), true));
        dockRow.AddChild(UiButton("INVENTORY", () => OpenMenu("inventory")));
        dockRow.AddChild(UiButton("RESEARCH", () => OpenMenu("research")));
        dockRow.AddChild(UiButton("CRAFT", () => OpenMenu("craft")));
        _axeButton = UiButton("AXE  X", () => SelectTool(HandTool.Axe), false);
        dockRow.AddChild(_axeButton);
        _pickaxeButton = UiButton("PICKAXE  V", () => SelectTool(HandTool.Pickaxe), true);
        dockRow.AddChild(_pickaxeButton);
        UpdateToolButtons();
        dockRow.AddChild(UiButton("ROTATE  R", () => _factory.RotatePreview()));
        dockRow.AddChild(UiButton("INSPECT  E", () => { _placing = false; _factory.ClearPreview(); ShowToast("Inspect mode"); }));
        dockRow.AddChild(UiButton("CLOSE  Esc", () => CloseMenu()));

        _popup = new PanelContainer { Visible = false, Position = new Vector2(16, 76), CustomMinimumSize = new Vector2(430, 500), Size = new Vector2(430, 500) };
        _popup.AddThemeStyleboxOverride("panel", PanelStyle("#172329f8", "#78918a", 14)); layer.AddChild(_popup);
        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _popup.AddChild(scroll); _popupContent = new VBoxContainer(); _popupContent.AddThemeConstantOverride("separation", 12); _popupContent.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; scroll.AddChild(_popupContent);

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
        s.ContentMarginLeft = 12; s.ContentMarginRight = 12; s.ContentMarginTop = 9; s.ContentMarginBottom = 9; return s;
    }
    private static Label UiLabel(string text, int size, string color) { var l = new Label { Text = text }; l.AddThemeFontSizeOverride("font_size", size); l.AddThemeColorOverride("font_color", new Color(color)); return l; }
    private static Button UiButton(string text, Action action, bool accent = false)
    {
        var b = new Button { Text = text, CustomMinimumSize = new Vector2(92, 42), FocusMode = Control.FocusModeEnum.None };
        b.AddThemeFontSizeOverride("font_size", 12); b.AddThemeColorOverride("font_color", accent ? new Color("#172329") : new Color("#e3ebe6"));
        b.AddThemeColorOverride("font_hover_color", accent ? new Color("#172329") : new Color("#ffffff"));
        b.AddThemeColorOverride("font_disabled_color", new Color("#718078"));
        var normal = PanelStyle(accent ? "#e0bd62" : "#2b3d42", accent ? "#f2d98d" : "#60766f", 8); b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("hover", PanelStyle(accent ? "#f0d17b" : "#3b5358", "#d8bd79", 8));
        b.Pressed += action; return b;
    }

    private void OpenMenu(string menu)
    {
        if (_openMenu == menu) { CloseMenu(); return; }
        _openMenu = menu; _popup.Visible = true; _placing = false; _factory.ClearPreview();
        _popup.CustomMinimumSize = menu == "furnace" ? new Vector2(900, 560) : new Vector2(430, 500);
        _popup.Size = _popup.CustomMinimumSize;
        PopulateMenu();
    }
    private void CloseMenu() { _openMenu = ""; if (_popup != null) _popup.Visible = false; }
    private void RefreshOpenMenu() { if (_popup != null && _popup.Visible && (_openMenu == "build" || _openMenu == "inventory" || _openMenu == "research" || _openMenu == "craft" || _openMenu == "victory" || _openMenu == "furnace")) PopulateMenu(); UpdateStatus(); }

    private void PopulateMenu()
    {
        foreach (Node child in _popupContent.GetChildren()) child.QueueFree();

        string heading = _openMenu switch
        {
            "build" => "CONSTRUCTION",
            "inventory" => "INVENTORY",
            "research" => "RESEARCH",
            "craft" => "HAND CRAFTING",
            "victory" => "MISSION COMPLETE",
            "furnace" => "FURNACE",
            _ => ""
        };
        _popupContent.AddChild(UiLabel(heading, 19, "#f0d27f"));
        _popupContent.AddChild(UiLabel(_openMenu switch
        {
            "build" => "Choose a machine to place in the world.",
            "inventory" => "Materials gathered by your engineer. Your hand tools are always available.",
            "research" => "Technology progress and unlocked capabilities.",
            "craft" => "Recipes you can produce from your inventory.",
            "victory" => "Your first rocket has reached orbit. Foundry continues in the space age.",
            "furnace" => "Choose what to smelt and which fuel to burn. Items are moved from your inventory into the furnace.",
            _ => _factory.Status
        }, 12, "#aebfb7"));
        _popupContent.AddChild(new HSeparator());

        if (_openMenu == "build")
        {
            var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            grid.AddThemeConstantOverride("h_separation", 9); grid.AddThemeConstantOverride("v_separation", 9); _popupContent.AddChild(grid);
            foreach (var d in BuildingCatalog.All.OrderBy(x => x.RequiredResearchTier).ThenBy(x => x.DisplayName))
            {
                string requirement = d.RequiredResearchTier > _factory.ResearchLevel ? $"Requires technology T{d.RequiredResearchTier}" : CostText(d);
                var button = UiButton($"{d.DisplayName}\n{requirement}", () => { Select(d.Type); CloseMenu(); });
                button.CustomMinimumSize = new Vector2(185, 66);
                button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                button.Alignment = HorizontalAlignment.Left;
                button.AddThemeFontSizeOverride("font_size", 13);
                button.Disabled = d.RequiredResearchTier > _factory.ResearchLevel;
                button.TooltipText = $"{d.DisplayName} · {CostText(d)}";
                grid.AddChild(button);
            }
            _popupContent.AddChild(UiLabel("Select a machine to enter placement mode. Press E to return to inspection.", 11, "#8fa49a"));
        }
        else if (_openMenu == "inventory")
        {
            int used = _factory.Inventory.Count;
            _popupContent.AddChild(UiLabel($"{used} / {GameConfig.InventorySlotCount} slots used", 13, "#d8e2dc"));
            var grid = new GridContainer { Columns = 4, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            grid.AddThemeConstantOverride("h_separation", 7); grid.AddThemeConstantOverride("v_separation", 7); _popupContent.AddChild(grid);
            var items = Enum.GetValues<ItemType>().Where(i => i != ItemType.None).OrderBy(i => i).ToArray();
            foreach (var item in items)
            {
                int count = _factory.Count(item);
                if (count <= 0) continue;
                var slot = new PanelContainer { CustomMinimumSize = new Vector2(84, 62), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
                slot.AddThemeStyleboxOverride("panel", PanelStyle("#26383b", "#536e67", 7));
                var content = new VBoxContainer(); content.AddThemeConstantOverride("separation", 2); slot.AddChild(content);
                var name = UiLabel(ItemCatalog.Get(item).DisplayName, 10, "#dce7df"); name.AutowrapMode = TextServer.AutowrapMode.WordSmart; content.AddChild(name);
                content.AddChild(UiLabel(count.ToString(), 16, "#f0d27f"));
                grid.AddChild(slot);
            }
            if (used == 0)
            {
                var startCard = new PanelContainer();
                startCard.AddThemeStyleboxOverride("panel", PanelStyle("#26383b", "#647d70", 8));
                _popupContent.AddChild(startCard);
                var startInfo = new VBoxContainer(); startInfo.AddThemeConstantOverride("separation", 5); startCard.AddChild(startInfo);
                startInfo.AddChild(UiLabel("YOUR STARTING TOOLS", 12, "#f0d27f"));
                startInfo.AddChild(UiLabel("AXE  ·  press X, then click a tree to collect wood", 11, "#dce7df"));
                startInfo.AddChild(UiLabel("PICKAXE  ·  press V, then click stone, iron or coal", 11, "#dce7df"));
                startInfo.AddChild(UiLabel("First goal: gather 5 stone and build a furnace. Chop trees for wood fuel, mine iron ore, smelt plates, craft gears, then build your first miner.", 11, "#aebfb7"));
            }
            _popupContent.AddChild(UiLabel("Q drops 10 items from the first available stack at your feet.", 11, "#8fa49a"));
        }
        else if (_openMenu == "research")
        {
            var summary = new PanelContainer(); summary.AddThemeStyleboxOverride("panel", PanelStyle("#26383b", "#647d70", 9)); _popupContent.AddChild(summary);
            var summaryContent = new VBoxContainer(); summaryContent.AddThemeConstantOverride("separation", 5); summary.AddChild(summaryContent);
            summaryContent.AddChild(UiLabel($"TECHNOLOGY TIER  {_factory.ResearchLevel}", 15, "#f0d27f"));
            summaryContent.AddChild(UiLabel($"Research points  {_factory.ResearchPoints} / 5", 12, "#dce7df"));
            var bar = new ProgressBar { MinValue = 0, MaxValue = 5, Value = _factory.ResearchPoints, ShowPercentage = false, CustomMinimumSize = new Vector2(340, 15), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            summaryContent.AddChild(bar);
            summaryContent.AddChild(UiLabel(_factory.ResearchLevel >= 4
                ? "Tier 5 requires space science. Launch a rocket, collect the science packs beside the silo, then supply them to a lab."
                : "Build a lab and supply science packs to advance research. Tier 5 requires space science from a rocket launch.", 11, "#aebfb7"));
            string[] tiers =
            {
                "Basic automation · Splitters and solar power",
                "Chemical processing · Underground belts and oil refinery",
                "Advanced manufacturing · Engines, batteries, processing units, railways and defenses",
                "Rocket engineering · Low-density structures, rocket fuel, satellites and rocket silos",
                "Space industry · Uranium fuel, nuclear reactors and production beacons"
            };
            for (int i = 0; i < tiers.Length; i++)
            {
                bool complete = i < _factory.ResearchLevel;
                var card = new PanelContainer(); card.AddThemeStyleboxOverride("panel", PanelStyle(complete ? "#203b32" : "#263238", complete ? "#56866c" : "#485e5c", 8)); _popupContent.AddChild(card);
                var row = new VBoxContainer(); row.AddThemeConstantOverride("separation", 3); card.AddChild(row);
                row.AddChild(UiLabel($"{(complete ? "UNLOCKED" : $"TIER {i + 1}")}", 10, complete ? "#91d5a5" : "#e0c77f"));
                var detail = UiLabel(tiers[i], 12, "#dce7df"); detail.AutowrapMode = TextServer.AutowrapMode.WordSmart; row.AddChild(detail);
            }
            _popupContent.AddChild(UiLabel($"Lifetime items produced: {_factory.TotalItemsProduced}", 11, "#8fa49a"));
            _popupContent.AddChild(UiLabel($"Rockets launched: {_factory.RocketsLaunched}", 11, "#8fa49a"));
        }
        else if (_openMenu == "craft")
        {
            foreach (var recipe in RecipeCatalog.All.Where(r => r.HandCraftable).OrderBy(r => r.RequiredResearchTier).ThenBy(r => r.Name))
            {
                string ingredients = string.Join("  +  ", recipe.Inputs.Select(x => $"{x.Value} {ItemCatalog.Get(x.Key).DisplayName}"));
                bool available = recipe.RequiredResearchTier <= _factory.ResearchLevel && recipe.Inputs.All(x => _factory.Count(x.Key) >= x.Value);
                var card = new PanelContainer(); card.AddThemeStyleboxOverride("panel", PanelStyle("#26383b", available ? "#688875" : "#46585a", 8)); _popupContent.AddChild(card);
                var body = new VBoxContainer(); body.AddThemeConstantOverride("separation", 4); card.AddChild(body);
                body.AddChild(UiLabel(recipe.Name, 13, "#f0d27f"));
                var ingredientLabel = UiLabel(ingredients, 11, "#c2d0c8"); ingredientLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart; body.AddChild(ingredientLabel);
                var craft = UiButton($"CRAFT  ·  {recipe.OutputCount} {ItemCatalog.Get(recipe.Output).DisplayName}", () => { _factory.CraftRecipe(recipe.Name); PopulateMenu(); });
                craft.CustomMinimumSize = new Vector2(0, 38); craft.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; craft.Disabled = !available; body.AddChild(craft);
            }
            _popupContent.AddChild(UiLabel("Machines can craft automatically when supplied with ingredients and power.", 11, "#8fa49a"));
        }
        else if (_openMenu == "furnace")
        {
            if (!_factory.Buildings.TryGetValue(_furnaceMenuTile, out var furnace) || furnace.Type != BuildingType.Furnace)
            {
                _popupContent.AddChild(UiLabel("This furnace is no longer available.", 12, "#dce7df"));
                return;
            }

            // Keep the inventory and furnace controls visible together so items
            // can be transferred without switching menus.
            _popup.CustomMinimumSize = new Vector2(900, 560);
            _popup.Size = new Vector2(900, 560);
            var columns = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
            columns.AddThemeConstantOverride("separation", 14);
            _popupContent.AddChild(columns);

            var inventoryPanel = new PanelContainer { CustomMinimumSize = new Vector2(340, 0), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
            inventoryPanel.AddThemeStyleboxOverride("panel", PanelStyle("#202f34", "#60766f", 9));
            columns.AddChild(inventoryPanel);
            var inventoryBody = new VBoxContainer(); inventoryBody.AddThemeConstantOverride("separation", 8); inventoryPanel.AddChild(inventoryBody);
            inventoryBody.AddChild(UiLabel("INVENTORY", 16, "#f0d27f"));
            inventoryBody.AddChild(UiLabel("Choose an item, then load it into the furnace.", 11, "#aebfb7"));
            var inventoryScroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
            inventoryBody.AddChild(inventoryScroll);
            var inventoryList = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            inventoryList.AddThemeConstantOverride("separation", 6); inventoryScroll.AddChild(inventoryList);
            var heldItems = Enum.GetValues<ItemType>().Where(i => i != ItemType.None && _factory.Count(i) > 0).OrderBy(i => i).ToArray();
            if (heldItems.Length == 0) inventoryList.AddChild(UiLabel("Your inventory is empty.", 12, "#8fa49a"));
            foreach (ItemType item in heldItems)
            {
                int count = _factory.Count(item);
                var itemCard = new PanelContainer(); itemCard.AddThemeStyleboxOverride("panel", PanelStyle("#26383b", "#536e67", 7)); inventoryList.AddChild(itemCard);
                var itemBody = new VBoxContainer(); itemBody.AddThemeConstantOverride("separation", 4); itemCard.AddChild(itemBody);
                itemBody.AddChild(UiLabel($"{ItemCatalog.Get(item).DisplayName}  ×{count}", 12, "#dce7df"));
                var actions = new HBoxContainer(); actions.AddThemeConstantOverride("separation", 5); itemBody.AddChild(actions);
                bool raw = item is ItemType.IronOre or ItemType.CopperOre or ItemType.IronPlate;
                bool fuelItem = item is ItemType.Coal or ItemType.Wood or ItemType.RocketFuel;
                if (raw)
                {
                    var loadInput = UiButton("LOAD INPUT", () => _factory.LoadFurnaceInput(_furnaceMenuTile, item, 1));
                    loadInput.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; actions.AddChild(loadInput);
                    var loadAllInput = UiButton("LOAD ALL", () => _factory.LoadFurnaceInput(_furnaceMenuTile, item, _factory.Count(item)));
                    loadAllInput.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; actions.AddChild(loadAllInput);
                }
                if (fuelItem)
                {
                    var loadFuel = UiButton("LOAD FUEL", () => _factory.LoadFurnaceFuel(_furnaceMenuTile, item, 1));
                    loadFuel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; actions.AddChild(loadFuel);
                    var loadAllFuel = UiButton("LOAD ALL", () => _factory.LoadFurnaceFuel(_furnaceMenuTile, item, _factory.Count(item)));
                    loadAllFuel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; actions.AddChild(loadAllFuel);
                }
                if (!raw && !fuelItem) itemBody.AddChild(UiLabel("Not accepted by this furnace", 10, "#8fa49a"));
            }

            var furnacePanel = new PanelContainer { CustomMinimumSize = new Vector2(490, 0), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
            furnacePanel.AddThemeStyleboxOverride("panel", PanelStyle("#202f34", "#8a7950", 9)); columns.AddChild(furnacePanel);
            var furnaceBody = new VBoxContainer(); furnaceBody.AddThemeConstantOverride("separation", 8); furnacePanel.AddChild(furnaceBody);
            furnaceBody.AddChild(UiLabel("FURNACE", 16, "#f0d27f"));
            furnaceBody.AddChild(UiLabel("Input, fuel and output", 11, "#aebfb7"));
            var slots = new GridContainer { Columns = 3, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            slots.AddThemeConstantOverride("h_separation", 8); slots.AddThemeConstantOverride("v_separation", 8); furnaceBody.AddChild(slots);
            AddFurnaceSlot(slots, "INPUT", furnace.Input <= 0 || furnace.InputItem == ItemType.None ? "Empty" : ItemCatalog.Get(furnace.InputItem).DisplayName, furnace.Input, "#dce7df");
            AddFurnaceSlot(slots, "FUEL", furnace.Fuel <= 0 || furnace.FuelItem == ItemType.None ? "Empty" : ItemCatalog.Get(furnace.FuelItem).DisplayName, furnace.Fuel, "#e5a45f");
            AddFurnaceSlot(slots, "OUTPUT", furnace.OutputItem == ItemType.None ? "Empty" : ItemCatalog.Get(furnace.OutputItem).DisplayName, furnace.Output, "#91c9a4");

            var outputButton = UiButton("COLLECT OUTPUT", () => _factory.CollectFurnaceOutput(_furnaceMenuTile));
            outputButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; outputButton.Disabled = furnace.Output <= 0; furnaceBody.AddChild(outputButton);
            var inputReturn = UiButton("RETURN INPUT TO INVENTORY", () => _factory.RemoveFurnaceInput(_furnaceMenuTile));
            inputReturn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; inputReturn.Disabled = furnace.Input <= 0; furnaceBody.AddChild(inputReturn);
            var fuelReturn = UiButton("RETURN FUEL TO INVENTORY", () => _factory.RemoveFurnaceFuel(_furnaceMenuTile));
            fuelReturn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; fuelReturn.Disabled = furnace.Fuel <= 0; furnaceBody.AddChild(fuelReturn);
            furnaceBody.AddChild(UiLabel("Iron ore → iron plate   ·   Copper ore → copper plate   ·   5 iron plates → steel plate", 10, "#8fa49a"));
        }
        else if (_openMenu == "victory")
        {
            var panel = new PanelContainer();
            panel.AddThemeStyleboxOverride("panel", PanelStyle("#203b32", "#75b88d", 10));
            _popupContent.AddChild(panel);
            var body = new VBoxContainer(); body.AddThemeConstantOverride("separation", 7); panel.AddChild(body);
            body.AddChild(UiLabel(_factory.RocketsLaunched == 1 ? "FIRST ROCKET LAUNCHED" : "ROCKET LAUNCH COMPLETE", 16, "#a6e0b4"));
            body.AddChild(UiLabel(_factory.RocketsLaunched == 1
                ? "Mission complete. You have established the first link between your factory and space."
                : "Another payload has reached orbit. Your space program is continuing.", 12, "#e1ebe3"));
            body.AddChild(UiLabel($"Total launches: {_factory.RocketsLaunched}", 12, "#f0d27f"));
            body.AddChild(UiLabel("A launch delivered 10 Space Science beside the silo. Pick it up, load it into a lab, and research tier 5 to unlock uranium power and beacons.", 11, "#b8c9c0"));
            var research = UiButton("OPEN RESEARCH", () => OpenMenu("research"), true);
            research.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            body.AddChild(research);
            var resume = UiButton("CONTINUE FACTORY", CloseMenu);
            resume.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _popupContent.AddChild(resume);
            _popupContent.AddChild(UiLabel("You can keep expanding and launch additional rockets for more space science.", 11, "#8fa49a"));
        }
    }

    private static string CostText(BuildingDefinition d) => FactorySimulation.BuildingCostDescription(d);

    private void OnRocketLaunched()
    {
        _openMenu = "victory";
        _popup.Visible = true;
        _placing = false;
        // ClearPreview raises StateChanged, which refreshes the visible
        // victory panel through the normal menu refresh path.
        _factory.ClearPreview();
        ShowToast(_factory.Status, 6f);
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

        if (_toastRemaining > 0)
        {
            _toastRemaining -= (float)delta;
            if (_toastRemaining <= 0 && _toastPanel != null)
                _toastPanel.Visible = false;
        }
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
        return terrain != TerrainType.Water && !WorldGenerator.HasTreeAt(tile.X, tile.Y);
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
            if (terrain == TerrainType.Water || _factory.IsTreePresent(tile)) return;
            // Most factory machines are walk-through, like in Factorio. Only
            // definitions explicitly marked as solid should block the engineer.
            if (_factory.Buildings.TryGetValue(tile, out BuildingState? building) &&
                BuildingCatalog.Get(building.Type).BlocksMovement) return;
        }
        _player.Position = next;
    }

    private void AddFurnaceSlot(GridContainer parent, string heading, string itemName, int count, string countColor)
    {
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(118, 94), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        panel.AddThemeStyleboxOverride("panel", PanelStyle("#26383b", "#71867a", 8)); parent.AddChild(panel);
        var body = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        body.AddThemeConstantOverride("separation", 4); panel.AddChild(body);
        body.AddChild(UiLabel(heading, 11, "#f0d27f"));
        var name = UiLabel(itemName, 11, "#dce7df"); name.HorizontalAlignment = HorizontalAlignment.Center; name.AutowrapMode = TextServer.AutowrapMode.WordSmart; body.AddChild(name);
        var amount = UiLabel(count.ToString(), 17, countColor); amount.HorizontalAlignment = HorizontalAlignment.Center; body.AddChild(amount);
    }

    private void AddFurnaceInventoryChoices(ItemType[] choices, bool fuel)
    {
        var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 7); grid.AddThemeConstantOverride("v_separation", 7); _popupContent.AddChild(grid);
        foreach (ItemType item in choices)
        {
            int count = _factory.Count(item);
            var choice = new VBoxContainer(); choice.AddThemeConstantOverride("separation", 3); grid.AddChild(choice);
            var one = UiButton($"{ItemCatalog.Get(item).DisplayName}  ×{count}  ·  LOAD 1", () =>
            {
                if (fuel) _factory.LoadFurnaceFuel(_furnaceMenuTile, item, 1);
                else _factory.LoadFurnaceInput(_furnaceMenuTile, item, 1);
                PopulateMenu();
            });
            one.CustomMinimumSize = new Vector2(0, 42); one.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            one.Disabled = count <= 0; choice.AddChild(one);
            var all = UiButton("LOAD ALL AVAILABLE", () =>
            {
                if (fuel) _factory.LoadFurnaceFuel(_furnaceMenuTile, item, count);
                else _factory.LoadFurnaceInput(_furnaceMenuTile, item, count);
                PopulateMenu();
            });
            all.CustomMinimumSize = new Vector2(0, 34); all.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            all.Disabled = count <= 0; choice.AddChild(all);
        }
    }

    private void UpdateStatus()
    {
        if (_status == null) return;
        string era = _factory.VictoryAchieved ? $"Space age · {_factory.RocketsLaunched} launches" : $"T{_factory.ResearchLevel}";
        _status.Text = $"{_factory.BuildingCount} buildings  ·  {era}  ·  Power {_factory.PowerConsumed}/{_factory.PowerGenerated}  ·  Enemies {_factory.Enemies.Count}";
    }
    private void ShowToast(string message, float duration = 2.8f)
    {
        if (_toastPanel == null || _toastLabel == null || string.IsNullOrWhiteSpace(message))
            return;

        _toastLabel.Text = message;
        _toastPanel.Visible = true;
        _toastRemaining = duration;
    }

    private void SelectTool(HandTool tool)
    {
        _activeTool = tool;
        _placing = false;
        _factory.ClearPreview();
        UpdateToolButtons();
        ShowToast(tool == HandTool.Axe ? "Axe selected · click a nearby tree to chop wood" : "Pickaxe selected · click a nearby ore or stone deposit to mine");
    }

    private void UpdateToolButtons()
    {
        if (_axeButton is null || _pickaxeButton is null) return;
        bool axeSelected = _activeTool == HandTool.Axe;
        UpdateToolButtonStyle(_axeButton, axeSelected);
        UpdateToolButtonStyle(_pickaxeButton, !axeSelected);
    }

    private static void UpdateToolButtonStyle(Button button, bool selected)
    {
        button.AddThemeColorOverride("font_color", selected ? new Color("#172329") : new Color("#e3ebe6"));
        button.AddThemeStyleboxOverride("normal", PanelStyle(selected ? "#e0bd62" : "#2b3d42", selected ? "#f2d98d" : "#60766f", 8));
        button.AddThemeStyleboxOverride("hover", PanelStyle(selected ? "#f0d17b" : "#3b5358", "#d8bd79", 8));
    }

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
                // Escape always leaves placement mode. Do not keep the last
                // selected building armed after the build menu is dismissed.
                CloseMenu();
                _placing = false;
                _factory.ClearPreview();
                ShowToast("Build mode cancelled · Inspect mode");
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
            case Key.X:
                SelectTool(HandTool.Axe);
                break;
            case Key.V:
                SelectTool(HandTool.Pickaxe);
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
            if (!(_popup?.Visible ?? false) && _placing) { Vector2 world = GetViewport().GetCanvasTransform().AffineInverse() * motion.Position; _lastHoveredTile = WorldRenderer.WorldToTile(world); _factory.SetPreview(_lastHoveredTile, _selected); }
            if (_rightDragging && motion.Relative.Length() > 1.5f)
            {
                _rightMoved = true;
                _camera.Position -= motion.Relative / Math.Max(0.01f, _zoom);
            }
        }
        if (e is InputEventMagnifyGesture magnify) Zoom(magnify.Factor);
        if (e is InputEventScreenTouch t) { if (!t.Pressed && !(_popup?.Visible ?? false)) { Vector2 w = GetViewport().GetCanvasTransform().AffineInverse() * t.Position; HandleTile(WorldRenderer.WorldToTile(w), true); } }
        if (e is InputEventScreenDrag drag && !(_popup?.Visible ?? false) && _placing) { Vector2 w = GetViewport().GetCanvasTransform().AffineInverse() * drag.Position; _lastHoveredTile = WorldRenderer.WorldToTile(w); _factory.SetPreview(_lastHoveredTile, _selected); }
    }

    private void HandleWorldClick(Vector2 screen, bool place) { Vector2 world = GetViewport().GetCanvasTransform().AffineInverse() * screen; HandleTile(WorldRenderer.WorldToTile(world), place); }
    private void HandleTile(Vector2I tile, bool place)
    {
        _lastHoveredTile = tile; if (_placing) _factory.SetPreview(tile, _selected);
        Vector2 tileCenter = new((tile.X + 0.5f) * WorldRenderer.TileSize, (tile.Y + 0.5f) * WorldRenderer.TileSize);
        if (_player.Position.DistanceTo(tileCenter) > BuildRange) { ShowToast("Too far away — move closer."); return; }
        if (!place) { _factory.Remove(tile); return; }
        if (_placing) _factory.Place(tile, _selected);
        else if (_factory.BuildingAt(tile) == BuildingType.Furnace)
        {
            _furnaceMenuTile = tile;
            _openMenu = "furnace"; _popup.Visible = true;
            _popup.CustomMinimumSize = new Vector2(900, 560);
            _popup.Size = _popup.CustomMinimumSize;
            PopulateMenu();
            return;
        }
        else _factory.Interact(tile, _activeTool);
        ShowToast(_factory.Status);
    }
    private void Select(BuildingType type) { _selected = type; _placing = true; _factory.SetPreview(_lastHoveredTile, _selected); ShowToast($"Selected {BuildingCatalog.Get(type).DisplayName}"); }
    private void Zoom(float factor) { _zoom = Mathf.Clamp(_zoom * factor, .65f, 3.5f); _camera.Zoom = new Vector2(_zoom, _zoom); }
    private void SaveFactory() { using var f = Godot.FileAccess.Open(GameConfig.SavePath, Godot.FileAccess.ModeFlags.Write); if (f == null) return; f.StoreString(JsonSerializer.Serialize(_factory.Export(), JsonOptions)); ShowToast("Factory saved"); }
    private void LoadFactory() { if (!Godot.FileAccess.FileExists(GameConfig.SavePath)) { ShowToast("No save file found"); return; } using var f = Godot.FileAccess.Open(GameConfig.SavePath, Godot.FileAccess.ModeFlags.Read); if (f == null) return; try { var d = JsonSerializer.Deserialize<FactorySaveData>(f.GetAsText(), JsonOptions); if (d != null && !_factory.Import(d)) GD.PushWarning(_factory.Status); ShowToast(_factory.Status); } catch (Exception ex) { GD.PushWarning($"Save load failed: {ex.Message}"); ShowToast("Could not load save"); } }
}
