using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Economy;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>Who is with the little ones of a household while everybody grown is at work: what was answered, and it stands until it is changed.</summary>
public sealed class Minding : JsObject
{
    /// <summary>"home" (one of them, <see cref="Who"/>), "kin" (somebody from outside, <see cref="Who"/>), "paid" (a childminder), or "" : asked, and not answered.</summary>
    public string Kind { get; set; } = "";
    public string? Who { get; set; }
    /// <summary>The sim minute it was last asked or settled (0: not yet).</summary>
    public double At { get; set; }
    /// <summary>Days of part pay had, and the last day that was settled up.</summary>
    public double Days { get; set; }
    public double? Paid { get; set; }
    /// <summary>The day this is being kept for, and what there has been of it: who stays at home and for how many minutes of their shift, and how many a childminder has had them.</summary>
    public double? On { get; set; }
    public string? Stays { get; set; }
    public double Stayed { get; set; }
    public double Minded { get; set; }
    /// <summary>A childminder has been asked for this day, and comes.</summary>
    public bool? Booked { get; set; }
    /// <summary>Somebody who has them for as long as nobody grown of their own can be there, whatever else is settled, for nothing (somebody's only parent is away).</summary>
    public string? Stand { get; set; }
}

/// <summary>A little one of the household was left alone, and somebody has said so: how many times, and when what was said comes to pass.</summary>
public sealed class Neglect : JsObject
{
    /// <summary>1: they have been told; 2: they have been given a day.</summary>
    public double Stage { get; set; }
    public double At { get; set; }
    /// <summary>Who said it, and is to have them.</summary>
    public string Who { get; set; } = "";
    public double? Due { get; set; }
    /// <summary>How many of the cards about it the player has had before them, in this house.</summary>
    public double Shown { get; set; }
    /// <summary>They have said somebody will be there (false: that it may be for the best); and it has happened again since.</summary>
    public bool? Word { get; set; }
    public bool? Again { get; set; }
}

// The days of a family with a little one: who stays at home, who has them meanwhile, and what comes of leaving them alone.
public static partial class Care
{
    /// <summary>Whoever has them for a fee: nobody of the lane.</summary>
    public const string MINDER = "childminder";
    public const string ARRANGE = "Arrange who minds them";
    /// <summary>What a childminder asks for a day, and how many days at home are paid, and how much of them.</summary>
    public const double FEE = 3, PAID_DAYS = 5, PART = 0.5;
    /// <summary>Days without it happening again after which it is forgotten.</summary>
    const double FORGOTTEN = 14;

    /// <summary>A day somebody has to be at work.</summary>
    static bool Works(World world, Agent agent, double day) => Commute.Schedule(world, agent) is { } job && Town.WorkDay(job.Site.CareerId, day);

    /// <summary>Before the first of them has to leave for work.</summary>
    const double DAWN = 3.5 * 60;

    static List<Agent> Raising(World world, string household) => Family.GrownAt(world, household).Where((agent) => agent.Life != null).ToList();

    /// <summary>Everybody grown there has work that day, and nobody has it off.</summary>
    static bool Needed(World world, List<Agent> grown, double day) => grown.Count > 0 && grown.All((agent) => Works(world, agent, day) && agent.Life!.OffDay != day);

    static Minding? Arranged(World world, string household) => world.Life?.Family?.Minding?.GetValueOrDefault(household);

    static string Names(World world, string household) => Journal.And(Family.InfantsAt(world, household).Where((one) => !Away(world, one)).Select((one) => one.Name.Split(' ')[0]).ToList());

    /// <summary>Somebody from outside who likes them well enough to be asked, and has the day free.</summary>
    internal static Agent? Kin(World world, string household, double day)
    {
        var grown = Raising(world, household);
        if (grown.Count == 0) return null;
        return world.Agents.Where((agent) => agent.Life != null && !Law.Kept(world, agent.Id) && agent.HouseholdId != household && Grown.Is(agent) && agent.Role != "player" && !Works(world, agent, day) && !Family.InfantsAt(world, agent.HouseholdId).Any())
            .Select((agent) => (Who: agent, How: grown.Max((one) => Family.Fondness(world, agent, one.Id)) + (grown.Any((one) => Family.Relation(world, agent.Id, one.Id) != "") ? 30 : 0)))
            .Where((row) => row.How >= 40).OrderByDescending((row) => row.How).ThenBy((row) => row.Who.Id, StringComparer.Ordinal).FirstOrDefault().Who;
    }

