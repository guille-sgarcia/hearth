using System;
using System.Collections.Generic;
using Godot;

namespace Hearth.Hud.Glass;

/// <summary>Which picture of a person: the whole head for a round, or the bust that stands on the panel.</summary>
public enum Cut { Head, Bust }

/// <summary>
/// Where people's pictures come from. The game sets <see cref="Source"/> (Play/FaceStudio); a part asks for a person by id and hears
/// of it through <see cref="Ready"/>. Until then, or without a source, a pale figure stands there.
/// </summary>
public static class Faces
{
    public interface ISource
    {
        /// <summary>The person's picture if there is one now; asking for it also has it made, or made again when their look has changed.</summary>
        Texture2D? Of(string id, Cut cut = Cut.Head);
    }

    public static ISource? Source { get; set; }

    /// <summary>Somebody who is not in the lane that is open: the people of a game that could be begun.</summary>
    /// <param name="Id">Who they are on their own lane, where somebody here may have the same name.</param>
    public sealed record Guest(string Id, Hearth.Core.Sim.Appearance Look, string Stage);
    /// <summary>What all those begin with.</summary>
    public const string GUEST = "guest:";
    static Dictionary<string, Guest> guests = new();
    /// <summary>These, by what their pictures are asked for by, and none of those before.</summary>
    public static void Guests(Dictionary<string, Guest> those) => guests = those;
    public static Guest? GuestOf(string id) => guests.GetValueOrDefault(id);
    /// <summary>A person's picture was made (their id).</summary>
    public static event Action<string>? Ready;
    public static void Tell(string id) => Ready?.Invoke(id);
}

/// <summary>
/// A person's picture, cut out, with nothing behind it; it keeps itself up to date and passes from one picture to the next in a short fade.
/// Until there is one, a pale figure on the round's own ground. A picture that is there when it is asked for is up at once.
/// </summary>
public sealed partial class Likeness : Control
{
    readonly Cut cut;
    readonly TextureRect old = Rect(), now = Rect();
    readonly bool round;
    string id = "";
    Tween? fade;

