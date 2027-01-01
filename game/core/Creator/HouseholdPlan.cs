using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Economy;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Creator;

/// <summary>Someone of a household being made for a new game. The creator dresses them afterwards; a null look is made up for them.</summary>
/// <param name="Frame">"feminine" or "masculine".</param>
public sealed record PlanPerson(string First, string Family, double Years, string Frame)
{
    /// <summary>Trait words (<see cref="Life.TRAITS"/>), one an axis.</summary>
    public IReadOnlyList<string> Traits { get; init; } = Array.Empty<string>();
    /// <summary>A career id, or null for nobody's hands but their own.</summary>
    public string? Career { get; init; }
    public LookV2? Look { get; init; }
    /// <summary>The player has said that they are nothing in particular to somebody here: nothing is supposed of them any more.</summary>
    public bool Loose { get; init; }
    public string Name => string.Join(" ", new[] { First.Trim(), Family.Trim() }.Where((part) => part.Length > 0));
}

/// <summary>
/// The player's own household, before there is a world for it: one to eight people of any age, what they are to each
/// other, what is in the purse and which house. Never changed in place: each edit gives a new plan, which only ever
/// holds ties that could be (<see cref="Options"/>). <see cref="Problem"/> says in words why it cannot begin yet.
/// </summary>
public sealed record HouseholdPlan
{
    public const int MOST = 8;
    /// <summary>Hands one workplace takes on, all told.</summary>
    public const int POSTS = 2;
    public const double OLDEST = 90, LEAST_PURSE = 0, MOST_PURSE = 500, USUAL_PURSE = 60;
    /// <summary>Years between a parent and a child, at least and at most.</summary>
    public const double PARENT_FROM = 18, PARENT_TO = 55;

    public IReadOnlyList<PlanPerson> People { get; init; } = Array.Empty<PlanPerson>();
    /// <summary>By places in <see cref="People"/>. "parent" reads A is a parent of B; the rest go both ways.</summary>
    public IReadOnlyList<CastTie> Ties { get; init; } = Array.Empty<CastTie>();
    public double Purse { get; init; } = USUAL_PURSE;
    /// <summary>A house's id, or null: an empty one if the lane has it, else the one with fewest people in it.</summary>
    public string? House { get; init; }

    /// <summary>What two people can be called to each other, seen from the first: "parent" (they are a parent of the other), "child", or a tie. Null is nothing in particular.</summary>
    public static readonly IReadOnlyList<(string Kind, string Label)> KINDS = new[]
    {
        ("partners", "Partner"), ("parent", "Parent"), ("child", "Child"), ("siblings", "Brother or sister"), ("family", "Other family"),
        ("friends", "Friend"), ("old_friends", "Old friend"), ("best_friends", "Best friend"), ("exes", "Ex"), ("rivals", "Rival"),
    };

    public static string LabelOf(string? kind) => KINDS.FirstOrDefault((row) => row.Kind == kind).Label ?? "Shares the house";

    /// <summary>One person to begin from, with a name of their own.</summary>
    public static HouseholdPlan Fresh(double seed) => new HouseholdPlan().Add(seed, 28);

    // ---- people

    /// <summary>One more, at the end of the list. A full house stays as it is.</summary>
    public HouseholdPlan Add(double seed, double years = 28)
    {
        if (People.Count >= MOST) return this;
        var next = new RngStream(Math.Floor(Math.Abs(seed)) * 31 + People.Count * 7919 + 1).Next;
        for (var i = 0; i < 4; i++) next();
        var frame = next() < 0.5 ? "feminine" : "masculine";
        var first = Casts.NameFor(frame, next, People.Select((person) => person.First).ToList());
        var family = People.Count > 0 ? People[0].Family : Casts.FamilyFor(next);
        return (this with { People = People.Append(new PlanPerson(first, family, Age(years), frame)).ToList() }).WithParents();
    }

    /// <summary>Take someone out; the others keep what they are to each other.</summary>
    public HouseholdPlan Remove(int at)
    {
        if (at < 0 || at >= People.Count) return this;
        int Down(int i) => i > at ? i - 1 : i;
        return (this with { People = People.Where((_, i) => i != at).ToList(), Ties = Ties.Where((tie) => tie.A != at && tie.B != at).Select((tie) => tie with { A = Down(tie.A), B = Down(tie.B) }).ToList() }).WithParents();
    }

