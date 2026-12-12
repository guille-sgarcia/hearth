using Godot;

namespace Hearth.Play;

/// <summary>
/// The HUD's live portrait (renderPortrait in the web build): a small viewport on the same world,
/// a camera in front of the controlled person's face, redrawn a few times a second.
/// </summary>
public partial class PortraitView : SubViewport
{
    readonly PeopleView _people;
    readonly Camera3D _eye = new() { Fov = 26, Near = 0.05f, Far = 30 };
    double _clock;

    public PortraitView(PeopleView people)
    {
        _people = people;
        Name = "Portrait";
        Size = new Vector2I(192, 192);
        TransparentBg = false;
        RenderTargetUpdateMode = UpdateMode.Disabled;
        Msaa3D = Msaa.Msaa2X;
    }

    public Texture2D Texture => GetTexture();

    public override void _Ready() => AddChild(_eye);

    /// <summary>Aim at this person's face and redraw now and then (about three times a second).</summary>
    public void Follow(string? id, double delta)
    {
        _clock -= delta;
        if (_clock > 0 || id == null) return;
        _clock = 0.35;
        foreach (var (who, person) in _people.People())
        {
            if (who != id || person.Figure is not { } figure) continue;
            var head = figure.HeadAttach.GlobalPosition + new Vector3(0, 0.06f, 0);
            var ahead = person.GlobalTransform.Basis.Z;
            ahead.Y = 0;
            ahead = ahead.LengthSquared() < 1e-4f ? Vector3.Back : ahead.Normalized();
            var at = head + ahead * 0.95f + new Vector3(0, 0.08f, 0);
            _eye.LookAtFromPosition(at, head, Vector3.Up);
            _eye.Current = true;
            RenderTargetUpdateMode = UpdateMode.Once;
            return;
        }
    }
}
