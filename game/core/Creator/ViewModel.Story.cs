using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;

namespace Hearth.Core.Creator;

/// <summary>
/// The Story zone: a person's starting history, written in the creator and seeded as life data on
/// commit (<see cref="Life.SeedBackstory"/>): who they are (traits, a want, fears), how they know each
/// person in the household and on the lane, and a memory or two.
/// </summary>
public static partial class CreatorVM
{
    public static class StoryText
    {
        public const string Zone = "Story", Self = "Who they are", Ties = "People they know", Past = "Memories";
        public const string IntroSelf = "Choose up to three traits. A fourth replaces the oldest. Leave blank to let the lane decide.";
        public const string IntroTies = "How do they know everyone? Old friends seek each other out; exes keep their distance.";
        public const string IntroPast = "A memory or two they arrive with. They show in how this person feels, and fade like any memory.";
        public const string Household = "Household", Neighbours = "On the lane", NoOne = "No one else lives here yet. Add a person, or start them in a lived-in neighbourhood.";
        public const string Fears = "Afraid of (up to two)", Wants = "Wants to", WantWho = "Who", TieNone = "Strangers";
        public const string Suggest = "Suggest", Clear = "Clear the story", AddMemory = "Add a memory", RemoveMemory = "Forget this one";
        public const string MemoryKind = "What happened", MemoryAbout = "With", MemoryWords = "In their words", MemoryWhen = "When";
        public const string Someone = "someone", Memory = "Memory {0}", Suggested = "A story to start from: change anything.";
        public const string SameHome = "Lives here";
    }

    static readonly (string Axis, string Label)[] STORY_AXES =
    {
        ("sociability", "With people"), ("diligence", "At work"), ("playfulness", "In spirit"), ("neatness", "At home"), ("nightOwl", "Their hours"),
    };

    public static readonly IReadOnlyDictionary<string, string> FEAR_LABELS = new Dictionary<string, string>
    {
        ["alone"] = "Being alone", ["rejection"] = "Being turned down", ["job"] = "Losing their job", ["mess"] = "A messy home", ["dark"] = "The dark",
    };

    static readonly (double Days, string Label)[] STORY_WHEN = { (3, "Days ago"), (7, "Last week"), (21, "A few weeks ago"), (60, "A while back") };

    /// <summary>The people a member's story can tie to: the other members (by agent id, or <c>member:N</c> when new) then the lane.</summary>
    public static (StoryPerson Self, List<StoryPerson> Others) StoryPeople(Draft draft, int at, IReadOnlyList<StoryPerson>? lane)
    {
        lane ??= Array.Empty<StoryPerson>();
        var byId = lane.GroupBy((p) => p.Id).ToDictionary((g) => g.Key, (g) => g.First());
        var home = lane.FirstOrDefault((p) => p.SameHome)?.Home ?? "";
        StoryPerson Of(int j)
        {
            var m = draft.Members[j];
            var id = m.AgentId ?? CreatorDraft.MemberRef(j);
            var years = m.AgentId != null && byId.TryGetValue(m.AgentId, out var known) ? known.Years : 30;
            return new StoryPerson(id, m.First, m.Family, home, years, true);
        }
        var others = new List<StoryPerson>();
        for (var j = 0; j < draft.Members.Count; j++) if (j != at) others.Add(Of(j));
        var inDraft = new HashSet<string>(draft.Members.Where((m) => m.AgentId != null).Select((m) => m.AgentId!));
        // (A household member taken out in the creator is no longer there to know.)
        foreach (var p in lane) if (!inDraft.Contains(p.Id) && !p.SameHome) others.Add(p);
        return (Of(at), others);
    }

    /// <summary>A suggested story for the member on show: the same for the same people and seed, keeping traits already chosen.</summary>
    public static Backstory SuggestStory(Draft draft, int at, IReadOnlyList<StoryPerson>? lane, double seed)
    {
        var (self, others) = StoryPeople(draft, at, lane);
        var traits = draft.Members[at].Story?.Traits;
        return Life.SuggestBackstory(self, others, seed, traits is { Count: > 0 } ? traits : null);
    }

    static string NameOf(StoryPerson p) => p.Family.Length > 0 ? $"{p.First} {p.Family}" : p.First;

    static VmAction StoryOp(Backstory next, string? self) => Ops(new Op.Story(Life.CleanBackstory(next, self)));

