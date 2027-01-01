using System;
using Godot;
using Hearth.Anim;
using Hearth.Core.Sim;
using Hearth.People;
using CoreLook = Hearth.Core.Sim.Appearance;
using DrawnLook = Hearth.People.LookData.Appearance;

namespace Hearth.Play;

/// <summary>
/// What people have on for a moment without the sim dressing them in it (a towel, swimwear behind the shower's glass), and
/// the shower itself: the way in and out (<see cref="ShowerWay"/>) and the piece that answers (<see cref="ShowerFitting"/>).
/// A costume is a figure of its own, cut behind the game as any other as soon as they set off for the water, kept on disk
/// with the rest and let go of a little after it was last worn. The clothed figure waits beside it, out of sight, so
/// changing is one frame either way and the body goes on moving through it (<see cref="Person.CarryOnFrom"/>).
/// </summary>
public partial class PeopleView
{
    sealed partial class Rig
    {
        /// <summary>What is worn now, and the clothed figure while that is a costume.</summary>
        public Costume Wears;
        public Person? Dressed;
        public readonly Person?[] Costumes = new Person?[5];
        public readonly bool[] Asked = new bool[5];
        /// <summary>The look the costumes were cut for, and how long none has been wanted.</summary>
        public string CostumesOf = "";
        public float Unworn;
        /// <summary>Under way in the shower: this frame's moment, and the hold's whole length in sim minutes.</summary>
        public ShowerWay.Moment? Shower;
        public double Whole;
        public string Stage0 = "", Gestured = "";
        /// <summary>How long they stood before the shower for the towel to be there: the way in is drawn that much later (seconds).</summary>
        public float Late;
        /// <summary>Where they were in the shower's frame when they began to leave, and how far on the leaving was then.</summary>
        public Vector2 LeftFrom;
        public float LeftAt;
        public Vector2 Local;
        /// <summary>How far off the shower's middle they stand by now, for the elbows (<see cref="ShowerWay.Room"/>).</summary>
        public (float X, float Z) Off;
        /// <summary>The shower's middle and the way out of it, while they are at it: the ground there is the tray's.</summary>
        public (Vector2 At, Vector2 Way)? Tray;
        /// <summary>Seconds since they came out in a towel; and how far round they are in changing out of it (1: not).</summary>
        public float ComeOut, Whirl = 1;
        /// <summary>When after that they began to rub their hair dry (0: not yet).</summary>
        public float Dried;
        /// <summary>How wet the hair is, 0..1.</summary>
        public float Wet, WetShown;

        /// <summary>The room's floor at the shower, felt for once.</summary>
        public float? TrayFloor;

        public float GroundAt(float x, float z)
        {
            if (Training is { Station.Up: > 0 } on)
            {
                // (Up on the deck of a machine, as far as that goes.)
                var by = new Vector2(x, z) - on.At;
                return MathF.Abs(by.Dot(on.Ahead)) < 0.88f && MathF.Abs(by.Cross(on.Ahead)) < 0.4f ? Floor + on.Station.Up : Floor;
            }
            if (Tray is not { } tray) return Floor;
            var off = new Vector2(x, z) - tray.At;
            return Floor + ShowerWay.Ground(off.Dot(new Vector2(tray.Way.Y, -tray.Way.X)), off.Dot(tray.Way));
        }
    }

    /// <summary>Which of an offer's ways is taken, for a film of that one (null: as it falls).</summary>
    public double? FilmRoll;
    /// <summary>The act played for training, whatever the piece, for a film (null: the piece's own).</summary>
    public string? FilmAct;

    static readonly Costume[] Bathing = { Costume.Towel, Costume.Swim };

    const string CostumeKey = "costume|";
    Fittings? _fittings;
    double _minutesASecond = Hearth.Core.Sim.Time.DEFAULT_TIMESCALE;

    static readonly (string Cloth, string Border)[] TOWELS =
    {
        ("#3f86c9", "#2b6399"), ("#f4f8fb", "#7fa3c0"), ("#5a9fdc", "#35719f"),
    };

    static readonly (string Top, string Bottom)[] SPORT = { ("#e4572e", "#26323d"), ("#2a9d8f", "#22303a"), ("#f2c14e", "#33415c"), ("#d1495b", "#2b2d42"), ("#7bb661", "#2f3e46"), ("#5b8fd6", "#1f2a3c") };

