using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>One way to answer a situation, for the card.</summary>
public sealed record StoryChoice(string Id, string Label, string Hint);

/// <summary>A situation waiting for the player: what it is, why it has come up, and the ways to answer it.</summary>
public sealed record StoryCard(string Id, string Kind, string Title, string Me, string? Other, string Cause, string Text, IReadOnlyList<StoryChoice> Choices, double Until)
{
    /// <summary>What happens if nobody says anything, and when: "Without an answer by 14:20 tomorrow, nothing is done". At a goal's turning: that it waits.</summary>
    public string By { get; init; } = "";
}

/// <summary>
/// The lane's story director. Every so often it looks for something that could honestly come up now, out of what is
/// already so (<see cref="Situations"/>: who told whom what, who owes rent, who is out in the storm), and lets it.
/// Somebody of the played household waits for the player's word, for a day; anyone else, and anyone left waiting too
/// long, answers by their nature. Whatever it came of is asked after again when the answer comes, and again when the
/// day comes for what was set going: things that have moved on are said to have. What there is to do about it, people go
/// and do (<see cref="Errands"/>), and it has happened when they have.
/// <para>
/// The played household has a clock of its own, a day and a half to three days between one thing and the next; the rest of
/// the lane has another. Nothing comes up twice in <see cref="REST"/> days, nobody is in two in a row, and nothing at all
/// comes to a house in grief, to somebody asleep, at work or at a wedding, or to a house with a child two days old.
/// </para>
/// </summary>
public static class Director
{
    /// <summary>Situations open to the player at once, and past ones kept.</summary>
    public const int AT_ONCE = 1, KEEP = 110, KEPT_OPEN = 8;
    /// <summary>Days in which no kind comes to a household more than twice while anything else could, and to no one person twice at all.</summary>
    const double SEASON = 84;
    /// <summary>Days after something came up at a neighbour's before the same can come to the played household.</summary>
    const double ELSEWHERE = 7;
    /// <summary>The same, for a household that has waited long: the neighbours' news had used up what little fitted somebody on their own.</summary>
    const double ELSEWHERE_PARCHED = 2;
    /// <summary>A situation of this weight seldom fits: when it does, it need not wait for the household's next turn, only for the last to have passed.</summary>
    public const double RARE = 3;
    /// <summary>Days before the same situation may come up again, for anyone.</summary>
    public const double REST = 24;
    /// <summary>Days somebody has been in one before they are in another.</summary>
    const double LET_BE = 4;
    /// <summary>Days between one and the next on the lane: at least, and how many more it may be (short waits oftener than long ones).</summary>
    const double GAP = 1, SPREAD = 3.6;
    /// <summary>The same for the played household.</summary>
    const double OWN_GAP = 1.5, OWN_SPREAD = 1.7, OWN_LET_BE = 2;
    /// <summary>Days without anything for the played household after which it need not be so new, nor they so rested.</summary>
    const double DRY = 3.5, DRY_REST = 16, DRY_LET_BE = 0.7;
    /// <summary>And after this many, anything that is so, if it was not so last week.</summary>
    const double PARCHED = 5, PARCHED_REST = 11, PARCHED_LET_BE = 0.4;
    /// <summary>How long the player has.</summary>
    public const double WAITS = 1440;
    /// <summary>The answer that was none.</summary>
    public const string NONE = "none";

    public static bool On(World world) => Life.On(world) && Family.On(world);

    public static StoryState StateOf(World world) => (world.Life ?? Life.Ensure(world)).Story ??= new StoryState();

    internal static string Serial(StoryState state)
    {
        var id = $"s{JsNumber.Format(state.NextId)}";
        state.NextId += 1;
        return id;
    }

    internal static Agent? Find(World world, string? id)
    {
        if (id != null) foreach (var agent in world.Agents) if (agent.Id == id) return agent;
        return null;
    }

    /// <summary>
    /// Off the lane, and nobody knows it yet: killed, and not found (core/Sim/Crime). Whatever is open with them is not spoken of until they
    /// are. That they cannot be had, said at the minute, would be the hour of it, which only one person knows.
    /// </summary>
    internal static bool Unfound(World world, string? id) => id != null && world.Life?.Crime is { Bodies.Count: > 0 } state && state.Bodies.Exists((body) => body.Who == id);
    internal static bool Unfound(World world, string me, string? other, string? third) => Unfound(world, me) || Unfound(world, other) || Unfound(world, third);

    /// <summary>Whether something can come up for them, or be about them: not from a cell, nor out on what a dark plan, a hearing or the way to a cell has them do.</summary>
    internal static bool Free(World world, Agent? agent) => agent?.Life != null && !Law.Kept(world, agent.Id) && !Plots.Holds(world, agent);

    /// <summary>Whether a result on its way is one the game still knows how to tell.</summary>
    internal static bool Known(string? kind, string? answer) =>
        kind != null && answer != null && (kind.StartsWith("work:", StringComparison.Ordinal) ? WorkMoments.Returns(kind[5..], answer) : Situations.Def(kind)?.Answer(answer)?.Later != null);

