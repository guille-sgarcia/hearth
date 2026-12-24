using System;
using Godot;

namespace Hearth.People;

/// <summary>
/// Places on a person's own face, found from the shaped skin and its landmarks (body metres), for what is worn there
/// or grows there: the mouth and the edge of its red, the nose, the chin and the ears, and the skin at a point of the face.
/// </summary>
public sealed class FaceSpots
{
    /// <summary>A point of the skin: its welded vertex (what it moves with), where it is and which way it faces.</summary>
    public readonly record struct Pin(int V, Vector3 At, Vector3 Normal);

    readonly ShapedPerson _person;
    readonly HumanAsset _asset;
    readonly float[] _p, _n, _face;
    readonly short[] _rings;
    readonly int _red;

    public readonly float EyeY, EyeZ, MouthY, MouthZ;
    /// <summary>Half the mouth's width; the red's top and bottom edges at the middle.</summary>
    public readonly float Half, LipTop, LipLow;
    /// <summary>The nose's tip, where it meets the lip, and the bottom of the chin.</summary>
    public readonly Vector3 Tip;
    public readonly float NoseBase, Chin;
    /// <summary>The lobe's middle, x outward.</summary>
    public readonly Vector3 Lobe;

    public FaceSpots(ShapedPerson person)
    {
        _person = person; _asset = person.Human.Asset; _p = person.Human.Positions; _n = person.Human.Normals;
        _face = _asset.FaceSkin();
        _rings = SkinPaint.LipRings(_asset);
        (_, _red) = SkinPaint.Red(person);
        EyeY = person.EyeL.Y; EyeZ = person.EyeL.Z;
        var lip = _asset.Landmarks["lipLoop"];
        foreach (var v in lip) { MouthY += _p[v * 3 + 1] / lip.Length; MouthZ = MathF.Max(MouthZ, _p[v * 3 + 2]); }
        foreach (var v in _asset.Landmarks["mouthCorners"]) Half = MathF.Max(Half, MathF.Abs(_p[v * 3]));
        LipTop = LipEdge(0, true); LipLow = LipEdge(0, false);
        var tip = new Vector3(0, (EyeY + MouthY) / 2, float.MinValue);
        for (int v = 0; v < _asset.Welded; v++)
        {
            var q = At(v);
            if (MathF.Abs(q.X) < 0.006f && q.Y < EyeY - 0.01f && q.Y > MouthY + 0.012f && q.Z > tip.Z && _face[v] > 0.2f) tip = q;
        }
        Tip = tip;
        // Where the nose's underside turns into the lip: the furthest back between the tip and the red, down the middle.
        float back = float.MaxValue, low = float.MaxValue; NoseBase = LipTop + 0.012f;
        for (int v = 0; v < _asset.Welded; v++)
        {
            var q = At(v);
            if (MathF.Abs(q.X) > 0.004f || _face[v] < 0.2f) continue;
            if (q.Y < tip.Y && q.Y > LipTop + 0.006f && q.Z > EyeZ && q.Z < back) { back = q.Z; NoseBase = q.Y; }
            if (q.Z > MouthZ - 0.022f && q.Y < LipLow) low = MathF.Min(low, q.Y);
        }
        Chin = low < float.MaxValue ? low : LipLow - 0.035f;
        if (_asset.Landmarks.TryGetValue("earLobeL", out var lobe)) foreach (var v in lobe) Lobe += At(v) / lobe.Length;
        else Lobe = new Vector3(0.07f, EyeY - 0.035f, EyeZ - 0.09f);
    }

    public Vector3 At(int v) => new(_p[v * 3], _p[v * 3 + 1], _p[v * 3 + 2]);
    public Vector3 Normal(int v) => new(_n[v * 3], _n[v * 3 + 1], _n[v * 3 + 2]);
    bool Head(int v) => _person.Major[v] == Bone.Head;

    /// <summary>The height of the red's upper or lower edge at <paramref name="x"/>.</summary>
    public float LipEdge(float x, bool upper)
    {
        int l = -1, r = -1;
        for (int v = 0; v < _rings.Length; v++)
        {
            if (_rings[v] != _red || (_p[v * 3 + 1] > MouthY) != upper) continue;
            float vx = _p[v * 3];
            if (vx <= x && (l < 0 || vx > _p[l * 3])) l = v;
            if (vx >= x && (r < 0 || vx < _p[r * 3])) r = v;
        }
        if (l < 0 && r < 0) return MouthY + (upper ? 0.007f : -0.008f);
        if (l < 0 || r < 0) return _p[Math.Max(l, r) * 3 + 1];
        float span = _p[r * 3] - _p[l * 3];
        return span < 1e-6f ? _p[l * 3 + 1] : Mathf.Lerp(_p[l * 3 + 1], _p[r * 3 + 1], (x - _p[l * 3]) / span);
    }

    Pin Of(int v) => new(v, At(v), Normal(v).Normalized());

    /// <summary>The skin nearest a point, of what <paramref name="keep"/> allows.</summary>
    public Pin Near(Vector3 to, Func<int, bool>? keep = null)
    {
        int best = 0; float least = float.MaxValue;
        for (int v = 0; v < _asset.Welded; v++)
        {
            if (!Head(v) || _face[v] <= 0 || (keep is not null && !keep(v))) continue;
            float d = At(v).DistanceSquaredTo(to);
            if (d < least) { least = d; best = v; }
        }
        return Of(best);
    }

    /// <summary>The skin seen from straight ahead at (x, y): the furthest forward there, never a fold or a lid behind it.</summary>
    public Pin Front(float x, float y, Func<int, bool>? keep = null)
    {
        int best = -1, nearest = 0; float near = float.MaxValue;
        for (float reach = 0.0025f; reach < 0.012f && best < 0; reach *= 2)
        {
            float most = float.MinValue;
            for (int v = 0; v < _asset.Welded; v++)
            {
                if (!Head(v) || _face[v] <= 0 || _n[v * 3 + 2] < 0.15f || (keep is not null && !keep(v))) continue;
                float d = new Vector2(_p[v * 3] - x, _p[v * 3 + 1] - y).Length();
                if (d < near) { near = d; nearest = v; }
                if (d < reach && _p[v * 3 + 2] > most) { most = _p[v * 3 + 2]; best = v; }
            }
        }
        // (Moved onto the very point asked for, along the skin.)
        var pin = Of(best < 0 ? nearest : best);
        var off = new Vector3(x - pin.At.X, y - pin.At.Y, 0);
        off.Z = -(off.X * pin.Normal.X + off.Y * pin.Normal.Y) / MathF.Max(0.3f, pin.Normal.Z);
        return pin with { At = pin.At + off };
    }

    /// <summary>The skin of one ear: what stands out about its lobe and up to its top, and <paramref name="deep"/> its hollow and the flap before it.</summary>
    public int[] Ear(int side, bool deep = false)
    {
        var found = new System.Collections.Generic.List<int>();
        for (int v = 0; v < _asset.Welded; v++)
        {
            var q = At(v); float x = q.X * side;
            if (x < Lobe.X - (deep ? 0.014f : 0.001f) || x > Lobe.X + 0.03f || q.Y < Lobe.Y - 0.01f || q.Y > Lobe.Y + 0.07f || q.Z > Lobe.Z + 0.022f || q.Z < Lobe.Z - 0.045f || !Head(v)) continue;
            found.Add(v);
        }
        return found.ToArray();
    }
}
