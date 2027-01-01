using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.Hud.Glass;
using Caption = Hearth.Hud.Glass.Caption;
using Control = Godot.Control;

namespace Hearth.Build;

/// <summary>
/// What building does to the people who live there, shown while building: a subtle room tag in the kit's own
/// language when no piece slip is open, what a piece adds to the room's feeling for the slip
/// (<see cref="RoomGainLine"/>), a toast when an edit changes a room, and the selected piece's swatches.
/// </summary>
public partial class BuildMode
{
    CanvasLayer? _roomTags;
    readonly List<(Control Chip, Vector3 At)> _tagSpots = new();
    Dictionary<string, RoomScore> _lastRooms = new();
    double _entryHome = double.NaN;
    string _roomsScoreKey = "";
    List<RoomScore>? _roomsCache;
    int _paintedRoomLevel = -1;
    string _paintedRoomKey = "";
    double _beforeScoreRev = -1;
    List<RoomScore>? _beforeScoreCache;
    Transform3D _lastTagCam;
    bool _lastTagHide;
    /// <summary>The window, the interface's size and the shelf's edge the tags were last placed for.</summary>
    (Vector2 Window, float Scale, float Top, float Foot) _lastTagRoom;

    string RoomScoreKey(HouseholdModel m) =>
        $"{m.Walls.Count}|{m.Openings.Count}|{m.Furniture.Count}|{m.FloorFinishes.Count}|"
        + string.Join(";", m.Walls.Select((w) => $"{w.Id}:{w.A.X:0.##},{w.A.Z:0.##}-{w.B.X:0.##},{w.B.Z:0.##}:{w.Interior}:{w.Story ?? 0}")) + "|"
        + string.Join(";", m.Openings.Select((o) => $"{o.Id}:{o.Kind}:{o.WallId}:{o.Along:0.##}")) + "|"
        + string.Join(";", m.Furniture.Select((f) => $"{f.Id}:{f.Kind}:{f.Catalog}:{f.Finish}:{f.Position.X:0.##},{f.Position.Z:0.##}:{f.Story ?? 0}")) + "|"
        + string.Join(";", m.FloorFinishes.OrderBy((kv) => kv.Key).Select((kv) => $"{kv.Key}={kv.Value}"));

    /// <summary>The household's scored rooms now (every story), cached by non-roof layout & furnishing fingerprint.</summary>
    public List<RoomScore> RoomScoresNow
    {
        get
        {
            var key = RoomScoreKey(_session.Model);
            if (_roomsCache != null && _roomsScoreKey == key) return _roomsCache;
            _roomsScoreKey = key;
            return _roomsCache = HomeRooms.OfBuilding(_world);
        }
    }

    /// <summary>The house's score now, and when build mode opened.</summary>
    public (double Now, double Entry) HomeScore => (RoomScores.HouseScore(RoomScoresNow), _entryHome);

    /// <summary>Redraw the room tags and say what an edit did to the rooms (edited false: just redraw).</summary>
    void PaintRooms(bool edited)
    {
        _roomTags ??= AddTags();
        var paintKey = RoomScoreKey(_session.Model);
        if (_roomsCache != null && _paintedRoomKey == paintKey && _paintedRoomLevel == _level) return;
        _paintedRoomKey = paintKey;
        _paintedRoomLevel = _level;
        var rooms = RoomScoresNow;
        if (double.IsNaN(_entryHome)) _entryHome = RoomScores.HouseScore(rooms);
        var now = rooms.ToDictionary((r) => r.RoomId + "@" + r.Story);
        if (edited)
        {
            foreach (var (key, room) in now)
            {
                if (!_lastRooms.TryGetValue(key, out var was) || was.Score == room.Score || room.Kind == "hall") continue;
                Toast($"{room.Title} {Signed(room.Score)} (was {Signed(was.Score)})");
                break;
            }
        }
        _lastRooms = now;
        ClearTags();
        var groundTop = (float)Stories.GroundWallTop(_session.Model);
        foreach (var room in rooms)
        {
            if (room.Story != _level || room.Kind == "hall") continue;
            var local = new Vector3((float)room.Centre.X, (float)Stories.StoryBaseY(_level, groundTop) + 1.2f, (float)room.Centre.Z);
            var chip = Chip($"{room.Title} {Signed(room.Score)}", RoomScores.FactorLine(room));
            chip.Name = $"RoomTag_{room.RoomId}";
            _roomTags.AddChild(chip);
            _tagSpots.Add((chip, Household.ToGlobal(local)));
        }
        PlaceTags(force: true);
    }