    static TextureRect Rect()
    {
        var rect = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale, MouseFilter = MouseFilterEnum.Ignore, TextureFilter = TextureFilterEnum.LinearWithMipmaps, Visible = false };
        rect.SetAnchorsPreset(LayoutPreset.FullRect);
        return rect;
    }

    /// <param name="round">Cut to a circle, for a round on its own ground.</param>
    public Likeness(Cut cut, bool round = false)
    {
        (this.cut, this.round) = (cut, round);
        MouseFilter = MouseFilterEnum.Ignore;
        if (round) old.Material = now.Material = Circle();
        else old.Material = now.Material = Stand();
        AddChild(old);
        AddChild(now);
        VisibilityChanged += Ask;
    }

    public Likeness() : this(Cut.Head) { }

    /// <summary>Whose it is.</summary>
    public string Of
    {
        get => id;
        set
        {
            if (id == value) return;
            id = value;
            fade?.Kill();
            old.Visible = now.Visible = false;
            old.Texture = now.Texture = null;
            QueueRedraw();
            Ask();
        }
    }

    public override void _EnterTree() { base._EnterTree(); Faces.Ready += Came; Ask(); }
    public override void _ExitTree() { base._ExitTree(); Faces.Ready -= Came; }
    void Came(string who) { if (who == id) Take(came: true); }

    /// <summary>Asks again whether the picture is still theirs: call it when their look or mood may have changed.</summary>
    public void Ask() => Take(came: false);

    void Take(bool came)
    {
        if (id.Length == 0 || !IsInsideTree() || !IsVisibleInTree()) return;
        var picture = Faces.Source?.Of(id, cut);
        if (picture == null || picture == now.Texture) return;
        fade?.Kill();
        // (Nothing was up before, and they were waited for by nobody: no fade out of the figure.)
        if (!came && now.Texture == null)
        {
            (now.Texture, now.Visible, now.Modulate) = (picture, true, Colors.White);
            QueueRedraw();
            return;
        }
        (old.Texture, old.Visible, old.Modulate) = (now.Texture, now.Texture != null, Colors.White);
        (now.Texture, now.Visible, now.Modulate) = (picture, true, new Color(1, 1, 1, 0));
        fade = CreateTween();
        var time = Kit.Still ? 0.08f : 0.18f;
        fade.TweenProperty(now, "modulate:a", 1f, time);
        // (The one before stays whole under it until the new one is there, or the ground would shine through both.)
        if (old.Visible) fade.TweenProperty(old, "modulate:a", 0f, time * 0.7f);
        fade.TweenCallback(Callable.From(() => { old.Visible = false; old.Texture = null; QueueRedraw(); }));
    }

    static readonly Color Pale = Color.FromHtml("#8db4d6");
    /// <summary>The figure that stands in: a head and shoulders, in one calm tone.</summary>
    public override void _Draw()
    {
        if (now.Texture != null && now.Modulate.A > 0.99f || id.Length == 0) return;
        var (w, h) = (Size.X, Size.Y);
        if (h < 4) return;
        // (In shares of the height; a head cut is nearer than a bust.)
        var near = cut == Cut.Head ? 1f : 0.62f;
        var middle = new Vector2(w / 2, h * (cut == Cut.Head ? 0.44f : 0.33f));
        var head = h * 0.22f * near;
        var foot = cut == Cut.Head && round ? h * 0.90f : h;
        var half = Mathf.Min(head * 2f, round ? w * 0.31f : w / 2);
        var top = middle.Y + head * 1.42f;
        DrawSetTransform(middle, 0, new Vector2(0.92f, 1.12f));
        DrawCircle(Vector2.Zero, head, Pale, true, -1, true);
        DrawSetTransform(Vector2.Zero);
        var bend = (int)Mathf.Min(half * 0.9f, foot - top);
        DrawStyleBox(new StyleBoxFlat { BgColor = Pale, CornerRadiusTopLeft = bend, CornerRadiusTopRight = bend, CornerRadiusBottomLeft = cut == Cut.Head ? bend / 2 : 0, CornerRadiusBottomRight = cut == Cut.Head ? bend / 2 : 0, CornerDetail = 12 },
            new Rect2(middle.X - half, top, half * 2, Mathf.Max(2, foot - top)));
    }

    static ShaderMaterial? stand;
    /// <summary>A bust ends with what it stands on: a round corner at its right, and a soft end at its left.</summary>
    static ShaderMaterial Stand() => stand ??= new ShaderMaterial
    {
        Shader = new Shader
        {
            Code = """
                shader_type canvas_item;
                void fragment() {
                    vec2 full = 1.0 / max(fwidth(UV), vec2(0.00001));
                    float unit = full.y;
                    vec2 from = (UV - vec2(1.0, 1.0)) * full / unit + 0.086;
                    float corner = from.x > 0.0 && from.y > 0.0 ? length(from) - 0.086 : -1.0;
                    COLOR.a *= 1.0 - smoothstep(-0.004, 0.004, corner);
                    COLOR.a *= smoothstep(0.0, 0.09, UV.x);
                }
                """,
        },
    };

    static ShaderMaterial? circle;
    static ShaderMaterial Circle() => circle ??= new ShaderMaterial
    {
        Shader = new Shader
        {
            Code = """
                shader_type canvas_item;
                void fragment() {
                    float far = distance(UV, vec2(0.5));
                    float edge = fwidth(far);
                    COLOR.a *= 1.0 - smoothstep(0.5 - edge, 0.5, far);
                }
                """,
        },
    };
}

/// <summary>
/// A person's head in a round: 64 beside the name, 72 on a card, 46 in lists. <c>new HeadRound(64).Of(id, name)</c>. It asks for the
/// picture itself. <see cref="KitButton.On"/> puts a green ring round it, <see cref="Badge"/> a small mark at its lower right.
/// </summary>
public sealed partial class HeadRound : KitButton
{
    readonly float size;
    readonly Likeness face = new(Cut.Head, round: true);
    (Color Top, Color Foot) ground = (Color.FromHtml("#e2f1fc"), Color.FromHtml("#a7cdea"));
    bool warned;

    public HeadRound(float size)
    {
        this.size = size;
        Face.AddChild(face);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
    }

    public HeadRound() : this(64) { }

