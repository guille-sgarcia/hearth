using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// Crime and justice (docs/swarm/crime.md, docs/swarm/crime-contract.md). This part keeps the records: what happened, what it
/// left behind and who is told. <see cref="Detecting"/> has what the police may do to find out, <see cref="Law"/> what may
/// follow. Nothing here draws from the world's rng, and a lane that has had no crime carries nothing of it.
/// </summary>
public static class Crime
{
    /// <summary>A constable from the town: runs a case where nobody on the lane is in the police.</summary>
    public const string TOWN = "town";
    public const int KEEP_EVENTS = 80;
    /// <summary>Days without anything new until an open case goes cold, and until a small one that is over is put out of the books.</summary>
    public const double COLD_AFTER = 10, KEEP_SMALL = 28;

    public static readonly string[] KINDS = { "killing", "attempt", "threat", "theft", "vandalism", "brawl", "noise", "lost" };
    public static readonly string[] CLUES = { "seen", "quarrel", "bought", "thing", "print", "cloth", "trace", "manner", "slip" };
    public static readonly string[] EVENTS = { "reported", "lead", "clue", "read", "statement", "named", "cleared", "arrested", "hearing", "acquitted", "fined", "jailed", "paroled", "released", "free", "cold", "reopened", "closed", "fled", "settled", "denied", "returned", "secured" };
    public static readonly string[] DARK = { "off", "mine", "everyone" };

    /// <summary>The kinds the "Dark stories" setting is about. The others are small cases.</summary>
    public static bool IsDark(string kind) => kind is "killing" or "attempt" or "threat";

    // ---- the setting

    /// <summary>"Dark stories": "off", "mine" (only if the player starts it) or "everyone" (rare).</summary>
    public static string DarkOf(World world) => world.Life?.Crime?.Dark is { } dark && Array.IndexOf(DARK, dark) >= 0 ? dark : "mine";

    public static string DarkLabel(string dark) => dark switch { "off" => "Off", "everyone" => "Everyone (rare)", _ => "Only if I start it" };

    /// <summary>The small cases happen here, whatever is chosen for the dark ones.</summary>
    public static bool Petty(World world) => world.Life?.Crime?.Petty == true;

    /// <summary>What was answered about the small cases: yes, no, or nobody has been asked yet (null).</summary>
    public static bool? PettyAsked(World world) => world.Life?.Crime?.Petty;

    public static void SetPetty(World world, bool on)
    {
        if (world.LifeOff || StateOf(world).Petty == on) return;
        // (A no is kept as a no: null is "never asked".)
        StateOf(world).Petty = on;
        if (!on) Scrapes.Off(world, StateOf(world));
    }

    /// <summary>
    /// What a new game begins with: "mine", with the small cases off, until the settings row and the crime cards are on screen. Then
    /// "everyone", which turns the small cases on too. This one line is all there is to change.
    /// </summary>
    public const string NEW_GAMES = "mine";

    /// <summary>What a new game begins with. An old save, or a lane made for a test, has neither until it is asked for.</summary>
    public static void Begin(World world)
    {
        if (world.LifeOff) return;
        SetDark(world, NEW_GAMES);
        if (NEW_GAMES == "everyone") SetPetty(world, true);
    }

