using System.Collections.Generic;
using Godot;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Hud.Rest;

/// <summary>What the camera looks into: a house, whether it has another floor, and which one is looked at.</summary>
public sealed record HouseSeen(string Id, bool Upper, int Story);

/// <summary>Beside the menu while a house is in view: the other floor, and the walls. The same as the rows of View, one press away.</summary>
public sealed partial class HouseView : Control
{
    /// <summary>The width that is kept for it, there or not, so nothing moves when it comes.</summary>
    public const float Room = 46 + 14;
    public readonly RoundButton Floor, Walls;

    public HouseView(TownBlock town)
    {
        Name = "HouseView";
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        AddChild(Floor = new RoundButton("upstairs", 46, "", town.TurnFloor) { Name = "FloorButton" });
        AddChild(Walls = new RoundButton("wall", 46, "", town.TurnWalls) { Name = "WallsButton" });
        Floor.Size = Walls.Size = new Vector2(46, 46);
        Walls.Position = new Vector2(0, 56);
        Size = new Vector2(46, 102);
    }

    public HouseView() : this(null!) { }

    public IEnumerable<Control> Stops => [Floor, Walls];

    public void Paint(HouseSeen? seen, int story, string walls)
    {
        if (Kit.Shown(this) != (seen != null)) Kit.Show(this, seen != null, new Vector2(12, 0));
        if (seen == null) return;
        if (Floor.Visible != seen.Upper) Floor.Visible = seen.Upper;
        Floor.Icon = story == 1 ? "stairs" : "upstairs";
        Floor.Number = seen.Upper ? $"{story + 1}" : "";
        Floor.Tip = story == 1 ? "Floor 2 · press for floor 1" : "Floor 1 · press for floor 2";
        Walls.Icon = walls switch { "down" => "foundation", "up" => "house", _ => "wall" };
        Walls.Tip = walls switch { "down" => "Walls: hidden · press for whole", "up" => "Walls: whole · press to cut", _ => "Walls: cut · press to hide" };
    }
}
