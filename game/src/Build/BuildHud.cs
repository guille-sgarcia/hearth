using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Hearth.Core.Building;
using Hearth.Hud;
using static Hearth.Hud.HudParts;

namespace Hearth.Build;

/// <summary>
/// Build mode's screen (the <c>.build-mode</c> section of build-mode.ts), in the HUD's theme
/// (<c>ui/hearth.theme</c>): a top bar with the hands, undo and redo, the story, the walls and
/// the plan camera, the purse and what this visit has cost, and Done and Cancel; a hint line; the
/// catalogue along the bottom (categories and picture cards); the tooltip that rides the pointer
/// with the ghost's price and the core's reasons; and toasts.
/// </summary>
public partial class BuildHud : CanvasLayer
{
    const float DesignHeight = 900f;

    readonly BuildMode _mode;
    Control _frame = null!;
    PanelContainer _bar = null!;
    readonly Dictionary<string, Button> _hands = new();
    Button _undo = null!, _redo = null!, _walls = null!, _camera = null!;
    Label _story = null!, _purse = null!, _spent = null!, _hint = null!, _home = null!;
    PanelContainer _pieceBar = null!;
    Label _pieceLabel = null!;
    HBoxContainer _swatches = null!;
    HBoxContainer _row = null!, _view = null!, _second = null!;
    string? _swatchKey;
    ColorRect _swatch = null!;
    PanelContainer _catalog = null!;
    Label _checklist = null!;
    Button _starter = null!;
    readonly Dictionary<string, Button> _cats = new();
    HFlowContainer _cards = null!;
    LineEdit _search = null!, _budget = null!;
    readonly Dictionary<string, Button> _cardButtons = new();
    PanelContainer _tip = null!;
    Label _tipLabel = null!;
    VBoxContainer _toasts = null!;
    Thumbs _thumbs = null!;
    float _scale = 1;

    public BuildHud(BuildMode mode) => _mode = mode;

    public Thumbs Pictures => _thumbs;
    /// <summary>The catalogue's scroller (scripted stills scroll it).</summary>
    public ScrollContainer? CardScroll { get; private set; }

    public override void _Ready()
    {
        Layer = 12;
        _thumbs = new Thumbs { Name = "Thumbs" };
        AddChild(_thumbs);
        _frame = new Control { Name = "Frame", MouseFilter = Control.MouseFilterEnum.Ignore, Theme = BuildTheme.Get() };
        AddChild(_frame);
        BuildBar();
        BuildCatalog();
        BuildPieceBar();
        _tip = Make<PanelContainer>("BuildTip", "Tip");
        _tip.MouseFilter = Control.MouseFilterEnum.Ignore;
        _tipLabel = Text("BuildTipLabel");
        _tip.AddChild(_tipLabel);
        _tip.Visible = false;
        _frame.AddChild(_tip);
        _toasts = Column(6);
        _toasts.Name = "Toasts";
        _frame.AddChild(_toasts);
        GetViewport().SizeChanged += Relayout;
        Relayout();
        ShowCategory(_mode.Category);
        Paint();
    }

    void Relayout()
    {
        if (_frame == null) return;
        var size = GetViewport().GetVisibleRect().Size;
        _scale = Mathf.Max(1f, size.Y / DesignHeight);
        _scale = Mathf.Min(_scale, Mathf.Max(0.75f, size.X / 1180f));
        Scale = new Vector2(_scale, _scale);
        _frame.Position = Vector2.Zero;
        _frame.Size = size / _scale;
        var w = _frame.Size.X;
        _bar.Position = new Vector2(14, 12);
        _bar.Size = new Vector2(w - 28, 0);
        FitBar(w - 28);
        _catalog.Position = new Vector2(14, _frame.Size.Y - 252);
        _catalog.Size = new Vector2(w - 28, 240);
        _pieceBar.Position = new Vector2(14, _frame.Size.Y - 252 - 58);
        _toasts.Position = new Vector2(w / 2 - 160, Mathf.Max(96, 12 + _bar.GetCombinedMinimumSize().Y + 12));
        _toasts.Size = new Vector2(320, 0);
    }

