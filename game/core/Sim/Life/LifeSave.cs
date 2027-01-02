using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>
/// Reading the life layer from a save. A save without it loads as before and grows a life on its
/// first tick; one with it is checked piece by piece, and anything broken is dropped, not trusted.
/// </summary>
public static class LifeSave
{
    static readonly HashSet<string> FEARS = new() { "alone", "rejection", "job", "mess", "dark", "child", "leftout", "rows", "school" };
    static readonly HashSet<string> STAGES = new() { "stranger", "acquaintance", "friend", "good_friend", "close_friend" };
    static readonly HashSet<string> ROMANCE = new() { "", "attracted", "flirting", "dating", "partners", "living", "ex" };
    static readonly HashSet<string> FEUDS = new() { "", "rivals", "enemies" };

    static double Finite(double value, double fallback) => double.IsFinite(value) ? value : fallback;

    /// <summary>Keep a notable memory's life fields when the journal is cleaned.</summary>
    public static void CleanMemory(Memory raw, Memory clean)
    {
        clean.Id = string.IsNullOrEmpty(raw.Id) ? null : raw.Id;
        if (string.IsNullOrEmpty(raw.Kind)) return;
        clean.Kind = raw.Kind;
        clean.About = string.IsNullOrEmpty(raw.About) ? null : raw.About;
        clean.Heard = string.IsNullOrEmpty(raw.Heard) ? null : raw.Heard;
        clean.From = string.IsNullOrEmpty(raw.From) ? null : raw.From;
        clean.StoryId = raw.StoryId;
        clean.Told = string.IsNullOrEmpty(raw.Told) ? null : raw.Told;
        clean.Repaired = raw.Repaired == true ? true : null;
        clean.Fade = raw.Fade is double fade && double.IsFinite(fade) && fade >= 0 ? Math.Min(1, fade) : Life.NOTABLE_FADE;
    }

