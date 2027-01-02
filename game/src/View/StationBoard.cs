using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Hearth.Core.Sim;
using Hearth.Play;

namespace Hearth.View;

/// <summary>One card per disclosed clue, joined only to another reading identifying the same person.</summary>
public partial class StationBoard : MultiMeshInstance3D
{
    readonly record struct Card(string Id, string? Points, bool Lab);
    Task<Card[]>? pending;
    Card[] shown = System.Array.Empty<Card>();
    ulong next;
    long version = -1;

    public void Refresh(PlaySession session)
    {
        if (version != session.Snapshot.WorldVersion)
        {
            version = session.Snapshot.WorldVersion;
            pending = null;
            next = 0;
            Draw(System.Array.Empty<Card>());
            shown = System.Array.Empty<Card>();
        }
        if (pending is { IsCompleted: true } job)
        {
            pending = null;
            if (job.IsCompletedSuccessfully && !shown.SequenceEqual(job.Result)) Draw(shown = job.Result);
        }
        if (pending != null || Godot.Time.GetTicksMsec() < next) return;
        next = Godot.Time.GetTicksMsec() + 1500;
        pending = session.Sim.Ask(w =>
        {
            var files = Crime.Files(w);
            var active = w.Agents.Select(a => a.Action?.PoliceOrder?.File).FirstOrDefault(id => id != null);
            var file = files.FirstOrDefault(f => f.Id == active) ?? files.FirstOrDefault(f => f.State is "open" or "charged");
            return file?.Clues.Select(c => new Card(c.Id, c.Points, c.NeedsLab)).ToArray() ?? System.Array.Empty<Card>();
        });
    }

    void Draw(Card[] cards)
    {

        int columns = Mathf.Max(4, Mathf.CeilToInt(Mathf.Sqrt(cards.Length * 1.5f)));
        int rows = Mathf.Max(2, (cards.Length + columns - 1) / columns);
        var pins = new Dictionary<string, Vector3>();
        var batch = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true,
            Mesh = new BoxMesh { Material = new StandardMaterial3D { VertexColorUseAsAlbedo = true } },
            InstanceCount = cards.Length == 0 ? 32 : cards.Length * 4 };
        int at = 0;
        void Add(Vector3 where, Vector3 size, string paint, float angle = 0)
        {
            batch.SetInstanceTransform(at, new Transform3D(new Basis(Vector3.Right, angle) * Basis.Identity.Scaled(size), where));
            batch.SetInstanceColor(at++, new Color(paint));
        }
        // A weekly rota fills an idle board. No pins or strings until evidence arrives.
        if (cards.Length == 0)
        {
            Add(new(-7.652f, 1.18f, 3.8f), new(.015f, .92f, 1.38f), "ffefca");
            Add(new(-7.64f, 1.55f, 3.8f), new(.012f, .09f, 1.23f), "365767");
            for (int day = 0; day < 7; day++)
                for (int row = 0; row < 4; row++)
                    Add(new(-7.64f, 1.39f - .16f * row, 3.29f + .17f * day), new(.012f, .105f, .13f),
                        (day + row) % 4 == 0 ? "b45b46" : row % 2 == 0 ? "739b99" : "b4c6b8");
        }
        for (int i = 0; i < cards.Length; i++)
        {
            var card = cards[i];
            var loc = new Vector3(-7.652f, 1.74f - (i / columns + .5f) * 1.12f / rows, 3 + (i % columns + .5f) * 1.6f / columns);
            Add(loc, new(.015f, .81f / rows, 1.25f / columns), card.Lab ? "9bc9ce" : "ffefca");
            Add(loc + new Vector3(.01f, 0, 0), new(.012f, .024f, .84f / columns), "47575c");
            var pin = loc + new Vector3(.025f, .27f / rows, 0);
            Add(pin, Vector3.One * .04f, "ab4031");
            if (card.Points is not { } who) continue;
            if (pins.TryGetValue(who, out var prior))
            {
                var d = pin - prior;
                Add((pin + prior) / 2, new(.012f, .014f, d.Length()), "ba3328", Mathf.Atan2(-d.Y, d.Z));
            }
            pins[who] = pin;
        }
        batch.VisibleInstanceCount = at;
        Multimesh = batch;
    }
}
