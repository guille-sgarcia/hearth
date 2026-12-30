using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Building;
using Hearth.Hud;
using Hearth.Hud.Glass;
using Hearth.Menu;
using Caption = Hearth.Hud.Glass.Caption;
using Control = Godot.Control;

namespace Hearth.Build;

/// <summary>
/// Build mode's HUD in the light-glass Sims 4 arrangement:
/// <list type="bullet">
/// <item>Top-centre floating glass tray: purse, undo/redo, and tools (Move, Turn, Paint, Sample, Copy room, Clear).</item>
/// <item>Top-right glass tray: floor, walls, plan camera, Cancel and Done (plus plot checklist &amp; Starter cottage when building on a clear plot).</item>
/// <item>Bottom single glass shelf in three zones: left interactive House &amp; Rooms diagram (<see cref="BuildDiagram"/>);
/// middle search, affordability filter and all 11 category kinds; right scrolling grid of large 3D pictures with prices
/// alongside a stationary chosen-piece card with swatches, grade and quick actions.</item>
/// </list>
/// </summary>
public partial class BuildHud : CanvasLayer
{
    const float BaseShelfHeight = 278f;
    const float TileWidth = 136f, TileHeight = 166f, TileGap = 10f;
    const float SlipWidth = 420f;

    readonly BuildMode _mode;
    Control _frame = null!;

    // Top-centre Sims 4 tool tray
    GlassSheet _tools = null!;
    PurseTag _purse = null!;
    Label _spentNote = null!;
    readonly Dictionary<string, RoundButton> _hands = new();
    RoundButton _copyRoom = null!, _undo = null!, _redo = null!;

    // Top-right view & exit tray
    GlassSheet _topRight = null!;
    Pill _story = null!, _walls = null!, _plan = null!, _cancel = null!, _done = null!;
    Caption _checklist = null!;
    HBoxContainer _checklistRow = null!;
    Pill _starter = null!;

    // Bottom single light-glass shelf (3 zones: Diagram | Kinds & Search | Scrolling Grid + Chosen Piece Card)
    GlassSheet _shelf = null!;
    HBoxContainer _shelfRow = null!;
    BuildDiagram _diagram = null!;
    VBoxContainer _midCol = null!;
    TextField _search = null!;
    CheckRow _canPay = null!;
    Label _countNote = null!;
    HFlowContainer _catBar = null!;
    readonly Dictionary<string, CategoryChip> _cats = new();

    HBoxContainer _rightZone = null!;
    ScrollContainer _gridScroll = null!;
    HFlowContainer _tileGrid = null!;
    Label _emptyNote = null!;
    readonly Dictionary<string, GlassTile> _tileButtons = new();
    readonly List<GlassTile> _tilePool = new();

    // Chosen piece / active tool inspector card docked on the right end of the bottom glass shelf
    GlassSheet _tray = null!;
    Label _trayTitle = null!, _trayPrice = null!;
    HBoxContainer _trayPriceRow = null!;
    HBoxContainer _trayBadges = null!, _trayControls = null!;
    HFlowContainer _traySwatches = null!;
    string _trayKey = "";

    // Passive floating glass slip beside the piece in hand (information only; never steals clicks)
    VBoxContainer _slipBox = null!;
    Caption _slipCaption = null!;
    Label _slipTitle = null!, _slipStatusText = null!, _slipBreakdown = null!, _slipLine = null!, _slipHint = null!;
    TextureRect _slipStatusIcon = null!;
    HBoxContainer _slipMoneyRow = null!;
    Label _slipCostLabel = null!, _slipCost = null!, _slipHave = null!, _slipLeft = null!;
    Caption _dimTag = null!;
    Label _dimLabel = null!;
    Transform3D _lastSlipCam;
    Vector3 _lastSlipWorld;

    // Exit confirmation modal when Escape is pressed with unsaved edits
    Dimmer _confirmDim = null!;
    GlassPanel _confirmPanel = null!;
    public bool ConfirmOpen => _confirmPanel != null && _confirmPanel.Visible;

    Caption _floatTip = null!;
    Label _floatTipLabel = null!;
    VBoxContainer _toasts = null!;
    Thumbs _thumbs = null!;

    float _scale = 1f;
    bool _narrow;
    bool _onlyAffordable;
    float _curShelfH = BaseShelfHeight;
    string _activeHousePart = "";
    List<Card> _filtered = new();
    string _slipKey = "";
    string _checklistKey = "";
    string? _tipText;
    double _lastBudget = -1;

    public BuildHud(BuildMode mode) => _mode = mode;

    public Thumbs Pictures => _thumbs;
    /// <summary>Scrolling catalogue container (<see cref="BuildScript"/>).</summary>
    public ScrollContainer? CardScroll => _gridScroll;
    public string? TipText => _tipText;
    public IEnumerable<string> Toasts => _toasts.GetChildren().OfType<Caption>().Select((c) => c.GetMeta("text", "").AsString());

    public override void _Ready()
    {
        Layer = 12;
        _thumbs = new Thumbs { Name = "Thumbs", YieldWhen = () => _mode.IsInteracting };
        AddChild(_thumbs);
        _frame = new Control { Name = "Frame", MouseFilter = Control.MouseFilterEnum.Ignore, Theme = Kit.Theme() };
        AddChild(_frame);

        BuildTopTools();
        BuildTopRight();
        BuildChecklist();
        BuildShelf();
        BuildSlip();
        BuildFloatTip();

        _toasts = Kit.Column(8);
        _toasts.Name = "Toasts";
        _frame.AddChild(_toasts);

        BuildConfirm();

        GetViewport().SizeChanged += Relayout;
        Prefs.Changed += OnPrefsChanged;
        Relayout();
        ShowCategory(_mode.Category);
        Paint();
    }

    public override void _ExitTree()
    {
        GetViewport().SizeChanged -= Relayout;
        Prefs.Changed -= OnPrefsChanged;
    }

    void OnPrefsChanged()
    {
        Kit.Theme();
        Relayout();
    }

    /// <summary>Called when build mode enters: animate the bottom glass shelf sliding in cleanly.</summary>
    public void OnEnter()
    {
        _activeHousePart = "";
        if (_search != null) _search.Text = "";
        _onlyAffordable = false;
        if (_canPay != null) _canPay.On = false;
        CloseConfirm();
        Relayout();
        ShowCategory(_mode.Category);
        if (_shelf != null)
        {
            if (_shelf.HasMeta("kit_shown")) _shelf.RemoveMeta("kit_shown");
            _shelf.Visible = false;
            Kit.Show(_shelf, true, new Vector2(0, 56), 0.20f);
        }
    }

    public override void _Input(InputEvent e)
    {
        if (!Visible || !_mode.Active) return;
        Nav.See(e);
    }

    /// <summary>Whether a screen-space pointer point lies over the bottom shelf or top trays.</summary>
    public bool PointerOnShelf(Vector2 screen)
    {
        var at = screen / _scale;
        if (_shelf != null && _shelf.Visible && _shelf.GetGlobalRect().HasPoint(at)) return true;
        if (_tools != null && _tools.Visible && _tools.GetGlobalRect().HasPoint(at)) return true;
        if (_topRight != null && _topRight.Visible && _topRight.GetGlobalRect().HasPoint(at)) return true;
        if (_starter != null && _starter.Visible && _starter.GetGlobalRect().HasPoint(at)) return true;
        if (_checklist != null && _checklist.Visible && _checklist.GetGlobalRect().HasPoint(at)) return true;
        return false;
    }