    /// <summary>Choose. Turning it off with a case open closes it gently: whoever was held is free, and nothing of it is kept.</summary>
    public static bool SetDark(World world, string dark)
    {
        if (world.LifeOff || Array.IndexOf(DARK, dark) < 0) return false;
        if (DarkOf(world) == dark) return true;
        var state = StateOf(world);
        state.Dark = dark == "mine" ? null : dark;
        // Only what the player has begun goes on: whatever a resident had in mind is let go of, at whatever stage.
        if (dark == "mine")
            foreach (var plan in state.Plans.ToList())
                if (plan.State is not ("over" or "away") && Find(world, plan.Who) is not { Role: "player" }) Plots.End(world, plan, "passed", "No more dark stories were wanted on the lane");
        if (dark != "off") return true;
        // Whoever nobody has found is at least mourned.
        foreach (var body in state.Bodies.ToList()) Aftermath.LaidToRest(world, body, false);
        var gone = state.Cases.Where((item) => IsDark(item.Kind)).ToList();
        var ids = gone.Select((item) => item.Id).ToHashSet();
        foreach (var agent in world.Agents)
            if (agent.Action is { PoliceOrder: { } order } shift && ids.Contains(order.File))
            {
                shift.PoliceOrder = null;
                shift.Waypoints = null;
                shift.Label = null;
            }
        // (Out of the cell while it is still known what for.)
        foreach (var custody in state.Custody.ToList()) if (ids.Contains(custody.CaseId) && custody.State != "over") Law.End(world, custody, Life.Now(world), "released");
        // (Nothing of it is kept: nor that a child lives somewhere else because of it.)
        foreach (var custody in state.Custody.ToList()) if (ids.Contains(custody.CaseId) && Find(world, custody.Who) is { } free) Jail.Home(world, custody, free);
        state.Cases.RemoveAll((item) => ids.Contains(item.Id));
        state.Custody.RemoveAll((item) => ids.Contains(item.CaseId));
        state.Events.RemoveAll((item) => ids.Contains(item.CaseId));
        // (A clue of no case yet belongs to a plan, and plans are all dark.)
        state.Clues.RemoveAll((item) => item.CaseId == "" || ids.Contains(item.CaseId));
        state.Grudges.Clear();
        state.Plans.Clear();
        state.Signs.Clear();
        state.Bodies.Clear();
        state.Locks = new();
        (state.SeenBy, state.LastSeen, state.LastSpot) = (null, new(), new());
        (state.Looked, state.Calm, state.Brooded) = (0, 0, 0);
        foreach (var bond in world.Life!.Bonds) (bond.Sworn, bond.SwornOver, bond.EnemiesSince) = (null, null, null);
        foreach (var agent in world.Agents)
        {
            agent.Memory.RemoveAll((memory) => (memory.Kind ?? "").StartsWith("dark_", StringComparison.Ordinal) || (memory.Told ?? "").StartsWith("dark_", StringComparison.Ordinal));
            agent.Life?.Moodlets.RemoveAll((moodlet) => moodlet.Id.StartsWith("dark:", StringComparison.Ordinal));
        }
        // (Nor among the reasons kept for how two people stand, or for what one of them did.)
        foreach (var row in world.Society?.Feelings ?? new())
            if (row.Contributions?.RemoveAll((change) => change.Chain.Exists((memory) => (memory.Kind ?? "").StartsWith("dark_", StringComparison.Ordinal))) > 0 && row.Contributions.Count == 0) row.Contributions = null;
        world.Life.RecentReactions?.RemoveAll((reaction) => reaction.Evidence?.Exists((memory) => (memory.Kind ?? "").StartsWith("dark_", StringComparison.Ordinal)) == true);
        if (world.Life.Journal is { } journal)
        {
            journal.Today.RemoveAll((entry) => entry.Kind == "dark");
            foreach (var day in journal.Days) day.Lines.RemoveAll((entry) => entry.Kind == "dark");
            foreach (var week in journal.Weeks) week.Lines.RemoveAll((entry) => entry.Kind == "dark");
            journal.Revision += 1;
        }
        world.Town?.Notes.RemoveAll((note) => note.Kind == "dark");
        if (gone.Any((item) => item.State is "open" or "charged")) Actions.Notify(world, "The matter is closed, and the lane goes on");
        return true;
    }

    // ---- the records

    public static CrimeState StateOf(World world) => (world.Life ?? Life.Ensure(world)).Crime ??= new CrimeState();

    internal static Agent? Find(World world, string? id)
    {
        if (id != null) foreach (var agent in world.Agents) if (agent.Id == id) return agent;
        return null;
    }

    internal static Case? CaseOf(World world, string? id)
    {
        if (id != null && world.Life?.Crime is { } state) foreach (var item in state.Cases) if (item.Id == id) return item;
        return null;
    }

    internal static Clue? ClueOf(World world, string? id)
    {
        if (id != null && world.Life?.Crime is { } state) foreach (var item in state.Clues) if (item.Id == id) return item;
        return null;
    }

    static bool Young(World world, string? id) => Find(world, id) is { } agent && !Grown.Is(agent);

