using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Hearth.Hud.Glass;
using Hearth.People;
using Hearth.Portraits;
using CoreLook = Hearth.Core.Sim.Appearance;

namespace Hearth.Play;

/// <summary>
/// The pictures of people in the interface, whoever they are and wherever they are: a cut-out bust, on nothing, all in the same soft
/// light, and the head out of the same picture for the small rounds. One small room of its own, apart from the lane (its own world): the
/// person is read from the figures on disk, sits down in it (<see cref="Sitting"/>), and is drawn once for each mood.
/// <para>A picture is made when a part asks for it (<see cref="Of"/>), and once made it lies on disk (<c>user://portraits</c>): it is made
/// again only when the look or the stage of life has changed. A change of mood takes another picture that is there already. The old one
/// stays up meanwhile. What the engine holds is touched on the main thread only; reading, cutting and writing files is done beside it.</para>
/// </summary>
public sealed partial class FaceStudio : SubViewport, Faces.ISource
{
    /// <summary>What a picture is of: the look, the years it shows, and the emotion.</summary>
    /// <param name="Guest">Somebody who is not in the lane that is open (<see cref="Faces.Guests"/>): their id on their own. They are drawn in one mood, and only while they are on show.</param>
    public readonly record struct Sitter(CoreLook Look, string Stage, string Emotion, string? Guest = null);

    /// <summary>The side it is drawn at; the bust as it is kept, and the head cut out of it.</summary>
    const int Raw = 768, BustWide = 400, BustHigh = 464, Side = 256;
    const int Kept = 48, OnDisk = 240;
    /// <summary>Where the hair begins and the chin is, as parts of the bust's height; the head's own cut has them where <see cref="FaceCheck"/> wants them.</summary>
    const float HairAt = 0.03f, ChinAt = 0.61f, HeadChin = 0.74f;
    const float Fov = 14;
    const string Shipped = "res://portraits/", Own = "user://portraits/";

    readonly Func<string, Sitter?> _who;
    readonly Func<bool> _busy;
    /// <summary>People as somebody is just making them (the creator): looks that nobody in the world wears yet.</summary>
    readonly Dictionary<string, Sitter> _drafts = new();
    /// <summary>While this says so no new picture is begun, the played person's neither: somebody waits for another figure.</summary>
    public Func<bool>? Hold { get; set; }

    /// <summary>From now on they are drawn as in this draft; null for as they are in the world again.</summary>
    public void Draft(string id, CoreLook? look)
    {
        if (look == null) _drafts.Remove(id);
        else _drafts[id] = new(look, _who(id)?.Stage ?? "adult", "");
    }

    /// <summary>The creator is closed: everybody is what they are in the world. Or only those whose id begins so have gone or moved.</summary>
    public void DropDrafts(string begins = "")
    {
        foreach (var id in _drafts.Keys.Where((id) => id.StartsWith(begins, StringComparison.Ordinal)).ToList())
        {
            _last.Remove(id);
            _drafts.Remove(id);
        }
        // (One that is being drawn is finished and kept under its own look; it is shown to nobody who does not wear it: Keep.)
        for (var node = _asked.First; node != null;)
        {
            var next = node.Next;
            if (node.Value.Draft && !_drafts.ContainsKey(node.Value.Id)) _asked.Remove(node);
            node = next;
        }
        foreach (var key in _seeking.Where((s) => s.Value.Job.Draft && !_drafts.ContainsKey(s.Value.Job.Id)).Select((s) => s.Key).ToList()) _seeking.Remove(key);
        if (begins.Length == 0) Hold = null;
    }

    /// <summary>Somebody new has only a place yet ("new:2"), and it changes when another goes: their picture is called by the look alone.</summary>
    static string Named(string id) => id.StartsWith("new:", StringComparison.Ordinal) ? "new" : id;

