using System;
using System.Collections.Generic;
using Godot;
using Hearth.Hud.Glass;

namespace Hearth.Build;

/// <summary>
/// Left zone of Build mode's Sims-4 bottom glass shelf: an interactive drawing of a cottage
/// (press the roof, wall, door, window, room, stair, foundation, fence, path or paint) and a
/// switchable floor-plan drawing of rooms (Living, Kitchen, Bedroom, Bath, Study, Garden).
/// Uses plain light surfaces with a single clean edge so only the outer shelf samples the scene.
/// </summary>
public sealed partial class BuildDiagram : VBoxContainer
{
    static readonly StyleBoxFlat WellStyle = FlatBox(Color.FromHtml("#eaf2f9"), new Color(Kit.Ink, 0.14f), 14, 1);
    static readonly StyleBoxFlat ChipRest = FlatBox(new Color(Colors.White, 0.92f), new Color(Kit.Ink, 0.15f), 11, 1);
    static readonly StyleBoxFlat ChipHover = FlatBox(Color.FromHtml("#f0f7ff"), new Color(Kit.IconInk, 0.35f), 11, 1);
    static readonly StyleBoxFlat ChipChosen = FlatBox(Color.FromHtml("#bdf2a3"), Color.FromHtml("#3c9c3a"), 11, 2);

    static StyleBoxFlat FlatBox(Color bg, Color border, int radius, int borderW)
    {
        var box = new StyleBoxFlat { BgColor = bg, BorderColor = border, AntiAliasingSize = 0.7f };
        box.SetCornerRadiusAll(radius);
        box.SetBorderWidthAll(borderW);
        return box;
    }

    readonly Action<HousePart> _pickHouse;
    readonly Action<string> _pickCategory;
    readonly DiagramTab _houseTab, _roomsTab;
    readonly Control _houseStage, _roomsStage;
    readonly Label _caption;
    readonly Dictionary<string, DiagramSpot> _houseSpots = new();
    readonly Dictionary<string, RoomSpot> _roomSpots = new();

    string _activeHouse = "";
    string _activeCat = "seats";
    string _hoverText = "";

    public BuildDiagram(Action<HousePart> pickHouse, Action<string> pickCategory)
    {
        _pickHouse = pickHouse;
        _pickCategory = pickCategory;
        Name = "BuildDiagram";
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 5);

        // Plain-surface mode switch: House structure vs. Objects by Room (no double-blur inside shelf)
        var tabRow = Kit.Row(6);
        tabRow.Name = "DiagramMode";
        _houseTab = new DiagramTab("House", () => SwitchTab(false)) { Name = "House", On = true };
        _roomsTab = new DiagramTab("Rooms", () => SwitchTab(true)) { Name = "Rooms", On = false };
        tabRow.AddChild(_houseTab);
        tabRow.AddChild(_roomsTab);
        AddChild(tabRow);