    // ---- the clock

    /// <summary>Each life minute.</summary>
    internal static void Tick(World world, bool halfHour)
    {
        if (!On(world)) return;
        var state = StateOf(world);
        var now = Life.Now(world);
        if (state.NextAt <= 0) state.NextAt = now + (0.8 + Life.Hash(world, "story", "first") * 0.7) * 1440;
        if (state.NextOwn <= 0) state.NextOwn = now + (0.9 + Life.Hash(world, "story", "own first") * 0.8) * 1440;
        Company(world, state, now);
        Farewells(world, state);
        if (state.Open.Count > 0) foreach (var ask in state.Open.ToList())
        {
            if (See(world, ask) is not { } view) continue;
            if (Consent.Ours(world, ask.Me)) ask.Left = null;
            else
            {
                // (Another household is being played, or they have moved to one. The card waits for as long as it said it would, and is there when they are
                // played again; after that they are a neighbour, and do as neighbours do.)
                ask.Left ??= now;
                if (now < ask.Until && view.Def.Still(view)) continue;
                state.Open.Remove(ask);
                state.NextOwn = Math.Min(state.NextOwn, Soon(world, now));
                if (!view.Def.Still(view)) Overtaken(world, view, ask.Since);
                else if (ByNature(view) is { } settled) Resolve(world, view, settled, false);
                else Silent(world, view, ask.Since);
                continue;
            }
            if (view.Def.Still(view) && now < ask.Until) continue;
            state.Open.Remove(ask);
            // (No answer is not a yes to anything: nothing is done, and the card has said so.)
            if (view.Def.Still(view)) Silent(world, view, ask.Since);
            else
            {
                Overtaken(world, view, ask.Since);
                // (Gone before anybody could well have answered it: that was not their turn.)
                if (now - ask.Since < 360) state.NextOwn = Math.Min(state.NextOwn, Soon(world, now));
            }
        }
        Errands.Tick(world, state);
        if (!halfHour) return;
        var hour = Commute.MinuteOfDay(world.Clock.Minute) / 60;
        if (hour is >= 8 and < 21.5) foreach (var row in state.Later.Where((row) => now >= row.Due).ToList())
            {
                // (What comes of it waits for whoever is locked in, and for whoever nobody has found yet.)
                if (Unfound(world, row.Me, row.Other, row.Third) || Law.Kept(world, row.Me) || Law.Kept(world, row.Other) || Law.Kept(world, row.Third)) continue;
                Come(world, state, row);
            }
        Endings.Tick(world, state);
        if (state.NextOwn != double.MaxValue && !state.Open.Any((ask) => Consent.Ours(world, ask.Me)) && (now >= state.NextOwn || now >= LastOwn(world, state) + OWN_GAP * 1440 && now > OWN_GAP * 1440))
        {
            // (Somebody who has waited long is looked in on each half hour: a storm or a tired evening is over by the next look.)
            var due = now >= state.NextOwn || now - Math.Max(LastOwn(world, state), 0) > PARCHED * 1440;
            // (Somebody on their own has fewer things that fit them: a little further apart, or they have had them all before the season is out.)
            if (Begin(world, state, now, true, !due)) state.NextOwn = Some(world, now, world.Agents.Count((agent) => LifeGoals.Played(world, agent)) == 1 ? OWN_GAP * 1.3 : OWN_GAP, OWN_SPREAD, "own");
            else if (due) state.NextOwn = SoonOwn(world, now);
        }
        if (now >= state.NextAt) state.NextAt = Begin(world, state, now, false, false) ? Some(world, now, GAP, SPREAD, "gap") : Soon(world, now);
    }

    /// <summary>So many days on, at any hour people are up: it does not wait for the morning, or it would always be the morning.</summary>
    static double Some(World world, double now, double least, double more, string salt)
    {
        var at = now + (least + Math.Pow(Life.Hash(world, "story", salt, now), 1.3) * more) * 1440;
        var minute = at % 1440;
        return minute is >= 8.6 * 60 and < 20.2 * 60 ? at : Math.Floor(at / 1440) * 1440 + (minute < 8.6 * 60 ? 0 : 1440) + (8.6 + Life.Hash(world, "story", salt + " hour", now) * 11.4) * 60;
    }

    /// <summary>Nothing to be had just now: in an hour or two.</summary>
    static double Soon(World world, double now)
    {
        var at = now + 50 + Life.Hash(world, "story", "again", now) * 90;
        return at % 1440 is >= 8.5 * 60 and < 23.4 * 60 ? at : Math.Floor(at / 1440) * 1440 + (at % 1440 < 8.5 * 60 ? 0 : 1440) + (8.5 + Life.Hash(world, "story", "morning", now) * 4) * 60;
    }