    /// <summary>Who has the little ones of this household today, from outside it; null: one of their own.</summary>
    static string? Minder(World world, string household, double day)
    {
        if (Arranged(world, household) is not { } row) return null;
        if (row.Stand != null && !Law.Kept(world, row.Stand) && Find(world, row.Stand) is { Life: not null } stands) return stands.Id;
        if (row.Kind == "paid") return row.On == day && row.Booked == true || Purse(world, household) >= FEE ? MINDER : null;
        return row.Kind == "kin" && !Law.Kept(world, row.Who) && Find(world, row.Who) is { Life: not null } kin && (row.On == day && row.Booked == true || !Works(world, kin, day)) ? kin.Id : null;
    }

    static double Purse(World world, string household) => world.Economy?.Households.FirstOrDefault((home) => home.Id == household)?.Marks ?? 0;

    /// <summary>Who stays at home today where everybody grown has work: whoever was settled on, or they take turns. With somebody from outside to have them, nobody need.</summary>
    static void Today(World world, FamilyState state, double day)
    {
        foreach (var home in state.Infants.Where((infant) => infant.Day == true || !Away(world, infant)).Select((infant) => infant.HouseholdId).Distinct().ToList())
        {
            var grown = Raising(world, home);
            if (!Needed(world, grown, day)) continue;
            var played = Family.Played(world, home);
            var row = Arranged(world, home);
            if (played && row != null && Minder(world, home, day) is { } minder)
            {
                Begin(world, home, row, day);
                // (Promised for today is for today, whatever comes up. The night itself does not count: work found at midnight is known by morning.)
                row.Booked = world.Clock.Minute >= DAWN ? true : null;
                continue;
            }
            if (played && row is { Kind: "kin" or "paid" })
                Actions.Notify(world, row.Kind == "paid" ? "There is not enough in the purse for the childminder" : $"{Family.NameOf(world, row.Who ?? "").Split(' ')[0]} cannot come today");
            // (Not the one the player has in hand, unless it was said so, nor one who does nothing unasked.)
            var stays = (row?.Kind == "home" ? grown.FirstOrDefault((agent) => agent.Id == row.Who) : null)
                ?? grown.OrderBy((agent) => (agent.Role == "player" ? 1 : 0) + (Autonomy.Acts(agent) ? 0 : 2)).ThenBy((agent) => agent.Life!.OffDay ?? -1).ThenBy((agent) => agent.Id, StringComparer.Ordinal).First();
            stays.Life!.OffDay = day;
            // (Seen to on a first morning, they may have set out already.)
            if (Commute.WorkTrip(stays.Action) && Consent.Yields(stays, Consent.Breaks.Wish)) { Actions.CancelAction(world, stays); stays.Commute = null; stays.ThinkAt = Life.Now(world); }
            if (!played) continue;
            row = Settle(state, home, row ?? new Minding());
            Begin(world, home, row, day);
            row.Stays = stays.Id;
            Actions.Notify(world, $"{Life.First(stays)} is at home with {Names(world, home)} today{(row.Days < PAID_DAYS ? ", on part pay" : "")}");
        }
    }

    /// <summary>The row is for this day from now on. What there was of the one before is settled first, whoever comes to it first: at midnight that is who stays at home the next day,
    /// and the day before was wiped out unpaid, the half pay and the childminder's marks both.</summary>
    static void Begin(World world, string home, Minding row, double day)
    {
        if (row.On == day) return;
        if (row.On != null) SettleUp(world, home, row);
        (row.On, row.Stays, row.Stayed, row.Minded, row.Booked) = (day, null, 0, 0, null);
    }

    /// <summary>Each minute of it counts, for whoever is at home instead of at work and for the childminder: changing it back and forth is paid and costs by what was used.</summary>
    static void Keep(World world, FamilyState state, double day, double minutes)
    {
        if (state.Minding is not { } all) return;
        foreach (var (home, row) in all)
        {
            Begin(world, home, row, day);
            if (row.Paid == day || !(minutes > 0)) continue;
            if (Family.InfantsAt(world, home).Any((one) => one.Day == true && one.StaysWith == MINDER)) row.Minded += minutes;
            if (row.Stays != null && Find(world, row.Stays) is { } stays && stays.HouseholdId == home && stays.Life?.OffDay == day && Commute.Schedule(world, stays) is { } job && world.Clock.Minute >= job.Start && world.Clock.Minute < job.End
                // (For the time they are at home. Sent to work by hand all the same, or there still, those hours are paid as work; and out on the Green they are not with anybody.)
                && Commute.AtHome(stays)) row.Stayed += minutes;
        }
    }