    // ---- Top bar -----------------------------------------------------------------------------

    void BuildBar()
    {
        _bar = Make<PanelContainer>("BuildBar", "Bar");
        _frame.AddChild(_bar);
        var column = Column(4);
        _bar.AddChild(column);
        var row = Row(6);
        row.Alignment = BoxContainer.AlignmentMode.Begin;
        column.AddChild(row);
        var brand = Text("PanelTitle", "Build");
        brand.CustomMinimumSize = new Vector2(70, 0);
        row.AddChild(brand);
        foreach (var hand in Cards.Hands)
        {
            var id = hand.Id;
            var button = Button("BuildTool", hand.Label, () => _mode.Choose(id), hand.Keys, toggle: true);
            button.Over(id switch
            {
                "move" => "arrows-out-cardinal", "wall" => "line-segment", "room" => "rectangle-dashed", "sample" => "eyedropper",
                "finish" => "paint-roller", "clear" => "eraser", _ => "arrow-clockwise",
            }, 18);
            button.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            _hands[id] = button;
            row.AddChild(button);
        }
        _swatch = new ColorRect { CustomMinimumSize = new Vector2(22, 22), Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore, TooltipText = "Sampled finish" };
        row.AddChild(_swatch);
        // Undo, the story and the walls: on the tools' line when the window is wide enough, else on a
        // second line under it (FitBar), so Cancel and Done never run off the edge.
        _view = Row(6);
        _view.AddChild(Gap());
        _undo = Button("BuildTool", "Undo", _mode.Undo, "Undo (Ctrl/Cmd+Z)").Over("arrow-u-up-left", 18);
        _redo = Button("BuildTool", "Redo", _mode.Redo, "Redo (Y)").Over("arrow-u-up-right", 18);
        _view.AddChild(_undo);
        _view.AddChild(_redo);
        _view.AddChild(Gap());
        _view.AddChild(IconButton("BuildTool", "caret-down", _mode.StoryDown, "Story down (Page Down)"));
        _story = Text("BuildStory", "Ground");
        _story.CustomMinimumSize = new Vector2(64, 0);
        _story.HorizontalAlignment = HorizontalAlignment.Center;
        _view.AddChild(_story);
        _view.AddChild(IconButton("BuildTool", "caret-up", _mode.StoryUp, "Story up (Page Up)"));
        _walls = Button("BuildTool", "Cut", _mode.CycleWalls, "Walls: cut, open, up (H)").Over("wall", 18);
        _camera = Button("BuildTool", "Plan", _mode.ToggleCamera, "Plan camera (T)", toggle: true).Over("blueprint", 18);
        foreach (var b in new[] { _undo, _redo, _walls, _camera }) b.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        _view.AddChild(_walls);
        _view.AddChild(_camera);
        row.AddChild(_view);
        _row = row;
        _second = Row(6);
        _second.Visible = false;
        column.AddChild(_second);
        var spring = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddChild(spring);
        var purse = Column(0);
        _purse = Text("PurseLabel", "0 marks");
        _purse.HorizontalAlignment = HorizontalAlignment.Right;
        _spent = Text("MetaLabel", "");
        _spent.HorizontalAlignment = HorizontalAlignment.Right;
        purse.AddChild(_purse);
        purse.AddChild(_spent);
        _home = Text("MetaLabel", "");
        _home.HorizontalAlignment = HorizontalAlignment.Right;
        _home.TooltipText = "How the rooms feel to the people who live here (−5 to +5): light, size, decor, a window";
        _home.MouseFilter = Control.MouseFilterEnum.Stop;
        purse.AddChild(_home);
        row.AddChild(purse);
        row.AddChild(Gap());
        foreach (var end in new[] { Button("SheetButton", "Cancel", _mode.Cancel, "Put the house and the purse back"), Button("BuildDone", "Done", _mode.Done, "Keep the changes") })
        {
            end.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            row.AddChild(end);
        }
        _hint = Text("NoteLabel", "");
        var status = Row(12);
        column.AddChild(status);
        _hint.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _hint.ClipText = true;
        status.AddChild(_hint);
        _checklist = Text("SectionLabel");
        status.AddChild(_checklist);
        _starter = Button("PrimaryButton", $"Starter cottage · {Hearth.Core.Sim.StarterHome.Price}", _mode.BuildStarter,
            "Build a two-bed cottage with a bathroom and fridge on this clear plot");
        status.AddChild(_starter);
    }

