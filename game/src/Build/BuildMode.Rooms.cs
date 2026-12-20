using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Building;
using Hearth.Core.Sim;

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
    Node3D? _roomTags;
    Dictionary<string, RoomScore> _lastRooms = new();
    double _entryHome = double.NaN;

    /// <summary>The household's scored rooms now (every story).</summary>
    public List<RoomScore> RoomScoresNow => HomeRooms.OfBuilding(_world);

    /// <summary>The house's score now, and when build mode opened.</summary>
    public (double Now, double Entry) HomeScore => (RoomScores.HouseScore(RoomScoresNow), _entryHome);

    static readonly Color Warm = Color.FromHtml("#3f8f5a");
    static readonly Color Cold = Color.FromHtml("#b4492f");
    static readonly Color Plain = Color.FromHtml("#3a302a");

    /// <summary>Recolour the tags and say what an edit did to the rooms (null: just redraw, nothing to say).</summary>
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
                var line = $"{room.Title} {Signed(room.Score)} (was {Signed(was.Score)})";
                Toast(line);
                break;
            }
        }
        _lastRooms = now;
        foreach (var child in _roomTags.GetChildren()) child.QueueFree();
        _roomTags.Transform = Household.Transform;
        var groundTop = (float)Stories.GroundWallTop(_session.Model);
        foreach (var room in rooms)
        {
            if (room.Story != _level || room.Kind == "hall") continue;
            var tone = room.Score >= 2 ? Warm : room.Score <= -2 ? Cold : Plain;
            var tag = new Label3D
            {
                Name = $"RoomTag_{room.RoomId}",
                Text = $"{room.Title} {Signed(room.Score)}\n{RoomScores.FactorLine(room)}",
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                NoDepthTest = true,
                FixedSize = true,
                PixelSize = 0.00055f,
                FontSize = 30,
                OutlineSize = 10,
                Modulate = tone,
                OutlineModulate = new Color(1f, 0.98f, 0.94f, 0.92f),
                RenderPriority = 10,
                OutlineRenderPriority = 9,
                Position = new Vector3((float)room.Centre.X, (float)Stories.StoryBaseY(_level, groundTop) + 2.1f, (float)room.Centre.Z),
            };
            _roomTags.AddChild(tag);
        }
    }

    Node3D AddTags()
    {
        var node = new Node3D { Name = "RoomTags" };
        AddChild(node);
        return node;
    }

    static string Signed(double v) => v > 0 ? $"+{v:0.#}" : v < 0 ? $"−{-v:0.#}" : "0";

    /// <summary>"Rooms +1.8 (was +0.5)" for the bar.</summary>
    public string HomeLine()
    {
        var (now, entry) = HomeScore;
        var was = double.IsNaN(entry) || Math.Abs(now - entry) < 0.05 ? "" : $" (was {Signed(entry)})";
        return $"Rooms {Signed(now)}{was}";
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

    /// <summary>Finish the selected piece in a swatch (saved with the house, drawn the same in play).</summary>
    public void SetFinish(string swatchId)
    {
        if (SelectedPiece is not { } piece || Swatches.Of(swatchId) is not { } swatch) return;
        Commit(Revise.TrySetPieceFinish(_session.Model, piece.Id, swatch.Id), $"{Catalog.EntryOf(piece)?.Label ?? "Piece"} in {swatch.Label.ToLowerInvariant()}");
    }

    /// <summary>A piece's decor value now (its own and its finish's).</summary>
    public static double DecorOf(FurniturePiece piece) => Catalog.DecorOf(piece);
}
