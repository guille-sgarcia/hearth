using System;
using System.Collections.Generic;
using Godot;
using Hearth.Hud.Glass;

namespace Hearth.Build;

/// <summary>
/// Left zone of Build mode's Sims-4 bottom glass shelf: an interactive drawing of a cottage
/// (press the roof, wall, door, window, room, stair, foundation, fence, path or paint) and a
/// switchable floor-plan drawing of rooms (Living, Kitchen, Bedroom, Bath, Study, Garden).
/// Every region is a real <see cref="KitButton"/> with keyboard focus, hover feedback and tooltips.
/// </summary>
public sealed partial class BuildDiagram : VBoxContainer
{
    readonly Action<HousePart> _pickHouse;
    readonly Action<string> _pickCategory;
    readonly Segments _modeTabs;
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
        AddThemeConstantOverride("separation", 6);

        // Mode toggle: House structure vs. Objects by Room
        _modeTabs = new Segments(["House", "Rooms"], "House", SwitchTab) { Name = "DiagramMode" };
        AddChild(_modeTabs);

        // Drawing canvas frame (sunken light-glass well)
        var frame = new Control
        {
            Name = "DiagramCanvas",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(248, 152),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        var well = new GlassPart(Glaze.Well with { Radius = 16 });
        well.SetAnchorsPreset(LayoutPreset.FullRect);
        frame.AddChild(well);

        _houseStage = new Control { Name = "HouseDrawing", MouseFilter = MouseFilterEnum.Ignore };
        _houseStage.SetAnchorsPreset(LayoutPreset.FullRect);
        frame.AddChild(_houseStage);

        _roomsStage = new Control { Name = "RoomsDrawing", MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        _roomsStage.SetAnchorsPreset(LayoutPreset.FullRect);
        frame.AddChild(_roomsStage);

        AddChild(frame);

        // Subtitle strip showing hovered or active part + price
        _caption = Kit.Words("Press a part of the house", 18, 600, Kit.Soft);
        _caption.HorizontalAlignment = HorizontalAlignment.Center;
        _caption.ClipText = true;
        _caption.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        AddChild(_caption);

        BuildHouseHotspots();
        BuildRoomHotspots();
        frame.Resized += LayoutStages;
    }

    public BuildDiagram() : this(_ => { }, _ => { }) { }

    void SwitchTab(string tab)
    {
        bool rooms = tab == "Rooms";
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
        // Architectural cottage silhouette: back-to-front draw order so door/window sit cleanly over the wall.
        HousePart ById(string id) => Array.Find(Cards.HouseParts, p => p.Id == id) ?? Cards.HouseParts[0];

        void Add(string id, DiagramShape shape, string labelOverride = "")
        {
            var hp = ById(id);
            var spot = new DiagramSpot(
                shape,
                labelOverride.Length > 0 ? labelOverride : hp.Label,
                hp.Icon,
                $"{hp.Label} ({hp.PriceText})",
                () => _pickHouse(hp),
                h => SetHover(h ? $"{hp.Label} · {hp.PriceText}" : ""))
            { Name = hp.Label };
            _houseSpots[id] = spot;
            _houseStage.AddChild(spot);
        }

        // Order matters: wall & room behind door/window/stairs; roof above wall; foundation below; fence/path/paint along the yard.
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

        // ---- Cottage elevation geometry inside _houseStage ----
        float padX = 12f, padTop = 8f;
        float chipH = 30f, chipGap = 6f, chipY = sz.Y - chipH - 6f;
        float drawH = Mathf.Max(82f, chipY - padTop - 6f);
        float drawW = sz.X - padX * 2f;

        float roofH = Mathf.Round(drawH * 0.35f);
        float foundH = Mathf.Round(Mathf.Clamp(drawH * 0.14f, 13f, 20f));
        float wallH = Mathf.Max(36f, drawH - roofH - foundH);

        float houseLeft = padX + drawW * 0.06f;
        float houseW = drawW * 0.88f;
        float roofTop = padTop;
        float wallTop = roofTop + roofH;
        float foundTop = wallTop + wallH;

        void Place(string id, float x, float y, float w, float h)
        {
            if (!_houseSpots.TryGetValue(id, out var s)) return;
            s.Position = new Vector2(Mathf.Round(x), Mathf.Round(y));
            s.Size = new Vector2(Mathf.Max(22, Mathf.Round(w)), Mathf.Max(16, Mathf.Round(h)));
        }

        // Roof overhangs walls slightly
        Place("roof", houseLeft - 8, roofTop, houseW + 16, roofH + 2);
        // Left 34% of the facade is Room cutaway; right 66% is main Wall
        float roomW = houseW * 0.36f;
        float mainWallX = houseLeft + roomW;
        float mainWallW = houseW - roomW;
        Place("room", houseLeft, wallTop, roomW, wallH);
        Place("wall", mainWallX, wallTop, mainWallW, wallH);
        // Door on left of main wall, Window in centre-right, Stair tucked at far right
        float doorW = Mathf.Clamp(mainWallW * 0.25f, 26f, 38f);
        float doorH = Mathf.Clamp(wallH * 0.72f, 30f, wallH - 6f);
        Place("door", mainWallX + mainWallW * 0.08f, foundTop - doorH, doorW, doorH);

        float winW = Mathf.Clamp(mainWallW * 0.26f, 26f, 38f);
        float winH = Mathf.Clamp(wallH * 0.48f, 22f, 34f);
        Place("window", mainWallX + mainWallW * 0.41f, wallTop + wallH * 0.18f, winW, winH);

        float stairW = Mathf.Clamp(mainWallW * 0.24f, 24f, 38f);
        float stairH = Mathf.Clamp(wallH * 0.68f, 28f, wallH - 6f);
        Place("stairs", mainWallX + mainWallW - stairW - 6f, foundTop - stairH, stairW, stairH);

        // Foundation plinth right underneath
        Place("foundation", houseLeft - 4, foundTop, houseW + 8, foundH);

        // 3 tidy yard/finish chips at the base: Fence · Path · Paint
        float chipW = Mathf.Floor((drawW - chipGap * 2f) / 3f);
        Place("fence", padX, chipY, chipW, chipH);
        Place("path", padX + chipW + chipGap, chipY, chipW, chipH);
        Place("paint", padX + (chipW + chipGap) * 2f, chipY, chipW, chipH);

        // ---- 2x3 Floor-Plan Rooms layout inside _roomsStage ----
        float rPad = 8f, rGap = 6f;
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

    /// <summary>One architectural hotspot drawn cleanly in light glass vector lines.</summary>
    sealed partial class DiagramSpot : KitButton
    {
        readonly DiagramShape _shape;
        readonly string _label;
        readonly TextureRect? _chipIcon;
        readonly Label? _chipLabel;
        readonly Action<bool> _hover;

        public DiagramSpot(DiagramShape shape, string label, string iconName, string tip, Action pressed, Action<bool> hover)
        {
            _shape = shape;
            _label = label;
            _hover = hover;
            Tip = tip;
            Pressed += pressed;
            MouseEntered += () => { _hover(true); QueueRedraw(); };
            MouseExited += () => { _hover(false); QueueRedraw(); };

            if (shape == DiagramShape.YardChip)
            {
                _chipIcon = Kit.Icon(iconName, 16, Kit.IconInk);
                _chipLabel = Kit.Words(label, 18, 620, Kit.Ink);
                _chipLabel.ClipText = true;
                Face.AddChild(_chipIcon);
                Face.AddChild(_chipLabel);
            }
        }

        public DiagramSpot() : this(DiagramShape.Wall, "Wall", "wall", "Wall", () => { }, _ => { }) { }

        protected override Glaze? Look() => _shape == DiagramShape.YardChip ? (On ? Glaze.Chosen with { Radius = 12 } : Glaze.Card with { Radius = 12 }) : null;

        protected override void Settle()
        {
            base.Settle();
            if (_chipIcon != null && _chipLabel != null)
            {
                _chipIcon.Position = new Vector2(4, (Size.Y - 16) / 2f);
                _chipIcon.Size = new Vector2(16, 16);
                _chipLabel.Position = new Vector2(22, 0);
                _chipLabel.Size = new Vector2(Mathf.Max(10, Size.X - 24), Size.Y);
            }
        }

        protected override void Restyle()
        {
            if (_chipIcon != null && _chipLabel != null)
            {
                _chipIcon.SelfModulate = On ? Kit.Plus : Kit.IconInk;
                _chipLabel.AddThemeColorOverride("font_color", Kit.Ink);
            }
        }

        protected override void Paint(CanvasItem on)
        {
            if (_shape == DiagramShape.YardChip) return;
            var hovered = IsHovered();
            var stroke = On ? Kit.Plus : Kit.IconInk;
            float lw = On ? 2.4f : hovered ? 2.0f : 1.6f;

            Color Fill(Color baseCol) => On
                ? new Color(Kit.Green, 0.78f)
                : hovered
                    ? baseCol.Lerp(new Color(0.66f, 0.86f, 1f, 0.96f), 0.45f)
                    : baseCol;

            var s = Size;
            switch (_shape)
            {
                case DiagramShape.Roof:
                {
                    // Pitched gable cottage roof + small chimney
                    var chim = new Rect2(s.X * 0.72f, 2, Mathf.Max(10, s.X * 0.085f), s.Y * 0.48f);
                    on.DrawRect(chim, Fill(new Color(0.84f, 0.91f, 0.97f, 0.95f)));
                    on.DrawRect(chim, stroke, false, lw);

                    Vector2[] pts = [new(0, s.Y - 1), new(s.X * 0.5f, 3), new(s.X, s.Y - 1)];
                    on.DrawColoredPolygon(pts, Fill(new Color(0.80f, 0.89f, 0.97f, 0.95f)));
                    on.DrawPolyline([pts[0], pts[1], pts[2], pts[0]], stroke, lw, true);
                    // Ridge accent
                    on.DrawLine(new Vector2(s.X * 0.25f, s.Y * 0.52f), new Vector2(s.X * 0.75f, s.Y * 0.52f), new Color(stroke, 0.28f), 1.2f, true);
                    break;
                }
                case DiagramShape.Wall:
                {
                    var r = new Rect2(0, 0, s.X, s.Y);
                    on.DrawRect(r, Fill(new Color(0.97f, 0.99f, 1f, 0.94f)));
                    on.DrawRect(r, stroke, false, lw);
                    break;
                }
                case DiagramShape.Room:
                {
                    // Cutaway room cube showing floor grid + interior corner lines
                    var r = new Rect2(0, 0, s.X, s.Y);
                    on.DrawRect(r, Fill(new Color(0.90f, 0.95f, 1f, 0.94f)));
                    // Interior perspective floor & back corner
                    float inset = Mathf.Min(12f, s.X * 0.18f);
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
                    on.DrawRect(r, Fill(new Color(0.86f, 0.93f, 0.98f, 0.98f)));
                    on.DrawRect(r, stroke, false, lw);
                    // Upper window panel + knob
                    on.DrawRect(new Rect2(5, 5, s.X - 10, s.Y * 0.36f), new Color(stroke, 0.22f), false, 1.2f);
                    on.DrawCircle(new Vector2(s.X - 7, s.Y * 0.58f), 2.3f, stroke, true, -1, true);
                    break;
                }
                case DiagramShape.Window:
                {
                    var r = new Rect2(0, 0, s.X, s.Y);
                    on.DrawRect(r, Fill(new Color(0.76f, 0.90f, 1f, 0.95f)));
                    on.DrawRect(r, stroke, false, lw);
                    // 4-pane mullions
                    on.DrawLine(new Vector2(s.X * 0.5f, 0), new Vector2(s.X * 0.5f, s.Y), stroke, 1.3f, true);
                    on.DrawLine(new Vector2(0, s.Y * 0.5f), new Vector2(s.X, s.Y * 0.5f), stroke, 1.3f, true);
                    break;
                }
                case DiagramShape.Stair:
                {
                    // Stepped staircase profile
                    var r = new Rect2(0, 0, s.X, s.Y);
                    on.DrawRect(r, Fill(new Color(0.92f, 0.96f, 1f, 0.95f)));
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
                    on.DrawRect(r, Fill(new Color(0.84f, 0.89f, 0.94f, 0.96f)));
                    on.DrawRect(r, stroke, false, lw);
                    // Subtle masonry stone joints
                    for (float x = s.X * 0.2f; x < s.X - 6; x += s.X * 0.2f)
                        on.DrawLine(new Vector2(x, 1), new Vector2(x, s.Y - 1), new Color(stroke, 0.28f), 1.1f);
                    break;
                }
            }
        }
    }

    /// <summary>One room tile inside the Rooms floor-plan view.</summary>
    sealed partial class RoomSpot : KitButton
    {
        readonly TextureRect _icon;
        readonly Label _label;

        public RoomSpot(string label, string iconName, string tip, Action pressed, Action<bool> hover)
        {
            Tip = tip;
            _icon = Kit.Icon(iconName, 20, Kit.IconInk);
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

        protected override Glaze? Look() => On ? Glaze.Chosen with { Radius = 12 } : Glaze.Card with { Radius = 12 };

        protected override void Settle()
        {
            base.Settle();
            _icon.Position = new Vector2((Size.X - 20) / 2f, Mathf.Max(4, Size.Y * 0.16f));
            _icon.Size = new Vector2(20, 20);
            _label.Position = new Vector2(2, Size.Y * 0.50f);
            _label.Size = new Vector2(Size.X - 4, Mathf.Max(20, Size.Y * 0.46f));
        }

        protected override void Restyle()
        {
            _icon.SelfModulate = On ? Kit.Plus : Kit.IconInk;
            _label.AddThemeColorOverride("font_color", Kit.Ink);
        }
    }
}