    /// <summary>Moves undo, the story and the walls to a second line when the top bar is too narrow for one.</summary>
    void FitBar(float width)
    {
        if (_view.GetParent() == _second)
        {
            _second.RemoveChild(_view);
            _row.AddChild(_view);
            _row.MoveChild(_view, _swatch.GetIndex() + 1);
        }
        var pad = _bar.GetThemeStylebox("panel") is { } box ? box.ContentMarginLeft + box.ContentMarginRight : 0;
        var one = _row.GetCombinedMinimumSize().X + pad <= width;
        if (!one)
        {
            _row.RemoveChild(_view);
            _second.AddChild(_view);
        }
        _second.Visible = !one;
        _bar.Size = new Vector2(width, 0);
    }

    static Control Gap() => new() { CustomMinimumSize = new Vector2(10, 0), MouseFilter = Control.MouseFilterEnum.Ignore };

    // ---- The selected piece ------------------------------------------------------------------

    /// <summary>Over the catalogue: the piece in hand, its decor value, and the swatches it can wear.</summary>
    void BuildPieceBar()
    {
        _pieceBar = Make<PanelContainer>("BuildBar", "PieceBar");
        _pieceBar.Visible = false;
        _frame.AddChild(_pieceBar);
        var row = Row(6);
        _pieceBar.AddChild(row);
        _pieceLabel = Text("BuildStory", "");
        row.AddChild(_pieceLabel);
        _swatches = Row(4);
        row.AddChild(_swatches);
    }

    void PaintPiece()
    {
        var piece = _mode.Active ? _mode.SelectedPiece : null;
        _pieceBar.Visible = piece != null;
        if (piece == null)
        {
            _swatchKey = null;
            return;
        }
        var key = $"{piece.Id}:{piece.Finish}";
        if (key == _swatchKey) return;
        _swatchKey = key;
        var entry = Catalog.EntryOf(piece);
        _pieceLabel.Text = $"{Hearth.Core.Sim.Builtins.ById(piece.Builtin)?.Label ?? entry?.Label ?? piece.Kind} · decor {BuildMode.DecorOf(piece):0.#}";
        Clear(_swatches);
        var swatches = BuildMode.PieceSwatches(piece);
        if (swatches.Count > 0 || piece.Finish != null)
        {
            // Its own colours come first; a piece nobody has painted wears them.
            var original = Composed("BuildCard", Text("BuildStory", "Original"), () => _mode.SetFinish(Swatches.ORIGINAL), "The colours it came in");
            original.ToggleMode = true;
            original.SetPressedNoSignal(piece.Finish == null);
            _swatches.AddChild(original);
        }
        foreach (var swatch in swatches)
        {
            var id = swatch.Id;
            var chip = new ColorRect { Color = Color.FromHtml(swatch.Hex), CustomMinimumSize = new Vector2(22, 22), MouseFilter = Control.MouseFilterEnum.Ignore };
            var button = Composed("BuildCard", chip, () => _mode.SetFinish(id), $"{swatch.Label}" + (swatch.Decor > 0 ? $" · decor +{swatch.Decor:0.##}" : ""));
            button.ToggleMode = true;
            button.SetPressedNoSignal(piece.Finish == id);
            _swatches.AddChild(button);
        }
    }