    /// <summary>Room tags use the kit's night caption (never bare text on the world, no third visual language).</summary>
    static Control Chip(string head, string why)
    {
        var panel = new Caption(14, 8) { Theme = Kit.Theme(), MouseFilter = Control.MouseFilterEnum.Ignore };
        var column = Kit.Column(1);
        column.AddChild(Kit.Words(head, 18, 700, Kit.Ink));
        if (why.Length > 0) column.AddChild(Kit.Words(why, 18, 540, Kit.Ink));
        panel.AddChild(column);
        return panel;
    }

    /// <summary>Keep each tag over its room as the camera moves; skip when camera and slip visibility are unchanged.</summary>
    void PlaceTags(bool force = false)
    {
        if (_roomTags == null || Camera == null) return;
        var hide = Slip != null;
        var cam = Camera.GlobalTransform;
        var window = GetViewport().GetVisibleRect().Size;
        var scale = Kit.ScaleFor(window);
        var room = (window, scale, _hud.TopsFoot, _hud.ShelfTop);
        if (!force && room == _lastTagRoom && hide == _lastTagHide && cam.Origin.DistanceSquaredTo(_lastTagCam.Origin) < 1e-6f && cam.Basis.Z.Dot(_lastTagCam.Basis.Z) > 0.999999f)
            return;
        _lastTagCam = cam;
        (_lastTagHide, _lastTagRoom) = (hide, room);
        _roomTags.Scale = new Vector2(scale, scale);
        foreach (var (chip, at) in _tagSpots)
        {
            if (!GodotObject.IsInstanceValid(chip)) continue;
            var behind = hide || Camera.IsPositionBehind(at);
            chip.Visible = !behind;
            if (behind) continue;
            var screen = Camera.UnprojectPosition(at) / scale;
            // Whole or not at all: inside the window, under the tools and over the shelf while its room is in the picture.
            var within = new Rect2(12, _hud.TopsFoot + 8, window.X / scale - 24, Mathf.Max(0, _hud.ShelfTop - _hud.TopsFoot - 16));
            var size = chip.GetCombinedMinimumSize();
            chip.Visible = within.HasPoint(screen);
            chip.Position = (screen - size * 0.5f).Clamp(within.Position, (within.End - size).Max(within.Position)).Round();
        }
    }

    void ClearTags()
    {
        foreach (var (chip, _) in _tagSpots)
            if (GodotObject.IsInstanceValid(chip)) chip.QueueFree();
        _tagSpots.Clear();
    }

    CanvasLayer AddTags()
    {
        var layer = new CanvasLayer { Name = "RoomTags", Layer = 11 };
        AddChild(layer);
        return layer;
    }

    static string Signed(double v) => v > 0 ? $"+{v:0.#}" : v < 0 ? $"−{-v:0.#}" : "0";

