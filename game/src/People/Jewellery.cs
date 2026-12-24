using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// Metal through the skin: at each lobe a stud, a hoop, a small ring, a long drop or a chain, each ear on its own; on the
/// upper ear a rim ring, a cuff or a stud on the flap before its hollow; on the face studs and rings at the nose, the
/// brow and the lip. Each is placed on the person's own ear, nose or lip, so it follows their shape, and what is on the
/// face moves with the point of skin it goes through.
/// </summary>
public static partial class Wear
{
    const string Gold = "#d4b26a", Silver = "#c9ccd2";

    /// <summary>What each lobe wears and in what metal (left, right). A look from before each ear had its own wears the same on both.</summary>
    public static (string Item, string Colour)[] Lobes(Appearance look)
    {
        string l = look.Text("earL", "none"), r = look.Text("earR", "none"), left = look.Text("earLColor", Gold);
        if (l == "none" && r == "none")
        {
            string both = look.Earrings switch { "studs" => "stud", "hoops" => "hoop", _ => "none" };
            return [(both, left), (both, left)];
        }
        return [(l, left), (r, look.Text("earRColor", left))];
    }

    static void Earrings(ShapedPerson person, Dressing d, Appearance look)
    {
        var lobes = Lobes(look);
        bool alike = lobes[0].Colour == lobes[1].Colour;
        var metal = new[] { new Build(), new Build() }; var stones = new Build();
        for (int i = 0; i < 2; i++)
        {
            int side = i == 0 ? 1 : -1;
            if (lobes[i].Item == "none" || Lobe(person, side) is not { } spot) continue;
            Hang(alike ? metal[0] : metal[i], stones, lobes[i].Item, side, spot.hole, spot.outer);
        }
        for (int i = 0; i < 2; i++)
            if (metal[i].P.Count > 0) d.Add(metal[i].Piece(i == 0 ? "earrings" : "earring right", Metal(Hex.Linear(lobes[i].Colour)), Bone.Head));
        if (stones.P.Count > 0) d.Add(stones.Piece("earring stones", Stone, Bone.Head));

        string upL = look.Text("earUpL", "none"), upR = look.Text("earUpR", "none");
        if (upL == "none" && upR == "none") return;
        var up = new Build(); var spots = new FaceSpots(person);
        Rim(up, spots, upL, 1); Rim(up, spots, upR, -1);
        if (up.P.Count > 0) d.Add(up.Piece("ear rings", Metal(Hex.Linear(look.Text("earUpColor", Silver)), 0.2f), Bone.Head));
    }

    static Material Stone() => new StandardMaterial3D { AlbedoColor = new Color(0.86f, 0.83f, 0.78f), Roughness = 0.15f, ClearcoatEnabled = true, Clearcoat = 0.6f };