    /// <summary>When everyone in the played household is at work or school, spread the retry across the free hours after the first returns, rather than piling up at the end of the shift.</summary>
    static double SoonOwn(World world, double now)
    {
        var earliest = double.PositiveInfinity;
        var any = false;
        foreach (var agent in world.Agents)
        {
            if (agent.Life == null || !LifeGoals.Played(world, agent) || !Grown.Is(agent) && Aging.YearsOf(agent) < 8) continue;
            if (!Taken(world, agent)) return Soon(world, now);
            any = true;
            if (Upbringing.InClass(world, agent) != null) earliest = Math.Min(earliest, Upbringing.SCHOOL_END);
            else if (Commute.Today(world, agent) is { } job && Channels.RunningActivities(agent).Any((action) => action.Type is "shift" or "ride" || action.Next?.Type is "shift" or "board"))
                earliest = Math.Min(earliest, job.End);
        }
        var from = earliest + 30;
        if (!any || !double.IsFinite(earliest) || from <= now % 1440 || from >= 19.5 * 60) return Soon(world, now);
        return Math.Floor(now / 1440) * 1440 + from + Life.Hash(world, "story", "after work", now) * (19.8 * 60 - from);
    }

    static StoryView? See(World world, string kind, string meId, string? otherId, string? thirdId, string? what)
    {
        // Only a HUD read through Believed.In includes an undiscovered person. The live
        // simulation still finds nobody here and leaves the situation alone until discovery.
        var (me, other, third) = (Find(world, meId), Find(world, otherId), Find(world, thirdId));
        if (Situations.Def(kind) is not { } def || me?.Life == null || otherId != null && other?.Life == null || thirdId != null && third?.Life == null) return null;
        return new StoryView(world, def, me, other, third, what);
    }

    static StoryView? See(World world, StoryAsk ask) => See(world, ask.Kind, ask.Me, ask.Other, ask.Third, ask.What) is { } view ? view with { Id = ask.Id, Since = ask.Since, Ref = ask.Ref } : null;
    internal static StoryView? See(World world, StoryErrand errand) => See(world, errand.Kind, errand.Me, errand.Other, errand.Third, errand.What) is { } view ? view with { Id = errand.Id, Since = errand.Since, Ref = errand.Ref } : null;

    // ---- things that do not come to their end

    /// <summary>Who has people round now: a happening of theirs is struck off after two days, and a visit as it ends, and a story may ask later.</summary>
    static void Company(World world, StoryState state, double now)
    {
        void Note(string? household) { if (household != null) (state.Round ??= new())[household] = now; }
        if (world.Town != null)
            foreach (var item in world.Town.Events) if (item.HostId != null && item.State == "on" && Find(world, item.HostId)?.HouseholdId is { } home && item.Came.Any((id) => Find(world, id) is { } guest && guest.HouseholdId != home)) Note(home);
        foreach (var visit in world.Visits) if (Find(world, visit.GuestId) is { } guest && guest.HouseholdId != visit.HostHouseholdId) Note(visit.HostHouseholdId);
    }

