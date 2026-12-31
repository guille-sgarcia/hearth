using System;
using Godot;
using Hearth.Core.Sim.Look;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// The people's materials: skin, cloth, shoes, hair and lashes, each a shader of its own (<c>People/Surface</c>) with
/// the look's colours as parameters, so a new colour repaints a figure and cuts nothing.
/// </summary>
public static class Materials
{
    // (Made by whoever comes first, and once: a figure's pieces are made side by side. Two that both found nothing made two of the same shader,
    // each with its own pipelines, and the file a figure is kept in was another one each time that happened. Nor under a lock: OneShader says why.)
    static readonly Hearth.View.OneShader.Kept _skin = new(() => Hearth.View.OneShader.Of(Surfaces.SkinShader.Code));
    static Shader SkinShader => _skin.Value;

    public static Material Skin(Appearance look, FacePainting? face)
    {
        var m = (ShaderMaterial)Skin(look);
        if (face is not null) SetFace(m, face);
        return m;
    }

    /// <summary>Lay a face painting on a skin material (a new one replaces the last).</summary>
    public static void SetFace(ShaderMaterial sm, FacePainting face)
    {
        sm.SetShaderParameter("face_on", true);
        sm.SetShaderParameter("face_rect", new Vector3(face.Left, face.Top, face.Span));
        sm.SetShaderParameter("face_base", ImageTexture.CreateFromImage(face.Base));
        sm.SetShaderParameter("face_has_over", face.Over is not null);
        if (face.Over is { } o) sm.SetShaderParameter("face_over", ImageTexture.CreateFromImage(o));
        sm.SetShaderParameter("face_fine", ImageTexture.CreateFromImage(face.Fine));
        sm.SetShaderParameter("fine_rect", face.FineRect);
        sm.SetShaderParameter("brow_color", face.Brow);
        sm.SetShaderParameter("line_a", face.LineA);
        sm.SetShaderParameter("line_b", face.LineB);
        if (Sculpt.On) sm.SetShaderParameter("line_turn", new Vector2(0.52f, 1.16f));
        sm.SetShaderParameter("scalp_color", face.Scalp);
        sm.SetShaderParameter("line_color", face.Line);
        sm.SetShaderParameter("beard_a", face.Beard.A);
        sm.SetShaderParameter("beard_b", face.Beard.B);
        sm.SetShaderParameter("beard_c", face.Beard.C);
        sm.SetShaderParameter("beard_color", face.BeardColour);
        sm.SetShaderParameter("face_has_art", face.Art is not null);
        if (face.Art is { } art)
        {
            sm.SetShaderParameter("face_art", ImageTexture.CreateFromImage(art));
            sm.SetShaderParameter("art_rect", face.ArtRect);
            sm.SetShaderParameter("art_color", face.ArtColour);
        }
    }

    public static Material Skin(Appearance look)
    {
        var m = new ShaderMaterial { Shader = SkinShader };
        Dress(m);
        SetSkin(m, SkinParams(look));
        SetAge(m, look);
        SkinRelief.Lay(m, look);
        return m;
    }

    public static SkinParams SkinParams(Appearance look) => LookPalette.Skin(look.Skin, look.LipColor, look.LipTint, look.Feminine, look.Freckles);

    static Vector3 V(Rgb c) => new(c.R, c.G, c.B);