    /// <summary>The end of the day: part pay for the part of it somebody stayed at home, and the childminder's marks for the part of it they came.</summary>
    static void SettleUp(World world, string home, Minding row)
    {
        if (row.Paid == row.On) return;
        row.Paid = row.On;
        if (row.Stayed > 0 && Find(world, row.Stays) is { } stays && Commute.Schedule(world, stays) is { } job)
        {
            // (To the nearest mark: cut down, a morning at home came to nothing after all, and had been called part pay.)
            var pay = Math.Floor(LeavePay(world, stays, row) * Math.Min(1, row.Stayed / Math.Max(1, job.End - job.Start)) + 0.5);
            if (pay > 0)
            {
                row.Days += 1;
                Link.DepositWage(world, stays, pay);
                Feedback.Money(world, stays.Id, pay, "Part pay, at home with a little one");
                Actions.Notify(world, $"{pay.Written()} {(pay == 1 ? "mark" : "marks")} of part pay for {Life.First(stays)}'s day at home");
            }
        }
        if (row.Minded <= 0 || Raising(world, home).FirstOrDefault() is not { } parent) return;
        var fee = Math.Min(Purse(world, home), Math.Min(FEE, Math.Ceiling(FEE * row.Minded / 360)));
        if (fee > 0) Link.SpendPurse(world, parent, fee, parent.HomeChunkId, MINDER);
    }

    /// <summary>The first morning of a game: before anybody sets out.</summary>
    internal static void Begin(World world)
    {
        if (world.LifeOff || world.Life?.Family is not { Infants.Count: > 0 } state) return;
        state.MindedDay = Math.Floor(world.Clock.Day);
        Today(world, state, state.MindedDay.Value);
    }

    static Minding Settle(FamilyState state, string home, Minding row) => (state.Minding ??= new())[home] = row;

    /// <summary>Part of a day's pay, for the first days of it.</summary>
    static double LeavePay(World world, Agent agent, Minding row)
    {
        if (row.Days >= PAID_DAYS || Commute.Schedule(world, agent) is not { } job || Careers.CareerOf(job.Site.CareerId) is not { } career || Life.PaidStep(world, agent.Id, career) is not { } step) return 0;
        var blocks = Math.Floor((career.ShiftEndSeconds - career.ShiftStartSeconds) / step.BlockSimSeconds);
        return Math.Max(1, Math.Floor(blocks * Life.WageOf(agent, step) * PART));
    }

    /// <summary>The player is asked before the first day on which nobody would be at home, and once.</summary>
    static void Ask(World world, FamilyState state, double day)
    {
        if (!Director.On(world) || world.Agents.FirstOrDefault((agent) => agent.Role == "player") is not { } player || !state.Infants.Any((infant) => infant.HouseholdId == player.HouseholdId && !Away(world, infant))) return;
        var row = state.Minding?.GetValueOrDefault(player.HouseholdId);
        if (row != null && (row.Kind != "" || row.At > 0 && Life.Now(world) - row.At < 20 * 1440)) return;
        var grown = Raising(world, player.HouseholdId);
        // (Somebody at home today because nobody had been asked yet is at home for the same reason.)
        if (grown.Count == 0 || !new[] { day, day + 1 }.Any((on) => grown.All((agent) => Works(world, agent, on)))) return;
        if (!Arrange(world, Grown.Is(player) ? player : grown[0])) return;
        if (row == null) Settle(state, player.HouseholdId, new Minding { At = Life.Now(world) });
        else row.At = Life.Now(world);
    }

    /// <summary>Put the question of who is with them to the player. False when it cannot be now.</summary>
    internal static bool Arrange(World world, Agent me)
    {
        if (!Director.Free(world, me) || Situations.Def("minding") is not { } def || Director.StateOf(world).Open.Any((ask) => ask.Kind == "minding")) return false;
        if (def.Find(new StoryView(world, def, me, null, null, null)) is not { } at) return false;
        Director.Raise(world, new StoryView(world, def, me, at.Other, at.Third, at.What) { Ref = at.Ref });
        return true;
    }