    /// <summary>
    /// Somebody it was about has died, gone, or been locked in: it is said to stop there, and stops. (What was to come of something already done
    /// waits for whoever is locked in: they come out again.) Of somebody nobody has found yet nothing is said till they are: <see cref="Unfound(World, string?)"/>.
    /// </summary>
    static void Farewells(World world, StoryState state)
    {
        var cells = world.Life?.Crime?.Custody.Count > 0;
        bool Gone(string? id) => id != null && Find(world, id) == null;
        bool Out(string? id) => Gone(id) || cells && Law.Kept(world, id);
        // (Every minute, and nearly always for nothing: looked over before anything is made for it.)
        var whole = true;
        foreach (var row in state.Open) whole &= !(Out(row.Me) || Out(row.Other) || Out(row.Third));
        foreach (var row in state.Errands) whole &= !(Out(row.Me) || Out(row.Other) || Out(row.Third));
        foreach (var row in state.Later) whole &= !(Gone(row.Me) || Gone(row.Other) || Gone(row.Third));
        if (whole) return;
        bool Ends(Func<string?, bool> lost, string me, string? other, string? third) => (lost(me) || lost(other) || lost(third)) && !Unfound(world, me, other, third);
        var broken = new List<(string Id, string Kind, string Me, string? Other, string? Third, double? Asked)>();
        foreach (var (kind, me, about) in state.Errands.Select((row) => (row.Kind, row.Me, row.Other, row.Third, row.Ref)).Concat(state.Later.Select((row) => (row.Kind, row.Me, row.Other, row.Third, row.Ref)))
            .Where((row) => Ends(Gone, row.Me, row.Other, row.Third)).Select((row) => (row.Kind, row.Me, row.Ref)).ToList()) Situations.Undone(world, kind, me, about);
        var back = new Dictionary<string, string>();
        foreach (var ask in state.Open.Where((row) => Ends(Out, row.Me, row.Other, row.Third)).ToList()) { state.Open.Remove(ask); broken.Add((ask.Id, ask.Kind, ask.Me, ask.Other, ask.Third, ask.Since)); }
        foreach (var row in state.Errands.Where((row) => Ends(Out, row.Me, row.Other, row.Third)).ToList()) { back[row.Id] = back.GetValueOrDefault(row.Id, "") + Errands.Drop(world, state, row); broken.Add((row.Id, row.Kind, row.Me, row.Other, row.Third, null)); }
        foreach (var row in state.Later.Where((row) => Ends(Gone, row.Me, row.Other, row.Third)).ToList()) { state.Later.Remove(row); broken.Add((row.Id, row.Kind, row.Me, row.Other, row.Third, null)); }
        foreach (var row in broken.DistinctBy((row) => row.Id))
        {
            var all = new[] { row.Me, row.Other, row.Third }.Where((id) => id != null).Select((id) => id!).ToList();
            // (Whoever is gone for good says more about how it ended than whoever is locked in.)
            var lost = all.FirstOrDefault(Gone) ?? all.First(Out);
            var here = all.Where((id) => !Out(id)).ToList();
            var name = Family.NameOf(world, lost);
            var how = !Gone(lost) ? "locked" : Family.PersonOf(world, lost)?.Died == null ? "left" : Killed(world, lost) ? "killed" : "died";
            string line;
            if (here.Count > 0)
            {
                var left = Family.NameOf(world, here[0]);
                line = how switch
                {
                    "locked" => $"{name} is locked in at the station, and what {name} and {left} had begun stops there",
                    "left" => $"{name} has left the lane, and what {name} and {left} had begun has gone no further",
                    _ => $"{name} {(how == "killed" ? "was killed" : "died")} with something still open between them and {left}. It stays as it was",
                };
                Life.Remember(world, Find(world, here[0])!, "story", how switch { "locked" => $"{name} was locked in before it was finished", "left" => $"{name} left before it was finished", _ => $"Never got to the end of it with {name}" }, null, -0.2, 40);
            }
            else
            {
                // Theirs alone: a word of it to the household it lay in front of, and to nobody else.
                if (row.Asked == null) { if (back.GetValueOrDefault(row.Id, "").Length == 0) continue; }
                line = how switch { "locked" => $"{name} is locked in at the station, and what they had to decide is left undecided", "left" => $"{name} has left the lane with something still undecided", _ => $"{name} {(how == "killed" ? "was killed" : "died")} with something still undecided. Nobody has to decide it now" };
            }
            line += back.GetValueOrDefault(row.Id, "");
            if (state.Past.LastOrDefault((past) => past.Id == row.Id) is { } was) was.Came = line;
            else if (row.Asked is { } at) state.Past.Add(new StoryPast { Id = row.Id, Kind = row.Kind, Me = row.Me, Other = row.Other, Third = row.Third, Answer = "", Day = Math.Floor(at / 1440), At = at, Line = line });
            if (state.Past.Count > KEEP) state.Past.RemoveAt(0);
            Life.Tell(world, line, here.Count > 0 ? here : new List<string> { lost }, row.Asked != null || here.Any((id) => LifeGoals.Played(world, Find(world, id)!)), "story", 48);
        }
    }

    /// <summary>By somebody's hand, as the lane knows by now.</summary>
    static bool Killed(World world, string id) => world.Life?.Crime?.Cases.Exists((item) => item.Kind == "killing" && item.Victim == id && item.State != "hidden") == true;

    /// <summary>The player said nothing: nothing is done, and nothing comes of it.</summary>
    static void Silent(World world, StoryView view, double at)
    {
        var line = view.Def.Unanswered(view);
        StateOf(world).Past.Add(new StoryPast { Id = view.Id, Kind = view.Def.Id, Me = view.Me.Id, Other = view.Other?.Id, Third = view.Third?.Id, Answer = NONE, Day = Math.Floor(at / 1440), At = at, Line = line });
        if (StateOf(world).Past.Count > KEEP) StateOf(world).Past.RemoveAt(0);
        Life.Tell(world, line, new List<string> { view.Me.Id }, false, "story", 40);
    }

    /// <summary>What it came of is no longer so: nobody has to answer, and it is said why.</summary>
    static string Overtaken(World world, StoryView view, double at)
    {
        var line = view.Def.Past(view);
        StateOf(world).Past.Add(new StoryPast { Id = view.Id, Kind = view.Def.Id, Me = view.Me.Id, Other = view.Other?.Id, Third = view.Third?.Id, Answer = "", Day = Math.Floor(at / 1440), At = at, Line = line });
        if (StateOf(world).Past.Count > KEEP) StateOf(world).Past.RemoveAt(0);
        Life.Tell(world, line, Who(view), false, "story", 40);
        return line;
    }

    // ---- something comes up