    Sitter? Who(string id) => _drafts.TryGetValue(id, out var draft) ? draft : _who(id);
    /// <summary>Milliseconds after the last figure of the lane before anything is made that nobody waits for.</summary>
    const ulong Settling = 10000;
    bool _hurry;
    ulong _calmSince = Godot.Time.GetTicksMsec();
    /// <summary>The played person: theirs is the first picture made, and it waits for nobody.</summary>
    public Func<string?>? First { get; init; }
    readonly Camera3D _eye = new() { Fov = Fov, Near = 0.05f, Far = 12 };
    readonly Node3D _stage = new() { Name = "Stage" };

    sealed class Print(Image bust, Image head)
    {
        ImageTexture? _bust, _head;
        public ulong Asked = Godot.Time.GetTicksMsec();
        public ImageTexture Picture(Cut cut) => cut == Cut.Bust ? _bust ??= ImageTexture.CreateFromImage(bust) : _head ??= ImageTexture.CreateFromImage(head);
        public void Drop() { _bust?.Dispose(); _head?.Dispose(); bust.Dispose(); head.Dispose(); }
        public byte[] Head() { using var plain = (Image)head.Duplicate(); plain.ClearMipmaps(); return plain.GetData(); }
    }

    sealed class Job
    {
        public required string Id, Key;
        public required Sitter Of;
        /// <summary>The moods to draw, the one that is wanted now first.</summary>
        public required List<string> Moods;
        /// <summary>Nobody waits for it: the moods they are not in now.</summary>
        public bool Quiet;
        /// <summary>Of a look that nobody in the world wears yet.</summary>
        public bool Draft;
        public ulong Since;
        /// <summary>People's look (<see cref="Style.Step"/>) when it was asked for: what is drawn, and what it is called, go by this one.</summary>
        public int Step = Style.Step;
    }

    readonly record struct Cutting(Person? Person, float Chin, Dictionary<string, (Image, Image)> Found);

    readonly Dictionary<string, Print> _kept = new();
    /// <summary>The last picture of each person, whatever they looked like: shown until the new one is there.</summary>
    readonly Dictionary<string, Print> _last = new();
    readonly LinkedList<Job> _asked = new();
    readonly HashSet<string> _failed = new(), _anew = new();
    /// <summary>Where the hair of a look ends, in metres: the next picture of the same look is aimed right at once.</summary>
    readonly Dictionary<string, float> _tops = new();
    readonly Dictionary<CoreLook, (string Id, string Stage, int Step, string Name)> _names = new(ReferenceEqualityComparer.Instance);

    Job? _job;
    Task<Cutting>? _cut;
    Task<(Image Bust, Image Head, string? Fault, int Hair)>? _print;
    byte[]? _pixels;
    bool _reading;
    Person? _person;
    Sitting _sitting;
    float _chin, _top;
    int _step, _tries, _rounds, _at;