    /// <summary>
    /// The drawn palette brought to the colours skin has. Skin of any depth is a mix of the same two pigments, so how
    /// green and how blue it is follows from how light it is; the drawn browns run more orange than that. Lips on deeper skin are darker and browner than the skin, not the same with a gloss on.
    /// </summary>
    static (Rgb Skin, Rgb Lip) Lifelike(Rgb skin, Rgb lip)
    {
        float light = skin.Luminance;
        float deep = Math.Clamp((0.34f - light) / 0.26f, 0, 1);
        float fair = Math.Clamp((skin.R - 0.15f) / 0.65f, 0, 1);
        var s = new Rgb(skin.R, MathF.Max(skin.G, skin.R * (0.38f + 0.24f * fair)), MathF.Max(skin.B, skin.R * (0.19f + 0.25f * fair)));
        // (At the lightness it had: only the hue is put right.)
        s *= light / MathF.Max(1e-4f, s.Luminance);
        var brown = new Rgb(s.R * 0.66f, s.G * 0.50f, s.B * 0.60f);
        // (The lips' red was mixed into the skin as drawn: it moves with it.)
        lip = new Rgb(lip.R * s.R / MathF.Max(1e-4f, skin.R), lip.G * MathF.Min(1.25f, s.G / MathF.Max(1e-4f, skin.G)), lip.B * MathF.Min(1.7f, s.B / MathF.Max(1e-4f, skin.B)));
        // (A drawn mouth has to show across a room, a man's too: redder and a little deeper than the skin about it.)
        lip = lip.Lerp(new Rgb(MathF.Min(lip.R, s.R * 0.80f), s.G * 0.46f, s.B * 0.48f), Style.Of(0, 0.5f, 0.6f));
        return (s, lip.Lerp(brown, (0.2f + 0.55f * deep) * Style.Of(1, 0.6f, 0.4f)));
    }

    /// <summary>A look's years on its skin (how uneven it is) or on its hair and brows (the share gone grey).</summary>
    public static void SetAge(Material material, Appearance look)
    {
        if (material is not ShaderMaterial { Shader: { } shader } m) return;
        if (shader == SkinShader) m.SetShaderParameter("age", SkinRelief.Age(look));
        if (shader == SkinShader || shader.Code.Contains("uniform float grey")) m.SetShaderParameter("grey", Grey(look));
    }

    /// <summary>The share of the hair gone grey: none before forty or so, most of it at eighty.</summary>
    public static float Grey(Appearance look) => Math.Clamp((float)(look.Slider("aged") ?? 0) * 0.95f - 0.25f, 0, 0.7f);

    /// <summary>The skin's palette and finish: all a new skin tone, lip colour, lip tint or freckles needs.</summary>
    public static void SetSkin(ShaderMaterial m, SkinParams p)
    {
        var (skin, lip) = Lifelike(p.Skin, p.Lip);
        m.SetShaderParameter("pal_skin", V(skin));
        // The play light's low-reflectance weight is constant across this skin.
        m.SetShaderParameter("deep_skin", 1f - Mathf.SmoothStep(0.015f, 0.1f, (skin.R + skin.G + skin.B) * 0.333f));
        m.SetShaderParameter("pal_socket", V(p.Socket));
        m.SetShaderParameter("pal_lip", V(lip));
        // (The drawn finish was set for a highlight several times as strong as skin's; at its true strength it can be tighter.)
        m.SetShaderParameter("roughness_base", p.Roughness - 0.06f);
        m.SetShaderParameter("specular_amount", p.Specular);
        m.SetShaderParameter("freckles", p.Freckles);
        m.SetShaderParameter("regions", p.Regions);
        m.SetShaderParameter("sheen", p.Sheen);
        m.SetShaderParameter("drawn", Style.Of(0, 0.5f, 1));
        m.SetShaderParameter("clean", Sculpt.On ? 1f : 0f);
    }

    /// <summary>The cloth's palette: top, bottom, accent (<see cref="LookPalette.Cloth(string, string, string)"/>).</summary>
    public static void SetCloth(ShaderMaterial m, Rgb[] palette)
    {
        m.SetShaderParameter("pal_top", V(palette[LookPalette.TOP]));
        m.SetShaderParameter("pal_bottom", V(palette[LookPalette.BOTTOM]));
        m.SetShaderParameter("pal_accent", V(palette[LookPalette.ACCENT]));
        if (m.GetMeta("band_slot", -1).AsInt32() is int slot and >= 0) m.SetShaderParameter("band_color", V(palette[slot]));
    }

    public static void SetHair(ShaderMaterial m, Rgb hair) => m.SetShaderParameter("hair_color", V(hair));