    /// <summary>The only one who lived in this house has been killed, and nobody has found them: it is as much theirs as ever, for all anybody knows.</summary>
    public static bool Unfound(World world, string house) =>
        world.Life?.Crime?.Bodies?.Exists((body) => body != null && world.Households.Exists((home) => home.Id == body.HouseholdId && home.HomeChunkId == house && home.MemberIds.Count == 0)) == true;

    /// <summary>Somebody is off the lane for good (a death, a move away): what only they knew goes with them, and nobody keeps a cell for them.</summary>
    internal static void Gone(World world, string id)
    {
        if (world.Life?.Crime is not { } state) return;
        foreach (var clue in state.Clues) if (clue.Holder == id && clue.State == "there") clue.State = "faded";
        foreach (var item in state.Cases)
        {
            if (item.Lead == id) item.Lead = null;
            if (item.State == "charged" && item.Hearing is { Guilty: null } hearing && hearing.Who == id) {
                (item.State, item.Hearing) = ("open", null);
                if (item.Suspects.Find((row) => row.Who == id) is { State: "charged" or "held" } row) row.State = "named";
            }
        }
        state.Grudges.RemoveAll((row) => row.Who == id || row.Target == id);
        state.Signs.RemoveAll((sign) => sign.Target == id);
        foreach (var plan in state.Plans)
        {
            if (plan.State == "over" || plan.Who != id && (plan.Target != id || plan.State is "moment" or "away")) continue;
            var why = plan.Who == id ? "They are not on the lane any more" : "The one it was meant for is not on the lane any more";
            (plan.State, plan.End, plan.Errand, plan.Because) = ("over", plan.End ?? "passed", null, plan.Because ?? why);
            Plots.Swept(state, plan);
            if (plan.Who != id && Find(world, plan.Who) is { Role: "player" }) Actions.Notify(world, $"The plan is off. {why}");
        }
        foreach (var row in state.Custody) if (row.Who == id && row.State != "over") Law.End(world, row, Life.Now(world), "gone");
    }

    /// <summary>A line of the lane's story of this kind: the journal, the notices, and a word to the player. All of it goes when the setting is turned off.</summary>
    internal static void Say(World world, string text, List<string> about, double weight, string? story = null, bool notice = true)
    {
        Journal.Note(world, "dark", weight, story ?? text, about, null);
        Town.Post(world, "dark", text, about.ToList());
        if (notice) Actions.Notify(world, text);
    }

    static string NewId(CrimeState state, string letter) => $"{letter}{Js.JsNumber.Format(state.NextId++)}";

    internal static string PlanId(World world) => NewId(StateOf(world), "p");
    internal static string SignId(World world) => NewId(StateOf(world), "g");
    internal static string StatementId(World world) => NewId(StateOf(world), "s");
    internal static string CustodyId(World world) => NewId(StateOf(world), "u");

    /// <summary>Something happened. Nobody knows of it yet: <see cref="Report"/> brings it to the police.</summary>
    internal static Case Happened(World world, string kind, string place, double x, double z, double story, string? victim, string? doer, string? what = null, double? at = null)
    {
        if (Array.IndexOf(KINDS, kind) < 0) throw new ArgumentException($"No such kind of case: {kind}", nameof(kind));
        // The hard line: nobody young is ever the one who does it, or the one it is done to.
        if (IsDark(kind) && (Young(world, victim) || Young(world, doer))) throw new ArgumentException("Children have no part in this");
        var state = StateOf(world);
        var item = new Case { Id = NewId(state, "c"), Kind = kind, At = at ?? Life.Now(world), Place = place, X = x, Z = z, Story = story, Victim = victim, Doer = doer, What = what };
        item.Stirred = item.At;
        state.Cases.Add(item);
        return item;
    }

    /// <summary>
    /// Keep a trace of something that has just truly happened. <see cref="Clue.Source"/> has to say what record it comes from.
    /// </summary>
    internal static Clue Leave(World world, Clue clue)
    {
        if (Array.IndexOf(CLUES, clue.Kind) < 0) throw new ArgumentException($"No such kind of clue: {clue.Kind}", nameof(clue));
        if (clue.Source.Length == 0) throw new ArgumentException("A clue comes from something that happened", nameof(clue));
        // (Nor do they see it. A clue of no case yet belongs to a plan, and plans are all dark.)
        if ((CaseOf(world, clue.CaseId) is not { } item || IsDark(item.Kind)) && (Young(world, clue.Holder) || Young(world, clue.Points) || Young(world, clue.Maker))) throw new ArgumentException("Children have no part in this");
        var state = StateOf(world);
        clue.Id = NewId(state, "k");
        if (clue.At == 0) clue.At = Life.Now(world);
        clue.Strength = Math.Clamp(clue.Strength, 0, 1);
        state.Clues.Add(clue);
        return clue;
    }

