using Godot;

namespace Hearth.Play;

/// <summary>
/// The HUD's live portrait (renderPortrait in the web build): a small viewport on the same world,
/// a camera in front of the controlled person's face, redrawn a few times a second.
/// <para>It sees only the person it is of (<see cref="Layer"/>, set on their meshes alone by <see cref="Show"/> and
/// <see cref="Watch"/>: someone in a talk stands where its camera is, and the picture was the back of their head)
/// against a plain backdrop, lit by the lane's sun and lamps and a fill of its own, with its own light <see cref="Environment"/>:
/// the lane's tonemap without SDFGI, volumetric fog, SSR, SSIL, SSAO or glow. Every
/// viewport keeps its own buffers for those effects, and every surface it draws needs pipelines for its
/// sample count; drawing the whole street again for a 192-pixel face cost as much memory as the main view.
/// On a slow (software) renderer the figure can be missing from the first portraits while its pipelines
/// for this viewport compile.</para>
/// </summary>
public partial class PortraitView : SubViewport
{
    readonly PeopleView _people;
    readonly Environment? _lane;
    readonly Environment _light = new();
    /// <summary>How far under the face the view is centred, so the chin clears the mood's word (metres).</summary>
    const float Sill = 0.04f;

    readonly Camera3D _eye = new() { Fov = 26, Near = 0.05f, Far = 30, CullMask = Layer };
    /// <summary>The render layer the person in the picture is drawn on besides the first (layer 11).</summary>
    public const uint Layer = 1u << 10;
    /// <summary>The portrait's backdrop, a warm paper.</summary>
    static readonly Color Backdrop = Color.FromHtml("#e8dccb");
    /// <summary>The fill that lights a face at any hour; the sun and the lamps still shape it.</summary>
    static readonly Color Fill = Color.FromHtml("#fff1e2");
    const float FillEnergy = 0.7f;
    double _clock;

    public PortraitView(PeopleView people, Environment? lane = null)
    {
        _people = people;
        _lane = lane;
        Name = "Portrait";
        Size = new Vector2I(192, 192);
        TransparentBg = false;
        RenderTargetUpdateMode = UpdateMode.Disabled;
        Msaa3D = Msaa.Msaa2X;
    }

    /// <summary>Whose picture it is.</summary>
    Node? _shown;

    /// <summary>Keeps the portrait's layer right on every mesh that enters the tree under <paramref name="people"/>.</summary>
    public void Watch(SceneTree tree, Node people) => tree.NodeAdded += (node) =>
    {
        if (node is VisualInstance3D visual && people.IsAncestorOf(visual)) Mark(visual);
    };

    void Mark(VisualInstance3D visual)
    {
        // (Not a sleeper's cover: seen from over the pillow it hides half the face.)
        bool seen = visual is not Hearth.People.DuvetView && visual.GetParent() is not Hearth.People.DuvetView
            && _shown is { } shown && IsInstanceValid(shown) && shown.IsAncestorOf(visual);
        uint layers = seen ? visual.Layers | Layer : visual.Layers & ~Layer;
        if (layers != visual.Layers) visual.Layers = layers;
    }

    /// <summary>The picture is of this person from now on, and of nobody else.</summary>
    void Show(Node person)
    {
        if (ReferenceEquals(_shown, person)) return;
        var before = _shown;
        _shown = person;
        if (before is not null && IsInstanceValid(before)) MarkAll(before);
        MarkAll(person);
    }

    void MarkAll(Node node)
    {
        if (node is VisualInstance3D visual) Mark(visual);
        foreach (var child in node.GetChildren(true)) MarkAll(child);
    }

    public Texture2D Texture => GetTexture();

    public override void _Ready()
    {
        AddChild(_eye);
        if (_lane != null)
        {
            Match();
            _eye.Environment = _light;
        }
    }

    /// <summary>The lane's sky and tonemap, which the atmosphere moves with the hour and weather.</summary>
    void Match()
    {
        if (_lane is not { } lane) return;
        _light.BackgroundMode = Environment.BGMode.Color;
        _light.BackgroundColor = Backdrop;
        _light.Sky = lane.Sky;
        // (Its own soft fill, not the lane's: at night the sky gives next to nothing, and the face went black.)
        _light.AmbientLightSource = Environment.AmbientSource.Color;
        _light.AmbientLightColor = Fill;
        _light.AmbientLightEnergy = FillEnergy / Mathf.Max(0.1f, lane.TonemapExposure);
        _light.ReflectedLightSource = lane.ReflectedLightSource;
        _light.TonemapMode = lane.TonemapMode;
        _light.TonemapExposure = lane.TonemapExposure;
        _light.AdjustmentEnabled = lane.AdjustmentEnabled;
        _light.AdjustmentSaturation = lane.AdjustmentSaturation;
        _light.AdjustmentContrast = lane.AdjustmentContrast;
    }

    /// <summary>Aim at this person's face and redraw now and then (about three times a second).</summary>
    public void Follow(string? id, double delta)
    {
        _clock -= delta;
        if (_clock > 0 || id == null) return;
        _clock = 0.35;
        // (At the end of the frame, once people have taken this frame's pose: aimed before it, the picture was empty when someone sat up out of bed in one step.)
        Callable.From(() => Aim(id)).CallDeferred();
    }

    void Aim(string id)
    {
        foreach (var (who, person) in _people.People())
        {
            if (who != id || person.Figure is not { } figure) continue;
            Show(person);
            // (From the pose, not the attachment, which follows a frame late.)
            var head = person.HeadWorld;
            var faces = figure.Skeleton.GlobalBasis * figure.Skeleton.GetBoneGlobalPose(Hearth.People.Bone.Head).Basis;
            // Where the face looks (the head turns to a talk partner while the body keeps its heading),
            // else the body's heading.
            var ahead = faces.Z.Normalized();
            // Lying down (on the back or on a side, or half up from it), the face is looked at as it lies, the crown at the top.
            bool lying = faces.Y.Normalized().Y < 0.6f;
            if (lying)
            {
                var under = head - faces.Y.Normalized() * Sill;
                _eye.LookAtFromPosition(under + ahead * 0.95f, under, faces.Y.Normalized());
                Redraw();
                return;
            }
            ahead.Y = 0;
            if (ahead.LengthSquared() < 1e-4f) ahead = person.GlobalTransform.Basis.Z;
            ahead.Y = 0;
            ahead = ahead.LengthSquared() < 1e-4f ? Vector3.Back : ahead.Normalized();
            var at = head + ahead * 0.95f + new Vector3(0, 0.08f, 0);
            var drop = Vector3.Down * Sill;
            _eye.LookAtFromPosition(at + drop, head + drop, Vector3.Up);
            Redraw();
            return;
        }
    }

    void Redraw()
    {
        _eye.Current = true;
        Match();
        RenderTargetUpdateMode = UpdateMode.Once;
    }
}
