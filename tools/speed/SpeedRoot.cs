using Godot;

namespace Hearth;

// The same world at the same render resolution. Only the final window shrinks.
public partial class SpeedRoot : Node
{
    public override void _Ready()
    {
        var main = GD.Load<PackedScene>("res://scenes/Main.tscn").Instantiate();
        if (System.Environment.GetEnvironmentVariable("SPEED_TINY") != "1")
        {
            AddChild(main);
            return;
        }
        var view = new SubViewport
        {
            Size = new Vector2I(1920, 1080),
            OwnWorld3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always
        };
        AddChild(view);
        AddChild(new TextureRect
        {
            Texture = view.GetTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            Size = new Vector2(160, 90)
        });
        view.AddChild(main);
    }
}