    /// <summary>"The bedroom feels +2. With this, +3." for the slip beside a piece being placed.</summary>
    string RoomGainLine(HouseholdModel after, Vec2 at, int story, Card card)
    {
        static List<RoomScore> Score(HouseholdModel model) =>
            RoomScores.Score(model, RoomScores.ThingsOf(model, BuildLife.FixtureOfPiece, (_) => 0), RoomScores.WindowsOf(model));
        if (_beforeScoreCache == null || _beforeScoreRev != _world.BuildRevision)
        {
            _beforeScoreRev = _world.BuildRevision;
            _beforeScoreCache = Score(_session.Model);
        }
        var roomsBefore = _beforeScoreCache;
        var roomsAfter = Score(after);
        var before = roomsBefore.FirstOrDefault((r) => r.Story == story && Geom.PointInPolygon(at, r.Polygon));
        var next = roomsAfter.FirstOrDefault((r) => r.Story == story && Geom.PointInPolygon(at, r.Polygon));
        if (before != null && next != null)
        {
            var roomName = RoomKindLabel(next);
            if (Math.Abs(next.Score - before.Score) >= 0.05)
                return $"The {roomName} feels {Signed(before.Score)}. With this, {Signed(next.Score)}.";
            return $"The {roomName} stays {Signed(before.Score)}.";
        }
        var entry = card.Kind != null ? Catalog.EntryOf(card.Kind, card.Catalog) : null;
        if (entry != null && entry.Decor > 0) return "Out here no room gains from it.";
        return card.Label;
    }

    /// <summary>Whether a piece stands in one of the house's closed rooms: out on the lawn it adds to none.</summary>
    bool InRoom(FurniturePiece piece) => RoomScoresNow.Exists((r) => r.Story == (piece.Story ?? 0) && Geom.PointInPolygon(piece.Position, r.Polygon));

    static string RoomKindLabel(RoomScore room) => room.Kind switch
    {
        "bedroom" => "bedroom",
        "living" => "living room",
        "kitchen" => "kitchen",
        "bathroom" => "bathroom",
        "dining" => "dining room",
        "study" => "study",
        _ => "room",
    };

    /// <summary>"Rooms +1.8 (was +0.5)" for the purse tooltip.</summary>
    public string HomeLine()
    {
        var (now, entry) = HomeScore;
        var was = double.IsNaN(entry) || Math.Abs(now - entry) < 0.05 ? "" : $" (was {Signed(entry)})";
        return $"Room score {Signed(now)}{was}";
    }

    // ---- The selected piece's swatches ---------------------------------------------------------

    /// <summary>The piece the move or turn hand last took hold of, if it is still there on the active floor.</summary>
    public FurniturePiece? SelectedPiece =>
        _selected is { Kind: "furniture" } s
            && _session?.Model.Furniture.FirstOrDefault((p) => p.Id == s.Id) is { } piece
            && Stories.StoryOf(piece.Story) == _level
            ? piece : null;

    /// <summary>The swatches a piece can wear: its shelf card's groups, or every swatch for a piece off no shelf.</summary>
    public static List<Swatch> PieceSwatches(FurniturePiece piece)
    {
        var entry = Catalog.EntryOf(piece);
        var list = Swatches.InGroups(entry?.Swatches);
        return list.Count > 0 ? list : entry == null ? Swatches.ALL.ToList() : list;
    }

    /// <summary>
    /// Finish the selected piece in a swatch (saved with the house, drawn the same in play), or with
    /// <see cref="Swatches.ORIGINAL"/> give it back the colours it was authored in.
    /// </summary>
    public void SetFinish(string swatchId)
    {
        if (swatchId == Swatches.ORIGINAL && SelectedPiece is { } plain)
        {
            Commit(Revise.TrySetPieceFinish(_session.Model, plain.Id, null), $"{Catalog.EntryOf(plain)?.Label ?? "Piece"} in its original colours", plain.Id);
            return;
        }
        if (SelectedPiece is not { } piece || Swatches.Of(swatchId) is not { } swatch) return;
        Commit(Revise.TrySetPieceFinish(_session.Model, piece.Id, swatch.Id), $"{Catalog.EntryOf(piece)?.Label ?? "Piece"} in {swatch.Label.ToLowerInvariant()}", piece.Id);
    }

    /// <summary>A piece's decor value now (its own and its finish's).</summary>
    public static double DecorOf(FurniturePiece piece) => Catalog.DecorOf(piece);
}