    public static void CleanAgent(Agent agent)
    {
        var life = agent.Life;
        if (life == null)
        {
            JsJson.DeleteKey(agent, "life");
            return;
        }
        life.Years = Finite(life.Years, Math.Floor(Aging.YearsOf(agent)));
        life.Traits = life.Traits == null ? Disposition.Classic(agent.Id) : Disposition.Clean(life.Traits);
        life.Stage = LifeStages.ALL.Contains(life.Stage) ? life.Stage : LifeStages.Of(Aging.YearsOf(agent));
        life.Moodlets = (life.Moodlets ?? new()).Where((m) => m != null && !string.IsNullOrEmpty(m.Id) && double.IsFinite(m.Value) && double.IsFinite(m.Until))
            .Select((m) => { m.Value = Math.Max(-30, Math.Min(30, m.Value)); m.Label ??= ""; m.Emotion ??= "content"; m.Source ??= "event"; return m; }).ToList();
        life.Wants = (life.Wants ?? new()).Where((w) => w != null && !string.IsNullOrEmpty(w.Id) && !string.IsNullOrEmpty(w.Kind) && double.IsFinite(w.Since))
            .Select((w) => { w.Label ??= ""; return w; }).Take(Wants.SLOTS).ToList();
        life.Fears = (life.Fears ?? new()).Where((f) => f != null && FEARS.Contains(f)).Distinct().ToList();
        life.Recent = (life.Recent ?? new()).Where((r) => r != null).ToList();
        life.WantAt = Finite(life.WantAt, 0);
        life.Standing = Math.Max(-20, Math.Min(20, Finite(life.Standing, 0)));
        life.Streak = Math.Max(0, Finite(life.Streak, 0));
        life.Step = Finite(life.Step, -1);
        life.LostAt = Finite(life.LostAt, 0);
        life.PromotedAt = Finite(life.PromotedAt, 0);
        life.Met = Math.Max(0, Finite(life.Met, 0));
        life.Lunch = Finite(life.Lunch, 0);
        // Live mode (all optional).
        if (life.Autonomy != null && life.Autonomy is not ("low" or "off")) life.Autonomy = null;
        if (life.IdleSince is double idle && (!double.IsFinite(idle) || idle < 0)) life.IdleSince = null;
        if (life.Autonomy == "off") { life.SelfDirected = null; life.IdleSince = null; }
        life.Aside = life.Aside?.Where((one) => one != null && double.IsFinite(one.Hold) && (one.To == null ? !string.IsNullOrEmpty(one.ObjectId) && !string.IsNullOrEmpty(one.Verb) : double.IsFinite(one.To.X) && double.IsFinite(one.To.Z) && double.IsFinite(one.To.Story))).ToList();
        if (life.Aside?.Count == 0) life.Aside = null;
        if (life.PracticeDay is not double day || !double.IsFinite(day)) life.PracticeDay = null;
        life.PracticeGains = life.PracticeGains?.Where(p => Skills.Known(p.Key) && double.IsFinite(p.Value))
            .ToDictionary(p => p.Key, p => Math.Clamp(p.Value, 0, Skills.DailyLimit));
        if (life.Carry != null && (life.Carry is not ("groceries" or "baby") || life.CarryUntil is not double until || !double.IsFinite(until))) { life.Carry = null; life.CarryUntil = null; }
        if (life.Feeling is { } feeling && (string.IsNullOrEmpty(feeling.Name) || !double.IsFinite(feeling.Strength))) life.Feeling = null;
        life.Mood = Finite(life.Mood, 0);
        if (life.Plate is double plate && !double.IsFinite(plate)) life.Plate = null;
        if (life.Urged != null && life.Urged is not ("Starving" or "Exhausted")) life.Urged = null;
        if (life.Carry == null) life.CarryUntil = null;
        if (life.Talked is double talked && (!double.IsFinite(talked) || talked <= 0)) life.Talked = null;
        if (life.Chased is double chased && (!double.IsFinite(chased) || chased <= 0)) life.Chased = null;
        else if (life.Chased is double many && many > Live.CHASE_TRIES) life.Chased = Live.CHASE_TRIES;
        if (life.Worked is double worked && !double.IsFinite(worked)) life.Worked = null;
        if (life.LeftWork is double leftWork && !double.IsFinite(leftWork)) life.LeftWork = null;
        if (life.PartHour is not double part || !double.IsFinite(part) || part <= 0 || Workplaces.WorkSiteById(life.PartHourAt ?? "") == null) { life.PartHour = null; life.PartHourAt = null; }
        LifeGoals.Clean(life);
        Careers.Clean(life);
        FamilySave.CleanAgent(agent, life);
        if (life.Used != null)
        {
            foreach (var id in life.Used.Where((row) => !double.IsFinite(row.Value)).Select((row) => row.Key).ToList()) life.Used.Remove(id);
            if (life.Used.Count == 0) life.Used = null;
        }
        if (life.Avoid != null)
        {
            foreach (var id in life.Avoid.Where((row) => !double.IsFinite(row.Value)).Select((row) => row.Key).ToList()) life.Avoid.Remove(id);
            if (life.Avoid.Count == 0) life.Avoid = null;
        }
        if (life.Walk is { } walk && (walk.Key == null || !new[] { walk.Left, walk.Round, walk.Lost, walk.X, walk.Z, walk.Story, walk.Pressed }.All(double.IsFinite))) life.Walk = null;
    }