    /// <summary>Lay on the patterns every figure shares (<see cref="Surfaces.SurfaceMaps"/>); a material that uses none is left alone.</summary>
    public static void Dress(Material material)
    {
        if (material is not ShaderMaterial { Shader: { } shader } m) return;
        // (By what the shader asks for: a piece read from the disk brings its own copy of the shader.)
        var code = shader.Code;
        if (code.Contains(" skin_map ")) m.SetShaderParameter("skin_map", Surfaces.SurfaceMaps.Skin);
        if (code.Contains(" strand_map ")) m.SetShaderParameter("strand_map", Surfaces.SurfaceMaps.Strands);
        if (code.Contains(" weave_map ")) m.SetShaderParameter("weave_map", Surfaces.SurfaceMaps.Weaves);
    }

    static readonly Hearth.View.OneShader.Kept _lashes = new(() => Hearth.View.OneShader.Of(Surfaces.HairShader.Lashes));
    public static Material Lashes(bool feminine)
    {
        var m = new ShaderMaterial { Shader = _lashes.Value, RenderPriority = 3 };
        m.SetShaderParameter("hairs", feminine ? 76f : 52f);
        return m;
    }

    static readonly Hearth.View.OneShader.Kept _cloth = new(() => Hearth.View.OneShader.Of(Surfaces.ClothShader.Code("skip_vertex_transform")));
    static readonly Hearth.View.OneShader.Kept _clothTwo = new(() => Hearth.View.OneShader.Of(Surfaces.ClothShader.Code("skip_vertex_transform, cull_disabled")));
    static Shader ClothShader => _cloth.Value;
    static Shader ClothTwoSided => _clothTwo.Value;

    /// <summary>A band drawn round the cloth: between two rest heights, clear of <c>Skip</c> either side of the front. <c>Slot</c> ≥ 0 takes its colour from the cloth palette.</summary>
    public readonly record struct Band(float Lo, float Hi, Color Color, float Skip = 0, float Roughness = 0.5f, int Slot = -1);

    public static Material Cloth(float roughness, string weave = "plain", bool twoSided = false, Band? band = null, Rgb[]? palette = null)
    {
        var m = new ShaderMaterial { Shader = twoSided ? ClothTwoSided : ClothShader };
        if (band is { } b)
        {
            if (b.Slot >= 0) m.SetMeta("band_slot", b.Slot);
            m.SetShaderParameter("band_lo", b.Lo);
            m.SetShaderParameter("band_hi", b.Hi);
            m.SetShaderParameter("band_skip", b.Skip);
            m.SetShaderParameter("band_color", new Vector3(b.Color.R, b.Color.G, b.Color.B));
            m.SetShaderParameter("band_roughness", b.Roughness);
        }
        m.SetShaderParameter("roughness_base", roughness);
        var (layer, tile, relief, threads, fuzz, rumple, cross) = weave switch
        {
            // (Tiles to the metre: a little coarser than cloth is, so the weave still shows across a room.)
            "denim" => (Surfaces.SurfaceMaps.Weave.Denim, 50f, 0.9f, 0.45f, 0.15f, 0.11f, 0.5f),
            // Thick wool is loose and fuzzy; a thin knit (leggings, smooth) is jersey.
            "knit" when roughness > 0.9f => (Surfaces.SurfaceMaps.Weave.Knit, 28f, 1f, 0.55f, 0.75f, 0.09f, 0f),
            "knit" => (Surfaces.SurfaceMaps.Weave.Jersey, 62f, 0.8f, 0.2f, 0.25f, 0.03f, 0f),
            _ => (Surfaces.SurfaceMaps.Weave.Plain, 88f, 0.55f, 0.2f, 0.4f, 0.10f, 0f),
        };
        m.SetShaderParameter("weave", layer);
        m.SetShaderParameter("tile", tile);
        m.SetShaderParameter("relief", relief);
        m.SetShaderParameter("threads", threads);
        m.SetShaderParameter("fuzz", fuzz);
        m.SetShaderParameter("rumple", rumple * Style.Of(1, 0.4f, 0.2f));
        m.SetShaderParameter("cross_threads", cross * Style.Of(1, 0.6f, 0.4f));
        if (palette is not null) SetCloth(m, palette);
        return m;
    }