    /// <summary>One lobe's piece, from the hole down.</summary>
    static void Hang(Build b, Build stones, string item, int side, Vector3 hole, float outer)
    {
        var face = new Vector3(side * outer, hole.Y, hole.Z);
        var turned = new Vector3(side * 0.5f, 0, 0.87f); // (A little from edge on, so a ring reads as one from the front and from the side.)
        switch (item)
        {
            case "stud":
                // A small round stone in a setting, on the lobe's outer face.
                b.Sphere(face + new Vector3(side * 0.0012f, 0, 0), new Vector3(0.0012f, 0.0024f, 0.0024f));
                break;
            case "hoop":
            {
                // Through the hole, hanging in the plane of the lobe.
                float r = 0.0095f; var ring = new List<Vector3>();
                for (int k = 0; k < 32; k++)
                {
                    float a = MathF.Tau * k / 32;
                    ring.Add(new Vector3(side * (outer - 0.0008f) + side * 0.0015f * (1 - MathF.Cos(a)), hole.Y - r + MathF.Cos(a) * r, hole.Z + MathF.Sin(a) * r));
                }
                var t = new Outfit.Tubes(); t.Add(ring, _ => 0.00085f, Vector3.Right, true, 8); b.Take(t);
                break;
            }
            case "huggie":
                // Close round the lobe's edge: over its outer face, under it and up behind.
                b.Ring(new Vector3(side * (outer - 0.0021f), hole.Y - 0.0034f, hole.Z), Vector3.Right * side, Vector3.Up, 0.0036f, 0.0011f);
                break;
            case "drop":
            {
                // A wire through the lobe, a bead, and a smooth stone hanging from it.
                var from = face + new Vector3(side * 0.0006f, 0, 0);
                b.Ring(from + new Vector3(0, -0.0021f, 0), Vector3.Up, turned, 0.0023f, 0.0004f);
                b.Sphere(from + new Vector3(0, -0.0052f, 0), Vector3.One * 0.0012f, 6, 8);
                var t = new Outfit.Tubes(); t.Add([from + new Vector3(0, -0.006f, 0), from + new Vector3(0, -0.013f, 0)], _ => 0.0004f, Vector3.Right, false, 6); b.Take(t);
                b.Sphere(from + new Vector3(0, -0.0136f, 0), new Vector3(0.0018f, 0.0012f, 0.0018f), 6, 10);
                stones.Sphere(from + new Vector3(0, -0.0188f, 0), new Vector3(0.0034f, 0.0056f, 0.0034f), 10, 14);
                break;
            }
            case "chain":
            {
                // From a small stud, fine links and a bar of metal at the end.
                b.Sphere(face + new Vector3(side * 0.0007f, 0, 0), new Vector3(0.0009f, 0.0017f, 0.0017f), 6, 10);
                var at = face + new Vector3(side * 0.0014f, -0.0012f, 0);
                for (int k = 0; k < 14; k++)
                    b.Ring(at + new Vector3(0, -0.0014f * k - 0.001f, 0), Vector3.Up, k % 2 == 0 ? Vector3.Back : Vector3.Right, 0.00105f, 0.00026f);
                var bar = new Outfit.Tubes(); bar.Add([at + new Vector3(0, -0.0208f, 0), at + new Vector3(0, -0.0212f, 0), at + new Vector3(0, -0.0292f, 0), at + new Vector3(0, -0.0296f, 0)], j => j is 0 or 3 ? 0.0004f : 0.00085f, Vector3.Right, false, 8); b.Take(bar);
                break;
            }
        }
    }

