using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Hearth.Anim;
using Hearth.Hud.Glass;
using Hearth.People;
using CoreLook = Hearth.Core.Sim.Appearance;
using Expression = Hearth.Anim.Expression;

namespace Hearth.Play;

/// <summary>
/// The pictures in the HUD's hoops: anyone's head and shoulders, whoever they are and wherever they are, on nothing, all in
/// the same light. One small room of its own, apart from the lane (its own world): the person is read from
/// the figures on disk, stood in it, drawn once and let go, so a picture costs nothing after it is made. The camera is set
/// by the head: the top of the hair (or a hat) at 14 % of the height and the chin at 74 %, children and tall hair alike.
/// <para>A picture is made when a hoop asks for it (<see cref="Of"/>) and again when the look or the mood has changed; the old one stays
/// up meanwhile. The newest 32 are kept.</para>
/// </summary>
public sealed partial class FaceStudio : SubViewport, Faces.ISource
{
    /// <summary>What a picture is of: the look, the years it shows, and the emotion.</summary>
    public readonly record struct Sitter(CoreLook Look, string Stage, string Emotion);

    const int Side = 384, Kept = 32;
    const float HairTop = FaceCheck.HairTop, ChinAt = 0.74f;
    const float Fov = 16;

    readonly Func<string, Sitter?> _who;
    readonly Func<bool> _busy;
    /// <summary>The played person: theirs is the first picture made, and it waits for nobody.</summary>
    public Func<string?>? First { get; init; }
    readonly Camera3D _eye = new() { Fov = Fov, Near = 0.05f, Far = 12 };
    readonly Node3D _stage = new() { Name = "Stage" };

    sealed class Print
    {
        public required ImageTexture Picture;
        public ulong Asked;
    }

    readonly Dictionary<string, Print> _kept = new();
    /// <summary>The last picture of each person, whatever they looked like: shown until the new one is there.</summary>
    readonly Dictionary<string, ImageTexture> _last = new();
    readonly LinkedList<(string Id, string Key, Sitter Of)> _asked = new();
    readonly HashSet<string> _failed = new();
    /// <summary>Where the hair of a look ends, in metres: the next face of the same look is aimed right at once.</summary>
    readonly Dictionary<string, float> _tops = new();
    readonly Dictionary<CoreLook, string> _keys = new(ReferenceEqualityComparer.Instance);

    (string Id, string Key, Sitter Of)? _job;
    ulong _since;
    Task<(Person Person, float Chin)>? _cut;
    Person? _person;
    float _chin, _top;
    int _step, _tries, _rounds;

    /// <summary>Pictures made so far, and what the slowest frame of making one took on this side (milliseconds).</summary>
    public int Made { get; private set; }
    /// <summary>Seconds from asking to the picture, all of them together.</summary>
    public double Waited { get; private set; }
    public double Slowest { get; private set; }
    /// <summary>Pictures that were taken and not shown, because they were no face.</summary>
    public int Refused { get; private set; }

    /// <summary>The picture of them as they look now is there (or cannot be made): nothing to wait for.</summary>
    public bool Settled(string id)
    {
        if (_who(id) is not { } sitter) return false;
        Of(id);
        var key = KeyOf(id, sitter);
        return _kept.ContainsKey(key) || _failed.Contains(key);
    }

    /// <summary>Other people are in the lane now (another day was opened): what they looked like before is no use.</summary>
    public void Forget()
    {
        _last.Clear();
        _failed.Clear();
    }

    /// <summary>What is wrong with the picture the hoops show of them, or null (the scripted player asks).</summary>
    public string? FaultOf(string id)
    {
        if (Of(id) is not ImageTexture shown) return "no picture of them yet";
        var image = shown.GetImage();
        image.ClearMipmaps();
        return FaceCheck.Fault(image.GetData(), Side);
    }

    /// <summary>Their picture is made again from the start, the camera on the floor as in a new game, or up where somebody taller was (a check's).</summary>
    public void Again(string id)
    {
        if (_who(id) is not { } sitter) return;
        _kept.Remove(KeyOf(id, sitter));
        _tops.Clear();
        if (_job == null) _eye.Position = Made % 2 == 0 ? Vector3.Zero : new Vector3(0, 2.6f, 1.4f);
        Of(id);
    }

    /// <param name="who">A person's look now, or null for nobody.</param>
    /// <param name="busy">True while the lane's own figures are being cut: they come first.</param>
    public FaceStudio(Func<string, Sitter?> who, Func<bool>? busy = null)
    {
        (_who, _busy) = (who, busy ?? (() => false));
        Name = "FaceStudio";
        Size = new Vector2I(Side, Side);
        OwnWorld3D = true;
        TransparentBg = true;
        Msaa3D = Msaa.Msaa4X;
        RenderTargetUpdateMode = UpdateMode.Disabled;
        ProcessMode = ProcessModeEnum.Always;
        // Nothing here glides from one place to the next: it stands where it is put.
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
    }

