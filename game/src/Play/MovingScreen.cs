using Godot;
using Hearth.Build;
using static Hearth.Hud.HudParts;

namespace Hearth.Play;

/// <summary>Only Godot's thread touches this layer. The sim publishes immutable counts.</summary>
public partial class MovingScreen : CanvasLayer
{
    readonly PlaySession _session;
    ulong _started;
    Label _stage = null!;
    ProgressBar _progress = null!;

    public MovingScreen(PlaySession session) => _session = session;

    public override void _Ready()
    {
        Layer = 110;
        Visible = false;
        var shade = new ColorRect { Color = new Color(0.08f, 0.09f, 0.1f, .78f), Theme = BuildTheme.Get() };
        AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var center = new CenterContainer();
        shade.AddChild(center);
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var panel = new PanelContainer();
        center.AddChild(panel);
        var column = Column(12);
        column.CustomMinimumSize = new Vector2(340, 0);
        panel.AddChild(column);
        column.AddChild(Text("PanelTitle", "Moving house"));
        _stage = Text("BodyLabel");
        column.AddChild(_stage);
        _progress = new ProgressBar { ShowPercentage = false, CustomMinimumSize = new Vector2(0, 12) };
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
        _stage.Text = move.Total == 0 ? move.Stage : $"{move.Stage}  ·  {move.Done} of {move.Total}";
        _progress.Visible = move.Total > 0;
        _progress.MaxValue = move.Total;
        _progress.Value = move.Done;
    }
}
