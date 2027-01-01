using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// What the police may do to find out: search a spot, have a thing read in the lab, ask somebody, name a suspect. It only
/// ever brings out what is there: no call here makes a clue. The same rules serve the player and a resident on duty; how good
/// they are at it is <c>skill</c>, 0..1, which the police side works out.
/// </summary>
public static class Detecting
{
    public static readonly string[] TOPICS = { "where", "saw", "heard", "about" };
    public static readonly string[] WAYS = { "calm", "firm", "clever" };

    /// <summary>Effort (minutes at a middling skill) after which a spot has no more to give; what lies plain is found much sooner.</summary>
    public const double THOROUGH = 32;
    /// <summary>What must speak against somebody before their home may be searched.</summary>
    public const double WARRANT = 24;
    /// <summary>A sighting this near the hour (minutes) speaks against someone who says they were elsewhere.</summary>
    const double NEAR = 45;

    static bool Running(Case? item) => item?.State is "open" or "charged";

    /// <summary>The clues of a case that the police have.</summary>
    internal static IEnumerable<Clue> InHand(World world, Case item) =>
        world.Life?.Crime?.Clues.Where((clue) => clue.CaseId == item.Id && clue.State == "found") ?? Enumerable.Empty<Clue>();

    /// <summary>
    /// In no order that says anything. They are written down as they come about, what the one who did it left first of all; read out like that,
    /// the first would always be theirs.
    /// </summary>
    internal static List<Clue> Mixed(World world, IEnumerable<Clue> clues) => clues.OrderBy((clue) => Life.Hash(world, clue.Id, "mixed")).ThenBy((clue) => clue.Id, StringComparer.Ordinal).ToList();

    /// <summary>It says nothing yet of whom it points to: the lab has not had it.</summary>
    internal static bool Waits(Clue clue) => clue.Lab == true && clue.Read != true;

    // ---- searching

    /// <summary>
    /// Where one can look at a place (the scene when none is named): the ground, what stands nearby, and the way in. They are
    /// the same whether or not anything is there.
    /// </summary>
    public static IReadOnlyList<SearchSpot> Spots(World world, string caseId, string? place = null)
    {
        var list = new List<SearchSpot>();
        if (Crime.CaseOf(world, caseId) is not { } item || item.State == "hidden") return list;
        place ??= item.Place;
        foreach (var (id, label, x, z, story, obj) in Around(world, item, place))
            list.Add(new SearchSpot(id, label, place, x, z, story, obj, Math.Min(1, (item.Looked.TryGetValue(id, out var done) ? done : 0) / THOROUGH)));
        return list;
    }