    /// <summary>Change someone. A new age drops the ties it makes impossible, and a job nobody that age holds.</summary>
    public HouseholdPlan Edit(int at, Func<PlanPerson, PlanPerson> change)
    {
        if (at < 0 || at >= People.Count) return this;
        var made = change(People[at]);
        made = made with { Years = Age(made.Years), Frame = made.Frame == "masculine" ? "masculine" : "feminine", First = Clean(made.First), Family = Clean(made.Family) };
        if (made.Career != null && (!Hired(made.Years) || Careers.CrewOf(made.Career) == null)) made = made with { Career = null };
        // (A place has two posts. Whoever has them keeps them.)
        if (made.Career != null && made.Career != People[at].Career && Posts(made.Career) >= POSTS) made = made with { Career = People[at].Career };
        var plan = this with { People = People.Select((person, i) => i == at ? made : person).ToList() };
        plan = plan with { Ties = plan.Ties.Where((tie) => plan.CouldBe(tie)).ToList() };
        // (Three in a row of brothers can be too far apart end to end: the last thing said goes first.)
        while (plan.Wrong != null && plan.Ties.Count > 0) plan = plan with { Ties = plan.Ties.Take(plan.Ties.Count - 1).ToList() };
        return plan.WithParents();
    }

    /// <summary>
    /// A child nobody has said anything about is the child of the first here who is old enough (and of their partner): a boy of four no more shares a house than he rents it.
    /// The player can say otherwise, and then that holds. Grown people share the house until something else is said.
    /// </summary>
    HouseholdPlan WithParents()
    {
        var plan = this;
        for (var at = 0; at < People.Count; at++)
        {
            if (Grown.Is(People[at].Years) || People[at].Loose || plan.Ties.Any((tie) => tie.A == at || tie.B == at)) continue;
            for (var other = 0; other < People.Count; other++)
                if (plan.Options(other, at).Contains("parent")) { plan = plan.Relate(other, at, "parent"); break; }
        }
        return plan;
    }

    /// <summary>Of an age to be taken on somewhere: at seventy they hang up their coat, whoever they are.</summary>
    public static bool Hired(double years) => years >= Grown.YEARS && years < Lodging.RETIRES;

    /// <summary>How many of them work there.</summary>
    public int Posts(string career) => People.Count((person) => person.Career == career);

    static double Age(double years) => double.IsFinite(years) ? Math.Clamp(Math.Floor(years), 0, OLDEST) : 28;

    static string Clean(string? name) => new((name ?? "").Where((c) => char.IsLetter(c) || c is ' ' or '-' or '\'').Take(20).ToArray());

    // ---- what they are to each other

    CastTie? Between(int a, int b) => Ties.FirstOrDefault((tie) => tie.A == a && tie.B == b || tie.A == b && tie.B == a);

    /// <summary>What <paramref name="a"/> is to <paramref name="b"/> ("parent", "child", "partners"...), or null.</summary>
    public string? TieOf(int a, int b) => Between(a, b) is not { } tie ? null : tie.Kind != "parent" ? tie.Kind : tie.A == a ? "parent" : "child";

    bool CouldBe(CastTie tie)
    {
        if (tie.A == tie.B || tie.A < 0 || tie.B < 0 || tie.A >= People.Count || tie.B >= People.Count) return false;
        var (a, b) = (People[tie.A], People[tie.B]);
        return tie.Kind switch
        {
            "parent" => a.Years >= Grown.YEARS && a.Years - b.Years is >= PARENT_FROM and <= PARENT_TO,
            "partners" => Grown.Fits(a.Years, b.Years),
            "exes" => Grown.Is(a.Years) && Grown.Is(b.Years),
            "siblings" => Math.Abs(a.Years - b.Years) <= Kinship.MOST_APART,
            "rivals" or "old_friends" => a.Years >= 13 && b.Years >= 13,
            _ => Life.TieDef(tie.Kind) != null,
        };
    }

    IEnumerable<int> Parents(int of) => Ties.Where((tie) => tie.Kind == "parent" && tie.B == of).Select((tie) => tie.A);
    int? Partner(int of) => Ties.Where((tie) => tie.Kind == "partners" && (tie.A == of || tie.B == of)).Select((tie) => (int?)(tie.A == of ? tie.B : tie.A)).FirstOrDefault();