    /// <summary>Their own look with a towel round them, or in plain swimwear that covers them.</summary>
    static DrawnLook InCostume(DrawnLook look, Costume costume, string id)
    {
        var l = look.Clone();
        (l.ShoeStyle, l.Belt, l.Necklace, l.Print) = ("barefoot", "none", "none", "none");
        l.SetExtra("hat", "none"); l.SetExtra("glasses", "none");
        uint seed = 7; foreach (var c in id) seed = seed * 31 + c;
        // (Blue, or white on a skin it stands out from: never a colour that could be taken for skin from afar.)
        var (cloth, border) = TOWELS[seed % TOWELS.Length];
        if (cloth == TOWELS[1].Cloth && new Color(look.Skin).Luminance > 0.45f) (cloth, border) = TOWELS[0];
        if (costume == Costume.Sport)
        {
            var (top, bottom) = SPORT[seed % SPORT.Length];
            (l.TopStyle, l.Top, l.TopAccent, l.BottomStyle, l.Bottom, l.ShoeStyle) = (seed / 7 % 2 == 0 ? "tank" : "tee", top, bottom, seed / 3 % 2 == 0 ? "leggings" : "shorts", bottom, "sneakers");
        }
        else if (costume == Costume.Lowered)
        {
            // (Their own from the waist up: only what is on the legs is down, and that is drawn round the ankles.)
            l = look.Clone();
            (l.BottomStyle, l.Bottom, l.Belt) = ("shorts", "#e9e6df", "none");
        }
        else if (costume == Costume.Towel) (l.TopStyle, l.Top, l.TopAccent, l.BottomStyle, l.Bottom) = (Outfit.TOWEL, cloth, border, "shorts", border);
        else (l.TopStyle, l.Top, l.TopAccent, l.BottomStyle, l.Bottom) = ("tank", "#28566b", "#28566b", "shorts", "#1f4455");
        return l;
    }

    /// <summary>Have the costumes cut if they are not there, the towel first.</summary>
    void Ready(Rig rig, CoreLook look, params Costume[] costumes)
    {
        rig.Unworn = 0;
        // (Nobody sees from across the street what they have on: only cut for who is near.)
        if (_camera != null && rig.Person is { } person && person.Position.DistanceTo(_eye) > 26) return;
        if (rig.CostumesOf != rig.WantKey && rig.Wears == Costume.Own) { DropCostumes(rig); rig.CostumesOf = rig.WantKey; }
        foreach (var costume in costumes)
        {
            if (rig.Asked[(int)costume]) continue;
            rig.Asked[(int)costume] = true;
            Send(rig.Id, InCostume(LookBridge.ToDrawn(look, rig.Id, rig.Stage), costume, rig.Id), $"{CostumeKey}{(int)costume}|{rig.CostumesOf}");
        }
    }

    /// <summary>Into another world: whatever they were at in the last one, in a towel, on a machine or at a bench, is not theirs in this.</summary>
    void Leave(Rig rig)
    {
        if (rig.Wears != Costume.Own) Change(rig, Costume.Own);
        DropCostumes(rig);
        (rig.CostumesOf, rig.Stage0, rig.Gestured, rig.BroughtFor, rig.Brought) = ("", "", "", null, default);
        (rig.Shower, rig.Tray, rig.TrayFloor, rig.Nook, rig.Visit, rig.Training, rig.Bath, rig.Toilet) = (null, null, null, null, null, null, null, null);
        (rig.Unworn, rig.ComeOut, rig.Dried, rig.Whirl, rig.Wet) = (0, 0, 0, 1, 0);
        if (rig.WetShown > 0) { rig.Person?.Figure?.Wet(0); rig.WetShown = 0; }
    }

    static void DropCostumes(Rig rig)
    {
        for (var i = 0; i < rig.Costumes.Length; i++) { rig.Costumes[i]?.QueueFree(); rig.Costumes[i] = null; rig.Asked[i] = false; }
    }

    /// <summary>Take in a cut figure if it is a costume; false: it is their own clothes.</summary>
    bool TookCostume(Rig? rig, string id, Person? person, string key)
    {
        if (!key.StartsWith(CostumeKey, StringComparison.Ordinal)) return false;
        var which = key[CostumeKey.Length] - '0';
        if (rig == null || person == null || key[(CostumeKey.Length + 2)..] != rig.CostumesOf || rig.Costumes[which] != null) { person?.Free(); return true; }
        Settle(rig, person, id);
        person.Visible = false;
        rig.Costumes[which] = person;
        AddChild(person);
        return true;
    }

    void Settle(Rig rig, Person person, string id)
    {
        person.Name = id;
        uint own = 2166136261; foreach (char c in id) own = (own ^ c) * 16777619; // (the same every time the game is opened)
        person.Manner = (int)((own ^ own >> 13) % 4);
        person.Ground = rig.GroundAt;
        person.Footfall += (_, at) => Footfall?.Invoke(id, at);
    }