    /// <summary>What staying at home brings in now: half pay, for as many days as there are left of it.</summary>
    internal static string PartPay(World world, string household) => (PAID_DAYS - (Arranged(world, household)?.Days ?? 0)) switch
    {
        <= 0 => "Without pay: the five days of half pay are used up",
        1 => "Half pay for one more day, then none",
        < PAID_DAYS and var left => $"Half pay for {(left > 3 ? "four" : left > 2 ? "three" : "two")} more days, then none",
        _ => "Half pay for five days, then none",
    };

    /// <summary>What goes on when nobody says anything: what was settled before, or they see to it among themselves.</summary>
    internal static (string Else, Func<string, string> Said) AsItIs(World world, string household)
    {
        var (row, grown) = (Arranged(world, household), Raising(world, household));
        string First(string? id) => Family.NameOf(world, id ?? "").Split(' ')[0];
        return row?.Kind switch
        {
            "paid" => ("the childminder goes on coming", (what) => $"The childminder goes on having {what}"),
            "kin" => ($"{First(row.Who)} goes on having them", (what) => $"{First(row.Who)} goes on having {what}"),
            "home" => ($"{First(row.Who)} goes on staying at home", (what) => $"{First(row.Who)} goes on staying at home with {what}"),
            _ when grown.Count == 1 => ($"{Life.First(grown[0])} stays at home", (what) => $"{Life.First(grown[0])} stays at home with {what}"),
            _ => ("one of them stays at home, and they take turns", (what) => $"Somebody stays at home with {what}, a day each in turn"),
        };
    }

    /// <summary>It has been settled: from now on, and from this morning if nobody has had to leave yet.</summary>
    internal static void Settled(World world, Agent me, string kind, string? who)
    {
        var (state, day) = (Family.StateOf(world), Math.Floor(world.Clock.Day));
        var row = Arranged(world, me.HouseholdId) ?? Settle(state, me.HouseholdId, new Minding());
        // (What there has been of today stands: who stayed, and how long a childminder had them.)
        (row.Kind, row.Who, row.At, row.Booked) = (kind, who, Life.Now(world), null);
        foreach (var agent in Raising(world, me.HouseholdId))
            if (agent.Life!.OffDay == day && row.On == day && row.Stays == agent.Id && Commute.Schedule(world, agent) is { } job && world.Clock.Minute < job.Start - 30) (agent.Life.OffDay, row.Stays) = (null, null);
        Today(world, state, day);
    }

    /// <summary>The only one grown at home with them, and nobody else to have them: they stay in.</summary>
    internal static bool Keeps(World world, Agent agent)
    {
        if (world.Life?.Family is not { Infants.Count: > 0 } state || world.LifeOff || !Grown.Is(agent) || !Commute.AtHome(agent)) return false;
        var any = false;
        foreach (var infant in state.Infants) any |= infant.HouseholdId == agent.HouseholdId && infant.StaysWith == null;
        if (!any) return false;
        foreach (var other in world.Agents) if (other != agent && other.HouseholdId == agent.HouseholdId && Grown.Is(other) && Commute.AtHome(other) && !Leaving(other)) return false;
        return true;
    }

    /// <summary>On the way out of the house this minute.</summary>
    static bool Leaving(Agent agent) => agent.Action is { Type: "go", Waypoints: { Count: > 0 } way } && Layout.InsideClosedHouse(way[^1].X, way[^1].Z)?.Id != agent.HomeChunkId;

    /// <summary>Would this take them out of the house?</summary>
    internal static bool LeavesHome(World world, Agent agent, Intent intent)
    {
        if (intent.ObjectId != null) return world.Objects.FirstOrDefault((obj) => obj.Id == intent.ObjectId)?.ChunkId != agent.HomeChunkId;
        if (intent.PartnerId != null) return Find(world, intent.PartnerId) is not { } other || Layout.InsideClosedHouse(other.X, other.Z)?.Id != agent.HomeChunkId;
        // (At work they are when somebody has the little ones, or there is nobody who could.)
        if (intent.Type == "job") return Minder(world, agent.HouseholdId, Math.Floor(world.Clock.Day)) == null && agent.Life?.OffDay == Math.Floor(world.Clock.Day);
        return intent.Type is not ("wander" or "care" or "eat" or "wash" or "sleep");
    }