    // ---- Catalogue ---------------------------------------------------------------------------

    void BuildCatalog()
    {
        _catalog = Make<PanelContainer>("Sheet", "Catalog");
        _frame.AddChild(_catalog);
        var row = Row(12);
        _catalog.AddChild(row);
        var cats = Column(3);
        cats.CustomMinimumSize = new Vector2(104, 0);
        row.AddChild(cats);
        foreach (var cat in Cards.Categories)
        {
            var id = cat.Id;
            var button = Button("BuildCategory", cat.Label, () => _mode.ShowCategory(id), null, toggle: true);
            button.With(id switch
            {
                "shell" => "house-line", "walls" => "wall", "openings" => "door", "cover" => "paint-brush-broad",
                "yard" => "tree", "lane" => "storefront", "pieces" => "armchair", _ => "lamp",
            }).Alignment = HorizontalAlignment.Left;
            _cats[id] = button;
            cats.AddChild(button);
        }
        var scroll = CardScroll = new ScrollContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var rack = Column(6);
        rack.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(rack);
        var filters = Row(8);
        rack.AddChild(filters);
        _search = new LineEdit { PlaceholderText = "Search all items", ClearButtonEnabled = true, CustomMinimumSize = new Vector2(244, 32) };
        _budget = new LineEdit { PlaceholderText = "Max marks", ClearButtonEnabled = true, CustomMinimumSize = new Vector2(145, 32) };
        foreach (var field in new[] { _search, _budget })
        {
            field.TextChanged += _ => ShowCategory(_mode.Category);
            field.TextSubmitted += _ => field.ReleaseFocus();
            filters.AddChild(field);
        }
        filters.AddChild(Button("PillButton", "Reset", () =>
        {
            _search.Clear();
            _budget.Clear();
            ShowCategory(_mode.Category);
        }));
        var angle = new LineEdit { PlaceholderText = "Angle °", CustomMinimumSize = new Vector2(100, 32),
            TooltipText = "Enter any angle in degrees for the selected piece or the next placement" };
        void Turn()
        {
            // (22,5 as well as 22.5.)
            if (double.TryParse(angle.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var degrees) && double.IsFinite(degrees)) _mode.Aim(degrees);
            else Toast("Enter an angle in degrees");
            angle.ReleaseFocus();
        }
        angle.TextSubmitted += _ => Turn();
        filters.AddChild(angle);
        filters.AddChild(Button("PillButton", "Turn", Turn));
        scroll.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        rack.AddChild(scroll);
        _cards = new HFlowContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _cards.AddThemeConstantOverride("h_separation", 8);
        _cards.AddThemeConstantOverride("v_separation", 8);
        scroll.AddChild(_cards);
    }