    /// <summary>Not now: they are asleep, at work or on the way there, or out at something that is not to be broken into.</summary>
    static bool Taken(World world, Agent agent)
    {
        if (!Free(world, agent) || SocialModel.PostureOf(agent) == "sleep" || Upbringing.InClass(world, agent) != null) return true;
        foreach (var action in Channels.RunningActivities(agent))
            if (action.Type is "shift" or "ride" || action.Next?.Type is "shift" or "board" || action.Next?.Verb == "sleep") return true;
        return Engaged(world, agent) || Expect.Of(world, agent.Id) is { } due && due.Due - Life.Now(world) < 720;
    }

    /// <summary>At something that nobody is called away from: a wedding, a farewell, a birthday, an evening with somebody.</summary>
    internal static bool Engaged(World world, Agent agent)
    {
        foreach (var action in Channels.RunningActivities(agent)) if (action.EventId is { } id && Happenings.EventById(world, id)?.Kind is "wedding" or "farewell" or "birthday" or "plan_date") return true;
        if (world.Town == null) return false;
        foreach (var item in world.Town.Events) if (item.State == "on" && item.Kind is "wedding" or "farewell" && (item.HostId == agent.Id || item.Came.Contains(agent.Id) || item.Invited?.Contains(agent.Id) == true)) return true;
        return false;
    }

    static double At(StoryPast row) => row.At ?? row.Day * 1440 + 1439;

    /// <summary>When the played household last had something put to it (not what was gone before anybody could answer).</summary>
    static double LastOwn(World world, StoryState state)
    {
        for (var i = state.Past.Count - 1; i >= 0; i--)
            if (state.Past[i].Answer.Length > 0 && Find(world, state.Past[i].Me) is { } who && LifeGoals.Played(world, who)) return At(state.Past[i]);
        return -1e9;
    }

    static bool Begin(World world, StoryState state, double now, bool own, bool rare)
    {
        // (A house in mourning is left alone, and so is a lane that is burying somebody.)
        if (world.Agents.Any((agent) => agent.Memory.Any((memory) => memory.Kind == "grief" && now - memory.Day * 1440 - memory.Minute < 2 * 1440))) return false;
        var player = world.Agents.FirstOrDefault((agent) => LifeGoals.Played(world, agent));
        if (own && (player == null || world.Life!.Family!.People.Any((person) => person.Born is { } born && now - born * 1440 < 2.5 * 1440 && (person.Parents.Any((id) => Find(world, id)?.HouseholdId == player.HouseholdId))))) return false;
        var mine = own ? LastOwn(world, state) : -1e9;
        var dry = own && now - Math.Max(mine, 0) > DRY * 1440;
        var parched = own && now - Math.Max(mine, 0) > PARCHED * 1440;
        // (Their own first of all. What went on at somebody else's a while ago does not keep it from coming to them.)
        var rest = parched ? PARCHED_REST : dry ? DRY_REST : REST;
        var lately = state.Past.Where((row) => now - At(row) < (!own || Find(world, row.Me) is not { } whose || LifeGoals.Played(world, whose) ? rest : parched ? ELSEWHERE_PARCHED : Math.Min(rest, ELSEWHERE)) * 1440).Select((row) => row.Kind).Concat(state.Open.Select((row) => row.Kind)).ToHashSet();
        var busy = state.Past.Where((row) => now - At(row) < (parched ? PARCHED_LET_BE : dry ? DRY_LET_BE : own ? OWN_LET_BE : LET_BE) * 1440).SelectMany((row) => new[] { row.Me, row.Other, row.Third })
            .Concat(state.Open.SelectMany((row) => new[] { row.Me, row.Other, row.Third }))
            // (Something arranged for Saturday does not take up their week.)
            .Concat(state.Errands.Where((row) => row.From < now + 720).SelectMany((row) => row.Who.Append(row.Other))).Where((id) => id != null).ToHashSet();
        var had = state.Past.Where((row) => Find(world, row.Me) is { } who && LifeGoals.Played(world, who) == own).Select((row) => row.Kind).ToHashSet();
        var last = state.Past.LastOrDefault()?.Me;
        var hour = Commute.MinuteOfDay(world.Clock.Minute) / 60;
        var (found, spare) = (new List<(StoryView View, double Weight)>(), new List<(StoryView View, double Weight)>());
        foreach (var agent in world.Agents)
        {
            if (agent.Life == null || LifeGoals.Played(world, agent) != own || busy.Contains(agent.Id) || agent.Id == last && !dry || Taken(world, agent)) continue;
            foreach (var def in Situations.ALL)
            {
                if (def.Called) continue;
                if (rare && (def.Weight < RARE || had.Contains(def.Id))) continue;
                // (The same card never comes to the same person twice in a season, and to their household twice; a third time only
                // when they have waited most of a week and nothing else fits.)
                var (times, theirs) = (0, false);
                foreach (var row in state.Past)
                    if (row.Kind == def.Id && now - At(row) < SEASON * 1440)
                    {
                        theirs |= row.Me == agent.Id;
                        if (own && (Find(world, row.Me) is not { } who || LifeGoals.Played(world, who))) times++;
                    }
                if (theirs || times >= (parched ? 3 : 2)) continue;
                if (hour < def.Hours.From || hour >= def.Hours.To || lately.Contains(def.Id) || def.Young == Grown.Is(agent) || def.Young && Aging.YearsOf(agent) < 8) continue;
                if (def.Find(new StoryView(world, def, agent, null, null, null)) is not { } at) continue;
                if (!Castable(world, at)) continue;
                if (!own && ByNature(new StoryView(world, def, agent, at.Other, at.Third, at.What) { Ref = at.Ref }) == null) continue;
                if (at.Other != null && busy.Contains(at.Other.Id) || at.Third != null && busy.Contains(at.Third.Id)) continue;
                // (Of two people it fits, sometimes the one and sometimes the other; and rather something new than something had before.)
                (times == 2 ? spare : found).Add((new StoryView(world, def, agent, at.Other, at.Third, at.What) { Ref = at.Ref }, def.Weight * (times > 0 ? 0.12 : had.Contains(def.Id) ? 0.5 : 1) * (0.4 + Life.Hash(world, agent.Id, def.Id, Math.Floor(world.Clock.Day)))));
            }
        }
        if (found.Count == 0) found = spare;
        if (found.Count == 0) return false;
        var roll = Life.Hash(world, "story", own ? "own pick" : "pick", now) * found.Sum((row) => row.Weight);
        Raise(world, found.FirstOrDefault((row) => (roll -= row.Weight) < 0) is { View: not null } picked ? picked.View : found[^1].View);
        return true;
    }