    public FaceStudio() : this((_) => null) { }

    public override void _Ready()
    {
        HumanAsset.Load();
        FigureShaders.Ready();
        AddChild(_stage);
        AddChild(_eye);
        _eye.Environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.ClearColor,
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.86f, 0.83f, 0.82f),
            AmbientLightEnergy = 0.75f,
            TonemapMode = Godot.Environment.ToneMapper.Agx,
            TonemapExposure = 1.12f,
            AdjustmentEnabled = true,
            AdjustmentSaturation = 1.12f,
        };
        // A window up on the left, and what the room gives back.
        _stage.AddChild(new DirectionalLight3D { LightEnergy = 2.0f, LightColor = new Color(1, 0.95f, 0.88f), RotationDegrees = new Vector3(-34, -30, 0), ShadowEnabled = true, ShadowBlur = 2, DirectionalShadowMaxDistance = 6, DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal });
        _stage.AddChild(new DirectionalLight3D { LightEnergy = 0.55f, LightColor = new Color(0.86f, 0.9f, 1), RotationDegrees = new Vector3(-12, 70, 0) });
        _stage.AddChild(new DirectionalLight3D { LightEnergy = 0.9f, LightColor = new Color(1, 0.96f, 0.9f), RotationDegrees = new Vector3(-28, 165, 0) });
    }

    /// <summary>Four faces do for a picture this size, and it is not made anew each time a mood shifts a little.</summary>
    static (string Name, Expression Face) FaceOf(string emotion)
    {
        var (name, face) = emotion switch
        {
            "cheerful" or "happy" or "flirty" or "excited" or "proud" or "inspired" => ("glad", FaceMap.For("cheerful", 0.5f)),
            "sad" or "lonely" or "tired" or "bored" or "hungry" or "grubby" or "embarrassed" or "grieving" => ("low", FaceMap.For("sad", 0.35f)),
            "angry" or "tense" or "uneasy" or "restless" or "jealous" or "scared" => ("sharp", FaceMap.For("tense", 0.7f)),
            _ => ("calm", FaceMap.For("content", 0.6f)),
        };
        // (The head stays up: it is looked at.)
        return (name, face with { Droop = 0, Slump = 0, Saccades = 0, Lids = 0 });
    }

    string KeyOf(string id, Sitter of)
    {
        // (A look is a new object when it changes, and writing it out is not free.)
        if (!_keys.TryGetValue(of.Look, out var look))
        {
            if (_keys.Count > 200) _keys.Clear();
            _keys[of.Look] = look = LookBridge.KeyOf(of.Look);
        }
        return $"{id}|{of.Stage}|{FaceOf(of.Emotion).Name}|{look}";
    }

    public Texture2D? Of(string id, Cut cut = Cut.Head)
    {
        if (_who(id) is not { } sitter) return _last.GetValueOrDefault(id);
        var key = KeyOf(id, sitter);
        if (_kept.TryGetValue(key, out var print))
        {
            print.Asked = Godot.Time.GetTicksMsec();
            return _last[id] = print.Picture;
        }
        if (!_failed.Contains(key) && _job?.Key != key)
        {
            // (Only their newest look, and the last to be asked for first: it is what the player just opened.)
            for (var node = _asked.First; node != null; node = node.Next) if (node.Value.Id == id) { _asked.Remove(node); break; }
            _asked.AddFirst((id, key, sitter));
            SetProcess(true);
        }
        return _last.GetValueOrDefault(id);
    }

    public override void _Process(double delta)
    {
        if (_job == null)
        {
            if (_asked.Count == 0) { SetProcess(false); return; }
            var first = First?.Invoke();
            var node = _asked.First!;
            for (var n = node; n != null; n = n.Next) if (n.Value.Id == first) { node = n; break; }
            if (node.Value.Id != first && _busy()) return;
            var next = node.Value;
            _asked.Remove(node);
            _job = next;
            _since = Godot.Time.GetTicksMsec();
            var look = LookBridge.ToDrawn(next.Of.Look, next.Id, next.Of.Stage);
            _cut = Task.Run(() =>
            {
                using var cached = FigureCache.Open();
                using (MeshSource.Packing())
                {
                    var made = Person.Build(look);
                    return (made, new FaceSpots(made.Figure.Person).Chin);
                }
            });
            return;
        }
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try { Step(); }
        catch (Exception error)
        {
            GD.PushWarning($"No picture of {_job?.Id}: {error.Message}");
            Drop(failed: true);
        }
        Slowest = Math.Max(Slowest, clock.Elapsed.TotalMilliseconds);
    }

    void Step()
    {
        if (_person == null)
        {
            if (_cut is not { IsCompleted: true } cut) return;
            _cut = null;
            (_person, _chin) = cut.Result;
            _person.Frozen = true;
            _person.Mood = FaceOf(_job!.Value.Of.Emotion).Face;
            _person.SetPose(PoseKind.Idle, 0);
            _person.Rotation = new Vector3(0, -0.12f, 0);
            _stage.AddChild(_person);
            (_step, _tries, _rounds, _top) = (0, 0, 0, _tops.GetValueOrDefault(TopKey, float.NaN));
            return;
        }
        // The full meshes, and the face's own paint.
        _person.Figure.KeepNear(0);
        if ((!_person.Figure.NearIn && !_person.Figure.NearLost || _person.Figure.FacePending) && _step++ < 600) return;
        if (_step < 1000) { _step = 1000; return; }
        switch (_step++)
        {
            case 1000: case 1001: return;
            case 1002: Aim(); return;
            // (A camera moved in this frame may be drawn from where it was: the picture is taken in the next.)
            case 1003: RenderTargetUpdateMode = UpdateMode.Once; return;
            // (It is drawn at the end of that frame, and read back from the card after.)
            case 1004: case 1005: return;
            default: break;
        }
        var image = GetTexture().GetImage();
        if (image != null && image.GetFormat() != Image.Format.Rgba8) image.Convert(Image.Format.Rgba8);
        var data = image?.GetData() ?? [];
        var hair = image == null ? -1 : FaceCheck.FirstRow(data, Side);
        // Nothing yet: the card may still be readying what draws them.
        if (hair < 0)
        {
            if (++_tries > 30) { Drop(failed: true); return; }
            _step = 1001;
            return;
        }
        // The hair, or the hat, is where the picture says it is: once more by that, if it is off.
        if (Math.Abs(hair / (float)Side - HairTop) > 0.015f && _tries < 33)
        {
            _tries = Math.Max(_tries, 31) + 1;
            _top = _eye.GlobalPosition.Y + (0.5f - hair / (float)Side) * Tall;
            _step = 1002;
            return;
        }
        // It is looked at before it is shown: what is no face is taken again from the start, and after that the hoop keeps what it has.
        if (FaceCheck.Fault(data, Side) is { } wrong)
        {
            Refused++;
            GD.Print($"Portrait of {_job!.Value.Id} not used: {wrong}");
            _tops.Remove(TopKey);
            if (++_rounds > 2) { Drop(failed: true); return; }
            (_tries, _step, _top) = (0, 1002, float.NaN);
            return;
        }
        if (_tops.Count > 200) _tops.Clear();
        _tops[TopKey] = _top;
        image!.GenerateMipmaps();
        var (id, key, _) = _job!.Value;
        var picture = ImageTexture.CreateFromImage(image);
        _kept[key] = new Print { Picture = picture, Asked = Godot.Time.GetTicksMsec() };
        _last[id] = picture;
        while (_kept.Count > Kept)
        {
            var old = _kept.MinBy((k) => k.Value.Asked);
            _kept.Remove(old.Key);
            foreach (var who in _last.Where((l) => l.Value == old.Value.Picture).Select((l) => l.Key).ToList()) _last.Remove(who);
        }
        Made++;
        Waited += (Godot.Time.GetTicksMsec() - _since) / 1000.0;
        Drop(failed: false);
        Faces.Tell(id);
    }

    string TopKey => $"{_job!.Value.Of.Stage}|{LookBridge.KeyOf(_job.Value.Of.Look)}";

    void Drop(bool failed)
    {
        if (failed && _job is { } job) _failed.Add(job.Key);
        _person?.QueueFree();
        (_person, _job, _cut) = (null, null, null);
    }

    /// <summary>How high the picture is at the person's face, in metres.</summary>
    float Tall = 0.4f;

    void Aim()
    {
        var marks = _person!.Figure.Plan.Marks;
        var chin = _chin * marks.Scale;
        if (float.IsNaN(_top)) _top = marks.Crown * marks.Scale + 0.03f;
        Tall = Math.Clamp((_top - chin) / (ChinAt - HairTop), 0.2f, 1.2f);
        var head = _person.HeadWorld;
        var middle = _top + HairTop * Tall - 0.5f * Tall;
        var away = Tall / 2 / Mathf.Tan(Mathf.DegToRad(Fov / 2));
        _eye.LookAtFromPosition(new Vector3(head.X, middle, head.Z + away), new Vector3(head.X, middle, head.Z), Vector3.Up);
        _eye.Current = true;
    }

    public override void _ExitTree()
    {
        if (ReferenceEquals(Faces.Source, this)) Faces.Source = null;
        _person?.QueueFree();
        // (Someone half built must not be let go of by two threads.)
        if (_cut is { } cut)
        {
            try { if (cut.Wait(4000)) cut.Result.Item1.QueueFree(); }
            catch (AggregateException) { }
        }
    }
}