    /// <summary>Each minute, for each home with little ones: with nobody grown in, whoever minds them has them, or one of their own comes home.</summary>
    static void Mind(World world, FamilyState state, double now, double minutes)
    {
        var day = Math.Floor(world.Clock.Day);
        Keep(world, state, day, minutes);
        if (state.MindedDay != day) { state.MindedDay = day; Today(world, state, day); }
        // (Before anybody sets out it is looked at once more: somebody who was to have them has found work, or the purse is empty.)
        else if (world.Clock.Minute >= DAWN && world.Clock.Minute - minutes < DAWN) Today(world, state, day);
        Ask(world, state, day);
        foreach (var home in state.Infants.Select((infant) => infant.HouseholdId).Distinct().ToList())
        {
            var (grown, little) = (Raising(world, home), Family.InfantsAt(world, home).ToList());
            var inside = grown.Any(Commute.AtHome);
            if (inside)
            {
                foreach (var infant in little.Where((infant) => infant.Day == true)) Back(infant);
                continue;
            }
            var left = little.Where((infant) => infant.StaysWith == null).ToList();
            if (left.Count == 0) continue;
            if ((Arranged(world, home)?.Stand != null || Family.Played(world, home) && grown.Count > 0 && grown.All((agent) => Works(world, agent, day))) && Minder(world, home, day) is { } minder)
            {
                Hand(world, home, left, minder, day, now);
                continue;
            }
            Call(world, home, grown, left, now);
        }
    }

    static void Hand(World world, string home, List<Infant> left, string minder, double day, double now)
    {
        var row = Arranged(world, home)!;
        Begin(world, home, row, day);
        // (Once a day is enough to say so.)
        var told = left.All((one) => one.CaredAt >= day * 1440 && one.Carer == minder);
        foreach (var infant in left)
        {
            if (infant.Held != null) PutDown(world, infant);
            (infant.StaysWith, infant.StaysUntil, infant.Day, infant.Asleep, infant.Crying, infant.Low) = (minder, now + 1440, true, false, null, null);
            (infant.Carer, infant.CaredAt) = (minder, now);
            infant.Dear[minder] = (infant.Dear.TryGetValue(minder, out var dear) ? dear : 0) + 1;
        }
        if (told || !Family.Played(world, home)) return;
        if (minder != MINDER) foreach (var one in Raising(world, home)) SocialModel.Nudge(world, one.Id, minder, ("friendship", 1), ("trust", 2));
        Actions.Notify(world, minder == MINDER ? $"{Journal.And(left.Select((one) => one.Name.Split(' ')[0]).ToList())} {(left.Count > 1 ? "are" : "is")} with the childminder" : $"{Journal.And(left.Select((one) => one.Name.Split(' ')[0]).ToList())} {(left.Count > 1 ? "are" : "is")} with {Life.First(Find(world, minder)!)}");
    }

    /// <summary>A little one has come, and nobody is in: one of theirs leaves work for the rest of the day, or comes in from wherever they are.</summary>
    internal static void Came(World world, string home)
    {
        var grown = Raising(world, home);
        if (grown.Count == 0 || grown.Any(Commute.AtHome)) return;
        var stays = grown.OrderBy((agent) => (agent.Role == "player" ? 1 : 0) + (Autonomy.Acts(agent) ? 0 : 2)).ThenBy((agent) => Channels.RunningActivities(agent).Any((action) => action.Type is "shift" or "ride") ? 1 : 0).ThenBy((agent) => agent.Id, StringComparer.Ordinal).First();
        Actions.WalkOut(world, stays);
        if (stays.Role != "player" || Autonomy.PlayingSelf(stays)) Actions.GoHome(world, stays);
    }

    /// <summary>
    /// Whoever brought them up alone is away, and cannot be there: from this hour <paramref name="who"/> has the little ones of this household whenever nobody grown is in, in the
    /// house they live in, for nothing, and for as long as it stands (null: no longer). It is no neglect, and moves nobody to another household.
    /// </summary>
    internal static void StandIn(World world, string household, string? who)
    {
        var state = Family.StateOf(world);
        if (who == null && Arranged(world, household) is not { }) return;
        var row = Arranged(world, household) ?? Settle(state, household, new Minding());
        if (row.Stand is { } previous && previous != who)
            foreach (var one in Family.InfantsAt(world, household))
                if (one.Day == true && one.StaysWith == previous) Back(one);
        row.Stand = who;
        if (who != null) state.Neglect?.Remove(household);
        foreach (var infant in Family.InfantsAt(world, household)) infant.Missed = 0;
    }