    /// <summary>Everybody it would be about is there for it.</summary>
    static bool Castable(World world, Found at) => (at.Other == null || Free(world, at.Other)) && (at.Third == null || Free(world, at.Third));

    /// <summary>It comes up: put to the player if it is their household's, else answered there and then.</summary>
    internal static void Raise(World world, StoryView view)
    {
        var state = StateOf(world);
        var now = Life.Now(world);
        view = view with { Id = Serial(state), Since = now };
        if (!LifeGoals.Played(world, view.Me))
        {
            if (ByNature(view) is { } settled) Resolve(world, view, settled, false);
            return;
        }
        state.Open.Add(new StoryAsk { Id = view.Id, Kind = view.Def.Id, Me = view.Me.Id, Other = view.Other?.Id, Third = view.Third?.Id, What = view.What, Ref = view.Ref, Since = now, Until = now + view.Def.Waits });
        Actions.Notify(world, $"{view.Def.Title}: {view.M} has something to decide");
    }

    /// <summary>Set one going now, if it holds for this person (a test, a preview, a script). False when it does not.</summary>
    public static bool Start(World world, string kind, string meId)
    {
        if (!On(world) || Situations.Def(kind) is not { } def || Find(world, meId) is not { Life: not null } me || StateOf(world).Open.Count((ask) => Consent.Ours(world, ask.Me)) >= AT_ONCE || !Free(world, me)) return false;
        if (def.Young == Grown.Is(me) || def.Find(new StoryView(world, def, me, null, null, null)) is not { } at || !Castable(world, at)) return false;
        Raise(world, new StoryView(world, def, me, at.Other, at.Third, at.What) { Ref = at.Ref });
        return true;
    }

    // ---- answers

    /// <summary>The start of a card's id when it is a goal come to a turning (<see cref="LifeGoals.Turning"/>): the rest is whose.</summary>
    const string GOAL = "goal:";

    /// <summary>What waits for the player now, or null: a situation first, else a goal of the household's that has come to a turning.</summary>
    public static StoryCard? Waiting(World world)
    {
        if (world.LifeOff) return null;
        // (Asked again each time it is shown, and again when it is answered: a card that is no longer so is not there to press.)
        if (world.Life?.Story?.Open.FirstOrDefault((one) => one.Until > Life.Now(world) && Consent.Ours(world, one.Me)) is not { } ask || See(world, ask) is not { } view || !view.Def.Still(view))
        {
            foreach (var agent in world.Agents)
                if (agent.Life?.Goals?.Now != null && !Law.Kept(world, agent.Id) && LifeGoals.Played(world, agent) && LifeGoals.Turning(world, agent) is { } turn)
                    return new StoryCard(GOAL + agent.Id, "goal", turn.Title, agent.Id, null, $"{Life.First(agent)} has got this far, and there are two ways on.", turn.Question, turn.Choices, 0) { By = LifeGoals.UNHURRIED };
            return null;
        }
        return new StoryCard(ask.Id, ask.Kind, view.Def.Title, view.Me.Id, view.Other?.Id, view.Def.Cause(view), view.Def.Text(view), view.Def.Answers.Where((answer) => answer.If?.Invoke(view) != false).OrderBy((answer) => Life.Hash(world, ask.Id, answer.Id)).Select((answer) => new StoryChoice(answer.Id, answer.Label(view), answer.Now?.Invoke(view) ?? answer.Hint)).ToList(), ask.Until)
        {
            By = $"Without an answer by {Time.FormatClock(ask.Until % 1440)}{(Math.Floor(ask.Until / 1440) > Math.Floor(world.Clock.Day) ? " tomorrow" : "")}, {view.Def.ElseNow?.Invoke(view) ?? view.Def.Else}",
        };
    }

