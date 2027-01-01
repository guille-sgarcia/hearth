using System;
using System.Threading.Tasks;
using Godot;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// Lays the fine shape of skin (<see cref="ReliefMap"/>) on a person: the two shared maps, and how much
/// of each kind of height is theirs: age and the lines they wear, how lean and how strong they are, and
/// what their face is doing this moment. The skin's shader takes three small pieces from here
/// (<see cref="Uniforms"/>, and <see cref="Fragment"/> where the normal is still the mesh's), and
/// nothing is read past <c>relief_far</c> metres, so people in the distance cost what they did.
/// </summary>
public static class SkinRelief
{
    public const int FineSize = 2048, BroadSize = 1024;

    /// <summary>Goes in with the skin shader's uniforms.</summary>
    public const string Uniforms = @"
uniform bool relief_on = false;
uniform sampler2D relief_fine : filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D relief_broad : filter_linear_mipmap, repeat_disable;
// Metres at full value, of (fine lines, age, smile, raised brow) and (bone, muscle, frown, vein).
uniform vec4 relief_a = vec4(0.0);
uniform vec4 relief_b = vec4(0.0);
uniform float relief_far = 7.0;
vec2 relief_at(vec2 uv) {
	vec4 a = (texture(relief_fine, uv) * 255.0 - 128.0) / 127.0;
	return vec2(dot(a, relief_a), dot(texture(relief_broad, uv), relief_b));
}
";

    /// <summary>Goes in the skin shader's fragment, once <c>c</c> (the colour) is known: turns NORMAL and shades the grooves.</summary>
    public const string Fragment = @"
	if (relief_on && -VERTEX.z < relief_far) {
		float near = 1.0 - smoothstep(relief_far * 0.55, relief_far, -VERTEX.z);
		vec2 tx = dFdx(UV), ty = dFdy(UV);
		const float fs = 0.8 / 2048.0;
		vec2 h0 = relief_at(UV), hx = relief_at(UV + vec2(fs, 0.0)), hy = relief_at(UV + vec2(0.0, fs));
		vec2 slope = vec2(hx.x + hx.y - h0.x - h0.y, hy.x + hy.y - h0.x - h0.y) / fs;
		vec3 px = dFdx(VERTEX), py = dFdy(VERTEX);
		vec3 r1 = cross(py, NORMAL), r2 = cross(NORMAL, px);
		float det = dot(px, r1);
		vec3 lean = sign(det) * (dot(slope, tx) * r1 + dot(slope, ty) * r2);
		// (A slope past about fifty degrees is a seam or an edge of the map, not skin.)
		float most = abs(det) * 1.2;
		lean *= min(1.0, most / max(length(lean), 1e-20));
		NORMAL = normalize(abs(det) * NORMAL - lean * near);
		// Less light reaches the bottom of a fold; what there is has come through skin.
		float deep = clamp(-h0.x * 700.0, 0.0, 0.5) * near;
		c *= mix(vec3(1.0), vec3(0.66, 0.5, 0.46), deep);
	}
";

    static Texture2D? _fine, _broad;
    static Task<(Image Fine, Image Broad)>? _making;
    static readonly System.Collections.Generic.List<ShaderMaterial> _waiting = new();
    static readonly object _lock = new();

    /// <summary>Stand still until the maps are ready instead of laying them a moment later (stills).</summary>
    public static bool Wait;

    /// <summary>Start working the maps out, or reading them back (a second or two of the workers' time, the first run only).</summary>
    public static void Begin()
    {
        lock (_lock) _making ??= Beside.Run(Task.Run(Make));
    }

    /// <summary>The file they are kept in, for as long as the code that makes them and the body they are made on are the same.</summary>
    static string Kept => $"skin-relief-{FigureCode.Hash}-{FigureCode.Body[..12]}.bin";

    /// <summary>Make them and put their file in this folder too (what the game is shipped with).</summary>
    public static void Bake(string folder)
    {
        Begin();
        _making!.Wait();
        System.IO.File.Copy(ProjectSettings.GlobalizePath("user://" + Kept), System.IO.Path.Combine(folder, Kept), true);
    }

    static (Image, Image) Make()
    {
        string path = "user://" + Kept;
        int fineBytes = Bytes(FineSize, 4), broadBytes = Bytes(BroadSize, 8);
        foreach (var from in FigureCache.Elsewhere == null ? new[] { path, FigureCache.Shipped + Kept } : []) try
        {
            if (!FileAccess.FileExists(from)) continue;
            using var read = FileAccess.OpenCompressed(from, FileAccess.ModeFlags.Read, FileAccess.CompressionMode.Zstd);
            if (read is not null && (int)read.GetLength() == fineBytes + broadBytes)
                return (Image.CreateFromData(FineSize, FineSize, true, Image.Format.Rgba8, read.GetBuffer(fineBytes)), Image.CreateFromData(BroadSize, BroadSize, true, Image.Format.Rgbah, read.GetBuffer(broadBytes)));
        }
        catch (Exception e) { GD.Print($"skin relief: made again ({e.Message})"); }
        var fine = ReliefMap.Picture(HumanAsset.Shared, FineSize, false); var broad = ReliefMap.Picture(HumanAsset.Shared, BroadSize, true);
        try
        {
            foreach (var old in DirAccess.GetFilesAt("user://")) if (old.StartsWith("skin-relief-")) DirAccess.RemoveAbsolute("user://" + old);
            // (Under its own name only when it is whole: a game closed meanwhile does not wait for this, and a file cut short would still tell its full length.)
            var kept = false;
            using (var write = FileAccess.OpenCompressed(path + ".part", FileAccess.ModeFlags.Write, FileAccess.CompressionMode.Zstd))
                kept = write != null && write.StoreBuffer(fine.GetData()) && write.StoreBuffer(broad.GetData());
            if (kept) DirAccess.RenameAbsolute(path + ".part", path);
        }
        catch (Exception e) { GD.Print($"skin relief: not kept ({e.Message})"); }
        return (fine, broad);
    }