    /// <summary>Home from the day with whoever minds them, which is nothing to tell.</summary>
    static void Back(Infant infant)
    {
        (infant.StaysWith, infant.StaysUntil, infant.Day) = (null, null, null);
        (infant.Fed, infant.Comfort, infant.Clean) = (Math.Max(infant.Fed, 75), Math.Max(infant.Comfort, 70), Math.Max(infant.Clean, 75));
    }

    /// <summary>Whoever is out for no reason that holds them comes home.</summary>
    static void Call(World world, string home, List<Agent> grown, List<Infant> left, double now)
    {
        var first = left[0].Name.Split(' ')[0];
        var label = $"Home to {first}";
        if (grown.Any((agent) => agent.Action?.Next?.Label == label)) return;
        var house = Households.HouseholdById(world, home)?.HomeChunkId;
        if (house == null || (CotOf(world, home) is { } cot ? (cot.UseX, cot.UseZ, cot.Story ?? 0) : Hearth.Core.Building.Occupy.WalkField().Entries.TryGetValue(house, out var door) ? (door.Inside.X, door.Inside.Z, 0.0) : ((double, double, double)?)null) is not { } to) return;
        bool Bound(Agent agent) => Channels.RunningActivities(agent).Any((action) => action.Type is "shift" or "ride" || action.Next?.Type is "shift" or "board" or "arrive") || SocialModel.PostureOf(agent) is "work" or "wash" || Hunger.Eating(world, agent) || Errands.Holds(world, agent);
        var comes = grown.Where((agent) => (agent.Role != "player" || Autonomy.PlayingSelf(agent)) && (Autonomy.Acts(agent) || Unasked(world, agent)) && Consent.Yields(agent, left.Any((one) => one.Crying is { } since && now - since > HELP / 2) ? Consent.Breaks.Danger : Consent.Breaks.Wish) && !Bound(agent))
            .OrderBy((agent) => Director.Engaged(world, agent) ? 1 : 0).ThenBy((agent) => Math.Abs(agent.X - to.Item1) + Math.Abs(agent.Z - to.Item2)).ThenBy((agent) => agent.Id, StringComparer.Ordinal).FirstOrDefault();
        if (comes == null) return;
        Actions.SendAbout(world, comes, to.Item1, to.Item2, to.Item3, label);
        comes.ThinkAt = now + 5;
    }

    /// <summary>
    /// They have been set to do nothing by themselves, and the player has gone on to another house: with a little one at home they see to it all the same, as anybody does in
    /// a house that nobody plays, and to what they need themselves for it. Nobody is there to tell them.
    /// </summary>
    internal static bool Unasked(World world, Agent agent) => world.Life?.Family is { Infants.Count: > 0 } state && !world.LifeOff && agent.Role != "player" && !Autonomy.Acts(agent) && Grown.Is(agent)
        && state.Infants.Exists((infant) => infant.HouseholdId == agent.HouseholdId) && !Family.Played(world, agent.HouseholdId);

    // ---- what comes of leaving them alone

    /// <summary>Nobody was there, and that was the player's doing: whoever could have been is where they were sent, or stood by.</summary>
    static bool ByThePlayer(World world, Infant infant)
    {
        var grown = Raising(world, infant.HouseholdId);
        bool Steered(Agent agent) => agent.Role == "player" && !Autonomy.PlayingSelf(agent) || Consent.Told(agent) || !Autonomy.Acts(agent);
        return grown.Any(Steered) && grown.Where(Commute.AtHome).All(Steered);
    }