    /// <summary>A piece higher up one ear, found on its own rim: the skin furthest out from the ear's middle that way.</summary>
    static void Rim(Build b, FaceSpots f, string item, int side)
    {
        if (item == "none") return;
        var ear = f.Ear(side, item == "tragus");
        if (ear.Length < 12) return;
        var mid = Vector3.Zero; float top = float.MinValue, front = float.MinValue;
        foreach (var v in ear) { var q = f.At(v); mid += q / ear.Length; top = MathF.Max(top, q.Y); front = MathF.Max(front, q.Z); }
        float low = f.Lobe.Y, tall = top - low;
        if (item == "tragus")
        {
            // The hollow is the deepest skin of the ear's front half; the flap stands up just in front of it.
            int hollow = -1;
            foreach (var v in ear)
            {
                var q = f.At(v);
                if (q.Y < low + tall * 0.25f || q.Y > low + tall * 0.55f || q.Z < mid.Z - 0.002f || q.Z > f.Lobe.Z + 0.012f) continue;
                if (hollow < 0 || MathF.Abs(q.X) < MathF.Abs(f.At(hollow).X)) hollow = v;
            }
            if (hollow < 0) return;
            var h = f.At(hollow);
            var near = ear.Where(v => { var q = f.At(v); return MathF.Abs(q.Y - h.Y) < 0.0045f && q.Z > h.Z + 0.001f && q.Z < h.Z + 0.012f; }).ToArray();
            if (near.Length == 0) return;
            float rise = MathF.Abs(h.X) + 0.75f * (near.Max(v => MathF.Abs(f.At(v).X)) - MathF.Abs(h.X));
            int flap = near.Where(v => MathF.Abs(f.At(v).X) >= rise).OrderBy(v => f.At(v).Z).First();
            var n = (f.Normal(flap) + new Vector3(side * 0.8f, 0, 0.35f)).Normalized();
            b.Sphere(f.At(flap) + n * 0.0007f, Vector3.One * 0.0016f, 8, 10);
            return;
        }
        // The way out over the rim, in the ear's own plane: up and back for the ring, straight back for the cuff.
        var want = item == "helix" ? new Vector2(0.6f, -0.8f) : new Vector2(0.05f, -1);
        int edge = ear[0]; float most = float.MinValue;
        float outermost = ear.Max(v => MathF.Abs(f.At(v).X));
        foreach (var v in ear)
        {
            var q = f.At(v);
            float score = (q.Y - mid.Y) * want.X + (q.Z - mid.Z) * want.Y - 0.6f * MathF.Abs(q.Y - mid.Y - want.X * tall * 0.45f);
            if (MathF.Abs(q.X) > outermost - 0.012f && score > most) { most = score; edge = v; }
        }
        var at = f.At(edge);
        float lo = float.MaxValue, hi = float.MinValue;
        foreach (var v in ear)
        {
            var q = f.At(v);
            if (new Vector2(q.Y - at.Y, q.Z - at.Z).Length() > 0.002f || MathF.Abs(MathF.Abs(q.X) - MathF.Abs(at.X)) > 0.0045f) continue;
            lo = MathF.Min(lo, MathF.Abs(q.X)); hi = MathF.Max(hi, MathF.Abs(q.X));
        }
        at.X = side * (lo + hi) / 2;
        var outward = new Vector3(0, at.Y - mid.Y, at.Z - mid.Z).Normalized(); var across = Vector3.Right * side;
        float thick = Math.Clamp(hi - lo, 0.0015f, 0.004f);
        if (item == "helix") b.Ring(at - outward * 0.0024f, outward, across, 0.0038f, 0.0006f);
        else
        {
            // A band round the rim's edge, open toward the ear.
            var along = outward.Cross(across).Normalized(); float r = thick / 2 + 0.0013f;
            for (int k = -2; k <= 2; k++) b.Ring(at - outward * (r - 0.0009f) + along * (k * 0.0009f), outward, across, r, 0.0006f, -0.36f, 0.36f);
        }
    }

    // ---------------------------------------------------------------- the face