    /// <summary>Pictures drawn so far (one read from disk is not drawn), and what the slowest frame of making one took on this side (milliseconds).</summary>
    public int Made { get; private set; }
    public int Read { get; private set; }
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
        var key = KeyOf(id, sitter, MoodOf(sitter.Emotion));
        return _kept.ContainsKey(key) || _failed.Contains(key);
    }

    /// <summary>Other people are in the lane now (another day was opened): what they looked like before is no use.</summary>
    public void Forget()
    {
        _last.Clear();
        _failed.Clear();
        _asked.Clear();
        _seeking.Clear();
        _unnamed.Clear();
    }

    /// <summary>What is wrong with the picture shown of them, or null (the scripted player asks).</summary>
    public string? FaultOf(string id) => Of(id) == null || !_last.TryGetValue(id, out var print) ? "no picture of them yet" : FaceCheck.Fault(print.Head(), Side);

    /// <summary>Their picture is drawn again from the start, the camera on the floor as in a new game, or up where somebody taller was (a check's).</summary>
    public void Again(string id)
    {
        if (_who(id) is not { } sitter) return;
        var key = KeyOf(id, sitter, MoodOf(sitter.Emotion));
        _kept.Remove(key);
        _anew.Add(key);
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
        Size = new Vector2I(Raw, Raw);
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
            AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.84f, 0.84f, 0.92f), AmbientLightEnergy = 0.52f,
            TonemapMode = Godot.Environment.ToneMapper.Agx, TonemapExposure = 1.06f, AdjustmentEnabled = true, AdjustmentSaturation = 1.24f, AdjustmentContrast = 1.04f,
        };
        // A window up on the left, large and soft; the room's blue beside it; a low sun behind for the warm edge.
        _stage.AddChild(new DirectionalLight3D { LightEnergy = 1.7f, LightColor = new Color(1, 0.95f, 0.88f), RotationDegrees = new Vector3(-34, -42, 0), ShadowEnabled = true, ShadowBlur = 3.5f, LightAngularDistance = 4, DirectionalShadowMaxDistance = 6, DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal });
        _stage.AddChild(new DirectionalLight3D { LightEnergy = 0.45f, LightColor = new Color(0.82f, 0.88f, 1), RotationDegrees = new Vector3(-8, 62, 0) });
        _stage.AddChild(new DirectionalLight3D { LightEnergy = 1.6f, LightColor = new Color(1, 0.84f, 0.64f), RotationDegrees = new Vector3(-22, 150, 0) });
    }

    /// <summary>Six moods do, and each is drawn once: a picture is not made because a mood shifts.</summary>
    static string MoodOf(string emotion) => emotion switch
    {
        "cheerful" or "happy" or "excited" or "proud" or "inspired" or "playful" => "glad",
        "flirty" => "flirty",
        "tired" => "tired",
        "sad" or "lonely" or "bored" or "hungry" or "grubby" or "embarrassed" or "grieving" => "low",
        "angry" or "tense" or "uneasy" or "restless" or "jealous" or "scared" => "sharp",
        _ => "calm",
    };

    /// <summary>What a look is called on disk, the same on every machine: who it is (what is drawn has touches of their own), their look, the stage of life, the mood and the art's number.</summary>
    string KeyOf(string id, Sitter of, string mood) => KeyOf(id, of, mood, Style.Step);

    /// <summary>By the look the sitting was asked for in: People's look can be changed while they sit, and the picture is still of the old one.</summary>
    string KeyOf(Job job, string mood) => KeyOf(job.Id, job.Of, mood, job.Step);

    string KeyOf(string id, Sitter of, string mood, int step)
    {
        id = of.Guest ?? Named(id);
        // (A look is a new object when it changes, and writing it out is not free.)
        if (!_names.TryGetValue(of.Look, out var name) || name.Id != id || name.Stage != of.Stage || name.Step != step)
        {
            if (_names.Count > 200) _names.Clear();
            _names[of.Look] = name = (id, of.Stage, step, PortraitName.Of(of.Look, id, of.Stage, step));
        }
        return $"{name.Name}-{mood}";
    }

    /// <summary>Asked for with a look that has no name yet: named in the next frames, a few at a time. (A list of people asks for all of theirs at once.)</summary>
    readonly Queue<string> _unnamed = new();

    public Texture2D? Of(string id, Cut cut = Cut.Head)
    {
        if (Who(id) is not { } sitter) return _last.GetValueOrDefault(id)?.Picture(cut);
        if (!_names.ContainsKey(sitter.Look) && id != First?.Invoke())
        {
            if (!_unnamed.Contains(id)) _unnamed.Enqueue(id);
            SetProcess(true);
            return _last.GetValueOrDefault(id)?.Picture(cut);
        }
        var mood = MoodOf(sitter.Emotion);
        var key = KeyOf(id, sitter, mood);
        if (_kept.TryGetValue(key, out var print))
        {
            print.Asked = Godot.Time.GetTicksMsec();
            _last[id] = print;
            return print.Picture(cut);
        }
        if (!_failed.Contains(key) && _job?.Key != key)
        {
            // (Only their newest look, and the last to be asked for first: it is what the player just opened.)
            var job = new Job { Id = id, Key = key, Of = sitter, Moods = [mood], Since = Godot.Time.GetTicksMsec(), Draft = _drafts.ContainsKey(id) };
            if (_anew.Contains(key) || _sought.Contains(key)) Ask(job);
            else if (!_seeking.ContainsKey(key))
            {
                var folder = ProjectSettings.GlobalizePath(Own);
                _seeking[key] = (job, Beside.Run(Task.Run(() => FromDisk(folder, key))));
                SetProcess(true);
            }
        }
        return _last.GetValueOrDefault(id)?.Picture(cut);
    }

    void GiveNames()
    {
        var from = Godot.Time.GetTicksUsec();
        while (Godot.Time.GetTicksUsec() - from < 1500 && _unnamed.TryDequeue(out var id))
        {
            if (Who(id) is not { } sitter) continue;
            var key = KeyOf(id, sitter, MoodOf(sitter.Emotion));
            Of(id);
            if (_kept.ContainsKey(key)) Faces.Tell(id);
        }
    }

    /// <summary>Those looked for on disk now, all at once and whatever else is being made; and those that were not there.</summary>
    readonly Dictionary<string, (Job Job, Task<(Image, Image)?> File)> _seeking = new();
    readonly HashSet<string> _sought = new();

    /// <summary>What was found on disk is up at once; what was not is asked for.</summary>
    void Found()
    {
        var from = Godot.Time.GetTicksUsec();
        foreach (var (key, (job, file)) in _seeking.Where((s) => s.Value.File.IsCompleted).ToList())
        {
            // (A list of people finds all of theirs at once: for two milliseconds of a frame, and the rest in the next.)
            if (Godot.Time.GetTicksUsec() - from > 2000) return;
            _seeking.Remove(key);
            if (file.Result is { } had)
            {
                Read++;
                Keep(job, job.Moods[0], had.Item1, had.Item2);
                continue;
            }
            if (_sought.Count > 400) _sought.Clear();
            _sought.Add(key);
            Ask(job);
        }
    }

    void Ask(Job job)
    {
        for (var node = _asked.First; node != null; node = node.Next)
            if (node.Value.Id == job.Id && node.Value.Draft == job.Draft && (node.Value.Quiet == job.Quiet || !job.Quiet))
            {
                if (node.Value.Key == job.Key && !node.Value.Quiet) return;
                _asked.Remove(node);
                break;
            }
        if (job.Quiet) _asked.AddLast(job); else _asked.AddFirst(job);
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        if (_unnamed.Count > 0) GiveNames();
        if (_seeking.Count > 0) { var since = Godot.Time.GetTicksUsec(); Found(); Hearth.View.LongFrames.Did("portraits found", since); }
        if (_job == null)
        {
            if (_asked.Count == 0) { SetProcess(_seeking.Count + _unnamed.Count > 0); return; }
            if (Hold?.Invoke() == true) return;
            var first = First?.Invoke();
            var node = _asked.First!;
            for (var n = node; n != null; n = n.Next) if (n.Value.Id == first && !n.Value.Quiet) { node = n; break; }
            var busy = _busy();
            if (busy) _calmSince = Godot.Time.GetTicksMsec();
            if ((node.Value.Id != first || node.Value.Quiet) && busy) return;
            // (The moods nobody is in wait until the lane has settled too: it has enough to do until then.)
            if (node.Value.Quiet && !_hurry && Godot.Time.GetTicksMsec() - _calmSince < Settling) return;
            _asked.Remove(node);
            // (Looked past already: others are on the page by now.)
            if (node.Value.Of.Guest != null && _who(node.Value.Id) == null) return;
            Begin(node.Value);
            return;
        }
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var (from, doing) = (Godot.Time.GetTicksUsec(), $"portrait of {_job.Id} step {_step}");
        try { Step(); }
        catch (Exception error)
        {
            GD.PushWarning($"No picture of {_job?.Id}: {error.Message}");
            Drop(failed: true);
        }
        Hearth.View.LongFrames.Did(doing, from);
        Slowest = Math.Max(Slowest, clock.Elapsed.TotalMilliseconds);
    }

    void Begin(Job job)
    {
        _job = job;
        var look = LookBridge.ToDrawn(job.Of.Look, job.Of.Guest ?? Named(job.Id), job.Of.Stage);
        var wanted = job.Moods.Select((m) => (Mood: m, Key: KeyOf(job, m), Anew: _anew.Contains(KeyOf(job, m)))).ToList();
        var folder = ProjectSettings.GlobalizePath(Own);
        var step = job.Step;
        _cut = Beside.Run(Task.Run(() =>
        {
            var found = new Dictionary<string, (Image, Image)>();
            foreach (var (mood, key, anew) in wanted)
                if (!anew && FromDisk(folder, key) is { } had) found[mood] = had;
            if (found.Count == wanted.Count) return new Cutting(null, 0, found);
            using var drawn = Style.For(step);
            using var cached = FigureCache.Open();
            using (MeshSource.Packing())
            {
                var made = Person.Build(look);
                return new Cutting(made, new FaceSpots(made.Figure.Person).Chin, found);
            }
        }));
    }

    void Step()
    {
        var job = _job!;
        if (_cut != null)
        {
            if (!_cut.IsCompleted) return;
            var cut = _cut.Result;
            _cut = null;
            foreach (var (mood, (bust, head)) in cut.Found)
            {
                Read++;
                Keep(job, mood, bust, head);
            }
            job.Moods.RemoveAll(cut.Found.ContainsKey);
            if (cut.Person == null) { Drop(failed: false); return; }
            (_person, _chin) = (cut.Person, cut.Chin);
            _person.Frozen = true;
            _stage.AddChild(_person);
            _at = 0;
            Sit();
            return;
        }
        if (_print != null) { if (_print.IsCompleted) Look(); return; }
        // The full meshes, and the face's own paint.
        _person!.Figure.KeepNear(0);
        if ((_step < 4 || !_person.Figure.NearIn && !_person.Figure.NearLost || _person.Figure.FacePending) && _step++ < 600) return;
        if (_step < 1000) { _step = 1000; return; }
        switch (_step)
        {
            case 1000: case 1001: _step++; return;
            case 1002: Aim(); _step++; return;
            // (A camera moved in this frame may be drawn from where it was: the picture is taken in the next.)
            case 1003: RenderTargetUpdateMode = UpdateMode.Once; _step++; return;
            // (It is drawn at the end of that frame, and read back from the card after.)
            case 1004: _step++; return;
            case 1005: Fetch(); _step++; return;
        }
        if (_pixels is not { } raw) { if (_step++ > 1200) throw new InvalidOperationException("the card never gave it back"); return; }
        _pixels = null;
        _print = Beside.Run(Task.Run(() => Develop(raw)));
    }

    /// <summary>They sit down for the mood that comes next.</summary>
    void Sit()
    {
        var job = _job!;
        var own = (job.Of.Guest ?? Named(job.Id)).Sum((c) => c) * 37 % 100 / 100f;
        _sitting = Sitting.For(job.Of.Stage.Split(':')[0], 30, job.Moods[_at], own, 0);
        _person!.Mood = _sitting.Face;
        _person.SetPose(PoseKind.Idle, 0);
        _person.Rotation = new Vector3(0, _sitting.Turn, 0);
        _person.Arrange = _sitting.Bones;
        _person.LookAway = _sitting.Gaze;
        (_step, _tries, _rounds, _top) = (0, 0, 0, _tops.GetValueOrDefault(KeyOf(job, job.Moods[_at]), float.NaN));
    }

    /// <summary>Has the picture read back from the card without holding it up; where that is not to be had, at once.</summary>
    void Fetch()
    {
        _pixels = null;
        if (_reading) return;
        if (RenderingServer.GetRenderingDevice() is { } card)
        {
            var texture = RenderingServer.TextureGetRdTexture(GetTexture().GetRid());
            if (texture.IsValid && card.TextureGetFormat(texture).Format is RenderingDevice.DataFormat.R8G8B8A8Unorm or RenderingDevice.DataFormat.R8G8B8A8Srgb)
            {
                _reading = true;
                if (card.TextureGetDataAsync(texture, 0, Callable.From<byte[]>((data) => { _reading = false; _pixels = data; })) == Error.Ok) return;
                _reading = false;
            }
        }
        using var image = GetTexture().GetImage();
        if (image == null) return;
        if (image.GetFormat() != Image.Format.Rgba8) image.Convert(Image.Format.Rgba8);
        _pixels = image.GetData();
    }

    /// <summary>Beside the game: the bust and the head are cut out of the square, and looked at.</summary>
    static (Image, Image, string?, int) Develop(byte[] raw)
    {
        var hair = FaceCheck.FirstRow(raw, Raw);
        using var whole = Image.CreateFromData(Raw, Raw, false, Image.Format.Rgba8, raw);
        var wide = Raw * BustWide / BustHigh;
        var bust = whole.GetRegion(new Rect2I((Raw - wide) / 2, 0, wide, Raw));
        bust.FixAlphaEdges();
        bust.Resize(BustWide, BustHigh, Image.Interpolation.Lanczos);
        var head = HeadOf(bust);
        var fault = FaceCheck.Fault(head.GetData(), Side);
        bust.GenerateMipmaps();
        head.GenerateMipmaps();
        return (bust, head, fault, hair);
    }

    /// <summary>The head with a little of the shoulders, out of the bust.</summary>
    static Image HeadOf(Image bust)
    {
        var side = Mathf.RoundToInt(BustHigh * (ChinAt - HairAt) / (HeadChin - FaceCheck.HairTop));
        var up = Mathf.RoundToInt(FaceCheck.HairTop * side - HairAt * BustHigh);
        var head = Image.CreateEmpty(side, side, false, Image.Format.Rgba8);
        head.BlitRect(bust, new Rect2I(0, 0, BustWide, Math.Min(BustHigh, side - up)), new Vector2I((side - BustWide) / 2, up));
        head.FixAlphaEdges();
        head.Resize(Side, Side, Image.Interpolation.Lanczos);
        return head;
    }

    /// <summary>The picture is there: is it a face, and where it belongs? Then it is kept; else it is taken again.</summary>
    void Look()
    {
        var job = _job!;
        var (bust, head, fault, hair) = _print!.Result;
        _print = null;
        // Nothing yet: the card may still be readying what draws them.
        if (hair < 0)
        {
            if (++_tries > 30) { Drop(failed: true); return; }
            _step = 1001;
            return;
        }
        // The hair, or the hat, is where the picture says it is: once more by that, if it is off.
        if (Math.Abs(hair / (float)Raw - HairAt) > 0.012f && _tries < 34)
        {
            _tries = Math.Max(_tries, 31) + 1;
            _top = _eye.GlobalPosition.Y + (0.5f - hair / (float)Raw) * _tall;
            _step = 1002;
            return;
        }
        var mood = job.Moods[_at];
        var key = KeyOf(job, mood);
        // It is looked at before it is shown: what is no face is taken again from the start, and after that the old one stays.
        if (fault != null)
        {
            Refused++;
            GD.Print($"Portrait of {job.Id} ({mood}) not used: {fault}");
            _tops.Remove(key);
            if (++_rounds > 2)
            {
                _failed.Add(key);
                Next();
                return;
            }
            (_tries, _step, _top) = (0, 1002, float.NaN);
            return;
        }
        if (_tops.Count > 400) _tops.Clear();
        _tops[key] = _top;
        Made++;
        _anew.Remove(key);
        var folder = ProjectSettings.GlobalizePath(Own);
        var copy = (Image)bust.Duplicate();
        Beside.Run(Task.Run(() =>
        {
            using (copy)
            {
                copy.ClearMipmaps();
                ToDisk(folder, key, copy.SaveWebpToBuffer(true, 0.93f));
            }
        }));
        Keep(job, mood, bust, head);
        Next();
    }

    /// <summary>The next mood of the same sitting, or somebody else.</summary>
    void Next()
    {
        if (++_at < _job!.Moods.Count) Sit(); else Drop(failed: false);
    }

    void Keep(Job job, string mood, Image bust, Image head)
    {
        var print = _kept[KeyOf(job, mood)] = new Print(bust, head);
        while (_kept.Count > Kept) _kept.Remove(_kept.MinBy((k) => k.Value.Asked).Key);
        if (job.Quiet) return;
        // (Somebody made in the creator who was not kept, or has changed since: whoever asks for that look finds it, nobody else is shown it.)
        if (!job.Draft || ReferenceEquals(Who(job.Id)?.Look, job.Of.Look)) _last[job.Id] = print;
        Waited += (Godot.Time.GetTicksMsec() - job.Since) / 1000.0;
        Faces.Tell(job.Id);
        // (A draft is only ever seen calm, and may be another face in a minute.)
        if (job.Draft) return;
        if (job.Of.Guest != null)
        {
            foreach (var gone in _last.Keys.Where((id) => id != job.Id && id.StartsWith(Faces.GUEST) && _who(id) == null).ToList()) _last.Remove(gone);
            return;
        }
        // Their other moods, when nothing else is asked for: a mood that changes in play then finds its picture ready.
        var others = Sitting.MOODS.Where((m) => m != mood && !_kept.ContainsKey(KeyOf(job, m)) && !_failed.Contains(KeyOf(job, m))).ToList();
        if (others.Count > 0) Ask(new Job { Id = job.Id, Key = "", Of = job.Of, Moods = others, Quiet = true, Step = job.Step });
    }

    void Drop(bool failed)
    {
        if (failed && _job is { } job) foreach (var mood in job.Moods.Skip(_at)) _failed.Add(KeyOf(job, mood));
        _person?.QueueFree();
        (_person, _job, _cut, _print, _pixels, _at) = (null, null, null, null, null, 0);
    }

    // ---- On disk

    /// <summary>A picture that was made before: ours, or one the game came with. A damaged file is thrown away, and the picture made again.</summary>
    static (Image, Image)? FromDisk(string folder, string key)
    {
        try
        {
            var path = Path.Combine(folder, key + ".webp");
            byte[]? data = File.Exists(path) ? File.ReadAllBytes(path) : Godot.FileAccess.FileExists(Shipped + key + ".face") ? Godot.FileAccess.GetFileAsBytes(Shipped + key + ".face") : null;
            if (data == null) return null;
            var bust = new Image();
            if (bust.LoadWebpFromBuffer(data) != Error.Ok || bust.GetWidth() != BustWide || bust.GetHeight() != BustHigh)
            {
                if (File.Exists(path)) File.Delete(path);
                return null;
            }
            if (bust.GetFormat() != Image.Format.Rgba8) bust.Convert(Image.Format.Rgba8);
            // (What is clear has lost its colour in the file: the smaller sizes would have a dark edge.)
            bust.FixAlphaEdges();
            var head = HeadOf(bust);
            if (FaceCheck.Fault(head.GetData(), Side) != null)
            {
                if (File.Exists(path)) File.Delete(path);
                return null;
            }
            bust.GenerateMipmaps();
            head.GenerateMipmaps();
            if (File.Exists(path)) File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
            return (bust, head);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Copies all the moods of these people to the folder the game ships them from, once each lies on disk (<c>portraits all ship</c>).
    /// Null when that is done; else what is still to be drawn. (They are WebP under a name of their own, or the engine would import them.)
    /// </summary>
    public string? Ship(IReadOnlyCollection<string> ids)
    {
        _hurry = true;
        var (own, to) = (ProjectSettings.GlobalizePath(Own), ProjectSettings.GlobalizePath(Shipped));
        var files = new List<string>();
        var missing = 0;
        foreach (var id in ids)
        {
            if (_who(id) is not { } sitter) continue;
            var keys = Sitting.MOODS.ToDictionary((m) => m, (m) => KeyOf(id, sitter, m));
            files.AddRange(keys.Values);
            var wanting = keys.Where((k) => !File.Exists(Path.Combine(own, k.Value + ".webp"))).Select((k) => k.Key).ToList();
            missing += wanting.Count;
            if (wanting.Count == 0 || _job != null || _asked.Count > 0) continue;
            // (Those the game came with before are drawn again as well.)
            foreach (var mood in wanting) { _anew.Add(keys[mood]); _failed.Remove(keys[mood]); }
            Ask(new Job { Id = id, Key = "", Of = sitter, Moods = wanting, Quiet = true });
        }
        if (missing > 0) return $"{missing} still to be drawn";
        lock (Writing)
        {
            Directory.CreateDirectory(to);
            foreach (var old in Directory.GetFiles(to, "*.face")) File.Delete(old);
            foreach (var key in files) File.Copy(Path.Combine(own, key + ".webp"), Path.Combine(to, key + ".face"));
        }
        return null;
    }

    static readonly object Writing = new();

    /// <summary>Written beside it and then moved, so that no half a file is ever read; the oldest go when there are too many.</summary>
    static void ToDisk(string folder, string key, byte[] data)
    {
        lock (Writing)
        {
            try
            {
                Directory.CreateDirectory(folder);
                var path = Path.Combine(folder, key + ".webp");
                File.WriteAllBytes(path + ".part", data);
                File.Move(path + ".part", path, true);
                foreach (var old in new DirectoryInfo(folder).GetFiles("*.webp").OrderByDescending((f) => f.LastWriteTimeUtc).Skip(OnDisk)) old.Delete();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>How high the picture is at the person's face, in metres.</summary>
    float _tall = 0.5f;

    void Aim()
    {
        var figure = _person!.Figure;
        var marks = figure.Plan.Marks;
        var skull = figure.Skeleton;
        // (The head is turned and bowed: its top and its chin are where the bone has them.)
        Vector3 OfHead(Vector3 rest) => skull.GlobalTransform * (skull.GetBoneGlobalPose(Bone.Head) * (rest - figure.Plan.Joints[Bone.Head]));
        var spots = figure.Plan.Joints[Bone.Head];
        var chin = OfHead(new Vector3(0, _chin, spots.Z + 0.08f)).Y;
        if (float.IsNaN(_top)) _top = OfHead(new Vector3(0, marks.Crown + 0.03f, spots.Z)).Y;
        _tall = Math.Clamp((_top - chin) / (ChinAt - HairAt), 0.2f, 1.4f);
        var face = OfHead(new Vector3(0, _chin + 0.09f, spots.Z + 0.05f));
        var across = (face.X * 2 + _person.GlobalPosition.X) / 3;
        var middle = _top + HairAt * _tall - 0.5f * _tall;
        var away = _tall / 2 / Mathf.Tan(Mathf.DegToRad(Fov / 2));
        _eye.LookAtFromPosition(new Vector3(across, middle, face.Z + away), new Vector3(across, middle, face.Z), Vector3.Up);
        _eye.Current = true;
    }

    public override void _ExitTree()
    {
        if (ReferenceEquals(Faces.Source, this)) Faces.Source = null;
        _person?.QueueFree();
        // (Someone half built must not be let go of by two threads.)
        if (_cut is { } cut)
        {
            try { if (cut.Wait(4000)) cut.Result.Person?.QueueFree(); }
            catch (AggregateException) { }
        }
        foreach (var print in _kept.Values.Concat(_last.Values).Distinct()) print.Drop();
        _kept.Clear();
        _last.Clear();
    }
}
