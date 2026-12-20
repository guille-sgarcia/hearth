using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Hearth.Core.Creator;
using Hearth.Core.Sim.Look;
using Hearth.People;
using Hearth.Play;
using CoreLook = Hearth.Core.Sim.Appearance;

namespace Hearth.Creator;

/// <summary>
/// Picture tiles (<see cref="TilePictures"/>): a small offscreen stage that draws the person wearing a
/// hair, makeup or accessory choice, one at a time, and keeps each picture in memory and in
/// <c>user://tile-pictures/</c>, keyed by the look and framing, so a tile is drawn once ever. A figure
/// that only needs paint to show the next choice (makeup) is repainted rather than cut again. It
/// waits while the creator's own stage is cutting a figure.
/// </summary>
public partial class TilePainter : SubViewport
{
    public const int Pixels = 112;
    const string Folder = "user://tile-pictures";

    sealed class Job
    {
        public required string Key;
        public required CoreLook Look;
        public required string Framing;
        public readonly List<Action<Texture2D>> Ready = new();
    }

    readonly Dictionary<string, Texture2D> _done = new();
    readonly LinkedList<Job> _queue = new();
    readonly Dictionary<string, Job> _queued = new();
    readonly Node3D _root = new() { Name = "Studio" };
    readonly Camera3D _camera = new() { Name = "Camera", Fov = 26, Current = true };
    Job? _job;
    Task<Person>? _build;
    Person? _person;
    Dictionary<string, string>? _personFlat;
    int _wait;
    /// <summary>True while something more urgent runs (the stage cutting a figure): the painter waits.</summary>
    public Func<bool> Busy = () => false;

    /// <summary>Nothing waiting to be drawn.</summary>
    public bool Idle => _job == null && _queue.Count == 0;

    /// <summary>Pictures drawn this session (for previews and tests).</summary>
    public int Painted { get; private set; }

    public TilePainter()
    {
        Name = "TilePainter";
        OwnWorld3D = true;
        TransparentBg = true;
        Size = new Vector2I(Pixels, Pixels);
        Msaa3D = Viewport.Msaa.Msaa2X;
        RenderTargetUpdateMode = UpdateMode.Disabled;
    }

    public override void _Ready()
    {
        AddChild(_root);
        _root.AddChild(_camera);
        _root.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-35, 35, 0), LightEnergy = 1.1f });
        _root.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-10, -140, 0), LightEnergy = 0.35f });
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.ClearColor,
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.78f, 0.76f, 0.74f), AmbientLightEnergy = 0.55f,
            TonemapMode = Godot.Environment.ToneMapper.Filmic,
        };
        _root.AddChild(new WorldEnvironment { Environment = env });
        DirAccess.MakeDirRecursiveAbsolute(Folder);
    }

    /// <summary>
    /// The picture for this look in this framing: at once if it was drawn before (here or on disk),
    /// else null, and <paramref name="ready"/> is called when it has been drawn.
    /// </summary>
    public Texture2D? Get(CoreLook look, string framing, Action<Texture2D> ready)
    {
        var key = TilePictures.Key(look, framing);
        if (_done.TryGetValue(key, out var tex)) return tex;
        var path = $"{Folder}/{key}.png";
        if (FileAccess.FileExists(path))
        {
            var image = Image.LoadFromFile(ProjectSettings.GlobalizePath(path));
            if (image != null && !image.IsEmpty())
            {
                tex = ImageTexture.CreateFromImage(image);
                _done[key] = tex;
                return tex;
            }
        }
        if (!_queued.TryGetValue(key, out var job))
        {
            job = new Job { Key = key, Look = look, Framing = framing };
            _queued[key] = job;
            _queue.AddLast(job);
        }
        job.Ready.Add(ready);
        return null;
    }

    /// <summary>Forget waiting pictures (the drawer moved on); the one being drawn finishes.</summary>
    public void Clear()
    {
        foreach (var job in _queue) _queued.Remove(job.Key);
        _queue.Clear();
    }

    public override void _Process(double delta)
    {
        if (_job == null)
        {
            if (_queue.Count == 0 || Busy()) return;
            _job = _queue.First!.Value;
            _queue.RemoveFirst();
            Start(_job);
            return;
        }
        if (_build != null)
        {
            if (!_build.IsCompleted) return;
            var built = _build;
            _build = null;
            if (!built.IsCompletedSuccessfully)
            {
                GD.PushWarning($"tile picture: could not build {_job.Key}: {built.Exception?.GetBaseException().Message}");
                Finish(null);
                return;
            }
            Show(built.Result, _job);
            return;
        }
        if (_person?.Figure is { FacePending: true } fig) { fig.Settle(); return; }
        if (--_wait > 0) return;
        if (_wait == 0)
        {
            Aim(_job.Framing);
            RenderTargetUpdateMode = UpdateMode.Always;
            return;
        }
        if (_wait > -3) return;
        Finish(GetTexture().GetImage());
    }

    void Start(Job job)
    {
        var flat = LookPalette.Flat(job.Look.ToRender());
        var drawn = LookBridge.ToDrawn(job.Look);
        // Paint (and height) only: the figure on this stage is repainted, not cut again.
        if (_person != null && _personFlat != null && LookRoute.Of(_personFlat, flat) is LookRouteKind.InPlace or LookRouteKind.Same
            && _person.Edit(drawn) == Figure.Edited.Done)
        {
            _personFlat = flat;
            _wait = 3;
            return;
        }
        _personFlat = flat;
        _build = Task.Run(() => Person.Build(drawn));
    }

    void Show(Person person, Job job)
    {
        if (_person != null)
        {
            _root.RemoveChild(_person);
            _person.QueueFree();
        }
        _person = person;
        person.Frozen = true;
        person.SetPose(PoseKind.Idle, 0);
        _root.AddChild(person);
        _wait = 3;
    }

    /// <summary>The camera on what the slot shows: the hair, the face, the eyes, the neck.</summary>
    void Aim(string framing)
    {
        if (_person == null) return;
        var head = _person.HeadWorld;
        float s = _person.Figure?.Plan.Marks.Scale ?? 1;
        (Vector3 at, Vector3 from, float dist) = framing switch
        {
            "hair" => (head + new Vector3(0, -0.06f, 0) * s, new Vector3(0.95f, 0.12f, 1), 0.9f),
            "eyes" => (head + new Vector3(0, 0.005f, 0.02f) * s, new Vector3(0.12f, 0.04f, 1), 0.36f),
            "neck" => (head + new Vector3(0, -0.2f, 0.02f) * s, new Vector3(0.2f, 0.12f, 1), 0.62f),
            _ => (head + new Vector3(0, -0.02f, 0.02f) * s, new Vector3(0.18f, 0.03f, 1), 0.62f),
        };
        _camera.Position = at + from.Normalized() * dist * s;
        _camera.LookAt(at, Vector3.Up);
    }

    void Finish(Image? image)
    {
        RenderTargetUpdateMode = UpdateMode.Disabled;
        var job = _job!;
        _job = null;
        _queued.Remove(job.Key);
        _wait = 0;
        if (image == null || image.IsEmpty()) return;
        image.SavePng($"{Folder}/{job.Key}.png");
        var tex = ImageTexture.CreateFromImage(image);
        _done[job.Key] = tex;
        Painted++;
        foreach (var ready in job.Ready) ready(tex);
    }

    public override void _ExitTree()
    {
        _person?.QueueFree();
        _person = null;
    }
}
