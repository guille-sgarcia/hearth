using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Building;
using Hearth.Hud;
using Hearth.Hud.Cloth;
using Hearth.Menu;
using Caption = Hearth.Hud.Cloth.Caption;
using Control = Godot.Control;

namespace Hearth.Build;

/// <summary>
/// Build mode's HUD in "The Thread" visual language (design section 12; s6, s6-720, s6-blocked):
/// top-left tool tape (Move, Turn, Finish, Sample, Clear, Undo, Redo), top-right floor/walls/plan,
/// purse, Cancel and Done, optional home checklist when building on a plot, the bottom paper shelf
/// with "The house" and the 8 furniture categories, search and "I can pay", thumbnails on the dark
/// plum ground with price tags, and the slip beside the piece with fits/won't fit, cost, room gain,
/// finishes and Place.
/// </summary>
public partial class BuildHud : CanvasLayer
{
    const float ShelfHeight = 322f;
    const float TileWidth = 152f, TileHeight = 206f, TileGap = 16f;
    const float SlipWidth = 436f;

    readonly BuildMode _mode;
    Control _frame = null!;
    ButtonTape _tools = null!;
    readonly Dictionary<string, ClothButton> _hands = new();
    ClothButton _undo = null!, _redo = null!;
    HBoxContainer _topRight = null!;
    WovenLabel _story = null!, _walls = null!, _plan = null!, _purse = null!, _cancel = null!, _done = null!;
    Caption _checklist = null!;
    HBoxContainer _checklistRow = null!;

    ShelfSurface _shelf = null!;
    Label _houseHeading = null!;
    GridContainer _houseGrid = null!;
    readonly Dictionary<string, HousePartTile> _houseButtons = new();
    HBoxContainer _catBar = null!;
    readonly Dictionary<string, CategoryTab> _cats = new();
    TextField _search = null!;
    SearchToggle _searchToggle = null!;
    CheckRow _canPay = null!;
    HBoxContainer _tileBar = null!;
    ClothButton _prevPage = null!, _nextPage = null!;
    HBoxContainer _tileRow = null!;
    Label _emptyNote = null!;
    readonly Dictionary<string, ShelfTile> _tileButtons = new();

    VBoxContainer _slipBox = null!;
    Caption _slipCaption = null!;
    Label _slipTitle = null!, _slipStatusText = null!, _slipLine = null!;
    TextureRect _slipStatusIcon = null!;
    HBoxContainer _slipMoneyRow = null!;
    Label _slipCost = null!, _slipHave = null!, _slipLeft = null!;
    HBoxContainer _slipActions = null!;
    WovenLabel _slipPlace = null!;
    ClothButton _slipTurn = null!, _slipClose = null!;
    HFlowContainer _slipSwatches = null!;
    PanelContainer _dimTag = null!;
    Label _dimLabel = null!;

    Caption _floatTip = null!;
    Label _floatTipLabel = null!;
    VBoxContainer _toasts = null!;
    Thumbs _thumbs = null!;

    float _scale = 1f;
    bool _narrow;
    bool _searchOpen;
    bool _onlyAffordable;
    string _activeHousePart = "";
    List<Card> _filtered = new();
    int _page;
    int _perPage = 7;
    string _slipKey = "";
    string _checklistKey = "";
    string? _tipText;

    public BuildHud(BuildMode mode) => _mode = mode;

    public Thumbs Pictures => _thumbs;
    /// <summary>Kept for scripted tools (<see cref="BuildScript"/>).</summary>
    public ScrollContainer? CardScroll => null;
    public string? TipText => _tipText;
    public IEnumerable<string> Toasts => _toasts.GetChildren().OfType<Caption>().Select((c) => c.GetMeta("text", "").AsString());

