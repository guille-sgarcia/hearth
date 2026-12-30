using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Control = Godot.Control;

namespace Hearth.Build;

/// <summary>
/// What building does to the people who live there, shown while building: a tag over each room of the
/// story being edited with how it feels ("Cosy living room +4") and why ("+2 Well kept · +1 Light"),
/// recoloured as edits land, a toast when an edit changes a room, and the house's score against what it
/// was on entering. The scores are the sim's own (<see cref="HomeRooms"/>), computed on each edit only.
/// Also the selected piece's swatches (<see cref="SetFinish"/>).
/// </summary>
public partial class BuildMode
{
    CanvasLayer? _roomTags;
    readonly List<(Control Chip, Vector3 At)> _tagSpots = new();
    Dictionary<string, RoomScore> _lastRooms = new();
    double _entryHome = double.NaN;

    /// <summary>The household's scored rooms now (every story).</summary>
    public List<RoomScore> RoomScoresNow => HomeRooms.OfBuilding(_world);

    /// <summary>The house's score now, and when build mode opened.</summary>
    public (double Now, double Entry) HomeScore => (RoomScores.HouseScore(RoomScoresNow), _entryHome);

    static readonly Color Warm = Color.FromHtml("#2f7a48");
    static readonly Color Cold = Color.FromHtml("#a63c24");
    static readonly Color Plain = Color.FromHtml("#3a302a");

    /// <summary>Redraw the room tags and say what an edit did to the rooms (edited false: just redraw).</summary>
    void PaintRooms(bool edited)
    {
        _roomTags ??= AddTags();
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
            var tone = room.Score >= 2 ? Warm : room.Score <= -2 ? Cold : Plain;
            var local = new Vector3((float)room.Centre.X, (float)Stories.StoryBaseY(_level, groundTop) + 1.2f, (float)room.Centre.Z);
            var chip = Chip($"{room.Title} {Signed(room.Score)}", RoomScores.FactorLine(room), tone);
            chip.Name = $"RoomTag_{room.RoomId}";
            _roomTags.AddChild(chip);
            _tagSpots.Add((chip, Household.ToGlobal(local)));
        }
        PlaceTags();
    }

    /// <summary>A small cream card: the room's feeling in its tone, the reasons under it.</summary>
    static Control Chip(string head, string why, Color tone)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        var box = new StyleBoxFlat
        {
            BgColor = new Color(1f, 0.98f, 0.94f, 0.9f),
            BorderColor = tone,
            BorderWidthLeft = 4,
            ContentMarginLeft = 9, ContentMarginRight = 9, ContentMarginTop = 4, ContentMarginBottom = 5,
        };
        box.SetCornerRadiusAll(8);
        panel.AddThemeStyleboxOverride("panel", box);
        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 0);
        var title = new Label { Text = head };
        title.AddThemeFontOverride("font", Hearth.Hud.HudTheme.Face(false, 650));
        title.AddThemeFontSizeOverride("font_size", 14);
        title.AddThemeColorOverride("font_color", tone);
        column.AddChild(title);
        if (why.Length > 0)
        {
            var reasons = new Label { Text = why };
            reasons.AddThemeFontOverride("font", Hearth.Hud.HudTheme.Face(false, 520));
            reasons.AddThemeFontSizeOverride("font_size", 11);
            reasons.AddThemeColorOverride("font_color", Plain);
            column.AddChild(reasons);
        }
        panel.AddChild(column);
        return panel;
    }

    /// <summary>Keep each tag over its room as the camera moves (hidden behind the camera).</summary>
    void PlaceTags()
    {
        if (_roomTags == null || Camera == null) return;
        foreach (var (chip, at) in _tagSpots)
        {
            if (!GodotObject.IsInstanceValid(chip)) continue;
            var behind = Camera.IsPositionBehind(at);
            chip.Visible = !behind;
            if (behind) continue;
            var screen = Camera.UnprojectPosition(at);
            chip.Position = (screen - chip.Size * 0.5f).Round();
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

    /// <summary>"Rooms +1.8 (was +0.5)" for the bar.</summary>
    public string HomeLine()
    {
        var (now, entry) = HomeScore;
        var was = double.IsNaN(entry) || Math.Abs(now - entry) < 0.05 ? "" : $" (was {Signed(entry)})";
        return $"Room score {Signed(now)}{was}";
    }

    // ---- The selected piece's swatches ---------------------------------------------------------

    /// <summary>The piece the move or turn hand last took hold of, if it is still there.</summary>
    public FurniturePiece? SelectedPiece =>
        _selected is { Kind: "furniture" } s ? _session?.Model.Furniture.FirstOrDefault((p) => p.Id == s.Id) : null;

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