    internal static void Note(World world, string kind, Case item, string text, string? who = null, string? other = null, string? @ref = null)
    {
        var state = StateOf(world);
        state.Events.Add(new CrimeEvent { Serial = state.NextEvent++, Kind = kind, At = Life.Now(world), CaseId = item.Id, Who = who, Other = other, Ref = @ref, Text = text });
        if (state.Events.Count > KEEP_EVENTS) state.Events.RemoveRange(0, state.Events.Count - KEEP_EVENTS);
    }

    /// <summary>What has come since the event with this number (0: all that are kept), oldest first.</summary>
    public static IReadOnlyList<CrimeEvent> EventsSince(World world, double serial) =>
        world.Life?.Crime is { } state ? state.Events.Where((item) => item.Serial > serial).ToList() : Array.Empty<CrimeEvent>();

    // ---- told to the police

    /// <summary>Somebody tells the police of it. False when there is nothing to tell, or they know.</summary>
    public static bool Report(World world, string caseId, string by)
    {
        return Find(world, by) != null && Reported(world, CaseOf(world, caseId), by);
    }

    /// <summary>The police know of it; nobody on the lane told them where <paramref name="by"/> is null.</summary>
    internal static bool Reported(World world, Case? item, string? by)
    {
        if (item is not { State: "hidden" }) return false;
        (item.State, item.Reported, item.ReportedBy) = ("open", Life.Now(world), by);
        item.Stirred = Life.Now(world);
        Note(world, "reported", item, by != null ? $"{Life.NameOf(world, by)} told the police: {Title(world, item)}" : $"The constable came upon it: {Title(world, item)}", by);
        return true;
    }

    /// <summary>What there is to be seen where something happened: the dust of the moment, a sheet, then the outline for some days. It never says who.</summary>
    public static IReadOnlyList<CrimeScene> Scenes(World world)
    {
        var list = new List<CrimeScene>();
        if (world.Life?.Crime is not { } state) return list;
        var now = Life.Now(world);
        foreach (var plan in state.Plans)
            if (plan.State == "moment" && Find(world, plan.Target) is { } target) list.Add(new("", "dust", Trail.PlaceOf(target), target.X, target.Z, target.Story ?? 0, now));
        foreach (var item in state.Cases)
            if (item.Kind == "killing" && item.State is not ("solved" or "closed") && item.Found is double found && now - found < 4 * 1440) list.Add(new(item.Id, now - found < 180 ? "sheet" : "outline", item.Place, item.X, item.Z, item.Story, found));
        return list;
    }

    /// <summary>May this one do police work at all? The rank and the shift are the police side's own business.</summary>
    public static bool Officer(World world, string? id) => id == TOWN || Find(world, id) is { } agent && Grown.Is(agent) && !Law.Kept(world, agent.Id);

    /// <summary>May they run this case? Not their own family's, and not one they are named in. The reason why not, or null.</summary>
    public static string? MayLead(World world, string caseId, string id)
    {
        if (CaseOf(world, caseId) is not { } item || item.State == "hidden") return "There is no such case";
        if (!Officer(world, id)) return "They cannot do police work now";
        if (id == TOWN) return null;
        if (item.Suspects.Exists((row) => row.Who == id && row.State != "cleared")) return "They are named in it";
        return TooClose(world, item, id);
    }

    /// <summary>
    /// Why somebody has to keep their hands off this one, or null: it was done to them or theirs, or somebody of theirs is named in it,
    /// with enough against them for an arrest (a name alone is no reason: in a small lane everybody is somebody's cousin),
    /// or (which nobody else is told: it is the same sentence) they had a part in it themselves.
    /// </summary>
    internal static string? TooClose(World world, Case item, string id)
    {
        bool Near(string? other) => other != null && (other == id || Family.Relation(world, id, other) != "" || Find(world, id) is { } me && Find(world, other) is { } them && me.HouseholdId == them.HouseholdId);
        return Near(item.Victim) && item.Kind != "lost" || item.Doer == id || item.Suspects.Exists((row) => row.State != "cleared" && Near(row.Who) && (row.Who == id || !IsDark(item.Kind) || Law.Weigh(world, item, row.Who).Total >= Law.ARREST)) ? "It is too close to home for them" : null;
    }