    public void ShowCategory(string id)
    {
        if (_cards == null) return;
        Clear(_cards);
        _cardButtons.Clear();
        _thumbs.ClearRequests();
        if (CardScroll != null) CardScroll.ScrollVertical = 0;
        var cap = int.TryParse(_budget.Text, out var limit) ? limit : double.PositiveInfinity;
        var cards = string.IsNullOrWhiteSpace(_search.Text)
            ? Cards.In(id).Where(c => c.Price <= cap)
            : Catalog.Search(Cards.Shelf.Concat(Cards.Floors).Concat(Cards.WallSkins).Select(c => new ShelfEntry
            {
                Id = c.Id, Label = c.Label, Catalog = c.Catalog, Tool = c.Tool, Price = c.Price, Use = Catalog.EntryOf(c.Kind ?? "", c.Catalog)?.Use,
            }), _search.Text, max: cap).Select(c => Cards.Find(c.Id)!);
        foreach (var card in cards)
        {
            var face = Column(2);
            var picture = new TextureRect
            {
                CustomMinimumSize = new Vector2(112, 77),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            face.AddChild(picture);
            var name = Text("BuildCardLabel", card.Label);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            name.CustomMinimumSize = new Vector2(112, 0);
            name.ClipText = true;
            face.AddChild(name);
            var price = card.Price > 0 ? $" · {card.Price:0} marks" + (card.Tool is "wall" or "roof" ? " a metre" : card.Tool == "slab" ? " a square" : "") : "";
            var button = Composed("BuildCard", face, () => _mode.Choose(card.Id), card.Label + price);
            button.ToggleMode = true;
            _cardButtons[card.Id] = button;
            _cards.AddChild(button);
            _thumbs.Request(card, (texture) =>
            {
                if (!GodotObject.IsInstanceValid(picture)) return;
                if (texture != null) picture.Texture = texture;
                else if (!Catalog.ShownWithoutPicture(card.Id)) button.Visible = false;
            });
        }
        if (_cardButtons.Count == 0) _cards.AddChild(Text("BuildCardLabel", "No matches. Try another name or price."));
        Paint();
    }

    // ---- Paint -------------------------------------------------------------------------------

    public void Paint()
    {
        if (_bar == null || !_mode.Active && !Visible) return;
        var armed = _mode.Hand == "place" ? _mode.Tool?.Id : _mode.Hand;
        foreach (var (id, button) in _hands) button.SetPressedNoSignal(id == armed);
        foreach (var (id, button) in _cats) button.SetPressedNoSignal(id == _mode.Category);
        foreach (var (id, button) in _cardButtons) button.SetPressedNoSignal(_mode.Hand == "place" && _mode.Tool?.Id == id);
        _walls.Text = _mode.Walls == "up" ? "Walls" : _mode.Walls == "down" ? "Open" : "Cut";
        _camera.SetPressedNoSignal(_mode.Camera.TopDown);
        _story.Text = _mode.Level == 0 ? "Ground" : _mode.Level == 1 ? "Second" : "Third";
        if (_mode.Active)
        {
            _undo.Disabled = !_mode.CanUndo;
            _redo.Disabled = !_mode.CanRedo;
            _purse.Text = $"{_mode.Money:0} marks";
            var spent = _mode.Spent;
            _spent.Text = spent > 0.5 ? $"−{spent:0} this visit" : spent < -0.5 ? $"+{-spent:0} back this visit" : "Nothing spent yet";
        }
        if (_mode.Active) _home.Text = _mode.HomeLine();
        _checklist.Visible = _mode.Active && _mode.Checklist != null;
        _starter.Visible = _checklist.Visible && Hearth.Core.Sim.StarterHome.Available(_mode.Session.Model);
        if (_checklist.Visible && _mode.Checklist is { } check)
        {
            string Item(bool done, string label) => done ? label : $"Need {label.ToLowerInvariant()}";
            _checklist.Text = (check.Ready && check.Wash && check.Dining && check.Beds >= check.Residents ? "Complete   ·   " : "") +
                string.Join("   ·   ", Item(check.Door, "Door"), check.BedLabel, Item(check.Food, "Food"), Item(check.Dining, "Somewhere to eat"),
                    Item(check.Toilet, "Toilet"), Item(check.Wash, "Wash"), $"{check.Total:0} incl. land");
        }
        PaintPiece();
        _swatch.Visible = _mode.SampleColor != null;
        if (_mode.SampleColor is { } c) _swatch.Color = c;
        _hint.Text = _mode.Hint(_mode.Tool);
    }

    // ---- Tooltip and toasts ------------------------------------------------------------------

    string? _tipText;

    /// <summary>Show the pointer's tooltip (null hides it). Not ok draws it in the warning tone.</summary>
    public void Tip(string? text, bool ok)
    {
        _tipText = text;
        if (_tip == null) return;
        _tip.Visible = !string.IsNullOrEmpty(text);
        if (text == null) return;
        _tipLabel.Text = text;
        _tip.ThemeTypeVariation = ok ? "BuildTip" : "BuildTipBad";
        _tip.ResetSize();
    }

    public string? TipText => _tipText;

    /// <summary>Keep the tooltip beside the pointer (in screen pixels), inside the window.</summary>
    public void Track(Vector2 mouse)
    {
        if (_tip == null || !_tip.Visible) return;
        var at = mouse / _scale + new Vector2(18, 16);
        var size = _tip.Size;
        at.X = Mathf.Min(at.X, _frame.Size.X - size.X - 6);
        at.Y = Mathf.Min(at.Y, _frame.Size.Y - size.Y - 6);
        _tip.Position = at;
    }

    public void Toast(string text)
    {
        if (_toasts == null || string.IsNullOrWhiteSpace(text)) return;
        var panel = Make<PanelContainer>("ToastPanel");
        panel.MouseFilter = Control.MouseFilterEnum.Ignore;
        var label = Text("ToastLabel", text);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        panel.AddChild(label);
        _toasts.AddChild(panel);
        while (_toasts.GetChildCount() > 3) _toasts.GetChild(0).Free();
        if (!panel.IsInsideTree()) return;
        var tween = panel.CreateTween();
        tween.TweenInterval(2.2);
        tween.TweenProperty(panel, "modulate:a", 0f, 0.4f);
        tween.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(panel)) panel.QueueFree(); }));
    }

    /// <summary>The toasts showing now (for scripted checks).</summary>
    public IEnumerable<string> Toasts => _toasts.GetChildren().OfType<PanelContainer>().Select((p) => p.GetChild<Label>(0).Text);
}