    /// <summary>
    /// Somebody has left the lane, or a home has emptied: what still names them is let go at once, by the same rules as
    /// loading, so a game that is loaded goes on exactly like the one that kept running.
    /// </summary>
    internal static void LetGo(World world)
    {
        if (world.Life is not { } state) return;
        var ids = new HashSet<string>(world.Agents.Select((agent) => agent.Id));
        var homes = new HashSet<string>(world.Households.Select((home) => home.Id));
        foreach (var bond in state.Bonds)
        {
            if (bond.Mover != null && !ids.Contains(bond.Mover)) bond.Mover = null;
            if (bond.LeftHome != null && !homes.Contains(bond.LeftHome)) bond.LeftHome = null;
        }
        WorksSave.Clean(world, state, ids, homes);
        HomePurse.Clean(state, homes);
        foreach (var renovation in state.Renovations ?? new()) renovation.Seen.RemoveAll((id) => !ids.Contains(id));
        if (state.Meals != null && state.Meals.RemoveAll((meal) => !homes.Contains(meal.HouseholdId)) > 0 && state.Meals.Count == 0) state.Meals = null;
        StorySave.Clean(world, state);
    }

    public static void CleanWorld(World world)
    {
        var state = world.Life;
        if (state == null) return;
        Careers.CleanRungs(world);
        SocialStories.CleanQuestion(world);
        Moments.Clean(world);
        var ids = new HashSet<string>(world.Agents.Select((agent) => agent.Id));
        var homes = new HashSet<string>(world.Households.Select((home) => home.Id));
        state.Bonds = (state.Bonds ?? new()).Where((b) => b != null && b.A != null && b.B != null && ids.Contains(b.A) && ids.Contains(b.B) && b.A != b.B)
            .Select((b) =>
            {
                if (string.CompareOrdinal(b.A, b.B) > 0) (b.A, b.B) = (b.B, b.A);
                b.Stage = STAGES.Contains(b.Stage ?? "") ? b.Stage! : "acquaintance";
                b.Romance = ROMANCE.Contains(b.Romance ?? "") ? b.Romance! : "";
                if (b.Union is not ("engaged" or "married") || b.Romance is not ("partners" or "living")) b.Union = null;
                SocialStories.Repair(b, Life.Now(world));
                if (b.MeetingId != null && (Happenings.EventById(world, b.MeetingId) is not { Kind: "plan_date" or "wedding" or "invite" } e
                    || e.HostId != b.A && e.HostId != b.B || e.Invited?.Contains(e.HostId == b.A ? b.B : b.A) != true))
                    b.MeetingId = null;
                b.Feud = FEUDS.Contains(b.Feud ?? "") ? b.Feud! : "";
                b.Since = Finite(b.Since, 0);
                b.RomanceSince = Finite(b.RomanceSince, 0);
                if (b.Mover != null && !ids.Contains(b.Mover)) b.Mover = null;
                if (b.LeftHome != null && !homes.Contains(b.LeftHome)) b.LeftHome = null;
                return b;
            })
            .GroupBy((b) => (b.A, b.B)).Select((g) => g.First()).ToList();
        state.Promises = (state.Promises ?? new()).Where((p) => p != null && ids.Contains(p.From ?? "") && ids.Contains(p.To ?? "") && double.IsFinite(p.Due)).ToList();
        var tidy = new OrderedMap<double>();
        foreach (var (key, value) in state.Tidy ?? new OrderedMap<double>())
        {
            if (homes.Contains(key) && double.IsFinite(value)) tidy[key] = Math.Max(0, Math.Min(100, value));
        }
        state.Tidy = tidy;
        state.Log = (state.Log ?? new()).Where((e) => e != null && e.Text != null).Select((e) => { e.About ??= new(); return e; }).ToList();
        state.NextId = double.IsFinite(state.NextId) && state.NextId >= 1 ? Math.Floor(state.NextId) : 1;
        state.Minute = Finite(state.Minute, -1);
        Guide.Clean(state);
        HomePurse.Clean(state, homes);
        WorksSave.Clean(world, state, ids, homes);
        if (state.Renovations != null)
        {
            // (A house whose people moved out keeps its news: they are still told of it by whoever lives there next.)
            var houses = new HashSet<string>(world.Households.Select((home) => home.HomeChunkId).Concat(Layout.STRUCTURES.Select((item) => item.Id)));
            houses.UnionWith(world.Buildings.Keys.Where(id => HomePlots.Find(id) != null));
            state.Renovations = state.Renovations
                .Where((r) => r != null && houses.Contains(r.House ?? "") && double.IsFinite(r.Before) && double.IsFinite(r.After) && double.IsFinite(r.Day))
                .Select((r) => { r.Seen = (r.Seen ?? new()).Where((id) => id != null && ids.Contains(id)).Distinct().ToList(); return r; })
                .GroupBy((r) => r.House).Select((g) => g.First()).ToList();
            if (state.Renovations.Count == 0) state.Renovations = null;
        }
        if (state.Watered != null)
        {
            var watered = new OrderedMap<double>();
            foreach (var (id, at) in state.Watered) if (id != null && double.IsFinite(at)) watered[id] = at;
            state.Watered = watered.Count > 0 ? watered : null;
        }
        if (state.Said != null)
        {
            var said = new OrderedMap<List<string>>();
            foreach (var (pair, keys) in state.Said)
            {
                var kept = (keys ?? new List<string>()).Where((k) => !string.IsNullOrEmpty(k)).Distinct().TakeLast(Lines.RECENT).ToList();
                if (pair != null && pair.Contains('|') && kept.Count > 0) said[pair] = kept;
            }
            state.Said = said.Count > 0 ? said : null;
        }
        if (state.Meals != null)
        {
            state.Meals = state.Meals.Where((m) => m != null && homes.Contains(m.HouseholdId ?? "") && double.IsFinite(m.Quality) && double.IsFinite(m.Servings) && double.IsFinite(m.Until))
                .Select((m) => { m.Quality = Math.Max(0, Math.Min(1, m.Quality)); m.Dish ??= "meal"; m.CookId ??= ""; m.Ate = (m.Ate ?? new()).Where((id) => id != null).ToList(); return m; }).ToList();
            if (state.Meals.Count == 0) state.Meals = null;
        }
        if (world.Society != null) BondLedger.Repair(world);
        Journal.Repair(state);
        ReactionHistory.Repair(state);
        FamilySave.Clean(world, state);
        CrimeSave.Clean(world, state);
        PoliceDay.Clean(world);
        StorySave.Clean(world, state);
        if (state.Scenes != null)
        {
            state.Scenes = state.Scenes.Where((s) => s != null && (s.Kind is "row" or "breakup" or "flirt" or "kiss" || SocialStories.Known(s.Kind)) && ids.Contains(s.A ?? "") && ids.Contains(s.B ?? "") && double.IsFinite(s.At))
                .Select((s) => { s.Seen = (s.Seen ?? new()).Where((id) => id != null && ids.Contains(id)).Distinct().ToList(); return s; }).ToList();
            if (state.Scenes.Count == 0) state.Scenes = null;
        }
        if (state.Glances != null)
        {
            var glances = new OrderedMap<double>();
            foreach (var (key, until) in state.Glances) if (!string.IsNullOrEmpty(key) && double.IsFinite(until)) glances[key] = until;
            state.Glances = glances.Count > 0 ? glances : null;
        }
        // A conversation's beat (Live mode): drop a broken one, it starts afresh.
        foreach (var group in world.Society?.Groups ?? new List<Conversation>())
        {
            var chat = group.Chat;
            if (chat == null) continue;
            if (chat.Topic == null || chat.SpeakerId == null || chat.Line == null || !double.IsFinite(chat.At) || !double.IsFinite(chat.Next) || !double.IsFinite(chat.Beats)) { group.Chat = null; continue; }
            chat.ToId ??= "";
            chat.Reactions = (chat.Reactions ?? new()).Where((r) => r != null && r.Id != null && r.Kind is "lands" or "flat" or "awkward" or "offends").ToList();
            chat.Used = (chat.Used ?? new()).Where((u) => u != null).ToList();
            if (!double.IsFinite(chat.Dull)) chat.Dull = 0;
        }
    }
}