    static List<Section> StorySections(Draft draft, int at, string tab, IReadOnlyList<StoryPerson>? lane)
    {
        var story = draft.Members[at].Story ?? Backstory.EMPTY;
        var (self, others) = StoryPeople(draft, at, lane);
        VmAction Put(Backstory next) => StoryOp(next, self.Id);
        var byId = others.ToDictionary((p) => p.Id);
        var output = new List<Section>();
        switch (tab)
        {
            case "ties":
            {
                output.Add(new Section.Note("story:intro", StoryText.IntroTies, "muted"));
                if (others.Count == 0) output.Add(new Section.Note("story:none", StoryText.NoOne));
                foreach (var (group, label) in new[] { (true, StoryText.Household), (false, StoryText.Neighbours) })
                {
                    var people = others.Where((p) => p.SameHome == group).ToList();
                    if (people.Count == 0) continue;
                    output.Add(new Section.Heading($"story:{(group ? "home" : "lane")}", label));
                    foreach (var p in people)
                    {
                        var have = story.TieWith(p.Id);
                        var options = new List<OptionVM> { new("", StoryText.TieNone, have == null) };
                        foreach (var tie in Life.TIES)
                        {
                            var fits = Life.TieFits(tie, self.Years, p.Years);
                            if (fits || tie.Id == have) options.Add(new OptionVM(tie.Id, tie.Label, tie.Id == have, Disabled: !fits));
                        }
                        var who = p.Id;
                        output.Add(new Section.Pick($"tie:{p.Id}", NameOf(p), p.SameHome ? StoryText.SameHome : p.Home, options,
                            (id) => Put(story.WithTie(who, id == "" ? null : id))));
                    }
                }
                break;
            }
            case "past":
            {
                output.Add(new Section.Note("story:intro", StoryText.IntroPast, "muted"));
                for (var i = 0; i < story.Memories.Count; i++)
                {
                    var index = i;
                    var m = story.Memories[i];
                    var def = Life.MemoryKindDef(m.Kind);
                    VmAction Change(Func<BackstoryMemory, BackstoryMemory> edit)
                    {
                        var list = story.Memories.ToList();
                        list[index] = edit(list[index]);
                        return Put(story with { Memories = list });
                    }
                    string Example(string kind, string? about)
                    {
                        var d = Life.MemoryKindDef(kind)!;
                        var name = about != null && byId.TryGetValue(about, out var p) ? p.First : StoryText.Someone;
                        return string.Format(d.Example, name);
                    }
                    output.Add(new Section.Heading($"memory:{i}", string.Format(StoryText.Memory, i + 1)));
                    output.Add(new Section.Pick($"memory:{i}:kind", StoryText.MemoryKind, null,
                        Life.MEMORY_KINDS.Select((k) => new OptionVM(k.Id, k.Label, k.Id == m.Kind)).ToList(),
                        (kind) => Change((was) =>
                        {
                            var about = Life.MemoryKindDef(kind)!.About ? was.About ?? others.FirstOrDefault()?.Id : null;
                            // (Words the player left as the example follow the new kind.)
                            var wasExample = Example(was.Kind, was.About);
                            var words = was.Label == wasExample || was.Label == Life.MemoryKindDef(was.Kind)?.Label ? Example(kind, about) : was.Label;
                            return was with { Kind = kind, About = about, Label = words };
                        })));
                    if (def?.About == true && others.Count > 0)
                        output.Add(new Section.Pick($"memory:{i}:about", StoryText.MemoryAbout, null,
                            others.Select((p) => new OptionVM(p.Id, NameOf(p), p.Id == m.About)).ToList(),
                            (who) => Change((was) => was with
                            {
                                About = who,
                                Label = was.Label == Example(was.Kind, was.About) ? Example(was.Kind, who) : was.Label,
                            })));
                    output.Add(new Section.Words($"memory:{i}:words", StoryText.MemoryWords, m.Label, def != null ? Example(m.Kind, m.About) : "", 60,
                        (text) => Change((was) => was with { Label = text })));
                    var when = STORY_WHEN.OrderBy((w) => Math.Abs(w.Days - m.DaysAgo)).First().Days;
                    output.Add(new Section.Segmented($"memory:{i}:when", StoryText.MemoryWhen,
                        STORY_WHEN.Select((w) => new OptionVM(w.Days.ToString(System.Globalization.CultureInfo.InvariantCulture), w.Label, w.Days == when)).ToList(),
                        (id) => Change((was) => was with { DaysAgo = double.Parse(id, System.Globalization.CultureInfo.InvariantCulture) })));
                    output.Add(new Section.Buttons($"memory:{i}:remove", new[]
                    {
                        new ButtonVM("remove", StoryText.RemoveMemory, Put(story with { Memories = story.Memories.Where((_, j) => j != index).ToList() })),
                    }));
                }
                if (story.Memories.Count < Life.MAX_STORY_MEMORIES)
                {
                    var about = story.Ties.FirstOrDefault((t) => Life.TieDef(t.Kind)?.Group is "friendly" or "family")?.With ?? others.FirstOrDefault()?.Id;
                    var kind = about != null ? "kind" : "moved_in";
                    var name = about != null && byId.TryGetValue(about, out var p) ? p.First : StoryText.Someone;
                    var fresh = new BackstoryMemory(kind, string.Format(Life.MemoryKindDef(kind)!.Example, name), about, 7);
                    output.Add(new Section.Buttons("memory:add", new[] { new ButtonVM("add", StoryText.AddMemory, Put(story with { Memories = story.Memories.Append(fresh).ToList() })) }));
                }
                break;
            }
            default:
            {
                output.Add(new Section.Note("story:intro", StoryText.IntroSelf, "muted"));
                var chosen = Disposition.Clean(story.Traits);
                var choices = Disposition.All.Where(d => d.Id != "romantic" || Grown.Is(self.Years)).ToList();
                output.Add(new Section.Segmented("story:traits", $"Traits · {chosen.Count}/3",
                    choices.Select(d => new OptionVM(d.Id, d.Name, chosen.Contains(d.Id))).ToList(),
                    id => Put(story.WithTrait(id, !chosen.Contains(id)))));
                foreach (var d in choices.Where(d => chosen.Contains(d.Id)))
                    output.Add(new Section.Note("story:why:" + d.Id, $"{d.Name}: {d.Motive}"));
                foreach (var (axis, label) in STORY_AXES)
                {
                    var pair = Life.TRAITS.Where((t) => t.Axis == axis).ToList();
                    output.Add(new Section.Segmented($"trait:{axis}", label,
                        pair.Select((t) => new OptionVM(t.Id, t.Label, story.Traits.Contains(t.Id))).ToList(),
                        (id) => Put(story.WithTrait(id, !story.Traits.Contains(id)))));
                }
                output.Add(new Section.Segmented("story:fears", StoryText.Fears,
                    Life.FEAR_KINDS.Select((f) => new OptionVM(f, FEAR_LABELS.TryGetValue(f, out var l) ? l : f, story.Fears.Contains(f))).ToList(),
                    (id) => Put(story.WithFear(id, !story.Fears.Contains(id)))));
                var wants = Life.START_WANTS.Where((w) => !w.Targeted || others.Count > 0).ToList();
                output.Add(new Section.Segmented("story:want", StoryText.Wants,
                    wants.Select((w) => new OptionVM(w.Kind, string.Format(w.Label, StoryText.Someone), w.Kind == story.Want)).ToList(),
                    (id) =>
                    {
                        if (id == story.Want) return Put(story with { Want = null, WantTarget = null });
                        var def = Life.WantDef(id)!;
                        var target = def.Targeted ? story.WantTarget ?? story.Ties.FirstOrDefault()?.With ?? others.FirstOrDefault()?.Id : null;
                        return Put(story with { Want = id, WantTarget = target });
                    }));
                if (story.Want != null && Life.WantDef(story.Want)?.Targeted == true && others.Count > 0)
                    output.Add(new Section.Pick("story:want-who", StoryText.WantWho, null,
                        others.Select((p) => new OptionVM(p.Id, NameOf(p), p.Id == story.WantTarget)).ToList(),
                        (who) => Put(story with { WantTarget = who })));
                break;
            }
        }
        output.Add(new Section.Buttons("story:actions", new[]
        {
            new ButtonVM("suggest", StoryText.Suggest, Ops(new Op.Story(SuggestStory(draft, at, lane, 1))) with { Toast = StoryText.Suggested }),
            new ButtonVM("clear", StoryText.Clear, Ops(new Op.Story(null)), story.IsEmpty),
        }));
        return output;
    }
}