    Kinship Kinfolk => new(People.Count, Ties);
    (int A, int B, string Why)? Wrong => Kinfolk.Wrong(People.Select((person) => person.Years).ToList());

    /// <summary>What two people are to each other by way of somebody else in the house ("a brother's brother"), where nothing nearer was said outright; or null.</summary>
    public string? KinOf(int a, int b)
    {
        if (a == b || a < 0 || b < 0 || a >= People.Count || b >= People.Count || Between(a, b)?.Kind is "parent" or "siblings" or "family" or "partners" or "exes") return null;
        var family = Kinfolk;
        return family.Siblings(a, b) ? "siblings" : family.Kin(a, b) ? "family" : null;
    }

    /// <summary>What <paramref name="a"/> could be to <paramref name="b"/> as the plan stands: romance for the grown and never within a family, a parent old enough, two parents at most, one partner each.</summary>
    public List<string> Options(int a, int b)
    {
        if (a == b || a < 0 || b < 0 || a >= People.Count || b >= People.Count) return new();
        var without = this with { Ties = Ties.Where((tie) => tie != Between(a, b)).ToList() };
        return KINDS.Select((row) => row.Kind).Where((kind) =>
        {
            var tie = kind == "child" ? new CastTie(b, a, "parent") : new CastTie(a, b, kind);
            if (!without.CouldBe(tie)) return false;
            if (kind == "partners" && (without.Partner(a) != null || without.Partner(b) != null)) return false;
            // The whole house has to hold together with it, not only these two.
            return (without with { Ties = without.Ties.Append(tie).ToList() }).Wrong == null;
        }).ToList();
    }

    /// <summary>
    /// Say what <paramref name="a"/> is to <paramref name="b"/> (null: nothing in particular). What cannot be is left
    /// as it was. A child of one of a pair is taken to be the other's too, where their ages allow; that can be undone.
    /// </summary>
    public HouseholdPlan Relate(int a, int b, string? kind)
    {
        var plain = this with { Ties = Ties.Where((tie) => tie != Between(a, b)).ToList() };
        if (kind == null) return plain with { People = People.Select((person, i) => i == a || i == b ? person with { Loose = true } : person).ToList() };
        if (!Options(a, b).Contains(kind)) return this;
        var tie = kind == "child" ? new CastTie(b, a, "parent") : new CastTie(a, b, kind);
        var made = plain with { Ties = plain.Ties.Append(tie).ToList() };
        if (tie.Kind == "parent" && made.Partner(tie.A) is { } other && made.Between(other, tie.B) == null && made.Options(other, tie.B).Contains("parent"))
            made = made with { Ties = made.Ties.Append(new CastTie(other, tie.B, "parent")).ToList() };
        return made;
    }

    // ---- beginning

    /// <summary>Why this household cannot begin yet, in a sentence, or null when it can.</summary>
    public string? Problem()
    {
        if (People.Count == 0) return "A household needs somebody in it";
        if (People.Count > MOST) return $"A house holds {MOST} at most";
        if (People.FirstOrDefault((person) => person.First.Trim().Length == 0) != null) return "Everybody needs a first name";
        if (People.All((person) => !Grown.Is(person.Years))) return "Somebody in the house has to be grown up: eighteen, at least";
        if (Ties.Any((tie) => !CouldBe(tie))) return "Two of them cannot be what they are said to be";
        if (People.GroupBy((person) => person.Career).FirstOrDefault((group) => group.Key != null && group.Count() > POSTS) is { } crowd) return $"The {Life.WorkName(crowd.Key!)} has work for {POSTS}, not {crowd.Count()}";
        if (Wrong is { } wrong) return $"{People[wrong.A].First} and {People[wrong.B].First} {wrong.Why}";
        return null;
    }

    /// <summary>The household as the lane takes it, for this house.</summary>
    public CastHousehold Cast(string house) => new()
    {
        House = house, Marks = Math.Clamp(double.IsFinite(Purse) ? Math.Floor(Purse) : USUAL_PURSE, LEAST_PURSE, MOST_PURSE), New = true,
        People = People.Select((person) => new CastPerson(person.First.Trim(), person.Family.Trim(), person.Years, person.Frame)
        {
            Look = person.Look, Career = person.Career,
            Story = person.Traits.Count > 0 ? person.Traits.Aggregate(Backstory.EMPTY, (story, trait) => story.WithTrait(trait, true)) : null,
        }).ToList(),
        Ties = Ties,
    };
}