    /// <summary>Into those clothes in this very frame, the body going on as it was. False: they are not cut yet.</summary>
    bool Change(Rig rig, Costume to)
    {
        if (rig.Wears == to) return true;
        if (rig.Person is not { Figure: not null } now || (to == Costume.Own ? rig.Dressed : rig.Costumes[(int)to]) is not { Figure: not null } next) return false;
        if (rig.Wears == Costume.Own) rig.Dressed = now;
        next.Visible = now.Visible;
        next.CarryOnFrom(now);
        next.Figure.Wet(rig.WetShown = rig.Wet);
        now.Visible = false;
        (rig.Person, rig.Wears) = (next, to);
        if (to == Costume.Own) rig.Dressed = null;
        next.Appear();
        return true;
    }

    /// <summary>Before anyone is placed: the shower they are at or on the way to, the towel after it, and what they wear for it.</summary>
    void Bathe(Rig rig, in AgentSnapshot agent)
    {
        rig.Shower = null; rig.Tray = null;
        if (rig.Wet > 0) Dry(rig);
        if (rig.Person == null) return;
        rig.Person.Puppet.Within = null;
        ObjectSnapshot piece = default;
        bool near = agent.ObjectId is { } id && _objects.TryGetValue(id, out piece) && piece.Fixture == "shower";
        bool at = near && agent.Action == "use" && agent.Clip == "bathe" && !Posted.ContainsKey(agent.Id);
        if (near && (at || agent.Action == "go") || Waits(agent)) Ready(rig, agent.Appearance, Bathing);
        if (!at)
        {
            if (rig.Bath == null && rig.Toilet == null && rig.Training == null) rig.TrayFloor = null;
            // (Called away at once, with no way out of it walked: not in what is worn behind the glass.)
            if (rig.Stage0 != "" && rig.Wears == Costume.Swim) Change(rig, Costume.Towel);
            rig.Stage0 = rig.Gestured = "";
            if (rig.Training != null || rig.Bath != null || rig.Toilet != null) { }
            else if (rig.Wears == Costume.Lowered) Change(rig, Costume.Own);
            else if (rig.Wears != Costume.Own) Redress(rig, agent);
            else if ((rig.Unworn += (float)_dt) > 25 && rig.CostumesOf != "") { DropCostumes(rig); rig.CostumesOf = ""; }
            return;
        }
        var way = new Vector2((float)(piece.UseX - piece.X), (float)(piece.UseZ - piece.Z)).Normalized();
        var middle = new Vector2((float)piece.X, (float)piece.Z);
        rig.Tray = (middle, way);
        rig.ComeOut = rig.Dried = 0; rig.Whirl = 1;
        var stage = agent.Stage ?? "hold";
        if (rig.Stage0 == "") rig.Late = 0;
        if (stage == "hold" && rig.Stage0 != "hold") rig.Whole = agent.HoldLeft + (rig.Stage0 == "" ? 8 : 0);
        if (stage == "exit" && rig.Stage0 != "exit") (rig.LeftFrom, rig.LeftAt) = (rig.Local, (float)agent.StageTime);
        rig.Stage0 = stage;
        float left = (float)(Math.Max(0, agent.HoldLeft) / _minutesASecond);
        float held = stage == "hold" ? (float)((rig.Whole - agent.HoldLeft) / _minutesASecond) : (float)agent.StageTime;
        // (Nobody turns round in their clothes: they stand before it until the towel is cut, and all that comes after is that much later.)
        if (stage != "exit" && rig.Wears == Costume.Own && rig.Costumes[(int)Costume.Towel] == null && rig.Asked[(int)Costume.Towel] && left > 4) rig.Late = MathF.Min(MostLate, rig.Late + (float)_dt);
        if (rig.Late > 0 && stage != "exit") (stage, held) = ShowerWay.Later(stage, held, rig.Late);
        var m = ShowerWay.At(stage, held, left, rig.Person.Anim.Acts.Move);
        if (stage == "exit" && (rig.LeftAt > 0.02f || rig.LeftFrom.Y > 0.2f))
        {
            // (Called away before they were in it, or half way: straight back from there, and nothing opened that was not.)
            float whole = (float)ObjectActions.EXIT_SECONDS["bathe"], u = Mixer<int>.Smooth((held - rig.LeftAt) / MathF.Max(0.05f, whole - rig.LeftAt));
            (m.X, m.Z) = (rig.LeftFrom.X * (1 - u), rig.LeftFrom.Y + (0.95f - rig.LeftFrom.Y) * u);
        }
        if (stage == "exit") m.Wears = rig.Wears == Costume.Own ? Costume.Own : Costume.Towel;
        rig.Off = stage == "hold" ? ShowerWay.Shift(rig.Off, m, rig.Person.Anim.Acts.Move, (float)_dt) : default;
        (m.X, m.Z) = (m.X + rig.Off.X, m.Z + rig.Off.Z);
        rig.Local = new Vector2(m.X, m.Z);
        // (Behind the glass in what there is: the swimwear, else the towel, else the clothes they came in.)
        if (!Change(rig, m.Wears) && m.Wears == Costume.Swim) Change(rig, Costume.Towel);
        if (m.Water) rig.Wet = 1;
        if (m.Gesture != rig.Gestured)
        {
            rig.Gestured = m.Gesture;
            if (m.Gesture != "" && ShowerWay.Pace(held + left) > 0.55f) rig.Person.Anim.Gesture(ActClips.For(m.Gesture));
        }
        rig.Shower = m;
        var (inside, shut) = ShowerWay.Cabin(stage, m);
        if (inside) rig.Person.Puppet.Within = new Cabin(middle, way, ShowerWay.Reach, shut);
        if (Beds is not { } drawn) return;
        _fittings ??= new Fittings(drawn.Drawn, this);
        (_fittings.Had<ShowerFitting>(piece.Id) ?? NewShower(piece.Id, new Vector3(middle.X, rig.Floor, middle.Y), MathF.Atan2(way.X, way.Y)))?.Want(m.Door, m.Water);
    }