    /// <summary>Whether a projected world point falls under the bottom glass shelf.</summary>
    public bool CoveredByTrayOrShelf(Vector2 screen)
    {
        var at = screen / _scale;
        return _shelf != null && _shelf.Visible && _shelf.GetGlobalRect().Grow(14).HasPoint(at);
    }

    public void FocusRegion(BuildMode.BuildRegion region)
    {
        if (region == BuildMode.BuildRegion.Tools) Nav.Into(_tools);
        else if (region == BuildMode.BuildRegion.Shelf)
        {
            if (_tileGrid.GetChildCount() > 0 && _tileGrid.GetChild(0) is Control first && first.Visible) Nav.Into(first);
            else Nav.Into(_catBar);
        }
    }

    // ---- Exit confirmation modal -------------------------------------------------------------

    void BuildConfirm()
    {
        _confirmDim = new Dimmer { Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        _confirmDim.AnchorLeft = _confirmDim.AnchorTop = _confirmDim.AnchorRight = _confirmDim.AnchorBottom = 0;
        _frame.AddChild(_confirmDim);

        _confirmPanel = new GlassPanel("Leave build mode?", 480) { Name = "BuildConfirm", Visible = false };
        _confirmPanel.Closed += CloseConfirm;
        _confirmPanel.Body.AddChild(Kit.Words(
            "Keep the changes you made to the house, or put the house and purse back as they were.",
            19, 560, Kit.Ink, wrap: true, most: 420));

        var row = Kit.Row(10);
        var keep = new Pill("Keep changes", Kit.Green, 20, 720) { High = 46, Icon = "check-circle" };
        keep.Pressed += () => { CloseConfirm(); _mode.Done(); };
        var discard = new Pill("Discard changes", Kit.Clear, 20, 680) { High = 46, Icon = "x" };
        discard.Pressed += () => { CloseConfirm(); _mode.Cancel(); };
        var stay = new Pill("Stay", Kit.Clear, 20, 640) { High = 46 };
        stay.Pressed += CloseConfirm;
        row.AddChild(keep);
        row.AddChild(discard);
        row.AddChild(stay);
        _confirmPanel.Foot.AddChild(row);
        _frame.AddChild(_confirmPanel);
    }

    public void OpenExitConfirm()
    {
        if (_confirmPanel == null) return;
        _confirmDim.Position = Vector2.Zero;
        _confirmDim.Size = _frame.Size;
        _confirmDim.Dim(0.45f);
        _confirmDim.Visible = true;
        _confirmPanel.Visible = true;
        _confirmPanel.Size = _confirmPanel.GetCombinedMinimumSize();
        _confirmPanel.Position = ((_frame.Size - _confirmPanel.Size) / 2).Round();
        Nav.Into(_confirmPanel);
    }

    public void CloseConfirm()
    {
        if (_confirmPanel == null) return;
        _confirmDim.Visible = false;
        _confirmPanel.Visible = false;
    }

    /// <summary>Fit-check for the build HUD frame (<see cref="HudFit"/>).</summary>
    public List<string> Fit() => HudFit.Check(_frame);

    // ---- Top-centre Sims 4 tool tray (Money, Undo/Redo, Pick/Move/Paint/Delete/Copy) ---------

    static readonly Glaze BarGlaze = Glaze.Panel with { Radius = 36 };

    static Control VertDivider(float h = 32) => new ColorRect
    {
        Color = Kit.Line,
        CustomMinimumSize = new Vector2(1.5f, h),
        SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    void BuildTopTools()
    {
        _tools = new GlassSheet(12) { Name = "BuildTools", Glaze = BarGlaze };
        _tools.Pad(14, 8);
        var row = Kit.Row(8);
        _tools.AddChild(row);

        // Household purse (animated coin + marks + spent delta)
        var moneyGroup = Kit.Row(6);
        moneyGroup.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        _purse = new PurseTag { Name = "Purse", Tip = "Household marks" };
        _purse.FocusMode = Control.FocusModeEnum.None;
        moneyGroup.AddChild(_purse);
        _spentNote = Kit.Words("", 18, 600, Kit.Soft, figures: true);
        _spentNote.Visible = false;
        moneyGroup.AddChild(_spentNote);
        row.AddChild(moneyGroup);

        row.AddChild(VertDivider(30));

        // Undo / Redo right beside money (Sims 4 top-centre rhythm)
        _undo = new RoundButton("arrow-u-up-left", 46, "Undo (Ctrl/Cmd+Z)", _mode.Undo) { Name = "UndoButton" };
        _redo = new RoundButton("arrow-u-up-right", 46, "Redo (Y)", _mode.Redo) { Name = "RedoButton" };
        row.AddChild(_undo);
        row.AddChild(_redo);

        row.AddChild(VertDivider(30));

        // Hand tools: Move/Pick, Turn, Paint/Finish, Sample/Eyedropper, Copy room, Delete/Clear
        foreach (var hand in Cards.Hands)
        {
            var id = hand.Id;
            var btn = new RoundButton(hand.Icon, 46, $"{hand.Label} — {hand.Keys}", () => _mode.Choose(id)) { Name = hand.Label + "Button" };
            _hands[id] = btn;
            row.AddChild(btn);
            if (id == "sample")
            {
                _copyRoom = new RoundButton("rectangle-dashed", 46, "Copy room — duplicate a room onto empty space", () => _mode.Choose("copy")) { Name = "CopyButton" };
                row.AddChild(_copyRoom);
            }
        }

        _frame.AddChild(_tools);
        _tools.MinimumSizeChanged += LayoutTop;
    }

    // ---- Top-right glass tray (Floor, Walls, Plan, Cancel, Done) -----------------------------

    void BuildTopRight()
    {
        _topRight = new GlassSheet(12) { Name = "BuildTopRight", Glaze = BarGlaze };
        _topRight.Pad(10, 8);
        var row = Kit.Row(6);
        _topRight.AddChild(row);

        _story = new Pill("Ground floor", Kit.Clear, 19, 640) { Name = "Floor", High = 44, Icon = "stairs", IconSize = 22, Pad = 11, Tip = "Switch floor (Page Up / Page Down)" };
        _story.Pressed += _mode.CycleStory;
        row.AddChild(_story);

        _walls = new Pill("Walls cut", Kit.Clear, 19, 640) { Name = "Walls", High = 44, Icon = "wall", IconSize = 22, Pad = 11, Tip = "Walls: cut, open, or up (H)" };
        _walls.Pressed += _mode.CycleWalls;
        row.AddChild(_walls);

        _plan = new Pill("Plan", Kit.Clear, 19, 640) { Name = "Plan", High = 44, Icon = "blueprint", IconSize = 22, Pad = 11, Tip = "Plan view (T)" };
        _plan.Pressed += _mode.ToggleCamera;
        row.AddChild(_plan);

        row.AddChild(VertDivider(30));

        _cancel = new Pill("Cancel", Kit.Clear, 19, 640) { Name = "Cancel", High = 44, Pad = 13, Tip = "Put the house and the purse back" };
        _cancel.Pressed += _mode.Cancel;
        row.AddChild(_cancel);

        _done = new Pill("Done", Kit.Green, 19, 720) { Name = "Done", High = 44, Pad = 15, Tip = "Keep the changes" };
        _done.Pressed += _mode.Done;
        row.AddChild(_done);

        _frame.AddChild(_topRight);
        _topRight.MinimumSizeChanged += LayoutTop;
    }

    // ---- Plot checklist (shown when building on an empty plot) -------------------------------

    void BuildChecklist()
    {
        _checklist = new Caption(16, 10) { Name = "HomeChecklist", Visible = false };
        _checklist.MinimumSizeChanged += LayoutTop;
        _checklistRow = Kit.Row(12);
        _checklist.AddChild(_checklistRow);
        _frame.AddChild(_checklist);

        _starter = new Pill($"Starter cottage · {Hearth.Core.Sim.StarterHome.Price:0}", Kit.Green, 19, 680, figures: true)
        {
            Name = "StarterCottage",
            Icon = "house-line",
            High = 44,
            Pad = 14,
            Visible = false,
            Tip = "Build a two-bed cottage with a bathroom and fridge on this clear plot",
        };
        _starter.Pressed += _mode.BuildStarter;
        _frame.AddChild(_starter);
    }

    void PaintChecklist()
    {
        var check = _mode.Active ? _mode.Checklist : null;
        if (check == null)
        {
            _checklist.Visible = false;
            _starter.Visible = false;
            _checklistKey = "";
            return;
        }
        _starter.Visible = Hearth.Core.Sim.StarterHome.Available(_mode.Session.Model);
        var key = $"{check.Door}{check.Bed}{check.Beds}{check.Residents}{check.Food}{check.Dining}{check.Toilet}{check.Wash}{check.Ready}{check.Total:0}";
        _checklist.Visible = true;
        if (key == _checklistKey) return;
        _checklistKey = key;
        foreach (var child in _checklistRow.GetChildren()) { _checklistRow.RemoveChild(child); child.QueueFree(); }
        void AddItem(bool ok, string label)
        {
            var item = Kit.Row(5);
            item.AddChild(Kit.Icon(ok ? "check-circle" : "warning", 18, ok ? Kit.Plus : Kit.Bad));
            item.AddChild(Kit.Words(label, 18, ok ? 600 : 700, ok ? Kit.Plus : Kit.Bad));
            _checklistRow.AddChild(item);
        }
        AddItem(check.Door, "Door");
        AddItem(check.Beds >= check.Residents && check.Bed, check.BedLabel);
        AddItem(check.Food, "Food");
        AddItem(check.Dining, "Eat");
        AddItem(check.Toilet, "Toilet");
        AddItem(check.Wash, "Wash");
        _checklistRow.AddChild(Kit.Words($"· {check.Total:0} incl. land", 18, 600, Kit.Ink, figures: true));
        LayoutTop();
    }

    // ---- Bottom one glass shelf (3 Sims-4 zones) ---------------------------------------------

    void BuildShelf()
    {
        _shelf = new GlassSheet(14) { Name = "BuildShelf", Glaze = Glaze.Panel };
        _shelf.Pad(16, 12);
        _frame.AddChild(_shelf);

        _shelfRow = Kit.Row(14);
        _shelfRow.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _shelfRow.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        _shelf.AddChild(_shelfRow);

        // ZONE 1 (Left): Interactive House & Rooms architectural drawing
        _diagram = new BuildDiagram(PickHousePart, PickCategory)
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        _shelfRow.AddChild(_diagram);

        _shelfRow.AddChild(new ColorRect
        {
            Color = Kit.Line,
            CustomMinimumSize = new Vector2(1.5f, 0),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });

        // ZONE 2 (Middle): Search, "I can pay" filter & all 11 category kinds (never collide at 100%-130% text)
        _midCol = Kit.Column(6);
        _midCol.Name = "KindsAndFilters";
        _midCol.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        _shelfRow.AddChild(_midCol);

        _search = new TextField("Find a piece", (_) => RebuildList(), 220) { Name = "Search" };
        _search.CustomMinimumSize = new Vector2(0, 42);
        _search.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _search.TextSubmitted += (_) => _search.ReleaseFocus();
        var mag = Kit.Icon("magnifying-glass", 18, Kit.Soft);
        mag.Position = new Vector2(12, 12);
        mag.Size = new Vector2(18, 18);
        _search.AddChild(mag);
        var kitTheme = Kit.Theme();
        foreach (var state in new[] { "normal", "focus", "read_only" })
            if (kitTheme.GetStylebox(state, "LineEdit") is StyleBoxFlat orig)
            {
                var copy = (StyleBoxFlat)orig.Duplicate();
                copy.ContentMarginLeft = 36;
                copy.ContentMarginTop = 6;
                copy.ContentMarginBottom = 6;
                _search.AddThemeStyleboxOverride(state, copy);
            }
        _midCol.AddChild(_search);

        var filterRow = Kit.Row(10);
        _canPay = new CheckRow("I can pay", false, (ticked) => { _onlyAffordable = ticked; RebuildList(); }) { Name = "ICanPay" };
        filterRow.AddChild(_canPay);
        _countNote = Kit.Words("", 18, 600, Kit.Soft, figures: true);
        _countNote.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _countNote.HorizontalAlignment = HorizontalAlignment.Right;
        filterRow.AddChild(_countNote);
        _midCol.AddChild(filterRow);

        _catBar = new HFlowContainer { Name = "Categories", MouseFilter = Control.MouseFilterEnum.Ignore };
        _catBar.AddThemeConstantOverride("h_separation", 5);
        _catBar.AddThemeConstantOverride("v_separation", 5);
        _catBar.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _midCol.AddChild(_catBar);

        foreach (var (id, label, icon) in Cards.Categories)
        {
            var catId = id;
            var chip = new CategoryChip(label, icon, () => PickCategory(catId)) { Name = label };
            _cats[catId] = chip;
            _catBar.AddChild(chip);
        }

        _shelfRow.AddChild(new ColorRect
        {
            Color = Kit.Line,
            CustomMinimumSize = new Vector2(1.5f, 0),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });

        // ZONE 3 (Right): Scrolling grid of large 3D pictures with prices + Chosen Piece Inspector Card
        _rightZone = Kit.Row(12);
        _rightZone.Name = "CatalogueZone";
        _rightZone.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _rightZone.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        _shelfRow.AddChild(_rightZone);

        var gridHost = new Control
        {
            Name = "GridHost",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _rightZone.AddChild(gridHost);

        _tileGrid = new HFlowContainer { Name = "Tiles", MouseFilter = Control.MouseFilterEnum.Ignore };
        _tileGrid.AddThemeConstantOverride("h_separation", (int)TileGap);
        _tileGrid.AddThemeConstantOverride("v_separation", (int)TileGap);
        _tileGrid.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

        _gridScroll = Fields.Scroll(_tileGrid, 0);
        _gridScroll.Name = "TileStrip";
        _gridScroll.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        gridHost.AddChild(_gridScroll);

        _emptyNote = Kit.Words("No pieces match that.", 19, 560, Kit.Soft);
        _emptyNote.Visible = false;
        _emptyNote.SetAnchorsPreset(Control.LayoutPreset.Center);
        gridHost.AddChild(_emptyNote);

        // Chosen piece / active tool inspector card docked cleanly inside Zone 3's right edge
        BuildInspectorCard();
    }

    void BuildInspectorCard()
    {
        _tray = new GlassSheet(12) { Name = "BuildTray", Glaze = Glaze.Card, Visible = false };
        _tray.Pad(14, 10);
        _tray.SizeFlagsVertical = Control.SizeFlags.ExpandFill;

        var col = Kit.Column(6);
        col.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        col.SizeFlagsVertical = Control.SizeFlags.ExpandFill;

        // Top header: piece title + coin price
        var head = Kit.Row(8);
        _trayTitle = Kit.Words("", 20, 740, Kit.Ink, most: 185);
        _trayTitle.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(_trayTitle);
        _trayPriceRow = Kit.Row(4);
        _trayPriceRow.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        _trayPriceRow.AddChild(Kit.Icon("coins", 18, Kit.Plus));
        _trayPrice = Kit.Words("", 19, 680, Kit.Plus, figures: true);
        _trayPriceRow.AddChild(_trayPrice);
        head.AddChild(_trayPriceRow);
        col.AddChild(head);

        // Grade / Decor / Light badges
        _trayBadges = Kit.Row(6);
        col.AddChild(_trayBadges);

        // Quick controls (Turn, Remove, Put away, Roof/Terrain toggles)
        _trayControls = Kit.Row(6);
        col.AddChild(_trayControls);

        // All finish swatches inside a clean scrollable area if many
        _traySwatches = new HFlowContainer { Name = "Swatches", MouseFilter = Control.MouseFilterEnum.Ignore };
        _traySwatches.AddThemeConstantOverride("h_separation", 6);
        _traySwatches.AddThemeConstantOverride("v_separation", 6);
        _traySwatches.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var swScroll = Fields.Scroll(_traySwatches, 0);
        swScroll.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        col.AddChild(swScroll);

        _tray.AddChild(col);
        _rightZone.AddChild(_tray);
    }

    void PickCategory(string id)
    {
        _activeHousePart = "";
        _mode.ShowCategory(id);
    }

    void PickHousePart(HousePart part)
    {
        _activeHousePart = part.Id;
        if (part.Id == "paint")
        {
            _mode.ShowCategory("house-paint");
            _mode.Choose("interior-plaster");
            return;
        }
        if (part.Id == "fence")
        {
            _mode.ShowCategory("house-fence");
            _mode.Choose("rail");
            return;
        }
        _mode.Choose(part.Id);
        if (part.SubCategory != null) _mode.ShowCategory(part.SubCategory);
        else Paint();
    }

    public void ShowCategory(string id)
    {
        if (_tileGrid == null) return;
        _gridScroll.ScrollVertical = 0;
        RebuildList();
    }

    void RebuildList()
    {
        var query = _search?.Text?.Trim() ?? "";
        IEnumerable<Card> list;
        if (query.Length > 0)
        {
            var searchable = Cards.AllSearchable().ToList();
            var entries = searchable.Select((c) => new ShelfEntry
            {
                Id = c.Id, Label = c.Label, Catalog = c.Catalog, Tool = c.Tool, Price = c.Price,
                Use = c.Kind != null ? Catalog.EntryOf(c.Kind, c.Catalog)?.Use : null,
            });
            list = Catalog.Search(entries, query).Select((e) => Cards.Find(e.Id)!).Where((c) => c != null);
        }
        else list = Cards.In(_mode.Category);

        if (_onlyAffordable)
        {
            var budget = _mode.Active ? _mode.Money : double.PositiveInfinity;
            list = list.Where((c) => c.Price <= budget);
        }

        _filtered = list.ToList();
        _countNote.Text = _filtered.Count == 1 ? "1 piece" : $"{_filtered.Count} pieces";
        RenderGrid();
    }

    void RenderGrid()
    {
        if (_tileGrid == null) return;
        _tileButtons.Clear();
        _thumbs.ClearRequests();

        var money = _mode.Active ? _mode.Money : 999999;
        _emptyNote.Visible = _filtered.Count == 0;

        for (var i = 0; i < _filtered.Count; i++)
        {
            var c = _filtered[i];
            GlassTile tile;
            if (i < _tilePool.Count)
            {
                tile = _tilePool[i];
                tile.Visible = true;
            }
            else
            {
                tile = new GlassTile();
                _tilePool.Add(tile);
                _tileGrid.AddChild(tile);
            }
            tile.Name = c.Label;
            var swatchCount = c.Kind != null ? BuildMode.CardSwatches(c).Count : 0;
            tile.Bind(c, money, swatchCount, () =>
            {
                _mode.Choose(c.Id);
                if (Nav.On) _mode.SetRegion(BuildMode.BuildRegion.World);
            });
            _tileButtons[c.Id] = tile;
            var boundId = c.Id;
            _thumbs.Request(c, (tex) =>
            {
                if (GodotObject.IsInstanceValid(tile) && tile.CardId == boundId && tex != null) tile.SetPicture(tex);
            });
        }
        for (var i = _filtered.Count; i < _tilePool.Count; i++)
            _tilePool[i].Visible = false;
        Paint();
    }

    // ---- Chosen piece / active tool inspector card -------------------------------------------

    static string GradeLabel(int grade) => grade switch
    {
        >= 2 => "Fine",
        1 => "Good",
        _ => "Plain",
    };

    void PaintTray()
    {
        if (_tray == null) return;
        var active = _mode.Active;
        var tool = active && _mode.Hand == "place" ? _mode.Tool : null;
        var sel = active && _mode.Hand != "place" ? _mode.SelectedPiece : null;

        bool isPieceTool = tool?.Kind != null;
        bool isTerrain = tool?.Tool == "terrain";
        bool isRoof = tool?.Tool == "roof";
        bool isStair = tool?.Tool == "stairs";

        if (!isPieceTool && !isTerrain && !isRoof && !isStair && sel == null)
        {
            _tray.Visible = false;
            _trayKey = "";
            return;
        }

        List<Swatch> swatches = isPieceTool
            ? BuildMode.CardSwatches(tool!)
            : sel != null ? BuildMode.PieceSwatches(sel) : new();
        bool hasOrig = isPieceTool ? tool!.Kind == "prop" : sel != null && (swatches.Count > 0 || sel.Finish != null);
        string? activeFinish = isPieceTool ? _mode.PreviewFinish : sel?.Finish;
        string title = isPieceTool ? tool!.Label
            : isTerrain ? "Ground"
            : isRoof ? "Roof"
            : isStair ? "Stair"
            : Hearth.Core.Sim.Builtins.ById(sel!.Builtin)?.Label ?? Catalog.EntryOf(sel)?.Label ?? sel.Kind;

        ShelfEntry? entry = isPieceTool
            ? Catalog.EntryOf(tool!.Kind!, tool.Catalog)
            : sel != null ? Catalog.EntryOf(sel) : null;
        double price = isPieceTool ? tool!.Price : entry?.Price ?? 0;
        var roof = isRoof ? _mode.ActiveStoryRoof : null;

        var key = $"{title}|{price:0}|{entry?.Grade}|{entry?.Decor:0.#}|{entry?.Light:0.#}|{isPieceTool}|{isTerrain}|{_mode.GroundMode}|{isRoof}|{roof?.Form}|{roof?.Chimney}|{roof?.Dormer}|{isStair}|{sel?.Id}|{activeFinish}|{swatches.Count}|{_narrow}";
        _tray.Visible = true;
        if (key == _trayKey) return;
        _trayKey = key;

        _trayTitle.Text = title;
        Kit.Trim(_trayTitle, _narrow ? 155 : 182);
        _trayPrice.Text = price > 0 ? $"{price:0}" : "";
        _trayPriceRow.Visible = price > 0;

        foreach (var c in _trayBadges.GetChildren()) { _trayBadges.RemoveChild(c); c.QueueFree(); }
        foreach (var c in _trayControls.GetChildren()) { _trayControls.RemoveChild(c); c.QueueFree(); }
        foreach (var c in _traySwatches.GetChildren()) { _traySwatches.RemoveChild(c); c.QueueFree(); }

        // Real grade, decor & light badges from the catalogue entry (zero invented stats)
        if (entry != null)
        {
            var gradePill = new TagChip(GradeLabel(entry.Grade), entry.Grade >= 2 ? Kit.Plus : entry.Grade == 1 ? Kit.IconInk : Kit.Soft, entry.Grade >= 1 ? "sparkle" : "");
            _trayBadges.AddChild(gradePill);
            if (entry.Decor > 0)
                _trayBadges.AddChild(new TagChip($"Room +{entry.Decor:0.#}", Kit.Plus, "star"));
            if (entry.Light > 0)
                _trayBadges.AddChild(new TagChip("Light", Kit.IconInk, "lamp"));
        }
        _trayBadges.Visible = _trayBadges.GetChildCount() > 0;

        if (isTerrain)
        {
            foreach (var (id, label) in new[] { ("rise", "Rise"), ("dip", "Dip"), ("terrace", "Terrace") })
            {
                var modeId = id;
                var btn = new Pill(label, Kit.Clear, 18, 660) { High = 38, Pad = 10, On = _mode.GroundMode == modeId };
                btn.Pressed += () => _mode.SetGround(modeId);
                _trayControls.AddChild(btn);
            }
        }
        else if (isRoof && roof != null)
        {
            if (_mode.RoofActionQuote("hip") is { } hipQ)
            {
                var hip = new Pill(hipQ.Label, Kit.Clear, 18, 660) { High = 38, Pad = 10, On = roof.Form == "hip", Tip = "Toggle gable / hip roof (H)" };
                hip.Pressed += _mode.ToggleRoofForm;
                _trayControls.AddChild(hip);
            }
            if (_mode.RoofActionQuote("chimney") is { } chimQ)
            {
                var chim = new Pill(chimQ.Label, Kit.Clear, 18, 660) { High = 38, Pad = 10, On = roof.Chimney == true, Tip = "Toggle chimney (C)" };
                chim.Pressed += _mode.ToggleChimney;
                _trayControls.AddChild(chim);
            }
            if (_mode.RoofActionQuote("dormer") is { } dormQ)
            {
                var dorm = new Pill(dormQ.Label, Kit.Clear, 18, 660) { High = 38, Pad = 10, On = roof.Dormer == true, Tip = "Toggle dormer (Alt+D)" };
                dorm.Pressed += _mode.ToggleDormer;
                _trayControls.AddChild(dorm);
            }
        }

        if (isPieceTool || isStair || sel != null)
            _trayControls.AddChild(new RoundButton("arrow-clockwise", 38, "Turn (R)", _mode.RotateCurrent) { Name = "TrayTurn" });
        if (sel != null)
            _trayControls.AddChild(new RoundButton("eraser", 38, "Remove (Del)", _mode.DeleteSelected) { Name = "TrayRemove" });
        _trayControls.AddChild(new RoundButton("x", 38, "Put away (Esc)", _mode.ClearHand) { Name = "TrayClose" });

        // All finish swatches (glossy round discs, active swatch gets crisp green ring)
        _traySwatches.Visible = swatches.Count > 0;
        if (swatches.Count > 0)
        {
            if (hasOrig)
                _traySwatches.AddChild(new SwatchDisc(null, "Original colours", activeFinish == null, () => _mode.PickFinish(Swatches.ORIGINAL)));
            foreach (var sw in swatches)
            {
                var swId = sw.Id;
                var note = sw.Decor > 0 ? $"{sw.Label} · room +{sw.Decor:0.##}" : sw.Label;
                _traySwatches.AddChild(new SwatchDisc(Color.FromHtml(sw.Hex), note, activeFinish == swId, () => _mode.PickFinish(swId)));
            }
        }
    }

    // ---- Passive floating glass slip beside the piece in hand --------------------------------

    void BuildSlip()
    {
        _slipBox = Kit.Column(6);
        _slipBox.Name = "BuildSlip";
        _slipBox.MouseFilter = Control.MouseFilterEnum.Ignore;
        _slipBox.Visible = false;
        _slipBox.CustomMinimumSize = new Vector2(SlipWidth, 0);
        _frame.AddChild(_slipBox);

        _slipCaption = new Caption(18, 12) { MouseFilter = Control.MouseFilterEnum.Ignore };
        _slipCaption.CustomMinimumSize = new Vector2(SlipWidth, 0);
        var capCol = Kit.Column(6);
        _slipCaption.AddChild(capCol);

        var head = Kit.Row(10);
        _slipTitle = Kit.Words("", 23, 760, Kit.Ink, most: 235);
        _slipTitle.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(_slipTitle);

        var statusRow = Kit.Row(6);
        statusRow.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        _slipStatusIcon = Kit.Icon("check-circle", 20, Kit.Plus);
        _slipStatusText = Kit.Words("Fits here", 19, 680, Kit.Plus);
        statusRow.AddChild(_slipStatusIcon);
        statusRow.AddChild(_slipStatusText);
        head.AddChild(statusRow);
        capCol.AddChild(head);

        _slipMoneyRow = Kit.Row(16);
        (_slipCostLabel, _slipCost) = MoneyPairWithLabel(_slipMoneyRow, "Costs");
        _slipHave = MoneyPair(_slipMoneyRow, "You have");
        _slipLeft = MoneyPair(_slipMoneyRow, "Left after");
        capCol.AddChild(_slipMoneyRow);

        _slipBreakdown = Kit.Words("", 18, 600, Kit.Ink, wrap: true, most: SlipWidth - 36);
        _slipBreakdown.Visible = false;
        capCol.AddChild(_slipBreakdown);

        _slipLine = Kit.Words("", 19, 560, Kit.Ink, wrap: true, most: SlipWidth - 36);
        capCol.AddChild(_slipLine);

        _slipHint = Kit.Words("Click to place · R to turn · Esc to put away", 18, 540, Kit.Soft);
        capCol.AddChild(_slipHint);
        _slipBox.AddChild(_slipCaption);

        _dimTag = new Caption(12, 5) { Name = "DimTag", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _dimLabel = Kit.Words("", 18, 600, Kit.Ink, figures: true);
        _dimTag.AddChild(_dimLabel);
        _frame.AddChild(_dimTag);
    }

    static (Label Caption, Label Value) MoneyPairWithLabel(HBoxContainer parent, string label)
    {
        var pair = Kit.Row(6);
        var cap = Kit.Words(label, 18, 540, Kit.Soft);
        pair.AddChild(cap);
        var num = Kit.Words("0", 21, 740, Kit.Ink, figures: true);
        pair.AddChild(num);
        parent.AddChild(pair);
        return (cap, num);
    }

    static Label MoneyPair(HBoxContainer parent, string label) => MoneyPairWithLabel(parent, label).Value;

    public void PaintSlip()
    {
        if (_slipBox == null) return;
        var slip = _mode.Active ? _mode.Slip : null;
        if (slip == null)
        {
            _slipBox.Visible = false;
            _dimTag.Visible = false;
            _slipKey = "";
            return;
        }
        _slipBox.Visible = true;
        _floatTip.Visible = false;

        var key = $"{slip.Title}|{slip.Fits}|{slip.CanPay}|{slip.Cost:0}|{slip.Have:0}|{slip.Breakdown}|{slip.Line}|{slip.IsPlacing}";
        if (key != _slipKey)
        {
            _slipKey = key;
            _slipTitle.Text = slip.Title;
            Kit.Trim(_slipTitle, 235);
            var statusCol = slip.Fits ? Kit.Plus : Kit.Bad;
            _slipStatusIcon.Texture = HudIcons.Get(slip.Fits ? "check-circle" : "warning");
            _slipStatusIcon.SelfModulate = statusCol;
            _slipStatusText.Text = slip.Fits ? "Fits here" : "Won't fit";
            _slipStatusText.AddThemeColorOverride("font_color", statusCol);
            _slipStatusIcon.Visible = _slipStatusText.Visible = slip.IsPlacing;

            _slipMoneyRow.Visible = slip.IsPlacing && Math.Abs(slip.Cost) > 0.01;
            if (_slipMoneyRow.Visible)
            {
                var refund = slip.Cost < -0.01;
                _slipCostLabel.Text = refund ? "Refunds" : "Costs";
                _slipCost.Text = refund ? $"+{-slip.Cost:0}" : $"{slip.Cost:0}";
                _slipCost.AddThemeColorOverride("font_color", refund ? Kit.Plus : Kit.Ink);
                _slipHave.Text = $"{slip.Have:0}";
                _slipLeft.Text = slip.Left < 0 ? $"−{-slip.Left:0}" : $"{slip.Left:0}";
                _slipLeft.AddThemeColorOverride("font_color", slip.Left < 0 ? Kit.Bad : Kit.Ink);
            }
            _slipBreakdown.Text = slip.Breakdown;
            _slipBreakdown.Visible = slip.IsPlacing && slip.Breakdown.Length > 0;

            _slipLine.Text = slip.Line;
            _slipLine.AddThemeColorOverride("font_color", !slip.Fits && slip.IsPlacing ? Kit.Bad : Kit.Ink);
            _slipLine.Visible = slip.Line.Length > 0;
            _slipHint.Visible = slip.IsPlacing && slip.Fits && slip.CanPay;
        }
        PlaceSlip(slip, force: true);
    }

    /// <summary>Reposition the slip only if the camera or piece world position moved (0 work at rest).</summary>
    public void PlaceSlipOnly()
    {
        if (_slipBox == null || !_slipBox.Visible || _mode.Slip is not { } slip) return;
        PlaceSlip(slip, force: false);
    }

    void PlaceSlip(BuildMode.BuildSlip slip, bool force = true)
    {
        if (_mode.Camera == null || !_mode.Camera.IsInsideTree()) return;
        var cam = _mode.Camera.GlobalTransform;
        if (!force
            && slip.WorldPos.DistanceSquaredTo(_lastSlipWorld) < 1e-6f
            && cam.Origin.DistanceSquaredTo(_lastSlipCam.Origin) < 1e-6f
            && cam.Basis.Z.Dot(_lastSlipCam.Basis.Z) > 0.999999f)
            return;
        _lastSlipCam = cam;
        _lastSlipWorld = slip.WorldPos;

        _slipBox.Size = new Vector2(SlipWidth, _slipBox.GetCombinedMinimumSize().Y);
        var frame = _frame.Size;
        var shelfTop = frame.Y - _curShelfH - 22;
        var topClear = 90f;
        var screen = _mode.Camera.UnprojectPosition(slip.WorldPos) / _scale;
        var anchor = new Rect2(screen - new Vector2(96, 62), new Vector2(192, 124));
        var box = new Rect2(22, topClear, frame.X - 44, Math.Max(120, shelfTop - topClear));
        var keeps = new List<Rect2>(5) { anchor };
        if (_checklist != null && _checklist.Visible) keeps.Add(_checklist.GetRect().Grow(8));
        if (_starter != null && _starter.Visible) keeps.Add(_starter.GetRect().Grow(8));
        if (_toasts != null && _toasts.GetChildCount() > 0) keeps.Add(new Rect2(_toasts.Position, _toasts.Size).Grow(6));
        var wanted = new Rect2(anchor.End.X + 22, screen.Y - _slipBox.Size.Y * 0.55f, _slipBox.Size.X, _slipBox.Size.Y);
        var spot = CardPlace.Nearest(wanted, keeps, box);
        _slipBox.Position = spot.Round();

        if (slip.Dimension.Length > 0)
        {
            _dimTag.Visible = true;
            _dimLabel.Text = slip.Dimension;
            _dimLabel.AddThemeColorOverride("font_color", slip.Fits ? Kit.Ink : Kit.Bad);
            _dimTag.Size = _dimTag.GetCombinedMinimumSize();
            var dimKeeps = new List<Rect2>(4) { _slipBox.GetRect().Grow(8) };
            if (_checklist != null && _checklist.Visible) dimKeeps.Add(_checklist.GetRect().Grow(6));
            if (_starter != null && _starter.Visible) dimKeeps.Add(_starter.GetRect().Grow(6));
            var dimWanted = new Rect2(screen.X - _dimTag.Size.X / 2, screen.Y - 68, _dimTag.Size.X, _dimTag.Size.Y);
            _dimTag.Position = CardPlace.Nearest(dimWanted, dimKeeps, box).Round();
        }
        else _dimTag.Visible = false;
    }

    // ---- Fallback floating tip (for wall/room drag hints when no piece slip is open) ---------

    void BuildFloatTip()
    {
        _floatTip = new Caption(16, 10) { Name = "BuildTip", Visible = false };
        _floatTipLabel = Kit.Words("", 18, 600, Kit.Ink);
        _floatTip.AddChild(_floatTipLabel);
        _frame.AddChild(_floatTip);
    }

    public void SetTipSummary(string text, bool ok)
    {
        _tipText = text;
        if (_floatTip != null) _floatTip.Visible = false;
    }

    public void Tip(string? text, bool ok)
    {
        _tipText = text;
        if (_floatTip == null) return;
        if (_slipBox != null && _slipBox.Visible) { _floatTip.Visible = false; return; }
        _floatTip.Visible = !string.IsNullOrEmpty(text);
        if (string.IsNullOrEmpty(text)) return;
        _floatTipLabel.Text = text;
        _floatTipLabel.AddThemeColorOverride("font_color", ok ? Kit.Ink : Kit.Bad);
        _floatTip.Size = _floatTip.GetCombinedMinimumSize();
    }

    public void Track(Vector2 mouse)
    {
        if (_slipBox != null && _slipBox.Visible && _mode.Slip is { } slip) PlaceSlip(slip);
        if (_floatTip == null || !_floatTip.Visible) return;
        var at = mouse / _scale + new Vector2(18, 16);
        var size = _floatTip.Size;
        at.X = Mathf.Clamp(at.X, 16, _frame.Size.X - size.X - 16);
        at.Y = Mathf.Clamp(at.Y, 90, _frame.Size.Y - _curShelfH - size.Y - 22);
        _floatTip.Position = at.Round();
    }

    // ---- Paint -------------------------------------------------------------------------------

    public void Paint()
    {
        if (_tools == null || (!_mode.Active && !Visible)) return;
        var armed = _mode.Hand == "place" ? _mode.Tool?.Id : _mode.Hand;
        foreach (var (id, btn) in _hands) btn.On = id == armed;
        _copyRoom.On = armed == "copy";
        if (_hands.TryGetValue("finish", out var fin))
            fin.Tip = _mode.SampleLabel != null ? $"Paint {_mode.SampleLabel}" : "Paint the sampled finish (sample one first)";

        foreach (var (id, chip) in _cats) chip.On = _activeHousePart == "" && id == _mode.Category;
        _diagram?.Sync(_activeHousePart, _mode.Category, _mode.Hand == "place" ? _mode.Tool?.Id : null);

        var money = _mode.Active ? _mode.Money : 999999;
        foreach (var (id, tile) in _tileButtons)
        {
            tile.On = _mode.Hand == "place" && _mode.Tool?.Id == id;
            tile.UpdateAfford(money);
        }

        var storyFull = _mode.Level == 0 ? "Ground floor" : _mode.Level == 1 ? "Second floor" : "Third floor";
        _story.Text = _narrow ? $"{_mode.Level + 1}F" : storyFull;
        _story.Icon = _mode.Level == 0 ? "stairs" : "upstairs";
        _story.Tip = $"{storyFull} — switch floor (Page Up / Page Down)";

        var wallsText = _mode.Walls == "up" ? "Walls up" : _mode.Walls == "down" ? "Walls open" : "Walls cut";
        _walls.Text = _narrow ? "" : wallsText;
        _walls.Pad = _narrow ? 12 : 14;
        _walls.Tip = $"{wallsText} — press to cycle (H)";

        _plan.Text = _narrow ? "" : "Plan";
        _plan.Pad = _narrow ? 12 : 14;
        _plan.On = _mode.Camera.TopDown;

        if (_mode.Active)
        {
            _undo.Refuse(_mode.CanUndo ? null : "Nothing to undo");
            _redo.Refuse(_mode.CanRedo ? null : "Nothing to redo");
            _purse.Marks = _mode.Money;
            var spent = _mode.Spent;
            _spentNote.Text = spent > 0.5 ? $"−{spent:0}" : spent < -0.5 ? $"+{-spent:0}" : "";
            _spentNote.Visible = _spentNote.Text.Length > 0;
            _spentNote.AddThemeColorOverride("font_color", spent > 0.5 ? Kit.LowInk : Kit.Plus);
            _purse.Tip = $"{_mode.Money:0} marks · {_mode.HomeLine()}";
            if (_onlyAffordable) RebuildListIfBudgetChanged(money);
        }
        PaintChecklist();
        PaintTray();
        PaintSlip();
        LayoutTop();
    }

    void RebuildListIfBudgetChanged(double money)
    {
        if (Math.Abs(money - _lastBudget) < 0.5) return;
        _lastBudget = money;
        RebuildList();
    }

    // ---- Layout ------------------------------------------------------------------------------

    void Relayout()
    {
        if (_frame == null) return;
        var window = GetViewport().GetVisibleRect().Size;
        _scale = Kit.ScaleFor(window);
        Kit.Sharpen(_scale);
        Scale = new Vector2(_scale, _scale);
        _frame.Position = Vector2.Zero;
        _frame.Size = window / _scale;
        _narrow = Kit.Narrow(_frame.Size);

        LayoutTop();
        LayoutShelf();
        Paint();
    }

    void LayoutTop()
    {
        if (_tools == null || _topRight == null) return;
        var w = _frame.Size.X;

        _topRight.Size = _topRight.GetCombinedMinimumSize();
        var rightX = w - 22f - _topRight.Size.X;
        _topRight.Position = new Vector2(rightX, 14).Round();

        // Sims-4 signature top-centre tool tray, maintaining a crisp gap before the top-right tray
        _tools.Size = _tools.GetCombinedMinimumSize();
        var idealX = (w - _tools.Size.X) * 0.5f;
        var toolsX = Mathf.Clamp(idealX, 22f, Mathf.Max(22f, rightX - _tools.Size.X - 36f));
        _tools.Position = new Vector2(toolsX, 14).Round();

        var belowTop = Mathf.Max(_tools.Position.Y + _tools.Size.Y, _topRight.Position.Y + _topRight.Size.Y) + 10f;
        if (_checklist != null && _checklist.Visible)
        {
            _checklist.Size = _checklist.GetCombinedMinimumSize();
            _checklist.Position = new Vector2(w - 22f - _checklist.Size.X, belowTop).Round();
        }
        if (_starter != null && _starter.Visible)
        {
            _starter.Size = _starter.GetCombinedMinimumSize();
            var sy = _checklist != null && _checklist.Visible ? _checklist.Position.Y + _checklist.Size.Y + 8 : belowTop;
            _starter.Position = new Vector2(w - 22f - _starter.Size.X, sy).Round();
        }
        if (_toasts != null)
        {
            float rightLimit = w - 22f;
            if (_checklist != null && _checklist.Visible) rightLimit = Math.Min(rightLimit, _checklist.Position.X - 16);
            if (_starter != null && _starter.Visible) rightLimit = Math.Min(rightLimit, _starter.Position.X - 16);
            var availW = Math.Max(220f, rightLimit - 22f);
            var toastW = Mathf.Min(560f, availW);
            var tx = Mathf.Clamp((w - toastW) / 2f, 22f, Math.Max(22f, rightLimit - toastW));
            _toasts.Size = new Vector2(toastW, 0);
            _toasts.Position = new Vector2(tx, belowTop).Round();
        }
    }

    void LayoutShelf()
    {
        if (_shelf == null) return;
        var w = _frame.Size.X;
        var shelfW = w - 44f;

        float diagW = _narrow ? 256f : 284f;
        float midW = _narrow ? 344f : 386f;
        float trayW = _narrow ? 268f : 302f;

        _diagram.CustomMinimumSize = new Vector2(diagW, 0);
        _midCol.CustomMinimumSize = new Vector2(midW, 0);
        _tray.CustomMinimumSize = new Vector2(trayW, 0);

        // Compute required height for Zone 2 (Search + I can pay + all 11 category chips at 100%-130% text)
        _catBar.CustomMinimumSize = new Vector2(midW, 0);
        _catBar.Size = new Vector2(midW, 0);
        var midNeedH = _midCol.GetCombinedMinimumSize().Y + 28f;
        _curShelfH = Mathf.Clamp(Mathf.Max(BaseShelfHeight, midNeedH), BaseShelfHeight, _frame.Size.Y * 0.42f);

        _shelf.Position = new Vector2(22f, _frame.Size.Y - _curShelfH - 14f).Round();
        _shelf.Size = new Vector2(shelfW, _curShelfH).Round();
    }

    // ---- Toasts ------------------------------------------------------------------------------

    public void Toast(string text)
    {
        if (_toasts == null || string.IsNullOrWhiteSpace(text)) return;
        foreach (var child in _toasts.GetChildren().OfType<Caption>())
            if (child.GetMeta("text", "").AsString() == text) return;
        var panel = new Caption(20, 10) { SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        panel.SetMeta("text", text);
        var label = Kit.Words(text, 20, 620, Kit.Ink);
        if (Kit.WidthOf(label) > 560) label = Kit.Words(text, 20, 620, Kit.Ink, wrap: true, most: 560);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        panel.AddChild(label);
        panel.Visible = false;
        _toasts.AddChild(panel);
        while (_toasts.GetChildCount() > 3)
        {
            var old = _toasts.GetChild(0);
            _toasts.RemoveChild(old);
            old.QueueFree();
        }
        Kit.Show(panel, true, new Vector2(0, -12));
        if (!panel.IsInsideTree()) return;
        var timer = panel.GetTree().CreateTimer(2.4);
        timer.Timeout += () =>
        {
            if (!GodotObject.IsInstanceValid(panel)) return;
            Kit.Show(panel, false, new Vector2(0, -12));
            panel.GetTree().CreateTimer(0.25).Timeout += () => { if (GodotObject.IsInstanceValid(panel)) panel.QueueFree(); };
        };
    }

    // ---- Light-glass shelf widgets built purely on Hearth.Hud.Glass --------------------------

    sealed partial class CategoryChip : KitButton
    {
        readonly TextureRect _icon;
        readonly Label _label;

        public CategoryChip(string text, string iconName, Action pressed)
        {
            Tip = text;
            _icon = Kit.Icon(iconName, 18, Kit.IconInk);
            _label = Kit.Words(text, 18, 640, Kit.Ink);
            Face.AddChild(_icon);
            Face.AddChild(_label);
            Pressed += pressed;
        }

        public CategoryChip() : this("Seats", "armchair", () => { }) { }

        public override Vector2 _GetMinimumSize() => new(Mathf.Ceil(_label.GetCombinedMinimumSize().X) + 40, 36);

        protected override Glaze? Look() => On ? Glaze.Chosen with { Radius = 18 } : Glaze.Card with { Radius = 18 };

        protected override void Settle()
        {
            base.Settle();
            _icon.Position = new Vector2(10, (Size.Y - 18) / 2f);
            _icon.Size = new Vector2(18, 18);
            _label.Position = new Vector2(32, 0);
            _label.Size = new Vector2(Mathf.Max(10, Size.X - 40), Size.Y);
        }

        protected override void Restyle()
        {
            _icon.SelfModulate = On ? Kit.Plus : Kit.IconInk;
            _label.AddThemeColorOverride("font_color", Kit.Ink);
        }
    }

    /// <summary>Large light-glass catalogue tile: crisp 3D picture on airy glass well, name, price badge and swatch indicator.</summary>
    sealed partial class GlassTile : KitButton
    {
        Card _card = new();
        Action? _onPress;
        readonly GlassPart _well;
        readonly TextureRect _picture;
        readonly Label _nameLabel, _priceLabel;
        readonly Control _dots;
        int _swatchCount;
        bool _tooDear;

        public string CardId => _card.Id;

        public GlassTile()
        {
            _well = new GlassPart(Glaze.Well with { Radius = 14 });
            Face.AddChild(_well);

            _picture = new TextureRect
            {
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            Face.AddChild(_picture);

            _dots = new Control { MouseFilter = MouseFilterEnum.Ignore };
            _dots.Draw += DrawSwatchDots;
            Face.AddChild(_dots);

            _nameLabel = Kit.Words("", 18, 640, Kit.Ink, most: TileWidth - 14);
            _nameLabel.HorizontalAlignment = HorizontalAlignment.Center;
            Face.AddChild(_nameLabel);

            _priceLabel = Kit.Words("", 18, 600, Kit.Plus, figures: true);
            _priceLabel.HorizontalAlignment = HorizontalAlignment.Center;
            Face.AddChild(_priceLabel);

            Pressed += () => _onPress?.Invoke();
        }

        public void Bind(Card next, double money, int swatchCount, Action pressed)
        {
            _card = next;
            _swatchCount = swatchCount;
            _onPress = pressed;
            var priceNote = _card.Price > 0 ? $" · {_card.Price:0} marks" : " · Free";
            Tip = _card.Label + priceNote;
            _picture.Texture = null;
            _nameLabel.Text = _card.Label;
            Kit.Trim(_nameLabel, TileWidth - 14);
            UpdateAfford(money);
            _dots.Visible = _swatchCount > 1;
            _dots.QueueRedraw();
            Settle();
            Again();
        }

        public void SetPicture(Texture2D tex) => _picture.Texture = tex;

        public void UpdateAfford(double money)
        {
            _tooDear = _card.Price > 0 && _card.Price > money;
            _picture.Modulate = new Color(1, 1, 1, _tooDear ? 0.56f : 1f);
            if (_card.Price <= 0)
            {
                _priceLabel.Text = "Free";
                _priceLabel.AddThemeColorOverride("font_color", Kit.Soft);
            }
            else if (_tooDear)
            {
                _priceLabel.Text = $"{_card.Price:0} · short";
                _priceLabel.AddThemeColorOverride("font_color", Kit.LowInk);
            }
            else
            {
                _priceLabel.Text = $"{_card.Price:0}";
                _priceLabel.AddThemeColorOverride("font_color", Kit.Plus);
            }
        }

        void DrawSwatchDots()
        {
            int n = Math.Min(3, _swatchCount);
            Color[] palette = [Kit.IconInk, Kit.Plus, Kit.Low];
            for (int i = 0; i < n; i++)
            {
                var c = new Vector2(6 + i * 9, 6);
                _dots.DrawCircle(c, 4.2f, Kit.White, true, -1, true);
                _dots.DrawCircle(c, 3.0f, palette[i], true, -1, true);
            }
        }

        public override Vector2 _GetMinimumSize() => new(TileWidth, TileHeight);

        protected override Glaze? Look() => On ? Glaze.Chosen with { Radius = 18 } : Glaze.Card with { Radius = 18 };

        protected override void Settle()
        {
            base.Settle();
            _well.Position = new Vector2(8, 8);
            _well.Size = new Vector2(TileWidth - 16, 102);
            _picture.Position = new Vector2(12, 10);
            _picture.Size = new Vector2(TileWidth - 24, 98);
            _dots.Position = new Vector2(12, 12);
            _dots.Size = new Vector2(36, 14);
            _nameLabel.Position = new Vector2(6, 114);
            _nameLabel.Size = new Vector2(TileWidth - 12, 24);
            _priceLabel.Position = new Vector2(6, 138);
            _priceLabel.Size = new Vector2(TileWidth - 12, 24);
        }
    }

    /// <summary>Compact light-glass pill badge for grade, room bonus, or light rating on the chosen piece card.</summary>
    sealed partial class TagChip : PanelContainer
    {
        public TagChip(string text, Color colour, string iconName = "")
        {
            MouseFilter = MouseFilterEnum.Ignore;
            var box = new StyleBoxFlat
            {
                BgColor = new Color(colour, 0.12f),
                BorderColor = new Color(colour, 0.35f),
                ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 2, ContentMarginBottom = 2,
                AntiAliasingSize = 0.7f,
            };
            box.SetBorderWidthAll(1);
            box.SetCornerRadiusAll(10);
            AddThemeStyleboxOverride("panel", box);
            var row = Kit.Row(4);
            if (iconName.Length > 0) row.AddChild(Kit.Icon(iconName, 15, colour));
            row.AddChild(Kit.Words(text, 18, 600, colour));
            AddChild(row);
        }

        public TagChip() : this("Plain", Kit.Soft) { }
    }

    /// <summary>Glossy round glass finish swatch button (zero cloth/weave lines).</summary>
    sealed partial class SwatchDisc : KitButton
    {
        readonly Color? _tone;

        public SwatchDisc(Color? tone, string tip, bool active, Action pressed)
        {
            _tone = tone;
            Tip = tip;
            On = active;
            Pressed += pressed;
        }

        public SwatchDisc() : this(Kit.Clear, "", false, () => { }) { }

        public override Vector2 _GetMinimumSize() => new(34, 34);

        protected override void Paint(CanvasItem on)
        {
            var c = Size / 2f;
            float r = Mathf.Min(Size.X, Size.Y) / 2f - 2f;
            // Outer active green ring or soft glass rim
            on.DrawCircle(c, r + 1.5f, On ? Kit.Plus : new Color(Kit.IconInk, 0.25f), true, -1, true);
            on.DrawCircle(c, r - (On ? 1.5f : 0f), Kit.White, true, -1, true);
            var fill = _tone ?? Kit.Clear;
            on.DrawCircle(c, r - 3.2f, fill, true, -1, true);
            // Subtle top-left glass specular glint
            on.DrawCircle(c + new Vector2(-r * 0.26f, -r * 0.26f), r * 0.22f, new Color(1, 1, 1, 0.35f), true, -1, true);
        }
    }
}