    // A shoe's parts are one mesh: each part's number rides in UV.x and picks its colour and finish
    // here, so the line between a sole and an upper is exact, not stepped across a vertex.
    static Shader ShoeShader => _shoe.Value;
    static readonly Hearth.View.OneShader.Kept _shoe = new(() => Hearth.View.OneShader.Of(@"shader_type spatial;
render_mode skip_vertex_transform, cull_disabled;
uniform vec3 part_color[16];
uniform float part_rough[16];
uniform sampler2DArray weave_map : filter_linear_mipmap_anisotropic, repeat_enable, hint_default_black;
varying vec3 rest;
" + Surfaces.ShaderParts.Noise + Surfaces.ShaderParts.Relief + @"
void vertex() {
	rest = CUSTOM0.xyz;
	VERTEX = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
	NORMAL = normalize((MODELVIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
}
void fragment() {
	int id = clamp(int(UV.x + 0.5), 0, 15);
	// Leather where the part is smooth, canvas where it is rough.
	float layer = part_rough[id] < 0.62 ? 3.0 : 0.0, size = layer > 0.0 ? 62.0 : 55.0;
	vec3 px = dFdx(VERTEX), py = dFdy(VERTEX), rx = dFdx(rest), ry = dFdy(rest);
	vec3 side = hearth_sides(rx, ry);
	vec4 sx = texture(weave_map, vec3(rest.zy * size, layer)), sy = texture(weave_map, vec3(rest.xz * size, layer)), sz = texture(weave_map, vec3(rest.xy * size, layer));
	vec3 slope = vec3(0.0, sx.g - 0.5, sx.r - 0.5) * side.x + vec3(sy.r - 0.5, 0.0, sy.g - 0.5) * side.y + vec3(sz.rg - 0.5, 0.0) * side.z;
	float high = sx.b * side.x + sy.b * side.y + sz.b * side.z, scuff = hearth_noise(rest * 60.0) - 0.5;
	ALBEDO = part_color[id] * (1.0 + (high - 0.8) * 0.2 + scuff * 0.08);
	NORMAL = hearth_bend(NORMAL, slope * 1.1, px, py, rx, ry);
	ROUGHNESS = clamp(part_rough[id] + scuff * 0.12, 0.1, 1.0);
	SPECULAR = 0.4;
}
"));

    public static Material Shoe(Color[] colors, float[] roughness)
    {
        var m = new ShaderMaterial { Shader = ShoeShader };
        var r = new float[16];
        for (int i = 0; i < 16; i++) r[i] = roughness[Math.Min(i, roughness.Length - 1)];
        SetShoe(m, colors);
        m.SetShaderParameter("part_rough", r);
        return m;
    }

    /// <summary>The shoe parts' colours (a recolour sets them again).</summary>
    public static void SetShoe(ShaderMaterial m, Color[] colors)
    {
        var c = new Vector3[16];
        for (int i = 0; i < 16; i++)
        {
            var k = colors[Math.Min(i, colors.Length - 1)];
            c[i] = new Vector3(k.R, k.G, k.B);
        }
        m.SetShaderParameter("part_color", c);
    }

    static readonly Hearth.View.OneShader.Kept _hair = new(() => Surfaces.CutOut.Made(Surfaces.HairShader.Code(false)));
    static readonly Hearth.View.OneShader.Kept _locks = new(() => Surfaces.CutOut.Made(Surfaces.HairShader.Code(true)));
    static Shader HairShader => _hair.Value;
    static Shader LocksShader => _locks.Value;

    public static Material Hair(Rgb color)
    {
        var m = new ShaderMaterial { Shader = HairShader };
        SetHair(m, color);
        return m;
    }

    /// <summary>The locks over the hair's volume: the hair's surface, with strand-cut tips.</summary>
    public static Material Locks(Rgb color)
    {
        var m = new ShaderMaterial { Shader = LocksShader };
        SetHair(m, color);
        return m;
    }
}