    /// <summary>The longest anyone stands before a shower for want of a towel.</summary>
    const float MostLate = 6;

    /// <summary>A wash is on their list, and somebody else is in there: their towel is ready when it is their turn.</summary>
    static bool Waits(in AgentSnapshot agent)
    {
        foreach (var label in agent.Queue) if (label == "Wash up") return true;
        return false;
    }

    ShowerFitting? NewShower(string id, Vector3 at, float yaw) => _fittings!.Of(id, node => new ShowerFitting(node, at, yaw));

    /// <summary>Out of the shower in a towel: they walk off in it, and change where they next stand still (at the latest before anything else is begun).</summary>
    void Redress(Rig rig, in AgentSnapshot agent)
    {
        rig.ComeOut += (float)_dt;
        var person = rig.Person!;
        bool stood = person.Kind == PoseKind.Idle && person.Motion.Speed < 0.06f && person.Puppet.Touch == null;
        // (Stood out on the mat: the hair rubbed dry, and round into the clothes at the end of it.)
        if (stood && rig.Dried == 0 && rig.ComeOut > 0.06f) { rig.Dried = rig.ComeOut; person.Anim.Gesture(ActClips.For("rub hair dry")); }
        bool now = agent.Action is "use" or "shift" or "talk" || rig.ComeOut > 6 || !Weathers.IsSheltered(agent.X, agent.Z) && agent.Story <= 0;
        if (rig.Whirl >= 1 && !now)
        {
            if (stood && rig.Dried > 0 && rig.ComeOut > rig.Dried + ActClips.For("rub hair dry").Seconds * 0.8f) { rig.Whirl = 0; person.Anim.Gesture(ActClips.For("whirl")); }
            return;
        }
        rig.Whirl = MathF.Min(1, rig.Whirl + (float)_dt / 0.58f);
        if (now || rig.Whirl > 0.45f) Change(rig, Costume.Own);
    }

    /// <summary>The hair dries over a minute or so.</summary>
    void Dry(Rig rig)
    {
        rig.Wet = MathF.Max(0, rig.Wet - (float)_dt / 75);
        if (MathF.Abs(rig.Wet - rig.WetShown) < 0.05f && rig.Wet > 0 || rig.Person?.Figure is not { } figure) return;
        figure.Wet(rig.WetShown = rig.Wet);
    }

    /// <summary>Where the shower has them this frame.</summary>
    static void InShower(Rig rig, ref Placement place)
    {
        if (rig.Shower is not { } m || rig.Tray is not { } tray) return;
        var right = new Vector2(tray.Way.Y, -tray.Way.X);
        var at = tray.At + right * m.X + tray.Way * m.Z;
        place = new Placement { X = at.X, Z = at.Y, Yaw = MathF.Atan2(tray.Way.X, tray.Way.Y) + m.Yaw, Kind = PoseKind.Idle, Talking = false };
    }

    /// <summary>The doors wait for whoever stands in their way.</summary>
    void Answer(float dt)
    {
        if (_fittings == null) return;
        foreach (var (fitting, _) in _fittings.All)
        {
            if (fitting is not ShowerFitting shower) continue;
            shower.Blocked = false;
            var frame = shower.Transform.AffineInverse();
            foreach (var rig in _rigs.Values)
            {
                if (rig.Person is not { Visible: true } person) continue;
                var at = frame * person.Position;
                var off = new Vector2(at.X - ShowerWay.HingeX, at.Z - ShowerWay.HingeZ);
                if (at.Z > ShowerWay.HingeZ - 0.12f && MathF.Abs(at.Y) < 1 && off.Length() < ShowerWay.DoorWide + 0.14f) { shower.Blocked = true; break; }
            }
        }
        _fittings.Step(dt);
    }
}