    /// <summary>
    /// Whoever leads it may not (a name has come up since, they were moved down, or they are gone): it goes on to somebody who can. Asked
    /// whenever a name is put on the board, and every half hour.
    /// </summary>
    internal static void HandOn(World world, Case item)
    {
        if (item.Lead is not { } lead || lead == TOWN || item.State is not ("open" or "charged" or "cold")) return;
        if (MayLead(world, item.Id, lead) == null && (Find(world, lead) is not { } officer || Careers.HasPoliceRank(world, officer, LeadRank(item.Kind)))) return;
        item.Lead = null;
        Note(world, "lead", item, $"{Life.NameOf(world, lead)} has handed it on", lead);
        // (Nobody else here who could: the town sends its constable.)
        if (!Constable.Staffed(world, item)) Lead(world, item.Id, TOWN);
        if (Find(world, lead) is { Role: "player" }) Actions.Notify(world, $"{Title(world, item)}: somebody else takes it from here");
    }

    /// <summary>What an officer may be told of a case beside its file: it can still be secured, and whether somebody has been found guilty of the like before.</summary>
    public static bool MaySecure(World world, string caseId) => CaseOf(world, caseId) is { State: "open", Secured: null } item && item.Kind is "killing" or "attempt";
    public static bool Convicted(World world, string who) => Find(world, who) is { } agent && Mourning.Marked(world, agent);

    /// <summary>The rank it takes to lead: a killing or an attempt is a detective's; a constable's part in it is the first hour.</summary>
    internal static PoliceDuty LeadRank(string kind) => kind is "killing" or "attempt" ? PoliceDuty.SearchScene : kind == "lost" ? PoliceDuty.LostProperty : PoliceDuty.Calls;

    /// <summary>
    /// The first officer there sees that nobody walks through it: what would have gone by the evening keeps a day longer. Then it is a
    /// detective's, or the town constable's where there is none.
    /// </summary>
    public static bool Secure(World world, string caseId, string by)
    {
        if (CaseOf(world, caseId) is not { State: "open", Secured: null } item || !Officer(world, by)) return false;
        item.Secured = by;
        foreach (var clue in StateOf(world).Clues) if (clue.CaseId == item.Id && clue.State == "there" && clue.Holder == null && clue.Place == item.Place && clue.Fades != null) clue.Fades += 1440;
        Note(world, "secured", item, by == TOWN ? "The scene has been secured" : $"{Life.NameOf(world, by)} was the first officer there", by == TOWN ? null : by);
        return true;
    }

    public static bool Lead(World world, string caseId, string id)
    {
        if (MayLead(world, caseId, id) != null) return false;
        var item = CaseOf(world, caseId)!;
        if (item.Lead == id) return true;
        item.Lead = id;
        if (id != TOWN) Detecting.OwnAccount(world, item, id);
        Note(world, "lead", item, id == TOWN ? "A constable from the town took it on" : $"{Life.NameOf(world, id)} took it on", id == TOWN ? null : id);
        return true;
    }

    /// <summary>Take a case up again that had gone cold or was put away.</summary>
    public static bool Reopen(World world, string caseId, string by)
    {
        if (CaseOf(world, caseId) is not { State: "cold" or "closed" or "solved" } item || !Officer(world, by)) return false;
        // (What has been settled on the spot, or handed back, is settled.)
        if (item.Settled != null) return false;
        (item.State, item.Closed, item.Stirred) = ("open", null, Life.Now(world));
        Note(world, "reopened", item, $"{Title(world, item)}: taken up again");
        return true;
    }

    internal static bool SecondLookAt(World world, string caseId) => CaseOf(world, caseId) is { } item && SecondLook(item, Life.Now(world));

    /// <summary>An officer takes a cold one up again, and leads it.</summary>
    public static bool TakeUp(World world, string caseId, string by)
    {
        if (MayLead(world, caseId, by) != null || !Reopen(world, caseId, by)) return false;
        CaseOf(world, caseId)!.Second = true;
        Lead(world, caseId, by);
        return true;
    }