    static void Piercings(ShapedPerson person, Dressing d, Appearance look)
    {
        string noseL = look.Text("noseL", "none"), noseR = look.Text("noseR", "none"), septum = look.Text("septum", "none"),
            browL = look.Text("browPierceL", "none"), browR = look.Text("browPierceR", "none"), lip = look.Text("lipPierce", "none");
        if (noseL == "none" && noseR == "none" && septum == "none" && browL == "none" && browR == "none" && lip == "none") return;
        var f = new FaceSpots(person);
        var b = new Build();
        void Stud(FaceSpots.Pin p, float r = 0.0015f) { b.Sphere(p.At + p.Normal * r * 0.35f, Vector3.One * r, 8, 12); b.With(p.V); }

        foreach (var (item, side) in new[] { (noseL, 1), (noseR, -1) })
        {
            if (item == "none") continue;
            // The wing of the nose: the widest of what lies beside and under the tip.
            var wing = new Vector3(side * 0.012f, f.Tip.Y - 0.004f, f.Tip.Z - 0.014f); float widest = 0;
            for (int v = 0; v < person.Human.Asset.Welded; v++)
            {
                var q = f.At(v); float x = q.X * side;
                if (x < 0.004f || x > 0.026f || q.Z < f.Tip.Z - 0.022f || q.Z > f.Tip.Z - 0.004f || q.Y > f.Tip.Y + 0.004f || q.Y < f.NoseBase - 0.001f || f.Normal(v).X * side < 0.6f) continue;
                if (x > widest) { widest = x; wing = q; }
            }
            var pin = f.Near(wing + new Vector3(0, 0.0015f, 0.0025f), v => f.Normal(v).X * side > 0.35f && f.At(v).Z > f.Tip.Z - 0.024f);
            var n = new Vector3(pin.Normal.X, 0, pin.Normal.Z).Normalized();
            if (n.X * side < 0.75f) n = new Vector3(side * 0.75f, 0, 0.66f);
            if (item == "stud") Stud(pin, 0.0013f);
            else
            {
                // Through the wing and round under its edge.
                const float r = 0.0042f, sunk = 0.35f;
                b.Ring(pin.At + Vector3.Down * (r * MathF.Sqrt(1 - sunk * sunk)) - n * (r * sunk), n, Vector3.Down, r, 0.0005f); b.With(pin.V);
            }
        }
        if (septum != "none")
        {
            // Under the wall between the nostrils, on the middle.
            var pin = f.Near(new Vector3(0, f.Tip.Y - 0.010f, f.Tip.Z - 0.009f), v => MathF.Abs(f.At(v).X) < 0.003f && f.Normal(v).Y < -0.2f);
            var at = pin.At with { X = 0 };
            if (septum == "stud") foreach (int s in new[] { 1, -1 }) { b.Sphere(at + new Vector3(s * 0.0034f, -0.0006f, 0.001f), Vector3.One * 0.0013f, 8, 10); b.With(pin.V); }
            else
            {
                const float r = 0.0045f; var up = new Vector3(0, 0.906f, 0.423f);
                b.Ring(at + new Vector3(0, r * 0.75f, -0.0005f) - up * r, Vector3.Right, up, r, 0.0006f); b.With(pin.V);
            }
        }
        var measured = FacePaint.Measure(person);
        foreach (var (item, side) in new[] { (browL, 1), (browR, -1) })
        {
            if (item == "none") continue;
            // Through the brow's outer third.
            var on = measured.BrowPeak.Lerp(measured.BrowTail, 0.4f); float half = measured.BrowRadius + 0.0024f;
            if (item == "stud") { Stud(f.Front(side * on.X, on.Y + half), 0.0014f); Stud(f.Front(side * (on.X + 0.0012f), on.Y - half), 0.0014f); }
            else
            {
                var pin = f.Front(side * on.X, on.Y);
                const float r = 0.0048f;
                b.Ring(pin.At - pin.Normal * (r * 0.35f), pin.Normal, (Vector3.Down - pin.Normal * Vector3.Down.Dot(pin.Normal)).Normalized(), r, 0.0006f); b.With(pin.V);
            }
        }
        if (lip != "none")
        {
            float x = lip == "side" ? f.Half * 0.68f : lip == "ring" ? 0.004f : 0, edge = f.LipEdge(x, false);
            if (lip == "stud") Stud(f.Front(0, edge - 0.0042f), 0.0015f);
            else
            {
                // In under the red, round over the lip to the line between the two.
                var pin = f.Front(x, edge - 0.0015f);
                float r = Math.Clamp((f.MouthY - pin.At.Y) / 2 + 0.0004f, 0.0038f, 0.0062f), ahead = pin.At.Z;
                for (int k = 0; k <= 4; k++) ahead = MathF.Max(ahead, f.Front(x, Mathf.Lerp(pin.At.Y, f.MouthY - 0.001f, k / 4f)).At.Z);
                b.Ring(new Vector3(pin.At.X, pin.At.Y + r, ahead + 0.0011f - r), Vector3.Back, Vector3.Up, r, 0.0006f); b.With(pin.V);
            }
        }
        if (b.P.Count > 0) d.Add(b.Piece("piercings", Metal(Hex.Linear(look.Text("facePierceColor", Silver)), 0.2f), Bone.Head));
    }
}