/// <summary>
/// The HUD theme with build mode's few additions (its bar, tool and category buttons, picture cards,
/// the Done button and the pointer tooltip), made at run time from <see cref="HudTheme"/> so
/// <c>ui/hearth.theme</c> stays the HUD's own.
/// </summary>
public static class BuildTheme
{
    static Theme? _theme;

    public static Theme Get()
    {
        if (_theme != null) return _theme;
        var t = (Theme)HudTheme.Get().Duplicate(true);
        var ink = HudTheme.Ink;
        var cream = HudTheme.Cream;
        var green = HudTheme.Green;
        StyleBoxFlat Box(Color bg, int radius, float padX, float padY, Color? border = null, float shadow = 0)
        {
            var box = new StyleBoxFlat { BgColor = bg, AntiAliasing = true, CornerDetail = 10 };
            box.SetCornerRadiusAll(radius);
            box.ContentMarginLeft = box.ContentMarginRight = padX;
            box.ContentMarginTop = box.ContentMarginBottom = padY;
            if (border is { } b)
            {
                box.BorderColor = b;
                box.SetBorderWidthAll(1);
            }
            if (shadow > 0)
            {
                box.ShadowColor = new Color(14 / 255f, 24 / 255f, 32 / 255f, shadow);
                box.ShadowSize = 16;
                box.ShadowOffset = new Vector2(0, 6);
            }
            return box;
        }
        void Kind(string type, string baseType, Color normal, Color hover, Color on, Color text, Color onText, int radius, float padX, float padY, int size, bool bold = true, Color? border = null)
        {
            t.SetTypeVariation(type, baseType);
            t.SetFont("font", type, HudTheme.Face(false, bold ? 650 : 560));
            t.SetFontSize("font_size", type, size);
            t.SetStylebox("normal", type, Box(normal, radius, padX, padY, border));
            t.SetStylebox("hover", type, Box(hover, radius, padX, padY, border));
            t.SetStylebox("pressed", type, Box(on, radius, padX, padY, border));
            t.SetStylebox("hover_pressed", type, Box(on.Lightened(0.08f), radius, padX, padY, border));
            t.SetStylebox("disabled", type, Box(new Color(normal, normal.A * 0.5f), radius, padX, padY, border));
            var focus = Box(Colors.Transparent, radius + 2, 0, 0, green);
            focus.DrawCenter = false;
            t.SetStylebox("focus", type, focus);
            t.SetColor("font_color", type, text);
            t.SetColor("font_hover_color", type, ink);
            t.SetColor("font_focus_color", type, text);
            t.SetColor("font_pressed_color", type, onText);
            t.SetColor("font_hover_pressed_color", type, onText);
            t.SetColor("font_disabled_color", type, new Color(text, 0.35f));
            foreach (var (state, tone) in new[] { ("normal", text), ("focus", text), ("hover", ink), ("pressed", onText), ("hover_pressed", onText), ("disabled", new Color(text, 0.35f)) })
                t.SetColor($"icon_{state}_color", type, tone);
            t.SetConstant("icon_max_width", type, size + 4);
            t.SetConstant("h_separation", type, 8);
        }
        t.SetStylebox("panel", "PopupPanel", Box(HudTheme.Paper, 15, 20, 17, HudTheme.InkA(0.15f)));
        t.SetTypeVariation("BuildBar", "PanelContainer");
        t.SetStylebox("panel", "BuildBar", Box(new Color(HudTheme.Paper, 0.97f), 18, 14, 9, HudTheme.InkA(0.08f), 0.16f));
        Kind("BuildTool", "Button", Colors.Transparent, HudTheme.InkA(0.07f), green, HudTheme.InkA(0.78f), cream, 8, 10, 6, 12);
        Kind("BuildCategory", "Button", Colors.Transparent, HudTheme.InkA(0.07f), ink, HudTheme.InkA(0.72f), cream, 10, 10, 4, 13, bold: false);
        Kind("BuildCard", "Button", new Color(1, 1, 1, 0.5f), new Color(1, 1, 1, 0.9f), new Color(green, 0.16f), ink, ink, 12, 5, 5, 11, border: HudTheme.InkA(0.1f));
        t.SetStylebox("pressed", "BuildCard", Box(new Color(green, 0.16f), 12, 5, 5, green));
        t.SetStylebox("hover_pressed", "BuildCard", Box(new Color(green, 0.22f), 12, 5, 5, green));
        Kind("BuildDone", "Button", green, green.Lightened(0.1f), green.Darkened(0.1f), cream, cream, 8, 16, 6, 13);
        t.SetColor("font_hover_color", "BuildDone", cream);
        t.SetTypeVariation("BuildCardLabel", "Label");
        t.SetFont("font", "BuildCardLabel", HudTheme.Face(false, 560));
        t.SetFontSize("font_size", "BuildCardLabel", 11);
        t.SetColor("font_color", "BuildCardLabel", ink);
        t.SetTypeVariation("BuildStory", "Label");
        t.SetFont("font", "BuildStory", HudTheme.Face(true, 700));
        t.SetFontSize("font_size", "BuildStory", 15);
        t.SetColor("font_color", "BuildStory", ink);
        t.SetTypeVariation("BuildTip", "PanelContainer");
        t.SetStylebox("panel", "BuildTip", Box(new Color(14 / 255f, 24 / 255f, 32 / 255f, 0.9f), 8, 10, 6, new Color(0.36f, 0.78f, 0.5f, 0.9f), 0.2f));
        t.SetTypeVariation("BuildTipBad", "PanelContainer");
        t.SetStylebox("panel", "BuildTipBad", Box(new Color(60 / 255f, 22 / 255f, 18 / 255f, 0.92f), 8, 10, 6, new Color(0.92f, 0.36f, 0.26f, 0.95f), 0.2f));
        t.SetTypeVariation("BuildTipLabel", "Label");
        t.SetFont("font", "BuildTipLabel", HudTheme.Face(false, 560));
        t.SetFontSize("font_size", "BuildTipLabel", 13);
        t.SetColor("font_color", "BuildTipLabel", cream);
        _theme = t;
        return t;
    }
}
