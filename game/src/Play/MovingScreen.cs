using Godot;
using Hearth.Hud.Glass;

namespace Hearth.Play;

/// <summary>Only Godot's thread touches this layer. The sim publishes immutable counts.</summary>
public partial class MovingScreen : CanvasLayer
{
    readonly PlaySession _session;
    ulong _started;
    Label _stage = null!;
    Bar _progress = null!;
    Dimmer _shade = null!;
    CenterContainer _center = null!;

    public MovingScreen(PlaySession session) => _session = session;

    public override void _Ready()
    {
        Layer = 110;
        Visible = false;
        _shade = new Dimmer { Theme = Kit.Theme() };
        _shade.Dim(.42f);
        AddChild(_shade);
        _center = new CenterContainer();
        AddChild(_center);
        _center.Theme = Kit.Theme();
        var panel = new GlassSheet(26);
        _center.AddChild(panel);
        var column = Kit.Column(12);
        column.CustomMinimumSize = new Vector2(420, 0);
        panel.AddChild(column);
        column.AddChild(Kit.Words("Moving day", 27, 760));
        _stage = Kit.Words("", 19, 560, figures: true);
        column.AddChild(_stage);
        _progress = new Bar();
        column.AddChild(_progress);
        _session.MoveStarted += Start;
        SetProcess(false);
        SetProcessInput(false);
    }

    public override void _ExitTree() => _session.MoveStarted -= Start;

    void Start()
    {
        _started = Time.GetTicksMsec();
        SetProcessInput(true);
        SetProcess(true);
    }

    public override void _Input(InputEvent input) => GetViewport().SetInputAsHandled();

    public override void _Process(double delta)
    {
        if (_session.Moving is not { } move)
        {
            Visible = false;
            SetProcessInput(false);
            SetProcess(false);
            return;
        }
        if (Time.GetTicksMsec() - _started < 300) return;
        Visible = true;
        // (As large as the rest of the interface in this window.)
        var window = GetViewport().GetVisibleRect().Size;
        var scale = Kit.ScaleFor(window);
        Scale = Vector2.One * scale;
        _shade.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        (_shade.Size, _center.Size) = (window / scale, window / scale);
        _stage.Text = move.Total == 0 ? move.Stage : $"{move.Stage}  ·  {move.Done} of {move.Total}";
        _progress.Visible = move.Total > 0;
        if (move.Total > 0) _progress.Share = move.Done / (float)move.Total;
    }
}