    /// <summary>A card with fewer minutes than this to answer in is gone in half a minute at top speed.</summary>
    const double SHORT = 240;

    /// <summary>Is there something to answer that will not wait long: a card of the evening, or the day's at work?</summary>
    public static bool Pressing(World world) => !world.LifeOff && (WorkMoments.Waiting(world) != null ||
        // The clock must not give away a disappearance while the same card is still on screen.
        world.Life?.Story?.Open.Any(ask => ask.Until > Life.Now(world) && Situations.Def(ask.Kind)?.Waits <= SHORT &&
            (Find(world, ask.Me) ?? Believed.Unfound(world, ask.Me)) is { } who && LifeGoals.Played(world, who)) == true);

    /// <summary>
    /// The pace the clock should have: down to the ordinary one when something pressing comes up, and back to what it was (kept in <paramref name="held"/>) once it is
    /// answered. A pace the player sets meanwhile is the player's. Null: as it is.
    /// </summary>
    public static double? Pace(bool pressing, double scale, ref double? held, ref bool was)
    {
        var came = pressing && !was;
        was = pressing;
        if (came && scale > Time.DEFAULT_TIMESCALE) { held = scale; return Time.DEFAULT_TIMESCALE; }
        if (held is not { } before || pressing && scale == Time.DEFAULT_TIMESCALE) return null;
        held = null;
        return !pressing && scale == Time.DEFAULT_TIMESCALE ? before : null;
    }

    /// <summary>The player's word on it. Returns how it went, to show.</summary>
    public static (bool Ok, string Line) Answer(World world, string askId, string answerId)
    {
        if (askId.StartsWith(GOAL, StringComparison.Ordinal)) return Find(world, askId[GOAL.Length..]) is { } whose && LifeGoals.Played(world, whose) ? LifeGoals.Turn(world, whose, answerId) : (false, "That has passed");
        if (world.Life?.Story is not { } state || state.Open.FirstOrDefault((ask) => ask.Id == askId) is not { } open || !Consent.Ours(world, open.Me) || See(world, open) is not { } view) return (false, "That has passed");
        // (Settled some other way while the card lay there: that is the answer.)
        if (!view.Def.Still(view)) { state.Open.Remove(open); return (false, Overtaken(world, view, open.Since)); }
        if (view.Def.Answer(answerId) is not { } answer || answer.If?.Invoke(view) == false) return (false, "That cannot be done now");
        state.Open.Remove(open);
        return (true, Resolve(world, view, answer, true));
    }

    /// <summary>
    /// What this person would do, left to themselves: their nature, with a little of the day in it. Nothing is asked of somebody in the
    /// player's household that is theirs to say yes to (<see cref="Consent"/>): the player has not been asked. Null: there is nothing left they could do.
    /// </summary>
    internal static StoryAnswer? ByNature(StoryView view) => view.Def.Answers.Where((answer) => answer.If?.Invoke(view) != false && Consent.Settles(view, answer))
        .OrderByDescending((answer) => answer.Leans(view) + Life.Hash(view.World, view.Me.Id, view.Def.Id + answer.Id, Math.Floor(view.World.Clock.Day)) * 0.3).FirstOrDefault();

    static string Resolve(World world, StoryView view, StoryAnswer answer, bool own)
    {
        var state = StateOf(world);
        if (answer.Alone) view = view with { Other = null, Third = null };
        var told = answer.Price > 0 && !Link.SpendPurse(world, view.Me, answer.Price, view.Me.HomeChunkId, "story") ? new Told($"{view.M} no longer had {answer.Price.Written()} marks for that", false, false) : answer.Do(view);
        var line = told.Line;
        state.Past.Add(new StoryPast { Id = view.Id, Kind = view.Def.Id, Me = view.Me.Id, Other = view.Other?.Id, Third = view.Third?.Id, Answer = answer.Id, Day = Math.Floor(view.Since / 1440), At = view.Since, Line = line });
        if (state.Past.Count > KEEP) state.Past.RemoveAt(0);
        if (answer.Goes == null)
        {
            if (told.Follows) Schedule(view, answer, told);
            Life.Tell(world, line, Who(view), false, "story", own ? 62 : 46);
            return line;
        }
        // (It could not even be begun: the marks were gone, say.)
        if (!told.Done)
        {
            state.Past[^1].Done = false;
            Life.Tell(world, line, Who(view), false, "story", own ? 56 : 40);
            return line;
        }
        // They have set out, and that is all that has happened yet.
        if (Errands.Begin(view, answer.Goes, answer.Price, own)) return line;
        line = view.Def.Doing(answer.Goes)!.Missed(view) + Errands.Return(world, view.Me.HouseholdId, answer.Price);
        (state.Past[^1].Line, state.Past[^1].Done) = (line, false);
        Life.Tell(world, line, Who(view), false, "story", own ? 56 : 40);
        return line;
    }