    /// <summary>Only a picture, never pressed.</summary>
    public HeadRound Plain()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        FocusMode = FocusModeEnum.None;
        return this;
    }

    /// <summary>Pressed twice in a row. (<c>Pressed</c> comes both times as well.)</summary>
    public event Action? Twice;

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, DoubleClick: true }) Twice?.Invoke();
    }

    /// <summary>Whose picture it is.</summary>
    public HeadRound Of(string id, string name = "", string? wool = null)
    {
        face.Of = id;
        face.Ask();
        return this;
    }

    /// <summary>The emotion's colours behind them; empty for the plain blue.</summary>
    public string Feeling
    {
        set
        {
            var to = value.Length > 0 ? Kit.Feeling(value) : (Color.FromHtml("#e2f1fc"), Color.FromHtml("#a7cdea"));
            if (to == ground) return;
            ground = to;
            Again();
        }
    }

    TextureRect? sign;

    /// <summary>An icon in the round instead of a face, for someone there is no portrait of: a baby. Empty: the face again.</summary>
    public HeadRound Sign(string icon)
    {
        if (sign == null)
        {
            if (icon.Length == 0) return this;
            Face.AddChild(sign = Kit.Icon(icon, Mathf.Round(size * 0.58f), Kit.IconInk));
            Settle();
        }
        sign.Visible = icon.Length > 0;
        face.Visible = !sign.Visible;
        if (sign.Visible) sign.Texture = HudIcons.Get(icon);
        return this;
    }

    BadgeOf? badge;

    /// <summary>A small mark at its lower right. Warned: orange, and an orange ring round the whole, for a low need. Empty for none.</summary>
    public void Badge(string icon, bool warned = false)
    {
        if (badge == null)
        {
            if (icon.Length == 0) return;
            Face.AddChild(badge = new BadgeOf());
            Settle();
        }
        badge.Set(icon, warned);
        if (this.warned == warned) return;
        this.warned = warned;
        Again();
    }

    sealed partial class BadgeOf : Control
    {
        readonly TextureRect picture = Kit.Icon("smiley", 18, Kit.Ink);
        string icon = "";
        bool warned;

        public BadgeOf()
        {
            MouseFilter = MouseFilterEnum.Ignore;
            AddChild(picture);
        }

        public void Set(string to, bool warn)
        {
            if (to == icon && warn == warned) return;
            (icon, warned) = (to, warn);
            Visible = to.Length > 0;
            if (Visible) picture.Texture = HudIcons.Get(to);
            QueueRedraw();
        }

        public override void _Notification(int what)
        {
            if (what is not ((int)NotificationResized or (int)NotificationEnterTree) || picture == null) return;
            picture.Size = Size * 0.7f;
            picture.Position = Size * 0.15f;
        }

        public override void _Draw()
        {
            DrawCircle(Size / 2, Size.X / 2 + 1.5f, warned ? Kit.LowInk : Kit.White, true, -1, true);
            DrawCircle(Size / 2, Size.X / 2, warned ? Kit.Low : Kit.Clear, true, -1, true);
        }
    }

    public override Vector2 _GetMinimumSize() => new(size, size);

    static readonly Color Chosen = Color.FromHtml("#3aa23a"), Orange = Color.FromHtml("#f07a24");
    // (The ring is its rim: a disc of the ring's colour under the ground's.)
    protected override Glaze? Look()
    {
        var ring = On ? Chosen : warned ? Orange : Kit.White;
        return new Glaze(ring, ring, Radius: 999, Shadow: 0.6f, Rim: 0, Reach: Mathf.Max(6, size * 0.14f));
    }

    readonly GlassPart disc = new(new Glaze(Colors.White, Colors.White, Radius: 999, Shadow: 0, Rim: 0, Reach: 0));

    protected override void Settle()
    {
        base.Settle();
        var ring = Mathf.Max(2, Mathf.Round(size * 0.045f));
        if (disc.GetParent() == null)
        {
            Face.AddChild(disc);
            Face.MoveChild(disc, 1);
        }
        (disc.Position, disc.Size) = (new Vector2(ring, ring), Size - new Vector2(ring, ring) * 2);
        (face.Position, face.Size) = (disc.Position, disc.Size);
        disc.Glaze = new Glaze(ground.Top, ground.Foot, Radius: 999, Shadow: 0, Rim: 0, Reach: 0);
        if (sign != null)
        {
            sign.Size = sign.CustomMinimumSize;
            sign.Position = ((Size - sign.Size) / 2).Round();
        }
        if (badge == null) return;
        badge.Size = Vector2.One * Mathf.Round(Mathf.Max(22, size * 0.34f));
        badge.Position = (Size - badge.Size + new Vector2(3, 3)).Round();
    }

    protected override void Restyle()
    {
        if (IsNodeReady()) disc.Glaze = new Glaze(ground.Top, ground.Foot, Radius: 999, Shadow: 0, Rim: 0, Reach: 0);
    }
}