    /// <summary>A grave one, cold for as long as it takes to go cold, that nobody has looked at again yet.</summary>
    internal static bool SecondLook(Case item, double now) => IsDark(item.Kind) && item.Kind != "threat" && item.State == "cold" && item.Second != true && now - item.Stirred >= 2 * COLD_AFTER * 1440;

    /// <summary>Put a case away: the cat came home, nobody wants it taken further, or there is no more to be done.</summary>
    public static bool Close(World world, string caseId, string by)
    {
        if (CaseOf(world, caseId) is not { State: "open" or "cold" } item || !Officer(world, by)) return false;
        (item.State, item.Closed) = ("closed", Life.Now(world));
        Note(world, "closed", item, $"{Title(world, item)}: put away");
        return true;
    }

    // ---- read

    /// <summary>What a case is called: "The killing of Jonah", "Theft: the takings from the stall".</summary>
    public static string Title(World world, Case item)
    {
        var who = item.Victim != null ? Family.NameOf(world, item.Victim) : null;
        var what = item.What is { Length: > 0 } said ? said : null;
        return item.Kind switch
        {
            "killing" => $"The killing of {who ?? "someone"}",
            "attempt" => $"The attempt on {who ?? "someone"}",
            "threat" => $"A threat to {who ?? "someone"}",
            "theft" => what != null ? $"Theft: {what}" : "A theft",
            "vandalism" => what != null ? $"Damage: {what}" : "Something smashed",
            "brawl" => what != null ? $"A brawl {what}" : "A brawl",
            "noise" => what != null ? $"Noise at night: {what}" : "Noise at night",
            _ => what != null ? $"Lost: {what}" : "Something lost",
        };
    }

    /// <summary>Every case the police have been told of, newest first.</summary>
    public static IReadOnlyList<CaseFile> Files(World world) => world.Life?.Crime is { } state
        ? state.Cases.Where((item) => item.State != "hidden").OrderByDescending((item) => item.Reported ?? item.At).Select((item) => File(world, item)).ToList()
        : Array.Empty<CaseFile>();

    /// <summary>What the police know of a case; null when they have not been told of it.</summary>
    public static CaseFile? File(World world, string caseId) => CaseOf(world, caseId) is { } item && item.State != "hidden" ? File(world, item) : null;

    static CaseFile File(World world, Case item) => new(item.Id, item.Kind, item.State, Title(world, item), item.At, item.Place, item.X, item.Z, item.Story,
        item.Victim, item.Lead, item.Reported, item.ReportedBy,
        Detecting.Mixed(world, Detecting.InHand(world, item)).OrderBy((clue) => clue.FoundAt ?? 0).Select(View).ToList(),
        item.Statements.Select(View).ToList(),
        item.Suspects.Select((row) => new SuspectView(row.Who, row.State, Law.Weigh(world, item, row.Who)) { Again = Again(world, item, row), Acquitted = row.Acquitted, Risks = Law.Risks(world, item.Id, row.Who) }).ToList(),
        Detecting.Clashes(world, item),
        (Hearing?)item.Hearing?.ShallowCopy()) { Settled = item.Settled };

    /// <summary>They came off the board, and more has been found since. (Older saves did not write down how much there was: it was under 30.)</summary>
    static bool Again(World world, Case item, Suspect row) => row.State == "cleared" && (row.Cleared is double had ? Law.Weigh(world, item, row.Who).Total > had + 0.5 : item.PutRight != true && Law.Weigh(world, item, row.Who).MayArrest);

    /// <summary>Somebody did something of the dark kind, and has not been made to answer for it.</summary>
    internal static bool Unanswered(World world, string id) => world.Life?.Crime?.Cases.Exists((item) => item.Kind is "killing" or "attempt" && item.Doer == id && !(item.State == "solved" && item.Hearing?.Who == id)) == true;