    internal static List<(string Id, string Label, double X, double Z, double Story, string? Obj)> Around(World world, Case item, string place)
    {
        var rows = new List<(string, string, double, double, double, string?)>();
        if (Layout.ChunkById(place) is not { } chunk) return rows;
        var scene = place == item.Place;
        var (x, z) = scene ? (item.X, item.Z) : ((chunk.Bounds.MinX + chunk.Bounds.MaxX) / 2, (chunk.Bounds.MinZ + chunk.Bounds.MaxZ) / 2);
        var story = scene ? item.Story : 0;
        if (!scene && Clear(place, "ground", x, z) is { } open) (x, z) = (open.X, open.Z);
        rows.Add(($"{place}/ground", scene ? item.Kind == "lost" ? "Where they last had it" : "Where it happened" : chunk.Kind == "house" ? "The front room" : "The ground", x, z, story, null));
        foreach (var obj in world.Objects.Where((obj) => obj.ChunkId == place && (!scene || (obj.Story ?? 0) == story))
            .OrderBy((obj) => (obj.X - x) * (obj.X - x) + (obj.Z - z) * (obj.Z - z)).ThenBy((obj) => obj.Id, StringComparer.Ordinal).Take(6))
            if (Beside(obj, place) is { } stand) rows.Add(($"{place}/{obj.Id}", obj.Label, stand.X, stand.Z, obj.Story ?? 0, obj.Id));
        if (Workplaces.WorkSiteById(place) is { } site) rows.Add(($"{place}/way", "By the door", site.DoorX, site.OutsideZ, 0, null));
        else if (chunk.Kind == "house" && Households.DoorStep(place) is { } door) rows.Add(($"{place}/way", "By the front door", door.X, door.Z, 0, null));
        else if (Clear(place, "way", x, Math.Max(chunk.Bounds.MinZ, z - 4)) is { } way) rows.Add(($"{place}/way", "The way there", way.X, way.Z, 0, null));
        return rows;
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Hearth.Core.Building.WalkField, Dictionary<(string, double, double), Spot?>> STANDS = new();

    /// <summary>
    /// Where somebody can stand and look at a thing: where it is used from; or, where that is walled up or built round, the nearest
    /// place one can truly walk to; or nowhere (it is left out then). Worked out once for a house as it stands.
    /// </summary>
    static Spot? Beside(SimObject obj, string place) => Standing(obj.Id, place, new Spot(obj.UseX, obj.UseZ), new Spot(obj.X, obj.Z), obj.Story ?? 0, 6);

    /// <summary>The same for a place that is not a thing: a point on open ground may lie in a hedge or a wall.</summary>
    static Spot? Clear(string place, string what, double x, double z) => Standing($"{place}/{what}", place, new Spot(x, z), new Spot(x, z), 0, 16);

    static Spot? Standing(string id, string place, Spot first, Spot round, double story, int rings)
    {
        var known = STANDS.GetValue(Hearth.Core.Building.Occupy.WalkField(), (_) => new());
        lock (known)
        {
            if (known.TryGetValue((id, first.X, first.Z), out var had)) return had;
            var from = Households.DoorStep(place) ?? new Spot(first.X, StreetMap.LANE_Z);
            bool Fits(double x, double z) => !Grid.BodyBlocked(x, z, Grid.BODY_RADIUS, story) && (story != 0 || Grid.FindPath(from.X, from.Z, x, z, 0, lived: true) is { Count: > 0 } way && Math.Abs(way[^1].X - x) + Math.Abs(way[^1].Z - z) < 0.6);
            Spot? found = Fits(first.X, first.Z) ? first : null;
            for (var ring = 1; found == null && ring <= rings; ring++)
                for (var turn = 0; found == null && turn < 12; turn++)
                {
                    var (x, z) = (round.X + Math.Cos(turn * Math.PI / 6) * ring * 0.3, round.Z + Math.Sin(turn * Math.PI / 6) * ring * 0.3);
                    if (Fits(x, z)) found = new Spot(x, z);
                }
            return known[(id, first.X, first.Z)] = found;
        }
    }

    /// <summary>The spot a trace left here would lie at: the nearest one, on the same floor.</summary>
    internal static string SpotFor(World world, Case item, string place, double x, double z, double story)
    {
        var best = $"{place}/ground";
        var least = double.PositiveInfinity;
        foreach (var row in Around(world, item, place))
        {
            if (row.Story != story) continue;
            var far = (row.X - x) * (row.X - x) + (row.Z - z) * (row.Z - z);
            if (far < least) (best, least) = (row.Id, far);
        }
        return best;
    }

    /// <summary>May the police look round this place? The reason why not, or null.</summary>
    public static string? MaySearch(World world, string caseId, string place)
    {
        var item = Crime.CaseOf(world, caseId);
        if (!Running(item)) return "The case is not open";
        if (Layout.ChunkById(place) is not { } chunk) return "There is no such place";
        if (place == item!.Place || chunk.Kind != "house") return null;
        if (Crime.Find(world, item.Victim)?.HomeChunkId == place) return null;
        foreach (var row in item.Suspects)
            if (row.State != "cleared" && Crime.Find(world, row.Who)?.HomeChunkId == place && Law.Weigh(world, item, row.Who).Total >= WARRANT) return null;
        return "Not without a better reason to look there";
    }

    /// <summary>
    /// Put time into a spot. What lies there comes out when enough effort has gone in: no luck in it, and nothing lost by
    /// coming back. A strong clue is found quickly, a faint one takes a good look or a good eye.
    /// </summary>
    public static SearchResult Search(World world, string caseId, string spotId, string by, double minutes, double skill)
    {
        static SearchResult No(string why) => new(Array.Empty<ClueView>(), false, why);
        if (!Crime.Officer(world, by)) return No("They cannot do police work now");
        var place = spotId.Split('/')[0];
        if (MaySearch(world, caseId, place) is { } why) return No(why);
        var item = Crime.CaseOf(world, caseId)!;
        var spots = Around(world, item, place).Select((row) => row.Id).ToList();
        if (!spots.Contains(spotId)) return No("There is nothing there to search");
        if (!(minutes > 0)) return No("That takes some time");
        var effort = (item.Looked.TryGetValue(spotId, out var had) ? had : 0) + Math.Min(240, minutes) * (0.6 + 0.8 * Skill(skill));
        item.Looked[spotId] = Math.Min(THOROUGH, effort);
        var found = new List<ClueView>();
        foreach (var clue in Mixed(world, Crime.StateOf(world).Clues.Where((clue) => clue.CaseId == item.Id)))
        {
            if (clue.State != "there" || clue.Holder != null || clue.Place != place) continue;
            // (What it lay by may have been carried off since: then it is where that stood.)
            if ((spots.Contains(clue.Spot) ? clue.Spot : spots[0]) != spotId || effort < 5 + 25 * (1 - clue.Strength)) continue;
            Take(world, item, clue, by);
            found.Add(Crime.View(clue));
        }
        return new(found, effort >= THOROUGH, null);
    }

    static double Skill(double skill) => double.IsFinite(skill) ? Math.Clamp(skill, 0, 1) : 0;

    internal static void Take(World world, Case item, Clue clue, string by)
    {
        (clue.State, clue.FoundBy, clue.FoundAt) = ("found", by, Life.Now(world));
        item.Stirred = Life.Now(world);
        Crime.Note(world, "clue", item, clue.Text, by == Crime.TOWN ? null : by, null, clue.Id);
    }

    /// <summary>The lab has read it: from now on it says whom it points to. (How long that takes is the police side's.)</summary>
    public static ClueView? ReadInLab(World world, string clueId, string by)
    {
        if (Crime.ClueOf(world, clueId) is not { State: "found" } clue || Crime.CaseOf(world, clue.CaseId) is not { } item || !Crime.Officer(world, by)) return null;
        if (!Waits(clue)) return Crime.View(clue);
        clue.Read = true;
        item.Stirred = Life.Now(world);
        Crime.Note(world, "read", item, clue.Reading ?? clue.Text, by == Crime.TOWN ? null : by, null, clue.Id);
        return Crime.View(clue);
    }

    // An officer can file a sighting without interviewing themselves. Reuse
    // the actual trace and its strength. Reassignment cannot duplicate it.
    internal static void OwnAccount(World w, Case item, string officer)
    {
        if (!Running(item)) return;
        // (Not what speaks against themselves: that is for others to ask.)
        var known = Crime.StateOf(w).Clues.Where(c => c.CaseId == item.Id && c.Holder == officer && c.State == "there" && c.Points != officer).ToList();
        foreach (var topic in new[] { "saw", "heard" })
        {
            var mine = known.Where(c => On(item, c, topic, null)).ToList();
            if (mine.Count == 0) continue;
            var statement = new Statement { Id = Crime.StatementId(w), Who = officer, TakenBy = officer,
                At = Life.Now(w), Topic = topic, Way = "calm", Text = string.Join(". ", mine.Select(c => c.Text)) };
            foreach (var clue in mine)
            {
                Take(w, item, clue, officer);
                statement.Clues.Add(clue.Id);
            }
            item.Statements.Add(statement);
            Crime.Note(w, "statement", item, statement.Text, officer, officer, statement.Id);
        }
    }

    // ---- asking

    /// <summary>May this be asked of them at all? The reason why not, or null. No child is ever asked about a killing.</summary>
    public static string? MayAsk(World world, string caseId, string who, string topic, string way, string? about = null)
    {
        var item = Crime.CaseOf(world, caseId);
        if (!Running(item)) return "The case is not open";
        if (Crime.Find(world, who) is not { } agent) return "They are not here";
        if (Array.IndexOf(TOPICS, topic) < 0 || Array.IndexOf(WAYS, way) < 0) return "That cannot be asked";
        if (topic == "about" && (about == null || about == who || Family.PersonOf(world, about) == null)) return "About whom?";
        if (!Grown.Is(agent)) return $"{Life.First(agent)} is too young to be asked";
        var today = Math.Floor(world.Clock.Day);
        if (item!.Statements.Exists((row) => row.Who == who && row.Topic == topic && row.Way == way && row.About == (topic == "about" ? about : null) && Math.Floor(row.At / 1440) == today))
            return $"{Life.First(agent)} has said all they will say to that today";
        return null;
    }

    /// <summary>
    /// Ask somebody. What they answer comes from what they truly saw, heard and did; whether they say it, from how they stand
    /// with the officer and with whoever it is about, their nature and the way they are asked. The one who did it does not say so.
    /// </summary>
    public static AskResult Ask(World world, string caseId, string who, string by, string topic, string way, double skill, string? about = null)
    {
        if (!Crime.Officer(world, by) || by == who) return new(null, "They cannot do police work now");
        if (topic != "about") about = null;
        if (MayAsk(world, caseId, who, topic, way, about) is { } why) return new(null, why);
        var item = Crime.CaseOf(world, caseId)!;
        var me = Crime.Find(world, who)!;
        skill = Skill(skill);
        var said = new Statement { Id = Crime.StatementId(world), Who = who, TakenBy = by, At = Life.Now(world), Topic = topic, About = about, Way = way };
        var back = topic == "where" && Where(world, item, me, said);
        if (topic != "where")
        {
            var open = Openness(world, me, by, way, skill);
            // (A small thing is easily told; and whoever came to the police with it wants to be heard.)
            var bar = Crime.IsDark(item.Kind) ? 0.45 : who == item.Victim || who == item.ReportedBy ? double.NegativeInfinity : 0.3;
            var lines = new List<string>();
            foreach (var clue in Mixed(world, Crime.StateOf(world).Clues.Where((clue) => clue.CaseId == item.Id)))
            {
                if (clue.Holder != who || !On(item, clue, topic, about)) continue;
                if (clue.State == "there")
                {
                    if (open + Side(world, me, clue.Points) < bar) { said.Kept = true; continue; }
                    Take(world, item, clue, by);
                }
                else if (clue.State != "found") continue;
                said.Clues.Add(clue.Id);
                lines.Add(clue.Text);
            }
            if (topic == "about" && item.Statements.FindLast((row) => row.Who == about && row.Claims != null)?.Claims is { } claim && claim != "cinder-street" && claim != item.Place && There(item, who, claim))
            {
                var place = claim == me.HomeChunkId ? "at home" : At(claim);
                var name = Family.NameOf(world, about);
                if (There(item, about!, claim))
                {
                    said.Backs = about;
                    lines.Add($"{name} was {place} with me at {Time.FormatClock(item.At % 1440)}. I can swear to that");
                }
                else if (open + Side(world, me, about) >= 0.45)
                {
                    said.Denies = about;
                    lines.Add($"I was {place} at {Time.FormatClock(item.At % 1440)}, and {name} was not");
                }
                // Those who love them may do more than keep quiet.
                else if (Family.Fondness(world, me, about!) >= 80 && Life.Hash(world, item.Id + who, "cover" + about) < 0.4)
                {
                    (said.Backs, said.False) = (about, true);
                    lines.Add($"{name} was {place} with me. All evening");
                }
                else said.Kept = true;
            }
            said.Text = lines.Count > 0 ? string.Join(". ", lines) : topic switch
            {
                "saw" => "I saw nothing out of the way",
                "heard" => "Nothing that I heard of",
                _ => $"I have nothing to say about {Family.NameOf(world, about)}",
            };
        }
        // (Not everybody shows it: two in five can say what is not so, or keep something back, and sound as sure as anybody. Or a calm answer would clear them.)
        var shows = Life.Hash(world, item.Id + me.Id, "straight face") >= 0.4;
        if ((shows && (said.Kept == true || said.False == true || back) || Disposition.Has(me, "anxious")) && skill + (way == "clever" ? 0.15 : 0) >= 0.5) said.Uneasy = true;
        item.Statements.Add(said);
        Crime.Note(world, "statement", item, $"{Life.First(me)}: “{said.Text}”", who, by == Crime.TOWN ? null : by, said.Id);
        return new(Crime.View(said), null);
    }

    /// <summary>TRUTH: they were at the place at that hour, by the lane's own record.</summary>
    static bool There(Case item, string who, string place) => item.Stays.Exists((stay) => stay.Who == who && stay.Place == place && stay.From <= item.At && stay.Until >= item.At - 1);

    static bool On(Case item, Clue clue, string topic, string? about)
    {
        // (What was heard through a wall is not seen. In the dark cases it has always counted with what they saw, and stays there.)
        var seen = clue.Kind == "seen" && (Crime.IsDark(item.Kind) || clue.Source != "heard");
        return topic switch { "saw" => seen, "heard" => !seen, _ => clue.Points == about };
    }

    /// <summary>Where they say they were. True: it is not what they said before, and nobody is at ease saying so.</summary>
    static bool Where(World world, Case item, Agent me, Statement said)
    {
        var truly = item.Stays.FirstOrDefault((stay) => stay.Who == me.Id && stay.From <= item.At && stay.Until >= item.At)?.Place;
        var before = item.Statements.FindLast((row) => row.Who == me.Id && row.Topic == "where");
        // (Not everybody uses the place they have seen to: "at home" is the easiest thing to say, for them as for anybody, and as hard to check. And some are
        // as much at a loss as somebody who truly was between two places.)
        var nerve = me.Role != "player" && (item.PlanId != null || !Crime.IsDark(item.Kind)) ? Life.Hash(world, (item.PlanId ?? item.Id) + me.Id, "what to say") : 1;
        var claim = me.Id != item.Doer ? truly : nerve < 0.12 ? null : nerve < 0.5 ? me.HomeChunkId : item.Alibi ?? me.HomeChunkId;
        if (me.Id != item.Doer)
        {
            // Somebody who had it in for the victim, or was about there that evening, and did nothing, may be frightened into a lie:
            // "at home" is what one says. It is as false as the other one, and it will look as bad. And some have another thing to keep to
            // themselves, and name somewhere they were not.
            if (Hides(world, item, me, truly) is { } elsewhere) (claim, item.Ashamed) = (elsewhere, (item.Ashamed ?? new()).Append(me.Id).Distinct().ToList());
            // (And now and then somebody simply does not know any more.)
            else if (Crime.IsDark(item.Kind) && me.Role != "player" && Life.Hash(world, item.Id + me.Id, "no idea") < 0.05) claim = null;
            else if (truly != null && truly != me.HomeChunkId && Afraid(world, item, me)) (claim, item.Afraid) = (me.HomeChunkId, (item.Afraid ?? new()).Append(me.Id).Distinct().ToList());
        }
        // Asked again, somebody who named a place they were not at may think better of it: the innocent with what is so, and the one who did it with the
        // next best thing. It sounds the same. Which of the two it is only somebody who was there can say.
        var again = before?.Claims != null && before.False == true && before.Claims != me.HomeChunkId;
        if (again && (me.Id != item.Doer || me.Role != "player" && Life.Hash(world, item.Id + me.Id, "think better") < 0.6))
            claim = me.Id != item.Doer ? truly : Life.Hash(world, item.Id + me.Id, "next best") < 0.5 || before!.Claims == "cinder-green" ? me.HomeChunkId : "cinder-green";
        if (claim != null && claim != truly) said.False = true;
        said.Claims = claim;
        said.Text = (claim == null ? "I could not tell you where I was, not to the minute" : claim == me.HomeChunkId ? "I was at home" : $"I was {At(claim)}") + (again && claim != before!.Claims ? ". I did not want to say so before" : "");
        return again && claim != before!.Claims;
    }

    /// <summary>
    /// Somebody who did nothing of the kind, and has something else to hide: a visit that is nobody's business, one more so if there is somebody at home who
    /// must not know; a row of their own that day; marks they owe. Or they were by themselves, had it in for the victim, and would rather have company. Where
    /// they say they were instead: with a friend, or on the Green, as the one who did it says. Null: they say what is so.
    /// </summary>
    static string? Hides(World world, Case item, Agent me, string? truly)
    {
        if (!Crime.IsDark(item.Kind) || me.Role == "player" || me.Id == item.Victim || truly == item.Place) return null;
        double cause = 0;
        if (truly != null && truly != me.HomeChunkId && Layout.ChunkById(truly)?.Kind == "house")
        {
            var theirs = world.Agents.Where((other) => other.Id != me.Id && other.HomeChunkId == truly && Grown.Is(other)).ToList();
            var partner = Life.PartnerOf(world, me.Id);
            cause += partner != null && theirs.Exists((other) => other.Id != partner && Life.RomanceOf(world, me.Id, other.Id) is "flirting" or "dating") ? 0.5 : 0.2;
        }
        var day = Math.Floor(item.At / 1440);
        if (me.Memory.Exists((memory) => memory.Heard == null && memory.Day >= day - 1 && memory.Kind is "argument" or "insult" or "fight" or "breakup" or "betrayed_secret")) cause += 0.2;
        if (world.Economy?.Households.FirstOrDefault((home) => home.Id == me.HouseholdId)?.Arrears > 0) cause += 0.12;
        if (item.Victim != null && (Life.FeudOf(world, me.Id, item.Victim) != "" || item.Rows?.Contains(me.Id) == true)) cause += 0.35;
        if (Disposition.Has(me, "anxious")) cause += 0.08;
        if (cause <= 0 || Life.Hash(world, item.Id + me.Id, "something else") >= cause) return null;
        var friend = Crime.Find(world, item.Victim)?.HouseholdId;
        var with = world.Agents.Where((other) => Grown.Is(other) && other.HouseholdId != me.HouseholdId && other.HouseholdId != friend && other.HomeChunkId != truly && other.HomeChunkId != item.Place && Family.Fondness(world, me, other.Id) >= 40)
            .OrderByDescending((other) => Family.Fondness(world, me, other.Id)).ThenBy((other) => other.Id, StringComparer.Ordinal).FirstOrDefault()?.HomeChunkId ?? "cinder-green";
        return with == truly ? null : with;
    }

    static bool Afraid(World world, Case item, Agent me)
    {
        if (item.Afraid?.Contains(me.Id) == true) return true;
        var points = item.Victim != null && Life.FeudOf(world, me.Id, item.Victim) != "" ? 0.45 : 0;
        if (Crime.StateOf(world).Clues.Exists((clue) => clue.CaseId == item.Id && clue.Points == me.Id && clue.Shows == "chance")) points += 0.25;
        return points > 0 && Life.Hash(world, item.Id + me.Id, "afraid") < points + (Disposition.Has(me, "anxious") ? 0.15 : 0);
    }

    /// <summary>"at the Bakery", "on Cinder Green".</summary>
    static string At(string place) => place switch
    {
        "cinder-green" => "on Cinder Green",
        "cinder-street" => "out on the lane",
        _ => Layout.ChunkById(place) is { } chunk ? chunk.Kind == "house" ? $"at {chunk.Name}" : $"at the {chunk.Name}" : "about",
    };

    /// <summary>How ready somebody is to talk to this officer, asked this way: about 0.2 to 1.</summary>
    static double Openness(World world, Agent me, string by, string way, double skill)
    {
        var trust = by == Crime.TOWN ? 45 : SocialModel.Feelings(world, me.Id, by).Trust;
        var open = 0.5 + (trust - 50) / 250 + skill * 0.25;
        var soft = Disposition.Has(me, "anxious") || Disposition.Has(me, "generous") || Disposition.Has(me, "family-minded") || Disposition.Has(me, "forgiving") || me.Memory.Exists((memory) => memory.Kind == "grief");
        var stiff = Disposition.Has(me, "hot-headed") || Disposition.Has(me, "grudge-holder");
        open += way switch
        {
            "calm" => soft ? 0.15 : 0.03,
            "firm" => soft ? -0.2 : stiff ? -0.12 : 0.1,
            _ => skill * 0.2 - 0.05,
        };
        return open + (Disposition.Has(me, "gossip") ? 0.12 : Disposition.Has(me, "loner") ? -0.08 : 0);
    }

    /// <summary>Those they love they cover for; those they cannot stand they give away gladly.</summary>
    static double Side(World world, Agent me, string? about)
    {
        if (about == null || about == me.Id || Crime.Find(world, about) == null) return 0;
        return (Life.FeudOf(world, me.Id, about) != "" ? 0.2 : 0) - Math.Min(100, Family.Fondness(world, me, about)) / 200;
    }

    // ---- putting it together

    /// <summary>What was said that does not go with what was found: they say they were elsewhere, and somebody or something puts them there.</summary>
    public static IReadOnlyList<Clash> Clashes(World world, string caseId) => Crime.CaseOf(world, caseId) is { } item ? Clashes(world, item) : Array.Empty<Clash>();

    internal static List<Clash> Clashes(World world, Case item)
    {
        var list = new List<Clash>();
        var clues = InHand(world, item).Where((clue) => clue.Shows == "chance" && !Waits(clue) && Math.Abs(clue.At - item.At) <= NEAR).ToList();
        foreach (var said in item.Statements)
        {
            // (What somebody has taken back is not held against them: the last they said of it is.)
            if (said.Claims == null || item.Statements.FindLast((row) => row.Who == said.Who && row.Topic == "where") is { } last && last != said) continue;
            foreach (var clue in clues)
                if (clue.Points == said.Who && clue.Place != said.Claims)
                    list.Add(new Clash(said.Id, clue.Id, $"{Family.NameOf(world, said.Who)} says: “{said.Text}”. But: {clue.Reading ?? clue.Text}"));
            foreach (var other in item.Statements)
                if (other.Denies == said.Who) list.Add(new Clash(said.Id, other.Id, $"{Family.NameOf(world, said.Who)} says: “{said.Text}”. {Family.NameOf(world, other.Who)}: “{other.Text}”"));
        }
        return list;
    }

    /// <summary>Somebody has said that they were with them then: asked about them, not merely named the same place. (It may be out of love.)</summary>
    internal static bool Vouched(Case item, string who) => item.Statements.Exists((said) => said.Backs == who && said.Who != who);

    /// <summary>Put a name on the board. The reason why not, or null.</summary>
    public static string? Name(World world, string caseId, string who, string by)
    {
        var item = Crime.CaseOf(world, caseId);
        if (!Running(item)) return "The case is not open";
        if (!Crime.Officer(world, by)) return "They cannot do police work now";
        if (Crime.Find(world, who) is not { } agent) return "They are not here";
        if (!Grown.Is(agent)) return $"{Life.First(agent)} is a child";
        if (who == item!.Victim) return "It was done to them";
        var row = item.Suspects.Find((row) => row.Who == who);
        if (row != null && row.State != "cleared") return null;
        if (row == null) item.Suspects.Add(row = new Suspect { Who = who });
        (row.State, row.By, row.At) = ("named", by, Life.Now(world));
        Crime.HandOn(world, item);
        Crime.Note(world, "named", item, $"{Life.First(agent)} is a suspect", who, by == Crime.TOWN ? null : by);
        // Whom it was done to hears that something is being done.
        if (Crime.IsDark(item.Kind) && item.Kind != "threat" && by != who && Crime.Find(world, item.Victim) is { } told && Family.Played(world, told.HouseholdId) && Crime.Find(world, by)?.Role != "player") Actions.Notify(world, $"The police have been to see {Life.First(told)}. They are looking at {Life.First(agent)}");
        return null;
    }

    /// <summary>
    /// Why a name may not come off the board, or null. It takes a reason: they have said where they were, somebody else says so
    /// too, and nothing that has been found says otherwise; or the hearing has found it was another.
    /// </summary>
    public static string? MayClear(World world, string caseId, string who, string by)
    {
        if (Crime.CaseOf(world, caseId) is not { } item) return "There is no such case";
        if (!Crime.Officer(world, by)) return "They cannot do police work now";
        if (item.Suspects.Find((row) => row.Who == who) is not { State: "named" }) return "They are not on the board";
        if (item.Hearing is { Guilty: true } heard && heard.Who != who && item.PutRight != true) return null;
        var name = Family.NameOf(world, who);
        if (!item.Statements.Exists((said) => said.Who == who && said.Topic == "where")) return $"{name} has not said yet where they were";
        // (Who cannot say has answered. With hardly anything against them there is no reason to keep the name up.)
        if (!item.Statements.Exists((said) => said.Who == who && said.Claims != null)) return Law.Weigh(world, item, who).Total < Law.ARREST ? null : $"{name} cannot say where they were, and there is too much against them";
        if (Clashes(world, item).Exists((clash) => item.Statements.Exists((said) => said.Id == clash.StatementId && said.Who == who))) return $"What {name} says does not hold";
        return Vouched(item, who) ? null : $"Nobody has borne out where {name} says they were";
    }

    /// <summary>Take a name off the board again. Null: done; else why not.</summary>
    public static string? Clear(World world, string caseId, string who, string by)
    {
        if (MayClear(world, caseId, who, by) is { } why) return why;
        var item = Crime.CaseOf(world, caseId)!;
        var row = item.Suspects.Find((row) => row.Who == who)!;
        (row.State, row.Cleared) = ("cleared", Law.Weigh(world, item, who).Total);
        Crime.Note(world, "cleared", item, $"{Family.NameOf(world, who)} is no longer a suspect", who, by == Crime.TOWN ? null : by);
        return null;
    }
}