    /// <summary>An outsider had to step in, too often: they are told, then given a day, and only then is the little one taken for a while.</summary>
    static void Left(World world, Infant infant, Agent helper, List<Agent> parents)
    {
        var state = Family.StateOf(world);
        var (home, now, played) = (infant.HouseholdId, Life.Now(world), Family.Played(world, infant.HouseholdId));
        // (Somebody has them while their own cannot be there: that is nobody's neglect.)
        if (Arranged(world, home)?.Stand != null) { infant.Missed = 0; return; }
        var row = state.Neglect?.GetValueOrDefault(home);
        // (What was said to neighbours, or on a card nobody had before them, was not said to the player.)
        if (row != null && (now - row.At > FORGOTTEN * 1440 || played && row.Shown < row.Stage && Director.StateOf(world).Open.All((ask) => ask.Kind is not ("left_alone" or "last_word")))) row = null;
        // (Only what happens while the player plays this house is the player's doing: what was said to them stands as it is meanwhile, and nothing is added to it.)
        if (!played && row is { Shown: > 0 }) { infant.Missed = 0; return; }
        if (row is { Due: not null }) { row.Again = true; return; }
        if (infant.Missed < (row == null ? TOO_OFTEN : TOO_OFTEN / 2)) return;
        if (row != null && now - row.At < 720) return;
        foreach (var other in Family.InfantsAt(world, home)) other.Missed = 0;
        row = (state.Neglect ??= new())[home] = new Neglect { Stage = (row?.Stage ?? 0) + 1, At = now, Who = helper.Id, Shown = row?.Shown ?? 0 };
        // (A day is only ever set in the house the player plays.)
        if (!played) row.Stage = 1;
        if (row.Stage >= 2) row.Due = (Math.Floor(world.Clock.Day) + 2) * 1440 + 600;
        if (played && parents.Count > 0)
        {
            var me = parents.FirstOrDefault((agent) => agent.Role == "player") ?? parents[0];
            if (Situations.Def(row.Stage >= 2 ? "last_word" : "left_alone") is { } def)
                Director.Raise(world, new StoryView(world, def, me, helper, null, infant.Name.Split(' ')[0]) { Ref = infant.Id });
            return;
        }
        foreach (var parent in parents)
            Life.Remember(world, parent, "helped", $"{Life.First(helper)} had a word with me about {infant.Name.Split(' ')[0]}", helper.Id, -0.15, 52);
    }

    /// <summary>The day somebody was given has come.</summary>
    static void Given(World world, FamilyState state, double now)
    {
        if (state.Neglect is not { Count: > 0 } all) return;
        if (Director.Waiting(world) is { Kind: "left_alone" or "last_word" } card && Find(world, card.Me) is { } whose && all.GetValueOrDefault(whose.HouseholdId) is { } about) about.Shown = Math.Max(about.Shown, card.Kind == "last_word" ? 2 : 1);
        foreach (var (home, row) in all.ToList())
        {
            if (row.Due is not { } due || now < due) { if (row.Due == null && now - row.At > FORGOTTEN * 1440) all.Remove(home); continue; }
            all.Remove(home);
            var infant = Neediest(world, home);
            if (infant == null) continue;
            var parents = Family.GrownAt(world, home);
            var played = Family.Played(world, home);
            var helper = Find(world, row.Who) ?? Helper(world, infant);
            // (Nothing more has happened since, whatever was or was not answered; or the player has not had both cards before them, in this house: that is the end of it.
            // Only who has said that it may be for the best has them fetched without more.)
            if (helper == null || !played || row.Shown < 2 || row.Again != true && row.Word != false)
            {
                if (played && row.Shown >= 2 && helper != null) Life.Tell(world, $"{Life.First(helper)} has seen that somebody is always with {infant.Name.Split(' ')[0]} now, and has let it rest", parents.Select((one) => one.Id).Append(helper.Id).ToList(), true, "helped", 60);
                continue;
            }
            TakenIn(world, infant, helper, parents);
        }
        if (all.Count == 0) state.Neglect = null;
    }

    /// <summary>What they said when they were given a day: somebody will be there.</summary>
    internal static void Promise(World world, string home, bool word) { if (world.Life?.Family?.Neglect?.GetValueOrDefault(home) is { } row) (row.Word, row.Shown) = (word, 2); }
    /// <summary>An answer to the first card: it has been before the player.</summary>
    internal static void Heard(World world, string home) { if (world.Life?.Family?.Neglect?.GetValueOrDefault(home) is { Shown: < 1 } row) row.Shown = 1; }
    internal static double? Due(World world, string home) => world.Life?.Family?.Neglect?.GetValueOrDefault(home)?.Due;
}