    /// <summary>An errand is over, and this is what it came to: only what came off has anything come of it.</summary>
    internal static void Done(StoryView view, string key, Told told)
    {
        var (world, state, line) = (view.World, StateOf(view.World), told.Line);
        var own = Who(view).Any((id) => LifeGoals.Played(world, Find(world, id)!));
        var past = state.Past.LastOrDefault((row) => row.Id == view.Id);
        var answer = view.Def.Answer(past?.Answer);
        var first = answer?.Goes == key || answer?.Ends == key;
        if (told.Follows && answer != null && answer.Ends == key) Schedule(view, answer, told);
        // (What somebody sets out to do days later, to pay it back, say, is another matter from what was set out to do.)
        if (past != null && first) past.Done = told.Done && past.Done != false;
        if (line.Length == 0) return;
        if (past != null) { if (first) past.Line = line; else past.Came = line; }
        Life.Tell(world, line, Who(view), own, "story", own ? 64 : 48);
    }

    /// <summary>Some days on, at an hour when people are about.</summary>
    static void Schedule(StoryView view, StoryAnswer answer, Told told)
    {
        if (told.As != null && view.Def.Answer(told.As) is { } other) answer = other;
        if (answer.Later == null) return;
        var (world, now) = (view.World, Life.Now(view.World));
        var day = Math.Floor(world.Clock.Day) + answer.Days.From + Math.Floor(Life.Hash(world, view.Id, "later", now) * (answer.Days.To - answer.Days.From + 1));
        StateOf(world).Later.Add(new StoryLater { Id = view.Id, Kind = view.Def.Id, Answer = answer.Id, Me = view.Me.Id, Other = view.Other?.Id, Third = view.Third?.Id, What = view.What, Ref = told.Ref ?? view.Ref, Well = told.Well, Since = view.Since, Due = day * 1440 + (answer.Hours.From + Life.Hash(world, view.Id, "hour", now) * (answer.Hours.To - answer.Hours.From)) * 60 });
    }

    static List<string> Who(StoryView view) => new[] { view.Me.Id, view.Other?.Id, view.Third?.Id }.Where((id) => id != null).Select((id) => id!).ToList();

    /// <summary>The day has come for what an answer set going.</summary>
    static void Come(World world, StoryState state, StoryLater row)
    {
        state.Later.Remove(row);
        if (row.Kind.StartsWith("work:", StringComparison.Ordinal))
        {
            if (Find(world, row.Me) is { Life: not null } worker) WorkMoments.Return(world, worker, row.Kind[5..], row.Answer, row.Well);
            return;
        }
        if (See(world, row.Kind, row.Me, row.Other, row.Third, row.What) is not { } seen || seen.Def.Answer(row.Answer)?.Later is not { } later) return;
        var view = seen with { Id = row.Id, Since = row.Since, Ref = row.Ref, Well = row.Well };
        var line = later(view);
        // (Nothing said: somebody has set out about it, and it will be told when they have been.)
        if (line.Length == 0) return;
        if (state.Past.LastOrDefault((past) => past.Id == row.Id) is { } was) was.Came = line;
        var own = Who(view).Any((id) => LifeGoals.Played(world, Find(world, id)!));
        Life.Tell(world, line, Who(view), own, "story", own ? 66 : 50);
    }

    /// <summary>A result that has another of its own, some days further on (<paramref name="answer"/> is one nobody is offered).</summary>
    internal static void Follow(StoryView view, string answer, double from, double to)
    {
        var (world, state, now) = (view.World, StateOf(view.World), Life.Now(view.World));
        var day = Math.Floor(world.Clock.Day) + from + Math.Floor(Life.Hash(world, view.Id + answer, "later", now) * (to - from + 1));
        state.Later.Add(new StoryLater { Id = view.Id, Kind = view.Def.Id, Answer = answer, Me = view.Me.Id, Other = view.Other?.Id, Third = view.Third?.Id, What = view.What, Ref = view.Ref, Well = view.Well, Since = view.Since, Due = day * 1440 + (9 + Life.Hash(world, view.Id + answer, "hour", now) * 10) * 60 });
    }

    /// <summary>What has been going on, newest first, for whoever wants to read back: the household's own, or the whole lane's.</summary>
    public static List<StoryPast> Lately(World world, bool all = false, int most = 12) => (world.Life?.Story?.Past ?? new())
        .Where((row) => all || Find(world, row.Me) is { } me && LifeGoals.Played(world, me) || Find(world, row.Other) is { } other && LifeGoals.Played(world, other)).Reverse().Take(most).ToList();
}