    /// <summary>The game closes: let go of them.</summary>
    public static void Drop()
    {
        _fine?.Dispose();
        _broad?.Dispose();
        (_fine, _broad) = (null, null);
    }

    static int Bytes(int size, int texel) { int sum = 0; for (; size > 0; size /= 2) sum += size * size * texel; return sum; }

    /// <summary>Lay the maps and a person's own amounts on their skin (the maps a moment later, if they are still being made).</summary>
    public static void Lay(ShaderMaterial skin, Appearance look)
    {
        Begin();
        Amounts(skin, look, default);
        if (_fine is null && (Wait || _making!.IsCompleted)) Ready();
        if (_fine is not null) { Put(skin); return; }
        lock (_lock)
        {
            _waiting.Add(skin);
            if (_waiting.Count == 1) _making!.ContinueWith(_ => Callable.From(Ready).CallDeferred());
        }
    }

    static void Ready()
    {
        if (_fine is null)
        {
            var (fine, broad) = _making!.GetAwaiter().GetResult();
            _broad = ImageTexture.CreateFromImage(broad); _fine = ImageTexture.CreateFromImage(fine);
        }
        lock (_lock)
        {
            foreach (var skin in _waiting) if (GodotObject.IsInstanceValid(skin)) Put(skin);
            _waiting.Clear();
        }
    }

    static void Put(ShaderMaterial skin)
    {
        skin.SetShaderParameter("relief_fine", _fine!);
        skin.SetShaderParameter("relief_broad", _broad!);
        skin.SetShaderParameter("relief_on", true);
    }

    /// <summary>What the face is doing, 0 to 1 each.</summary>
    public readonly record struct Pull(float Smile, float BrowUp, float BrowDown, float Frown);

    /// <summary>How old a look's skin is, 0 (under thirty) to 1 (eighty): its own lines, and its years where it carries them.</summary>
    public static float Age(Appearance look)
    {
        float lines = (float)Math.Clamp(look.Slider("lines") ?? 0, 0, 1);
        float years = look.Slider("aged") is { } a ? (float)Math.Clamp(a, 0, 1) : 0;
        return MathF.Min(1, MathF.Max(lines, years) + 0.35f * MathF.Min(lines, years));
    }

    static bool Child(Appearance look) => look.Slider("years") is { } y && y < 18;

    /// <summary>The share of each kind of height a person has at rest: fine, age, smile, brow; bone, muscle, frown, vein.</summary>
    public static float[] Shares(Appearance look, Pull pull)
    {
        float age = Age(look), fat = Math.Clamp((float)(look.Weight - 0.4) / 0.6f, -0.67f, 1), strong = Math.Clamp((float)look.Muscle, 0, 1);
        bool fem = look.Feminine, child = Child(look);
        float lean = Math.Clamp(0.75f - fat, 0.1f, 1.35f);
        float skin = child ? 0.35f : 1;
        return
        [
            (child ? 0.45f : 0.85f) + 0.3f * age,
            child ? 0 : 0.08f + 1.05f * age,
            pull.Smile * skin * (0.6f + 0.6f * age),
            pull.BrowUp * skin * (0.75f + 0.5f * age),
            (child ? 0.3f : fem ? 0.75f : 0.95f) * lean + 0.25f * age,
            child ? 0 : Math.Clamp((strong - 0.2f) * 1.5f, 0, 1.2f) * (fem ? 0.55f : 1) * Math.Clamp(1.05f - fat, 0.15f, 1.3f),
            Math.Clamp(pull.BrowDown + 0.4f * pull.Frown, 0, 1) * skin * (0.75f + 0.45f * age),
            child ? 0 : Math.Clamp((fem ? 0.12f : 0.45f) * lean + 0.75f * age + 0.35f * MathF.Max(0, strong - 0.5f), 0, 1.2f),
        ];
    }

    static void Amounts(ShaderMaterial skin, Appearance look, Pull pull)
    {
        var s = Shares(look, pull); var r = ReliefMap.Reach;
        // (The head's own form is sculpted, and the light finds it: of what is under the skin only the years show.)
        float face = 0.35f * Age(look); s[1] *= 0.35f + 0.6f * Age(look);
        // (A smile's own fold, from the nose to the mouth, lies lightly on the young too.)
        for (int i = 0; i < 8; i++) s[i] *= i == 2 ? 0.30f + 0.35f * Age(look) : i is 3 or 6 ? face : i == 1 ? Style.Of(1, 0.6f, 0.4f) : 0;
        skin.SetShaderParameter("relief_a", new Vector4(s[0] * r[0], s[1] * r[1], s[2] * r[2], s[3] * r[3]));
        skin.SetShaderParameter("relief_b", new Vector4(s[4] * r[4], s[5] * r[5], s[6] * r[6], s[7] * r[7]));
    }

    /// <summary>The face has moved: its folds with it.</summary>
    public static void Express(ShaderMaterial skin, Appearance look, Pull pull) => Amounts(skin, look, pull);
}