    internal static ClueView View(Clue clue)
    {
        var waits = Detecting.Waits(clue);
        return new(clue.Id, clue.Kind, waits || clue.Reading == null ? clue.Text : $"{clue.Text}. {clue.Reading}", waits ? null : clue.Points, waits ? null : clue.Shows, waits ? 0 : clue.Strength,
            clue.Place, clue.X, clue.Z, clue.Story, waits, clue.FoundBy ?? "", clue.FoundAt ?? 0, clue.Holder) { Fits = waits ? Array.Empty<string>() : clue.Fits?.ToArray() ?? Array.Empty<string>() };
    }

    internal static StatementView View(Statement item) =>
        new(item.Id, item.Who, item.TakenBy, item.At, item.Topic, item.About, item.Way, item.Text, item.Claims, item.Clues.ToList(), item.Uneasy == true);

    // ---- time passing

    /// <summary>
    /// Once a sim minute. A lane that has nothing of this, and is not asked to have, stops at the first line. By the minute only
    /// what is under way is looked at; motives four times a day.
    /// </summary>
    internal static void Tick(World world, double minute, bool halfHour)
    {
        if (world.Life?.Crime is not { } state) return;
        var now = Life.Now(world);
        Trail.Minute(world, state, now);
        if (state.Plans.Count > 0) Plots.Minute(world, state, now);
        Believed.Look(world, state, now);
        if (state.Bodies.Count > 0) Aftermath.Minute(world, state, now);
        if (state.Custody.Count > 0) Jail.Minute(world, state, now);
        if (state.Cases.Count > 0)
        {
            foreach (var item in state.Cases) if (now - item.At < Deed.AFTER) { Traces.AboutAfter(world, item, now); }
            After.Minute(world, state, now);
            Hearings.Minute(world, state, now);
        }
        if (state.Petty == true) Scrapes.Minute(world, state, now);
        if (!halfHour) return;
        if (state.Petty == true) Scrapes.HalfHour(world, state, now);
        if (state.Custody.Count > 0 && world.Clock.Minute is >= 12 * 60 and < 12.5 * 60) Jail.Noon(world, state, now);
        Tick(world);
        Constable.HalfHour(world, state, now);
        if (DarkOf(world) == "off") return;
        Plots.HalfHour(world, state, now);
        Danger.HalfHour(world, state, now);
        Aftermath.HalfHour(world, state, now);
        var slot = Math.Floor(minute / Brooding.EVERY);
        if (slot == state.Looked) return;
        state.Looked = slot;
        Brooding.Step(world, state);
        Plots.Step(world, state, now);
        if (slot % 4 == 3) Plots.Turn(world, state, now);
    }

    /// <summary>Every half hour: what fades, the hearings, the terms that end, the cases that go cold.</summary>
    internal static void Tick(World world)
    {
        if (world.Life?.Crime is not { } state) return;
        var now = Life.Now(world);
        foreach (var clue in state.Clues)
            if (clue.State == "there" && clue.Fades <= now) clue.State = "faded";
        Law.Tick(world, state, now);
        foreach (var item in state.Cases)
        {
            HandOn(world, item);
            // (What an officer comes to know as a neighbour goes into the file they lead.)
            if (item.Lead is { } lead && lead != TOWN) Detecting.OwnAccount(world, item, lead);
            if (item.State != "open" || now - item.Stirred < COLD_AFTER * 1440 || IsDark(item.Kind) && Law.Waits(world, item)) continue;
            item.State = "cold";
            Note(world, "cold", item, $"{Title(world, item)}: no way forward for now");
        }
        state.Signs.RemoveAll((sign) => now - sign.At > 6 * 1440 && !state.Plans.Exists((plan) => plan.Id == sign.PlanId && plan.State != "over"));
        foreach (var home in state.Locks.Where((row) => row.Value <= now).Select((row) => row.Key).ToList()) state.Locks.Remove(home);
        // The small ones that are over go out of the books after a season.
        foreach (var item in state.Cases.Where((item) => !IsDark(item.Kind) && item.State is "solved" or "closed" && now - item.Closed > KEEP_SMALL * 1440 && !state.Custody.Exists((row) => row.CaseId == item.Id && row.State != "over")).ToList())
        {
            state.Cases.Remove(item);
            state.Clues.RemoveAll((clue) => clue.CaseId == item.Id);
            state.Custody.RemoveAll((row) => row.CaseId == item.Id);
            // (And what was said of it goes with it.)
            state.Events.RemoveAll((row) => row.CaseId == item.Id);
        }
    }
}