        // Recessed plain light-surface drawing canvas (no Pane.Material)
        var frame = new PanelContainer
        {
            Name = "DiagramCanvas",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(236, 118),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        frame.AddThemeStyleboxOverride("panel", WellStyle);

        var stageHost = new Control
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        frame.AddChild(stageHost);

        _houseStage = new Control { Name = "HouseDrawing", MouseFilter = MouseFilterEnum.Ignore };
        _houseStage.SetAnchorsPreset(LayoutPreset.FullRect);
        stageHost.AddChild(_houseStage);

        _roomsStage = new Control { Name = "RoomsDrawing", MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        _roomsStage.SetAnchorsPreset(LayoutPreset.FullRect);
        stageHost.AddChild(_roomsStage);

        AddChild(frame);

        // Subtitle strip showing hovered or active part + price
        _caption = Kit.Words("Press a house part", 18, 600, Kit.Soft);
        _caption.HorizontalAlignment = HorizontalAlignment.Center;
        _caption.ClipText = true;
        _caption.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        AddChild(_caption);

        BuildHouseHotspots();
        BuildRoomHotspots();
        stageHost.Resized += LayoutStages;
    }

    public BuildDiagram() : this(_ => { }, _ => { }) { }

    public void SwitchTab(bool rooms)
    {
        _houseTab.On = !rooms;
        _roomsTab.On = rooms;
        _houseStage.Visible = !rooms;
        _roomsStage.Visible = rooms;
        UpdateCaption();
    }

    /// <summary>Synchronize active highlight state from <see cref="BuildHud.Paint"/>.</summary>
    public void Sync(string activeHousePart, string activeCategory, string? armedToolId)
    {
        _activeHouse = activeHousePart;
        _activeCat = activeCategory;
        foreach (var (id, spot) in _houseSpots)
            spot.On = activeHousePart == id || armedToolId == id;
        foreach (var (catId, spot) in _roomSpots)
            spot.On = activeHousePart == "" && activeCategory == catId;
        UpdateCaption();
    }

    void UpdateCaption()
    {
        if (_hoverText.Length > 0)
        {
            _caption.Text = _hoverText;
            _caption.AddThemeColorOverride("font_color", Kit.Ink);
            return;
        }
        if (_houseStage.Visible)
        {
            var part = Array.Find(Cards.HouseParts, p => p.Id == _activeHouse);
            _caption.Text = part != null ? $"{part.Label} · {part.PriceText}" : "Press a house part";
            _caption.AddThemeColorOverride("font_color", part != null ? Kit.Plus : Kit.Soft);
        }
        else
        {
            var cat = Array.Find(Cards.Categories, c => c.Id == _activeCat);
            _caption.Text = cat.Label != null ? $"Room: {cat.Label}" : "Press a room";
            _caption.AddThemeColorOverride("font_color", Kit.Soft);
        }
    }

    void SetHover(string text)
    {
        _hoverText = text;
        UpdateCaption();
    }

    void BuildHouseHotspots()
    {
        HousePart ById(string id) => Array.Find(Cards.HouseParts, p => p.Id == id) ?? Cards.HouseParts[0];

        void Add(string id, DiagramShape shape)
        {
            var hp = ById(id);
            var spot = new DiagramSpot(
                shape,
                hp.Label,
                hp.Icon,
                $"{hp.Label} ({hp.PriceText})",
                () => _pickHouse(hp),
                h => SetHover(h ? $"{hp.Label} · {hp.PriceText}" : ""))
            { Name = hp.Label };
            _houseSpots[id] = spot;
            _houseStage.AddChild(spot);
        }

        Add("wall", DiagramShape.Wall);
        Add("room", DiagramShape.Room);
        Add("roof", DiagramShape.Roof);
        Add("door", DiagramShape.Door);
        Add("window", DiagramShape.Window);
        Add("stairs", DiagramShape.Stair);
        Add("foundation", DiagramShape.Foundation);
        Add("fence", DiagramShape.YardChip);
        Add("path", DiagramShape.YardChip);
        Add("paint", DiagramShape.YardChip);
    }

    void BuildRoomHotspots()
    {
        var rooms = new (string CatId, string Label, string Icon)[]
        {
            ("seats", "Living", "couch"),
            ("kitchen", "Kitchen", "cooking-pot"),
            ("beds", "Bedroom", "bed"),
            ("bath", "Bath", "bathtub"),
            ("study", "Study", "book"),
            ("garden", "Garden", "tree"),
        };
        foreach (var (catId, label, icon) in rooms)
        {
            var cid = catId;
            var lbl = label;
            var spot = new RoomSpot(lbl, icon, $"{lbl} pieces", () => _pickCategory(cid), h => SetHover(h ? $"{lbl} room" : ""))
            { Name = $"Room_{lbl}" };
            _roomSpots[cid] = spot;
            _roomsStage.AddChild(spot);
        }
    }

    void LayoutStages()
    {
        var sz = _houseStage.Size;
        if (sz.X < 60 || sz.Y < 60) return;

        float padX = 8f, padTop = 6f;
        float chipH = 28f, chipGap = 5f, chipY = sz.Y - chipH - 5f;
        float drawH = Mathf.Max(74f, chipY - padTop - 5f);
        float drawW = sz.X - padX * 2f;

        float roofH = Mathf.Round(drawH * 0.35f);
        float foundH = Mathf.Round(Mathf.Clamp(drawH * 0.14f, 11f, 18f));
        float wallH = Mathf.Max(32f, drawH - roofH - foundH);

        float houseLeft = padX + drawW * 0.06f;
        float houseW = drawW * 0.88f;
        float roofTop = padTop;
        float wallTop = roofTop + roofH;
        float foundTop = wallTop + wallH;

        void Place(string id, float x, float y, float w, float h)
        {
            if (!_houseSpots.TryGetValue(id, out var s)) return;
            s.Position = new Vector2(Mathf.Round(x), Mathf.Round(y));
            s.Size = new Vector2(Mathf.Max(22, Mathf.Round(w)), Mathf.Max(14, Mathf.Round(h)));
        }

        Place("roof", houseLeft - 8, roofTop, houseW + 16, roofH + 2);
        float roomW = houseW * 0.36f;
        float mainWallX = houseLeft + roomW;
        float mainWallW = houseW - roomW;
        Place("room", houseLeft, wallTop, roomW, wallH);
        Place("wall", mainWallX, wallTop, mainWallW, wallH);

        float doorW = Mathf.Clamp(mainWallW * 0.25f, 24f, 36f);
        float doorH = Mathf.Clamp(wallH * 0.72f, 26f, wallH - 5f);
        Place("door", mainWallX + mainWallW * 0.08f, foundTop - doorH, doorW, doorH);

        float winW = Mathf.Clamp(mainWallW * 0.26f, 24f, 36f);
        float winH = Mathf.Clamp(wallH * 0.48f, 20f, 32f);
        Place("window", mainWallX + mainWallW * 0.41f, wallTop + wallH * 0.18f, winW, winH);

        float stairW = Mathf.Clamp(mainWallW * 0.24f, 22f, 36f);
        float stairH = Mathf.Clamp(wallH * 0.68f, 24f, wallH - 5f);
        Place("stairs", mainWallX + mainWallW - stairW - 6f, foundTop - stairH, stairW, stairH);

        Place("foundation", houseLeft - 4, foundTop, houseW + 8, foundH);

        float chipW = Mathf.Floor((drawW - chipGap * 2f) / 3f);
        Place("fence", padX, chipY, chipW, chipH);
        Place("path", padX + chipW + chipGap, chipY, chipW, chipH);
        Place("paint", padX + (chipW + chipGap) * 2f, chipY, chipW, chipH);

        // (With larger words there is no room for their pictures: then none of the three has one.)
        DiagramSpot[] yard = [_houseSpots["fence"], _houseSpots["path"], _houseSpots["paint"]];
        var bare = Array.Exists(yard, (spot) => spot.WordsWide + 27 > chipW);
        foreach (var spot in yard) spot.Bare = bare;

        // 2x3 Floor-Plan Rooms layout
        float rPad = 7f, rGap = 6f;
        float rw = Mathf.Floor((sz.X - rPad * 2f - rGap * 2f) / 3f);
        float rh = Mathf.Floor((sz.Y - rPad * 2f - rGap) / 2f);
        string[] order = ["seats", "kitchen", "beds", "bath", "study", "garden"];
        for (int i = 0; i < order.Length; i++)
        {
            int col = i % 3, row = i / 3;
            var sp = _roomSpots[order[i]];
            sp.Position = new Vector2(rPad + col * (rw + rGap), rPad + row * (rh + rGap));
            sp.Size = new Vector2(rw, rh);
        }
    }

    enum DiagramShape { Roof, Wall, Room, Door, Window, Stair, Foundation, YardChip }

    sealed partial class DiagramTab : KitButton
    {
        static readonly StyleBoxFlat TabRest = FlatBox(new Color(Colors.White, 0.90f), new Color(Kit.Ink, 0.14f), 16, 1);
        static readonly StyleBoxFlat TabHover = FlatBox(Color.FromHtml("#eef6ff"), new Color(Kit.IconInk, 0.30f), 16, 1);
        static readonly StyleBoxFlat TabOn = FlatBox(Color.FromHtml("#a9eb8b"), Color.FromHtml("#3a9a38"), 16, 2);

        readonly Label _label;

        public DiagramTab(string text, Action pressed)
        {
            Tip = text == "House" ? "Build by house part" : "Browse furniture by room";
            _label = Kit.Words(text, 18, 660, Kit.Ink);
            _label.HorizontalAlignment = HorizontalAlignment.Center;
            Face.AddChild(_label);
            Pressed += pressed;
        }

        public DiagramTab() : this("House", () => { }) { }

        public override Vector2 _GetMinimumSize() => new(Mathf.Ceil(_label.GetCombinedMinimumSize().X) + 28, 34);
        protected override void Settle() { base.Settle(); _label.Size = Size; }
        protected override void Restyle() => _label?.AddThemeColorOverride("font_color", Kit.Ink);
        protected override void Paint(CanvasItem on) => on.DrawStyleBox(On ? TabOn : IsHovered() ? TabHover : TabRest, new Rect2(Vector2.Zero, Size));
    }

    sealed partial class DiagramSpot : KitButton
    {
        readonly DiagramShape _shape;
        readonly TextureRect? _chipIcon;
        readonly Label? _chipLabel;
        readonly Action<bool> _hover;

        public DiagramSpot(DiagramShape shape, string label, string iconName, string tip, Action pressed, Action<bool> hover)
        {
            _shape = shape;
            _hover = hover;
            Tip = tip;
            Pressed += pressed;
            MouseEntered += () => { _hover(true); QueueRedraw(); };
            MouseExited += () => { _hover(false); QueueRedraw(); };

            if (shape == DiagramShape.YardChip)
            {
                _chipIcon = Kit.Icon(iconName, 15, Kit.IconInk);
                _chipLabel = Kit.Words(label, 18, 620, Kit.Ink);
                _chipLabel.ClipText = true;
                Face.AddChild(_chipIcon);
                Face.AddChild(_chipLabel);
            }
        }

        internal float WordsWide => _chipLabel == null ? 0 : Kit.WidthOf(_chipLabel);
        internal bool Bare { get => _bare; set { if (_bare == value) return; _bare = value; Settle(); } }
        bool _bare;

        public DiagramSpot() : this(DiagramShape.Wall, "Wall", "wall", "Wall", () => { }, _ => { }) { }

        protected override void Settle()
        {
            base.Settle();
            if (_chipIcon != null && _chipLabel != null)
            {
                _chipIcon.Visible = !_bare;
                _chipLabel.HorizontalAlignment = _bare ? HorizontalAlignment.Center : HorizontalAlignment.Left;
                // 15 px icon (x=6..21), and at most a 7 px gap to the label
                var from = _bare ? 3 : Mathf.Clamp(Size.X - WordsWide - 5, 23, 28);
                _chipIcon.Position = new Vector2(6, (Size.Y - 15) / 2f);
                _chipIcon.Size = new Vector2(15, 15);
                _chipLabel.Position = new Vector2(from, 0);
                _chipLabel.Size = new Vector2(Mathf.Max(10, Size.X - from - 3), Size.Y);
            }
        }

        protected override void Restyle()
        {
            if (_chipIcon != null && _chipLabel != null)
            {
                _chipIcon.SelfModulate = On ? Kit.Ink : Kit.IconInk;
                _chipLabel.AddThemeColorOverride("font_color", Kit.Ink);
            }
        }

        protected override void Paint(CanvasItem on)
        {
            var hovered = IsHovered();
            if (_shape == DiagramShape.YardChip)
            {
                on.DrawStyleBox(On ? ChipChosen : hovered ? ChipHover : ChipRest, new Rect2(Vector2.Zero, Size));
                return;
            }
            var stroke = On ? Kit.Plus : Kit.IconInk;
            float lw = On ? 2.4f : hovered ? 2.0f : 1.6f;

            Color Fill(Color baseCol) => On
                ? Color.FromHtml("#a9eb8b")
                : hovered
                    ? baseCol.Lerp(Color.FromHtml("#cfe6ff"), 0.55f)
                    : baseCol;

            var s = Size;
            switch (_shape)
            {
                case DiagramShape.Roof:
                {
                    var chim = new Rect2(s.X * 0.72f, 2, Mathf.Max(10, s.X * 0.085f), s.Y * 0.48f);
                    on.DrawRect(chim, Fill(Color.FromHtml("#dbe9f6")));
                    on.DrawRect(chim, stroke, false, lw);

                    Vector2[] pts = [new(0, s.Y - 1), new(s.X * 0.5f, 3), new(s.X, s.Y - 1)];
                    on.DrawColoredPolygon(pts, Fill(Color.FromHtml("#d2e4f5")));
                    on.DrawPolyline([pts[0], pts[1], pts[2], pts[0]], stroke, lw, true);
                    on.DrawLine(new Vector2(s.X * 0.25f, s.Y * 0.52f), new Vector2(s.X * 0.75f, s.Y * 0.52f), new Color(stroke, 0.28f), 1.2f, true);
                    break;
                }
                case DiagramShape.Wall:
                {
                    var r = new Rect2(0, 0, s.X, s.Y);
                    on.DrawRect(r, Fill(Colors.White));
                    on.DrawRect(r, stroke, false, lw);
                    break;
                }
                case DiagramShape.Room:
                {
                    var r = new Rect2(0, 0, s.X, s.Y);
                    on.DrawRect(r, Fill(Color.FromHtml("#ebf4fc")));
                    float inset = Mathf.Min(11f, s.X * 0.18f);
                    var back = new Rect2(inset, inset * 0.7f, s.X - inset * 1.4f, s.Y - inset * 1.8f);
                    on.DrawRect(back, new Color(stroke, 0.08f));
                    on.DrawLine(new Vector2(0, s.Y), new Vector2(back.Position.X, back.End.Y), new Color(stroke, 0.4f), 1.3f, true);
                    on.DrawLine(new Vector2(s.X, s.Y), new Vector2(back.End.X, back.End.Y), new Color(stroke, 0.4f), 1.3f, true);
                    on.DrawLine(new Vector2(back.Position.X, back.End.Y), new Vector2(back.End.X, back.End.Y), new Color(stroke, 0.4f), 1.3f, true);
                    on.DrawLine(new Vector2(back.Position.X, back.Position.Y), new Vector2(back.Position.X, back.End.Y), new Color(stroke, 0.35f), 1.2f, true);
                    on.DrawRect(r, stroke, false, lw);
                    break;
                }
                case DiagramShape.Door:
                {
                    var r = new Rect2(0, 0, s.X, s.Y);
                    on.DrawRect(r, Fill(Color.FromHtml("#dfeef9")));
                    on.DrawRect(r, stroke, false, lw);
                    on.DrawRect(new Rect2(5, 4, s.X - 10, s.Y * 0.35f), new Color(stroke, 0.22f), false, 1.2f);
                    on.DrawCircle(new Vector2(s.X - 6, s.Y * 0.58f), 2.2f, stroke, true, -1, true);
                    break;
                }
                case DiagramShape.Window:
                {
                    var r = new Rect2(0, 0, s.X, s.Y);
                    on.DrawRect(r, Fill(Color.FromHtml("#c7e4fb")));
                    on.DrawRect(r, stroke, false, lw);
                    on.DrawLine(new Vector2(s.X * 0.5f, 0), new Vector2(s.X * 0.5f, s.Y), stroke, 1.3f, true);
                    on.DrawLine(new Vector2(0, s.Y * 0.5f), new Vector2(s.X, s.Y * 0.5f), stroke, 1.3f, true);
                    break;
                }
                case DiagramShape.Stair:
                {
                    var r = new Rect2(0, 0, s.X, s.Y);
                    on.DrawRect(r, Fill(Color.FromHtml("#eef5fb")));
                    int steps = 4;
                    float dx = s.X / steps, dy = s.Y / steps;
                    var pts = new Vector2[steps * 2 + 1];
                    for (int i = 0; i < steps; i++)
                    {
                        pts[i * 2] = new Vector2(i * dx, s.Y - i * dy);
                        pts[i * 2 + 1] = new Vector2((i + 1) * dx, s.Y - i * dy);
                    }
                    pts[steps * 2] = new Vector2(s.X, 0);
                    on.DrawPolyline(pts, stroke, lw, true);
                    on.DrawRect(r, new Color(stroke, 0.45f), false, 1.2f);
                    break;
                }
                case DiagramShape.Foundation:
                {
                    var r = new Rect2(0, 0, s.X, s.Y);
                    on.DrawRect(r, Fill(Color.FromHtml("#d7e3ee")));
                    on.DrawRect(r, stroke, false, lw);
                    for (float x = s.X * 0.2f; x < s.X - 6; x += s.X * 0.2f)
                        on.DrawLine(new Vector2(x, 1), new Vector2(x, s.Y - 1), new Color(stroke, 0.28f), 1.1f);
                    break;
                }
            }
        }
    }

    sealed partial class RoomSpot : KitButton
    {
        readonly TextureRect _icon;
        readonly Label _label;

        public RoomSpot(string label, string iconName, string tip, Action pressed, Action<bool> hover)
        {
            Tip = tip;
            _icon = Kit.Icon(iconName, 19, Kit.IconInk);
            _label = Kit.Words(label, 18, 640, Kit.Ink);
            _label.HorizontalAlignment = HorizontalAlignment.Center;
            _label.ClipText = true;
            Face.AddChild(_icon);
            Face.AddChild(_label);
            Pressed += pressed;
            MouseEntered += () => hover(true);
            MouseExited += () => hover(false);
        }

        public RoomSpot() : this("Living", "couch", "Living", () => { }, _ => { }) { }

        protected override void Settle()
        {
            base.Settle();
            _icon.Position = new Vector2((Size.X - 19) / 2f, Mathf.Max(4, Size.Y * 0.14f));
            _icon.Size = new Vector2(19, 19);
            _label.Position = new Vector2(2, Size.Y * 0.48f);
            _label.Size = new Vector2(Size.X - 4, Mathf.Max(20, Size.Y * 0.48f));
        }

        protected override void Restyle()
        {
            _icon.SelfModulate = On ? Kit.Ink : Kit.IconInk;
            _label.AddThemeColorOverride("font_color", Kit.Ink);
        }

        protected override void Paint(CanvasItem on) =>
            on.DrawStyleBox(On ? ChipChosen : IsHovered() ? ChipHover : ChipRest, new Rect2(Vector2.Zero, Size));
    }
}