    public override void _Ready()
    {
        Layer = 12;
        _thumbs = new Thumbs { Name = "Thumbs" };
        AddChild(_thumbs);
        _frame = new Control { Name = "Frame", MouseFilter = Control.MouseFilterEnum.Ignore, Theme = Kit.Theme() };
        AddChild(_frame);

        BuildTopLeft();
        BuildTopRight();
        BuildChecklist();
        BuildShelf();
        BuildSlip();
        BuildFloatTip();

        _toasts = Kit.Column(8);
        _toasts.Name = "Toasts";
        _frame.AddChild(_toasts);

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

    /// <summary>Called when build mode enters: animate the shelf rising (220 ms, or fade when reduced motion).</summary>
    public void OnEnter()
    {
        _activeHousePart = "";
        _page = 0;
        _searchOpen = false;
        if (_search != null) _search.Text = "";
        _onlyAffordable = false;
        if (_canPay != null) _canPay.On = false;
        Relayout();
        ShowCategory(_mode.Category);
        Paint();
        if (_shelf != null)
        {
            if (_shelf.HasMeta("kit_shown")) _shelf.RemoveMeta("kit_shown");
            _shelf.Visible = false;
            Kit.Show(_shelf, true, new Vector2(0, 80), 0.22f);
        }
    }

    public override void _Input(InputEvent e)
    {
        if (!Visible || !_mode.Active) return;
        Nav.See(e);
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown or MouseButton.WheelUp } wheel)
        {
            var at = wheel.Position / _scale;
            if (_shelf != null && _shelf.GetGlobalRect().HasPoint(at))
            {
                PageBy(wheel.ButtonIndex == MouseButton.WheelDown ? 1 : -1);
                GetViewport().SetInputAsHandled();
            }
        }
    }

    /// <summary>Whether a screen-space pointer point lies on the slip beside the piece (freezes the ghost so the player can click Place or swatches).</summary>
    public bool PointerOnSlip(Vector2 screen)
    {
        if (_slipBox == null || !_slipBox.Visible) return false;
        var at = screen / _scale;
        return _slipBox.GetGlobalRect().Grow(6).HasPoint(at);
    }

    /// <summary>Whether a screen-space pointer point lies over the bottom shelf or top bars (so picking a tile does not drop a slip over the floor).</summary>
    public bool PointerOnShelf(Vector2 screen)
    {
        var at = screen / _scale;
        if (_shelf != null && _shelf.Visible && _shelf.GetGlobalRect().HasPoint(at)) return true;
        if (_tools != null && _tools.Visible && _tools.GetGlobalRect().HasPoint(at)) return true;
        if (_topRight != null && _topRight.Visible && _topRight.GetGlobalRect().HasPoint(at)) return true;
        return false;
    }

    /// <summary>Fit-check for the build HUD frame (<see cref="HudFit"/>).</summary>
    public List<string> Fit() => HudFit.Check(_frame);

    // ---- Top-left tool tape ------------------------------------------------------------------

    void BuildTopLeft()
    {
        _tools = new ButtonTape { Name = "BuildTools" };
        _frame.AddChild(_tools);
        foreach (var hand in Cards.Hands)
        {
            var id = hand.Id;
            var btn = _tools.Add(hand.Icon, hand.Label, hand.Keys, () => _mode.Choose(id), 50);
            _hands[id] = btn;
        }
        _tools.AddChild(new Control { CustomMinimumSize = new Vector2(14, 1), MouseFilter = Control.MouseFilterEnum.Ignore });
        _undo = _tools.Add("arrow-u-up-left", "Undo", "Undo (Ctrl/Cmd+Z)", _mode.Undo, 50);
        _redo = _tools.Add("arrow-u-up-right", "Redo", "Redo (Y)", _mode.Redo, 50);
    }

    // ---- Top-right controls ------------------------------------------------------------------

    void BuildTopRight()
    {
        _topRight = Kit.Row(10);
        _topRight.Name = "BuildTopRight";
        _frame.AddChild(_topRight);

        _story = new WovenLabel("Ground floor", Kit.Town, 20, 660) { Name = "Floor", High = 46, Icon = "stairs", Tip = "Switch floor (Page Up / Page Down)" };
        _story.Pressed += _mode.CycleStory;
        _topRight.AddChild(_story);

        _walls = new WovenLabel("Walls cut", Kit.Town, 20, 660) { Name = "Walls", High = 46, Icon = "wall", Tip = "Walls: cut, open, or up (H)" };
        _walls.Pressed += _mode.CycleWalls;
        _topRight.AddChild(_walls);

        _plan = new WovenLabel("Plan", Kit.Town, 20, 660) { Name = "Plan", High = 46, Icon = "blueprint", Tip = "Plan view (T)" };
        _plan.Pressed += _mode.ToggleCamera;
        _topRight.AddChild(_plan);

        _topRight.AddChild(new Control { CustomMinimumSize = new Vector2(8, 1), MouseFilter = Control.MouseFilterEnum.Ignore });

        _purse = new WovenLabel("0", Kit.Undyed, 21, 760, figures: true) { Name = "Purse", High = 46, Icon = "coins" }.Plain();
        _purse.MouseFilter = Control.MouseFilterEnum.Pass;
        _topRight.AddChild(_purse);

        _cancel = new WovenLabel("Cancel", Kit.Plum, 20, 680) { Name = "Cancel", High = 46, Tip = "Put the house and the purse back" };
        _cancel.Pressed += _mode.Cancel;
        _topRight.AddChild(_cancel);

        _done = new WovenLabel("Done", Kit.Butter, 20, 720) { Name = "Done", High = 46, Tip = "Keep the changes" };
        _done.Pressed += _mode.Done;
        _topRight.AddChild(_done);
        _topRight.MinimumSizeChanged += LayoutTop;
    }

    // ---- Optional plot checklist (shown when building on an empty plot / swarm/homes data) ---

    void BuildChecklist()
    {
        _checklist = new Caption(16, 10) { Name = "HomeChecklist", Visible = false };
        _checklist.MinimumSizeChanged += LayoutTop;
        _checklistRow = Kit.Row(14);
        _checklist.AddChild(_checklistRow);
        _frame.AddChild(_checklist);
    }

    void PaintChecklist()
    {
        var check = _mode.Active ? _mode.Checklist : null;
        if (check == null)
        {
            _checklist.Visible = false;
            _checklistKey = "";
            return;
        }
        var key = $"{check.Door}{check.Bed}{check.Food}{check.Toilet}{check.Wash}{check.Total:0}";
        _checklist.Visible = true;
        if (key == _checklistKey) return;
        _checklistKey = key;
        foreach (var child in _checklistRow.GetChildren()) { _checklistRow.RemoveChild(child); child.QueueFree(); }
        void AddItem(bool ok, string label)
        {
            var item = Kit.Row(5);
            item.AddChild(Kit.Icon(ok ? "check-circle" : "warning", 18, ok ? Kit.Fits : Kit.WontFit));
            item.AddChild(Kit.Words(label, 18, ok ? 600 : 700, ok ? Kit.Fits : Kit.WontFit));
            _checklistRow.AddChild(item);
        }
        AddItem(check.Door, "Door");
        AddItem(check.Bed, "Bed");
        AddItem(check.Food, "Food");
        AddItem(check.Toilet, "Toilet");
        AddItem(check.Wash, "Wash");
        _checklistRow.AddChild(Kit.Words($"· {check.Total:0} incl. land", 18, 660, Kit.Cream, figures: true));
        LayoutTop();
    }

    // ---- Bottom shelf ------------------------------------------------------------------------

    void BuildShelf()
    {
        _shelf = new ShelfSurface { Name = "BuildShelf" };
        _frame.AddChild(_shelf);

        // Left: "The house"
        _houseHeading = Kit.Words("The house", 22, 740, Kit.Ink);
        _shelf.AddChild(_houseHeading);

        _houseGrid = new GridContainer { Name = "TheHouse", Columns = 5, MouseFilter = Control.MouseFilterEnum.Ignore };
        _houseGrid.AddThemeConstantOverride("h_separation", 4);
        _houseGrid.AddThemeConstantOverride("v_separation", 4);
        _shelf.AddChild(_houseGrid);

        foreach (var part in Cards.HouseParts)
        {
            var hp = part;
            var tile = new HousePartTile(hp, () => PickHousePart(hp)) { Name = hp.Label };
            _houseButtons[hp.Id] = tile;
            _houseGrid.AddChild(tile);
        }

        // Right top: Categories + Search + "I can pay"
        _catBar = Kit.Row(4);
        _catBar.Name = "Categories";
        _shelf.AddChild(_catBar);
        foreach (var (id, label, icon) in Cards.Categories)
        {
            var catId = id;
            var tab = new CategoryTab(label, icon, () => PickCategory(catId)) { Name = label };
            _cats[catId] = tab;
            _catBar.AddChild(tab);
        }

        _search = new TextField("Find a piece", (_) => { _page = 0; RebuildList(); }, 196) { Name = "Search" };
        _search.TextSubmitted += (_) => _search.ReleaseFocus();
        var mag = Kit.Icon("magnifying-glass", 18, Kit.Soft);
        mag.Position = new Vector2(12, 13);
        mag.Size = new Vector2(18, 18);
        _search.AddChild(mag);
        var kitTheme = Kit.Theme();
        foreach (var state in new[] { "normal", "focus", "read_only" })
            if (kitTheme.GetStylebox(state, "LineEdit") is StyleBoxFlat orig)
            {
                var copy = (StyleBoxFlat)orig.Duplicate();
                copy.ContentMarginLeft = 36;
                _search.AddThemeStyleboxOverride(state, copy);
            }
        _shelf.AddChild(_search);

        _searchToggle = new SearchToggle(() =>
        {
            _searchOpen = !_searchOpen;
            LayoutShelf();
            if (_searchOpen) _search.GrabFocus();
            else { _search.Text = ""; _page = 0; RebuildList(); }
        }) { Name = "SearchButton", Tip = "Find a piece" };
        _shelf.AddChild(_searchToggle);

        _canPay = new CheckRow("I can pay", false, (ticked) => { _onlyAffordable = ticked; _page = 0; RebuildList(); }) { Name = "ICanPay" };
        _shelf.AddChild(_canPay);

        // Right bottom: Tile strip + page arrows
        _tileBar = Kit.Row(10);
        _tileBar.Name = "TileStrip";
        _shelf.AddChild(_tileBar);

        _prevPage = new ClothButton("caret-left", 44, "Previous pieces", () => PageBy(-1)) { Name = "PrevPage", Visible = false };
        _tileBar.AddChild(_prevPage);

        _tileRow = Kit.Row(TileGap);
        _tileRow.Name = "Tiles";
        _tileBar.AddChild(_tileRow);

        _emptyNote = Kit.Words("No pieces match that.", 19, 560, Kit.Soft);
        _emptyNote.Visible = false;
        _tileBar.AddChild(_emptyNote);

        _nextPage = new ClothButton("caret-right", 44, "More pieces", () => PageBy(1)) { Name = "NextPage", Visible = false };
        _tileBar.AddChild(_nextPage);
    }

    void PickCategory(string id)
    {
        _activeHousePart = "";
        _page = 0;
        _mode.ShowCategory(id);
    }

    void PickHousePart(HousePart part)
    {
        _activeHousePart = part.Id;
        _page = 0;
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

    void PageBy(int delta)
    {
        if (_filtered.Count == 0) return;
        var pages = Math.Max(1, (_filtered.Count + _perPage - 1) / _perPage);
        var next = Math.Clamp(_page + delta, 0, pages - 1);
        if (next == _page) return;
        _page = next;
        RenderPage();
    }

    public void ShowCategory(string id)
    {
        if (_tileRow == null) return;
        _page = 0;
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
        var pages = Math.Max(1, (_filtered.Count + _perPage - 1) / _perPage);
        _page = Math.Clamp(_page, 0, pages - 1);
        RenderPage();
    }

    void RenderPage()
    {
        if (_tileRow == null) return;
        foreach (var child in _tileRow.GetChildren()) { _tileRow.RemoveChild(child); child.QueueFree(); }
        _tileButtons.Clear();
        _thumbs.ClearRequests();

        var start = _page * _perPage;
        var slice = _filtered.Skip(start).Take(_perPage).ToList();
        var money = _mode.Active ? _mode.Money : 999999;

        _emptyNote.Visible = slice.Count == 0;
        _prevPage.Visible = _page > 0;
        _nextPage.Visible = start + _perPage < _filtered.Count;

        foreach (var card in slice)
        {
            var c = card;
            var tile = new ShelfTile(c, money, () => _mode.Choose(c.Id)) { Name = c.Label };
            _tileButtons[c.Id] = tile;
            _tileRow.AddChild(tile);
            _thumbs.Request(c, (tex) =>
            {
                if (GodotObject.IsInstanceValid(tile) && tex != null) tile.SetPicture(tex);
            });
        }
        Paint();
    }

    // ---- The slip beside the piece -----------------------------------------------------------

    void BuildSlip()
    {
        _slipBox = Kit.Column(10);
        _slipBox.Name = "BuildSlip";
        _slipBox.Visible = false;
        _slipBox.CustomMinimumSize = new Vector2(SlipWidth, 0);
        _frame.AddChild(_slipBox);

        _slipCaption = new Caption(22, 16) { MouseFilter = Control.MouseFilterEnum.Stop };
        _slipCaption.CustomMinimumSize = new Vector2(SlipWidth, 0);
        var capCol = Kit.Column(8);
        _slipCaption.AddChild(capCol);

        var head = Kit.Row(10);
        _slipTitle = Kit.Words("", 24, 760, Kit.Cream, most: 245);
        _slipTitle.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(_slipTitle);

        var statusRow = Kit.Row(6);
        statusRow.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        _slipStatusIcon = Kit.Icon("check-circle", 20, Kit.Fits);
        _slipStatusText = Kit.Words("Fits here", 19, 700, Kit.Fits);
        statusRow.AddChild(_slipStatusIcon);
        statusRow.AddChild(_slipStatusText);
        head.AddChild(statusRow);
        capCol.AddChild(head);

        _slipMoneyRow = Kit.Row(18);
        _slipCost = MoneyPair(_slipMoneyRow, "Costs");
        _slipHave = MoneyPair(_slipMoneyRow, "You have");
        _slipLeft = MoneyPair(_slipMoneyRow, "Left after");
        capCol.AddChild(_slipMoneyRow);

        _slipLine = Kit.Words("", 19, 560, Kit.Cream, wrap: true, most: SlipWidth - 44);
        capCol.AddChild(_slipLine);
        _slipBox.AddChild(_slipCaption);

        _slipActions = Kit.Row(10);
        _slipPlace = new WovenLabel("Place", Kit.Butter, 20, 720) { Name = "Place", High = 46, Icon = "check-circle" };
        _slipPlace.Pressed += _mode.PlaceFromSlip;
        _slipActions.AddChild(_slipPlace);
        _slipTurn = new ClothButton("arrow-clockwise", 46, "Turn (R)", _mode.RotateCurrent) { Name = "SlipTurn" };
        _slipActions.AddChild(_slipTurn);
        _slipClose = new ClothButton("x", 46, "Put away (Esc)", _mode.ClearHand) { Name = "SlipClose" };
        _slipActions.AddChild(_slipClose);
        _slipBox.AddChild(_slipActions);

        _slipSwatches = new HFlowContainer { Name = "Swatches", MouseFilter = Control.MouseFilterEnum.Ignore };
        _slipSwatches.AddThemeConstantOverride("h_separation", 5);
        _slipSwatches.AddThemeConstantOverride("v_separation", 6);
        _slipSwatches.CustomMinimumSize = new Vector2(SlipWidth, 0);
        _slipBox.AddChild(_slipSwatches);

        // Dimension tag ("1.56 m") above the footprint
        _dimTag = new PanelContainer { Name = "DimTag", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _dimLabel = Kit.Words("", 18, 680, Kit.Ink, figures: true);
        _dimTag.AddChild(_dimLabel);
        _frame.AddChild(_dimTag);
    }

    static Label MoneyPair(HBoxContainer parent, string label)
    {
        var pair = Kit.Row(6);
        pair.AddChild(Kit.Words(label, 18, 540, new Color(Kit.Cream, 0.8f)));
        var num = Kit.Words("0", 20, 760, Kit.Cream, figures: true);
        pair.AddChild(num);
        parent.AddChild(pair);
        return num;
    }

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

        var key = $"{slip.Title}|{slip.Fits}|{slip.CanPay}|{slip.Cost:0}|{slip.Have:0}|{slip.Line}|{slip.IsPlacing}|{slip.ActiveFinish}|{slip.Swatches.Count}";
        if (key != _slipKey)
        {
            _slipKey = key;
            _slipTitle.Text = slip.Title;
            Kit.Trim(_slipTitle, 245);
            var statusCol = slip.Fits ? Kit.Fits : Kit.WontFit;
            _slipStatusIcon.Texture = HudIcons.Get(slip.Fits ? "check-circle" : "warning");
            _slipStatusIcon.SelfModulate = statusCol;
            _slipStatusText.Text = slip.Fits ? "Fits here" : "Won't fit";
            _slipStatusText.AddThemeColorOverride("font_color", statusCol);
            _slipStatusIcon.Visible = _slipStatusText.Visible = slip.IsPlacing;

            _slipMoneyRow.Visible = slip.IsPlacing && slip.Cost > 0;
            if (_slipMoneyRow.Visible)
            {
                _slipCost.Text = $"{slip.Cost:0}";
                _slipHave.Text = $"{slip.Have:0}";
                _slipLeft.Text = slip.Left < 0 ? $"−{-slip.Left:0}" : $"{slip.Left:0}";
                _slipLeft.AddThemeColorOverride("font_color", slip.Left < 0 ? Kit.WontFit : Kit.Cream);
            }
            _slipLine.Text = slip.Line;
            _slipLine.Visible = slip.Line.Length > 0;

            _slipPlace.Visible = slip.IsPlacing;
            if (slip.IsPlacing)
            {
                _slipPlace.Text = slip.Cost > 0 ? $"Place for {slip.Cost:0}" : "Place";
                _slipPlace.Refuse(slip.Fits && slip.CanPay ? null : slip.Line);
            }

            foreach (var child in _slipSwatches.GetChildren()) { _slipSwatches.RemoveChild(child); child.QueueFree(); }
            var showSwatches = slip.Fits && slip.Swatches.Count > 0;
            _slipSwatches.Visible = showSwatches;
            if (showSwatches)
            {
                if (slip.HasOriginal)
                {
                    var orig = new SwatchButton(null, "Original colours", slip.ActiveFinish == null, () => _mode.PickFinish(Swatches.ORIGINAL));
                    _slipSwatches.AddChild(orig);
                }
                foreach (var sw in slip.Swatches.Take(8))
                {
                    var swId = sw.Id;
                    var note = sw.Decor > 0 ? $"{sw.Label} · decor +{sw.Decor:0.##}" : sw.Label;
                    _slipSwatches.AddChild(new SwatchButton(Color.FromHtml(sw.Hex), note, slip.ActiveFinish == swId, () => _mode.PickFinish(swId)));
                }
            }
        }
        PlaceSlip(slip);
    }

    void PlaceSlip(BuildMode.BuildSlip slip)
    {
        if (_mode.Camera == null || !_mode.Camera.IsInsideTree()) return;
        _slipBox.Size = new Vector2(SlipWidth, _slipBox.GetCombinedMinimumSize().Y);
        var frame = _frame.Size;
        var shelfTop = frame.Y - ShelfHeight - 14;
        var topClear = 94f;
        var screen = _mode.Camera.UnprojectPosition(slip.WorldPos) / _scale;
        var anchor = new Rect2(screen - new Vector2(96, 62), new Vector2(192, 124));
        var box = new Rect2(34, topClear, frame.X - 68, Math.Max(120, shelfTop - topClear));
        var wanted = new Rect2(anchor.End.X + 22, screen.Y - _slipBox.Size.Y * 0.55f, _slipBox.Size.X, _slipBox.Size.Y);
        var spot = CardPlace.Nearest(wanted, new[] { anchor }, box);
        _slipBox.Position = spot.Round();

        if (slip.Dimension.Length > 0)
        {
            _dimTag.Visible = true;
            _dimLabel.Text = slip.Dimension;
            var style = new StyleBoxFlat
            {
                BgColor = slip.Fits ? Kit.BarPaper : Kit.Low,
                BorderColor = Kit.Ink,
                ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 3, ContentMarginBottom = 3,
                AntiAliasingSize = 0.7f,
            };
            style.SetBorderWidthAll(1);
            style.SetCornerRadiusAll(3);
            _dimTag.AddThemeStyleboxOverride("panel", style);
            _dimTag.Size = _dimTag.GetCombinedMinimumSize();
            var dimPos = new Vector2(screen.X - _dimTag.Size.X / 2, Math.Clamp(screen.Y - 68, topClear, shelfTop - _dimTag.Size.Y));
            _dimTag.Position = dimPos.Round();
        }
        else _dimTag.Visible = false;
    }

    // ---- Fallback tip (for wall/room drag hints when no piece slip is open) ------------------

    void BuildFloatTip()
    {
        _floatTip = new Caption(16, 10) { Name = "BuildTip", Visible = false };
        _floatTipLabel = Kit.Words("", 18, 600, Kit.Cream);
        _floatTip.AddChild(_floatTipLabel);
        _frame.AddChild(_floatTip);
    }

    /// <summary>Record tip text for <see cref="BuildScript"/> checks without opening a duplicate float box over the slip.</summary>
    public void SetTipSummary(string text, bool ok)
    {
        _tipText = text;
        if (_floatTip != null) _floatTip.Visible = false;
    }

    /// <summary>Show a small pointer hint (null hides it).</summary>
    public void Tip(string? text, bool ok)
    {
        _tipText = text;
        if (_floatTip == null) return;
        if (_slipBox != null && _slipBox.Visible) { _floatTip.Visible = false; return; }
        _floatTip.Visible = !string.IsNullOrEmpty(text);
        if (string.IsNullOrEmpty(text)) return;
        _floatTipLabel.Text = text;
        _floatTipLabel.AddThemeColorOverride("font_color", ok ? Kit.Cream : Kit.WontFit);
        _floatTip.Size = _floatTip.GetCombinedMinimumSize();
    }

    /// <summary>Keep the pointer hint and slip anchored every frame.</summary>
    public void Track(Vector2 mouse)
    {
        if (_slipBox != null && _slipBox.Visible && _mode.Slip is { } slip) PlaceSlip(slip);
        if (_floatTip == null || !_floatTip.Visible) return;
        var at = mouse / _scale + new Vector2(18, 16);
        var size = _floatTip.Size;
        at.X = Mathf.Clamp(at.X, 16, _frame.Size.X - size.X - 16);
        at.Y = Mathf.Clamp(at.Y, 92, _frame.Size.Y - ShelfHeight - size.Y - 12);
        _floatTip.Position = at.Round();
    }

    // ---- Paint -------------------------------------------------------------------------------

    public void Paint()
    {
        if (_tools == null || (!_mode.Active && !Visible)) return;
        var armed = _mode.Hand == "place" ? _mode.Tool?.Id : _mode.Hand;
        foreach (var (id, btn) in _hands) btn.On = id == armed;
        if (_hands.TryGetValue("finish", out var fin))
            fin.Tip = _mode.SampleLabel != null ? $"Paint {_mode.SampleLabel}" : "Paint the sampled finish (sample one first)";

        foreach (var (id, tab) in _cats) tab.On = _activeHousePart == "" && id == _mode.Category;
        foreach (var (id, hp) in _houseButtons)
            hp.On = _activeHousePart == id || (_mode.Hand == "place" && _mode.Tool?.Id == id);
        var money = _mode.Active ? _mode.Money : 999999;
        foreach (var (id, tile) in _tileButtons)
        {
            tile.On = _mode.Hand == "place" && _mode.Tool?.Id == id;
            tile.UpdateAfford(money);
        }

        _story.Text = _mode.Level == 0 ? "Ground floor" : _mode.Level == 1 ? "Second floor" : "Third floor";
        _story.Icon = _mode.Level == 0 ? "stairs" : "upstairs";

        var wallsText = _mode.Walls == "up" ? "Walls up" : _mode.Walls == "down" ? "Walls open" : "Walls cut";
        _walls.Text = _narrow ? "" : wallsText;
        _walls.Pad = _narrow ? 12 : 0;
        _walls.Tip = $"{wallsText} — press to cycle (H)";

        _plan.Text = _narrow ? "" : "Plan";
        _plan.Pad = _narrow ? 12 : 0;
        _plan.On = _mode.Camera.TopDown;

        if (_mode.Active)
        {
            _undo.Refuse(_mode.CanUndo ? null : "Nothing to undo");
            _redo.Refuse(_mode.CanRedo ? null : "Nothing to redo");
            _purse.Text = $"{_mode.Money:0}";
            var spent = _mode.Spent;
            _purse.Note = spent > 0.5 ? $"{spent:0} spent" : spent < -0.5 ? $"+{-spent:0} back" : "";
            _purse.Tip = $"{_mode.Money:0} marks · {_mode.HomeLine()}";
            if (_onlyAffordable) RebuildListIfBudgetChanged(money);
        }

        PaintChecklist();
        PaintSlip();
        LayoutTop();
    }

    double _lastBudget = -1;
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

        foreach (var tab in _cats.Values) tab.SetNarrow(_narrow);
        LayoutTop();
        LayoutShelf();

        var toastW = Mathf.Min(640, _frame.Size.X - 68);
        _toasts.Size = new Vector2(toastW, 0);
        _toasts.Position = new Vector2((_frame.Size.X - toastW) / 2, 86);
        Paint();
    }

    void LayoutTop()
    {
        if (_tools == null || _topRight == null) return;
        _tools.Size = _tools.GetCombinedMinimumSize();
        _tools.Position = new Vector2(34, 14);

        _topRight.Size = _topRight.GetCombinedMinimumSize();
        _topRight.Position = new Vector2(_frame.Size.X - 34 - _topRight.Size.X, 22).Round();

        if (_checklist != null && _checklist.Visible)
        {
            _checklist.Size = _checklist.GetCombinedMinimumSize();
            _checklist.Position = new Vector2(_frame.Size.X - 34 - _checklist.Size.X, 78).Round();
        }
    }

    void LayoutShelf()
    {
        if (_shelf == null) return;
        var w = _frame.Size.X;
        var houseW = _narrow ? 546f : 578f;
        _shelf.Position = new Vector2(0, _frame.Size.Y - ShelfHeight);
        _shelf.Size = new Vector2(w, ShelfHeight);
        _shelf.DividerX = 34 + houseW + 10;

        _houseHeading.Position = new Vector2(34, 34);
        _houseGrid.Position = new Vector2(34, 68);
        var cellW = Mathf.Floor((houseW - 16) / 5f);
        foreach (var hp in _houseButtons.Values) hp.SetTileWidth(cellW);
        _houseGrid.Size = new Vector2(houseW, ShelfHeight - 80);

        var rightX = _shelf.DividerX + 18;
        var rightW = w - rightX - 34;

        // Category row + search + "I can pay"
        _canPay.Size = _canPay.GetCombinedMinimumSize();
        var payX = rightX + rightW - _canPay.Size.X;
        _canPay.Position = new Vector2(payX, 34).Round();

        if (_narrow && !_searchOpen)
        {
            _search.Visible = false;
            _searchToggle.Visible = true;
            _searchToggle.Size = new Vector2(44, 44);
            _searchToggle.Position = new Vector2(payX - 10 - 44, 35).Round();
        }
        else
        {
            _searchToggle.Visible = false;
            _search.Visible = true;
            var sw = _narrow ? 200f : 196f;
            _search.Size = new Vector2(sw, 44);
            _search.Position = new Vector2(payX - 12 - sw, 35).Round();
        }

        _catBar.Position = new Vector2(rightX, 32).Round();
        _catBar.Size = _catBar.GetCombinedMinimumSize();

        // Tiles row
        var stripY = _narrow ? 98f : 94f;
        _tileBar.Position = new Vector2(rightX, stripY).Round();
        _tileBar.Size = new Vector2(rightW, TileHeight);

        var arrowRoom = 54f;
        var nextPerPage = Math.Max(1, (int)Math.Floor((rightW - arrowRoom + TileGap) / (TileWidth + TileGap)));
        if (nextPerPage != _perPage)
        {
            _perPage = nextPerPage;
            RenderPage();
        }
    }

    // ---- Toasts ------------------------------------------------------------------------------

    public void Toast(string text)
    {
        if (_toasts == null || string.IsNullOrWhiteSpace(text)) return;
        foreach (var child in _toasts.GetChildren().OfType<Caption>())
            if (child.GetMeta("text", "").AsString() == text) return;
        var panel = new Caption(22, 11) { SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        panel.SetMeta("text", text);
        var label = Kit.Words(text, 20, 620, Kit.Cream);
        if (Kit.WidthOf(label) > 600) label = Kit.Words(text, 20, 620, Kit.Cream, wrap: true, most: 600);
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

    // ---- Custom shelf parts (all drawn with Kit) ---------------------------------------------

    sealed partial class ShelfSurface : Control
    {
        public float DividerX { get; set; } = 622;

        public ShelfSurface()
        {
            MouseFilter = MouseFilterEnum.Stop;
            TextureFilter = TextureFilterEnum.Linear;
        }

        public override void _Draw()
        {
            Kit.Draw(this, "paper/shelf", new Rect2(Vector2.Zero, Size));
            // Vertical dashed seam separating "The house" from Furniture (s6.jpg).
            for (var y = 38f; y < Size.Y - 14f; y += 10f)
                DrawLine(new Vector2(DividerX, y), new Vector2(DividerX, Math.Min(y + 5.5f, Size.Y - 14f)), Kit.Seam, 2f);
        }
    }

    sealed partial class HousePartTile : KitButton
    {
        readonly TextureRect icon;
        readonly Label nameLabel, priceLabel;
        float width = 110;

        public HousePartTile(HousePart part, Action pressed)
        {
            Tip = $"{part.Label} ({part.PriceText})";
            icon = Kit.Icon(part.Icon, 30, Kit.Ink);
            nameLabel = Kit.Words(part.Label, 18, 700, Kit.Ink);
            priceLabel = Kit.Words(part.PriceText, 18, 540, Kit.Soft);
            Face.AddChild(icon);
            Face.AddChild(nameLabel);
            Face.AddChild(priceLabel);
            Pressed += pressed;
        }

        public HousePartTile() : this(Cards.HouseParts[0], () => { }) { }

        public void SetTileWidth(float w)
        {
            width = w;
            UpdateMinimumSize();
            Settle();
        }

        public override Vector2 _GetMinimumSize() => new(width, 110);

        protected override void Settle()
        {
            base.Settle();
            icon.Position = new Vector2(4, 8);
            icon.Size = new Vector2(30, 30);
            nameLabel.Position = new Vector2(4, 44);
            nameLabel.Size = new Vector2(Size.X - 8, 24);
            priceLabel.Position = new Vector2(4, 68);
            priceLabel.Size = new Vector2(Size.X - 8, 24);
        }

        protected override void Shadow(CanvasItem on) { }

        protected override void Cloth(CanvasItem on)
        {
            if (On)
            {
                on.DrawRect(new Rect2(Vector2.Zero, Size), new Color(Kit.Butter, 0.45f));
                DrawDashedRect(on, new Rect2(1, 1, Size.X - 2, Size.Y - 2), Kit.Ink, 2f);
            }
            else if (IsHovered())
            {
                on.DrawRect(new Rect2(Vector2.Zero, Size), new Color(Kit.BarPaper, 0.45f));
            }
        }
    }

    sealed partial class CategoryTab : KitButton
    {
        readonly TextureRect icon;
        readonly Label label;
        bool narrow;

        public CategoryTab(string text, string iconName, Action pressed)
        {
            Tip = text;
            icon = Kit.Icon(iconName, 20, Kit.Ink);
            label = Kit.Words(text, 19, 680, Kit.Ink);
            Face.AddChild(icon);
            Face.AddChild(label);
            Pressed += pressed;
        }

        public CategoryTab() : this("Seats", "armchair", () => { }) { }

        public void SetNarrow(bool isNarrow)
        {
            if (narrow == isNarrow) return;
            narrow = isNarrow;
            label.ThemeTypeVariation = Kit.Style(18, 660);
            label.HorizontalAlignment = narrow ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            UpdateMinimumSize();
            Settle();
        }

        public override Vector2 _GetMinimumSize()
        {
            var lw = label.GetCombinedMinimumSize().X;
            return narrow ? new Vector2(Mathf.Max(64, lw + 12), 54) : new Vector2(lw + 44, 44);
        }

        protected override void Settle()
        {
            base.Settle();
            if (narrow)
            {
                icon.Position = new Vector2((Size.X - 22) / 2, 5);
                icon.Size = new Vector2(22, 22);
                label.Position = new Vector2(0, 28);
                label.Size = new Vector2(Size.X, 22);
            }
            else
            {
                icon.Position = new Vector2(10, (Size.Y - 20) / 2);
                icon.Size = new Vector2(20, 20);
                label.Position = new Vector2(35, 0);
                label.Size = new Vector2(Size.X - 42, Size.Y);
            }
        }

        protected override void Restyle()
        {
            var c = On ? Kit.Cream : Kit.Ink;
            icon.SelfModulate = c;
            label.AddThemeColorOverride("font_color", c);
        }

        protected override void Shadow(CanvasItem on) { }

        protected override void Cloth(CanvasItem on)
        {
            if (On) on.DrawRect(new Rect2(Vector2.Zero, Size), Kit.Plum);
            else if (IsHovered()) on.DrawRect(new Rect2(Vector2.Zero, Size), new Color(Kit.BarPaper, 0.55f));
        }
    }

    sealed partial class SearchToggle : KitButton
    {
        readonly TextureRect icon;

        public SearchToggle(Action pressed)
        {
            icon = Kit.Icon("magnifying-glass", 22, Kit.Ink);
            Face.AddChild(icon);
            Pressed += pressed;
        }

        public SearchToggle() : this(() => { }) { }

        public override Vector2 _GetMinimumSize() => new(44, 44);

        protected override void Settle()
        {
            base.Settle();
            icon.Position = (Size - new Vector2(22, 22)) / 2;
            icon.Size = new Vector2(22, 22);
        }

        protected override void Shadow(CanvasItem on) { }

        protected override void Cloth(CanvasItem on)
        {
            on.DrawRect(new Rect2(Vector2.Zero, Size), Color.FromHtml("#fbf0d8"));
            on.DrawRect(new Rect2(0, Size.Y - 3, Size.X, 3), Color.FromHtml("#8a5a3a"));
        }
    }

    sealed partial class ShelfTile : KitButton
    {
        readonly Card card;
        readonly TextureRect picture;
        readonly Label nameLabel, shortLabel, priceLabel;
        bool tooDear;

        public ShelfTile(Card card, double money, Action pressed)
        {
            this.card = card;
            var priceNote = card.Price > 0 ? $" · {card.Price:0} marks" : "";
            Tip = card.Label + priceNote;
            picture = new TextureRect
            {
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            Face.AddChild(picture);

            priceLabel = Kit.Words(card.Price > 0 ? $"{card.Price:0}" : "", 18, 760, Kit.Ink, figures: true);
            priceLabel.HorizontalAlignment = HorizontalAlignment.Center;
            priceLabel.Visible = card.Price > 0;
            Face.AddChild(priceLabel);

            nameLabel = Kit.Words(card.Label, 18, 660, Kit.Ink, most: TileWidth - 10);
            nameLabel.HorizontalAlignment = HorizontalAlignment.Center;
            Face.AddChild(nameLabel);

            shortLabel = Kit.Words("", 18, 680, Kit.LowInk, figures: true);
            shortLabel.HorizontalAlignment = HorizontalAlignment.Center;
            shortLabel.Visible = false;
            Face.AddChild(shortLabel);

            UpdateAfford(money);
            Pressed += pressed;
        }

        public ShelfTile() : this(new Card(), 0, () => { }) { }

        public void SetPicture(Texture2D tex) => picture.Texture = tex;

        public void UpdateAfford(double money)
        {
            tooDear = card.Price > 0 && card.Price > money;
            picture.Modulate = new Color(1, 1, 1, tooDear ? 0.62f : 1f);
            shortLabel.Visible = tooDear;
            if (tooDear) shortLabel.Text = $"× {Math.Ceiling(card.Price - money):0} short";
        }

        public override Vector2 _GetMinimumSize() => new(TileWidth, TileHeight);

        protected override void Settle()
        {
            base.Settle();
            picture.Position = new Vector2(12, 10);
            picture.Size = new Vector2(128, 120);
            if (priceLabel.Visible)
            {
                var tw = Mathf.Max(54, priceLabel.GetCombinedMinimumSize().X + 34);
                priceLabel.Position = new Vector2(TileWidth - tw + 24, 1);
                priceLabel.Size = new Vector2(tw - 28, 32);
            }
            nameLabel.Position = new Vector2(4, 144);
            nameLabel.Size = new Vector2(TileWidth - 8, 24);
            shortLabel.Position = new Vector2(4, 170);
            shortLabel.Size = new Vector2(TileWidth - 8, 24);
        }

        protected override void Shadow(CanvasItem on) { }

        protected override void Cloth(CanvasItem on)
        {
            if (On)
            {
                on.DrawRect(new Rect2(Vector2.Zero, Size), Kit.BarPaper);
                DrawDashedRect(on, new Rect2(1.5f, 1.5f, Size.X - 3, Size.Y - 3), Kit.Ink, 2f);
            }
            else if (IsHovered())
            {
                on.DrawRect(new Rect2(Vector2.Zero, Size), new Color(Kit.BarPaper, 0.45f));
            }
            // Dark plum furniture ground (s6.jpg / ASSETS.md: paper/furniture_ground)
            on.DrawTextureRect(Kit.Picture("paper/furniture_ground"), new Rect2(3, 3, 146, 134), false);
            if (priceLabel.Visible)
            {
                var tw = Mathf.Max(54, priceLabel.GetCombinedMinimumSize().X + 34);
                Kit.Draw(on, "paper/tag", new Rect2(TileWidth - tw, 0, tw, 34), Kit.BarPaper);
            }
        }
    }

    sealed partial class SwatchButton : KitButton
    {
        readonly Color? tone;

        public SwatchButton(Color? tone, string tip, bool active, Action pressed)
        {
            this.tone = tone;
            Tip = tip;
            On = active;
            Pressed += pressed;
        }

        public SwatchButton() : this(Kit.Undyed, "", false, () => { }) { }

        public override Vector2 _GetMinimumSize() => new(44, 44);
        protected override void Shadow(CanvasItem on) => on.DrawRect(new Rect2(1, 3, Size.X, Size.Y), Kit.Under);

        protected override void Cloth(CanvasItem on)
        {
            var r = new Rect2(Vector2.Zero, Size);
            var fill = tone ?? Kit.BarPaper;
            on.DrawRect(r, fill);
            // Subtle woven diagonal lines like s6.jpg swatches
            var line = new Color(Kit.On(fill), 0.14f);
            for (var i = -44f; i < 88f; i += 8f)
                on.DrawLine(new Vector2(Mathf.Max(0, i), Mathf.Max(0, -i)), new Vector2(Mathf.Min(44, i + 44), Mathf.Min(44, 44 - i)), line, 1.5f);
            var rim = On ? Kit.Butter : Kit.Cream;
            var w = On ? 3.5f : 2f;
            on.DrawRect(r.Grow(-w / 2), rim, false, w);
        }
    }

    static void DrawDashedRect(CanvasItem on, Rect2 rect, Color color, float width)
    {
        void Line(Vector2 a, Vector2 b)
        {
            var len = a.DistanceTo(b);
            var dir = (b - a) / Math.Max(1f, len);
            for (var d = 0f; d < len; d += 10f)
                on.DrawLine(a + dir * d, a + dir * Math.Min(d + 6f, len), color, width);
        }
        var tl = rect.Position;
        var tr = new Vector2(rect.End.X, rect.Position.Y);
        var br = rect.End;
        var bl = new Vector2(rect.Position.X, rect.End.Y);
        Line(tl, tr); Line(tr, br); Line(br, bl); Line(bl, tl);
    }
}
