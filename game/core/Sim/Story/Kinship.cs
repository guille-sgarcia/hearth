using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// What the ties of a household come to, taken together: a brother of a brother is a brother, a parent's sister is an
/// aunt, and nobody marries into what they were born to. The plan and the lane both read a household through this, so
/// they cannot take the same ties differently.
/// </summary>
public sealed class Kinship
{
    readonly IReadOnlyList<CastTie> _ties;
    readonly int[] _of;
    readonly List<int>[] _parents;

    public Kinship(int people, IReadOnlyList<CastTie> ties)
    {
        _ties = ties.Where((tie) => tie.A >= 0 && tie.B >= 0 && tie.A < people && tie.B < people).ToList();
        _of = Enumerable.Range(0, people).ToArray();
        _parents = _of.Select((_) => new List<int>()).ToArray();
        foreach (var tie in _ties)
        {
            if (tie.Kind == "parent") _parents[tie.B].Add(tie.A);
            if (tie.Kind != "siblings") continue;
            var (keep, drop) = (_of[tie.A], _of[tie.B]);
            for (var i = 0; i < people; i++) if (_of[i] == drop) _of[i] = keep;
        }
    }

    public int Count => _of.Length;

    /// <summary>Said to be brother or sister, straight out or by way of another; or of the same parent.</summary>
    public bool Siblings(int a, int b) => a != b && (_of[a] == _of[b] || _parents[a].Intersect(_parents[b]).Any());

    /// <summary>Someone, those they come from, and those who come from the same: up the ties and across them, never down. (Two parents of one child are no kin to each other for it.)</summary>
    HashSet<int> Line(int of)
    {
        var seen = new HashSet<int> { of };
        var todo = new Queue<int>(seen);
        void See(int who) { if (seen.Add(who)) todo.Enqueue(who); }
        while (todo.Count > 0)
        {
            var at = todo.Dequeue();
            foreach (var up in _parents[at]) See(up);
            for (var i = 0; i < _of.Length; i++) if (_of[i] == _of[at]) See(i);
            foreach (var tie in _ties) if (tie.Kind == "family" && (tie.A == at || tie.B == at)) See(tie.A == at ? tie.B : tie.A);
        }
        return seen;
    }

    public bool Kin(int a, int b) => a != b && Line(a).Overlaps(Line(b));

    bool Above(int a, int b, int deep = 0) => deep < 8 && _parents[b].Any((up) => up == a || Above(a, up, deep + 1));

    /// <summary>The first two people whose ties cannot all be true, with why; or null. <paramref name="years"/>: their ages.</summary>
    public (int A, int B, string Why)? Wrong(IReadOnlyList<double> years)
    {
        for (var a = 0; a < Count; a++)
        {
            if (_parents[a].Distinct().Count() > 2) return (a, _parents[a][0], "has more than two parents");
            // (A couple with a child between them are not each other's family; brother and sister are not a couple.)
            if (_parents[a].Count == 2 && Kin(_parents[a][0], _parents[a][1])) return (_parents[a][0], _parents[a][1], "are family, and cannot both be parents of one child");
        }
        for (var a = 0; a < Count; a++)
        for (var b = a + 1; b < Count; b++)
        {
            if (Above(a, b) && (Above(b, a) || Siblings(a, b)) || Above(b, a) && Siblings(a, b)) return (a, b, "cannot be parent and child and brother or sister too");
            if (_of[a] == _of[b])
            {
                if (Math.Abs(years[a] - years[b]) > MOST_APART) return (a, b, "are too far apart in years to be brothers or sisters");
                if (_parents[a].Count == 2 && _parents[b].Count == 2 && !_parents[a].Intersect(_parents[b]).Any()) return (a, b, "have different parents, and cannot be brother or sister");
            }
            if (_ties.Any((tie) => tie.Kind is "partners" or "exes" && (tie.A == a && tie.B == b || tie.A == b && tie.B == a)) && Kin(a, b)) return (a, b, "are family, and cannot have been a couple");
        }
        return null;
    }

    public const double MOST_APART = 25;
}
