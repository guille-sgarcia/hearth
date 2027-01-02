using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>
/// What people actually say (Live mode). Each topic has a bank of line templates, some only when the
/// context fits (the weather, the hour, the season, a job, a hobby, a want, a mood cause, the memory or the
/// happening the line is about). Holes like <c>{them}</c> or <c>{place}</c> are filled from the world.
/// A pair does not hear the same template again while it is among the last <see cref="RECENT"/> they shared
/// (<see cref="LifeState.Said"/>). Reactions have banks too. All hashed, so the same world says the same.
/// </summary>
public static class Lines
{
    /// <summary>How many recent line templates a pair remembers hearing.</summary>
    public const int RECENT = 24;

    /// <summary>A template and the condition it needs (null: always fits).</summary>
    sealed record Template(string Text, Func<Ctx, bool>? When = null);

    static Template T(string text, Func<Ctx, bool>? when = null) => new(text, when);

    /// <summary>What a line can draw on.</summary>
    sealed class Ctx
    {
        public World World = null!;
        public Agent Me = null!, Them = null!;
        public TopicOption Topic;
        public string Sky = "clear", Season = "Spring", Weekday = "Monday", Part = "day", Feel = "Mild";
        public double Celsius = 12;
        public string? Place, TheirPlace, Hobby, Event, EventState, About, Want, Fear, Cause, Romance = "", Feud = "";
        public Memory? Memory;
        public bool SharedHobby, SameWork, Wet, Hungry, Tired, Sad, Angry, Happy;
        public readonly Dictionary<string, string> Fill = new();
    }

    // ---- the banks

    static readonly Template[] SMALL_TALK =
    {
        T("How's your day going?"), T("Busy day?"), T("Good to see you, {them}."), T("What have you been up to?"),
        T("{them}! How are things?"), T("Anything new with you?"), T("Haven't seen you in a while."), T("You keeping well?"),
        T("Morning, {them}. Sleep all right?", c => c.Part == "morning"), T("Early start for you too?", c => c.Part == "morning"),
        T("Got through the morning, then.", c => c.Part == "afternoon"), T("Long afternoon, isn't it?", c => c.Part == "afternoon"),
        T("Evening, {them}. Good day?", c => c.Part == "evening"), T("Nearly done for the day.", c => c.Part == "evening"),
        T("Still up, {them}?", c => c.Part == "night"), T("Can't sleep either?", c => c.Part == "night"),
        T("{weekday} already.", c => c.Weekday is not ("Saturday" or "Sunday")), T("Any plans for the weekend?", c => c.Weekday is "Thursday" or "Friday"),
        T("Lazy {weekday} for you?", c => c.Weekday is "Saturday" or "Sunday"), T("Back to it tomorrow.", c => c.Weekday == "Sunday"),
        T("Mondays, eh?", c => c.Weekday == "Monday"), T("Lane's quiet today.", c => c.Event == null),
        T("How's {household} treating you?", c => c.Fill.ContainsKey("household")),
        T("Been anywhere nice lately?"), T("Did you eat yet?", c => c.Part is "afternoon" or "evening"),
        T("Nice to run into you."), T("Out and about, {them}?"), T("How's the family?"), T("What's the news, then?"),
        T("You look well, {them}."), T("Can't stop long, but hello!"), T("Feels like ages, {them}."), T("All right there?"),
        T("Busy week at yours?"), T("Keeping out of trouble?"), T("Fancy seeing you here."), T("How are you getting on?"),
        T("Did you sleep at all? You look done in.", c => c.Fill.ContainsKey("theyTired")), T("Off somewhere nice?", c => c.Part != "night"),
        T("Good {weekday} so far?"), T("Quiet {part}, isn't it?"),
    };

    static readonly Template[] WEATHER =
    {
        T("Snow again!", c => c.Sky == "snow"), T("Look at all this snow.", c => c.Sky == "snow"), T("Mind the ice out there.", c => c.Sky == "snow"),
        T("Proper {season} snow, this.", c => c.Sky == "snow"), T("My boots are full of snow.", c => c.Sky == "snow"),
        T("Some rain, eh?", c => c.Sky is "rain" or "storm"), T("Soaked on the way here.", c => c.Sky is "rain" or "storm"), T("Will it ever stop?", c => c.Sky is "rain" or "storm"),
        T("Good day for staying in.", c => c.Sky is "rain" or "storm"), T("The gutters can't keep up.", c => c.Sky is "rain" or "storm"),
        T("Hear that thunder?", c => c.Sky == "storm"), T("Hold onto your hat, {them}.", c => c.Sky == "storm"), T("The lights flickered at ours.", c => c.Sky == "storm"),
        T("Can't see the end of the lane.", c => c.Sky == "fog"), T("Thick fog this {part}.", c => c.Sky == "fog"), T("Like walking through soup.", c => c.Sky == "fog"),
        T("Grey old {weekday}.", c => c.Sky == "cloudy"), T("Might rain later.", c => c.Sky == "cloudy"), T("Sun's hiding today.", c => c.Sky == "cloudy"),
        T("Cold one today.", c => c.Celsius < 3), T("My hands are frozen.", c => c.Celsius < 3), T("{celsius} degrees. In {season}!", c => c.Celsius < 3),
        T("Wrap up warm, {them}.", c => c.Celsius < 6), T("Chilly, isn't it?", c => c.Celsius < 8 && c.Celsius >= 3),
        T("Hot one today!", c => c.Celsius > 24), T("Too warm to move.", c => c.Celsius > 24), T("{celsius} degrees, they say.", c => c.Celsius > 24),
        T("I'd sell my soul for some shade.", c => c.Celsius > 26), T("Fancy something cold to drink?", c => c.Celsius > 22),
        T("{season} already.", c => c.Sky == "clear"), T("Lovely day for it.", c => c.Sky == "clear" && c.Part != "night"), T("Nice out, isn't it?", c => c.Sky == "clear" && c.Part != "night"),
        T("Look at that sky.", c => c.Sky == "clear"), T("Clear night. You can see every star.", c => c.Sky == "clear" && c.Part == "night"),
        T("Mild for {season}.", c => c.Feel is "Mild" or "Warm" && c.Season is "Autumn" or "Winter"),
        T("Feels like {season} is finally here.", c => c.Fill.GetValueOrDefault("dayOfSeason") == "early"),
        T("Not long till {next}.", c => c.Fill.GetValueOrDefault("dayOfSeason") == "late"),
        T("The leaves are turning.", c => c.Season == "Autumn"), T("Everything's in bloom.", c => c.Season == "Spring"), T("Long light evenings now.", c => c.Season == "Summer"),
        T("Dark so early these days.", c => c.Season == "Winter"),
    };

    static readonly Template[] WORK =
    {
        T("Long day at the {place}."), T("The {place} was busy today."), T("Things at the {place}..."), T("You'd never guess what happened at the {place}."),
        T("The {place} could use another pair of hands."), T("Same old at the {place}."), T("I think the {place} would fall apart without me."),
        T("Early start at the {place} tomorrow.", c => c.Part is "evening" or "night"), T("Off to the {place} soon.", c => c.Part == "morning"),
        T("A {weekday} at the {place}. Joy.", c => c.Weekday != "Sunday"),
        T("We should swap stories from the {place}, {them}.", c => c.SameWork), T("Did they put you on the late shift at the {place} too?", c => c.SameWork),
        T("Is the {theirplace} as mad as the {place}?", c => c.TheirPlace != null && !c.SameWork),
        T("They noticed my work at the {place} at last.", c => c.Fill.ContainsKey("doingWell")), T("The {place} hasn't been kind to me lately.", c => c.Fill.ContainsKey("doingBadly")),
        T("Too wet to walk to the {place} today.", c => c.Wet), T("Thinking of asking for a raise at the {place}.", c => c.Want?.Contains("promot") == true),
    };

    static readonly Template[] HOBBY =
    {
        T("Done any {hobby} lately?"), T("I've been into {hobby} again."), T("Got a minute for {hobby} talk?"), T("I could talk {hobby} all day."),
        T("You and me, {them}, we should do some {hobby} together.", c => c.SharedHobby), T("Nobody else here gets {hobby} like you do.", c => c.SharedHobby),
        T("Have you ever tried {hobby}?", c => !c.SharedHobby), T("You'd like {hobby}, I think.", c => !c.SharedHobby),
        T("Perfect weather for {hobby}.", c => c.Sky == "clear" && c.Part != "night"), T("Too wet for {hobby} today.", c => c.Wet),
        T("{season} is the best time for {hobby}.", c => !c.Wet), T("Spent all {weekday} on {hobby}.", c => c.Weekday is "Saturday" or "Sunday"),
        T("Got myself some new {hobby} things.", c => c.Fill.ContainsKey("flush")), T("I'm getting better at {hobby}, honestly.", c => c.Happy),
        T("{hobby} keeps me sane.", c => c.Sad || c.Fill.ContainsKey("doingBadly")),
    };

    static readonly Template[] EVENT_ON =
    {
        T("How do you like {event}?"), T("Isn't {event} fun?"), T("Shall we look round together?"), T("What's your favorite part of {event}?"),
        T("Did you try anything at {event}?"), T("I wonder who else will come."), T("Even in this rain!", c => c.Wet),
        T("Shall we stay for the rest of {event}?"),
    };

    static readonly Template[] EVENT_LATER =
    {
        T("Going to {event}?"), T("Can't wait for {event}."), T("Are you coming to {event}, {them}?"), T("Save me a spot at {event}."),
        T("What do you wear to {event}?"), T("Hope it stays dry for {event}.", c => c.Sky is "cloudy" or "rain"), T("I hear {event} is the thing this {weekday}."),
        T("Walk over to {event} together?"), T("I wonder who'll be at {event}."), T("We could meet at {event}."), T("Is {household} going to {event}?", c => c.Fill.ContainsKey("household")),
    };

    static readonly Template[] GOSSIP_BAD =
    {
        T("Did you hear about {about}?"), T("{about}... don't get me started."), T("You won't believe what {about} did."), T("Between us, {about} is a piece of work."),
        T("Has {about} been odd with you too?"), T("I'm keeping my distance from {about}."), T("Don't tell {about} I said this, but...", c => true),
        T("{about} had a row with me, you know.", c => c.Memory?.Kind is "argument" or "feud"), T("{about} turned me away. Can you believe it?", c => c.Memory?.Kind == "turned_away"),
        T("{about} broke a promise to me.", c => c.Memory?.Kind == "broken_promise"), T("{about} and I are done, by the way.", c => c.Memory?.Kind == "breakup"),
        T("{about} said the rudest thing to me.", c => c.Memory?.Kind == "offended"), T("I heard {about} was let go.", c => c.Memory?.Kind == "lost_job"),
        T("Word is {about} is trouble.", c => c.Memory?.Kind == "heard"),
        T("I saw {about} have a row with {other}, right there.", c => c.Memory?.Kind == "saw_row" && c.Fill.ContainsKey("other")),
        T("{about} and {other}, shouting at each other! I saw it.", c => c.Memory?.Kind == "saw_row" && c.Fill.ContainsKey("other")),
        T("I was there when {about} broke up with {other}.", c => c.Memory?.Kind == "saw_breakup" && c.Fill.ContainsKey("other")),
        T("I saw {about} with {other}. You know what I mean.", c => c.Memory?.Kind is "saw_couple" or "heartache" or "jealous" && c.Fill.ContainsKey("other")),
        T("{about} walked past me like I wasn't there.", c => c.Memory?.Kind == "snubbed"),
    };

    static readonly Template[] GOSSIP_GOOD =
    {
        T("{about} has been so kind lately."), T("Have you met {about} properly?"), T("{about}'s good company, you know."), T("I've got a soft spot for {about}."),
        T("You should talk to {about} more."), T("{about} always cheers me up."), T("{about} brought me a present!", c => c.Memory?.Kind == "gift"),
        T("{about} cooked for us. Delicious.", c => c.Memory?.Kind is "meal" or "cooked"), T("{about} kept their word to me.", c => c.Memory?.Kind == "kept_promise"),
        T("{about} got promoted, did you hear?", c => c.Memory?.Kind is "promoted" or "raise"), T("{about} and I had the best talk.", c => c.Memory?.Kind is "good_talk" or "confided"),
        T("I think I'm sweet on {about}. Don't tell.", c => c.Memory?.Kind is "crush" or "flirt"), T("{about} and I are together now!", c => c.Memory?.Kind == "together"),
        T("Heard {about} is lovely.", c => c.Memory?.Kind == "heard"),
        T("I saw {about} with {other}. Sweet, isn't it?", c => c.Memory?.Kind == "saw_couple" && c.Fill.ContainsKey("other")),
        T("{about} and {other}! Did you know?", c => c.Memory?.Kind == "saw_couple" && c.Fill.ContainsKey("other")),
        T("I was having a bad day, and {about} noticed.", c => c.Memory?.Kind == "comforted"),
    };

    static readonly Template[] MEMORY_EXTRA =
    {
        T("I was just thinking about that, {them}."), T("Good times, weren't they?"), T("We should do that again."), T("That's still one of my favorite days."),
        T("Remember that, {them}? I do."), T("Funny what sticks with you."), T("I told everyone at home about it."),
        T("Feels like yesterday."), T("Do you remember that day?"), T("I smile every time I think of it."),
        T("We'll laugh about that for years, {them}."), T("That was a good {season} day."), T("You were there, so you know."),
        T("I'd do it all again."), T("Makes me glad I live on this lane."),
    };

    static readonly Template[] FLIRT =
    {
        T("You look nice today."), T("I like talking to you, {them}."), T("Has anyone told you that smile..."), T("Doing anything later?"),
        T("You always make my day, {them}."), T("Is it warm in here or is it you?"), T("I keep finding reasons to come by."), T("You've got lovely eyes, you know."),
        T("Walk me home sometime?"), T("Save me a dance at {event}?", c => c.Event != null), T("Even the rain's nice with you here.", c => c.Wet),
        T("Cold out. Stand a bit closer?", c => c.Celsius < 8), T("Nice evening for a stroll. Just saying.", c => c.Part == "evening" && !c.Wet),
        T("Dinner, you and me, this {weekday}?", c => c.Romance is "" or "attracted" or "flirting"),
        T("I missed you today.", c => c.Romance is "dating" or "partners" or "living"), T("Come here, you.", c => c.Romance is "partners" or "living"),
        T("Lucky me, living with you.", c => c.Romance == "living"), T("Still glad I said yes, {them}.", c => c.Romance is "partners" or "living"),
    };

    static readonly Template[] DEEP =
    {
        T("Can I tell you something?"), T("Do you ever wonder where it's all going?"), T("I've been thinking about my life."), T("What do you want, really?"),
        T("Are you happy, {them}? Really?"), T("What scares you most?"), T("I don't say this enough, but thank you."), T("Do you ever feel stuck?"),
        T("I really want to {want}.", c => c.Want != null), T("Lately all I think about is how to {want}.", c => c.Want != null),
        T("Honestly? {fear}", c => c.Fear != null), T("I've been low lately, {them}.", c => c.Sad),
        T("Long winter evenings make me think too much.", c => c.Season == "Winter"), T("Nights like this make me think.", c => c.Part == "night"),
        T("Where do you see us in a year?", c => c.Romance is "dating" or "partners" or "living"), T("I'm glad you're in my life.", c => c.Fill.ContainsKey("close")),
    };

    static readonly Template[] COMPLAIN =
    {
        T("What a day."), T("Nothing's going right."), T("Honestly, some people!"), T("Don't ask."), T("I need a holiday."), T("Everything aches."),
        T("I'm starving.", c => c.Hungry), T("When did I last eat?", c => c.Hungry), T("I'm so tired.", c => c.Tired), T("I could sleep for a week.", c => c.Tired),
        T("{cause}. Don't ask.", c => c.Cause != null), T("Honestly, {lcause}... it gets to me.", c => c.Cause != null),
        T("This weather!", c => c.Wet || c.Celsius < 3), T("Soaked through. Again.", c => c.Wet), T("I'm boiling.", c => c.Celsius > 26),
        T("The {place} is wearing me down.", c => c.Place != null && c.Fill.ContainsKey("doingBadly")), T("Another {weekday}. Brilliant.", c => c.Weekday is "Monday" or "Tuesday"),
        T("I'm fuming, {them}.", c => c.Angry), T("Today's been heavy.", c => c.Sad),
    };

    static readonly Template[] JOKE =
    {
        T("So a ferry walks into a bar..."), T("Heard the one about the kiln?"), T("Knock knock."), T("Why did the goose cross Cinder Lane?"),
        T("What's a baker's favorite song? Rye-ders on the storm."), T("I told the kiln a joke. It cracked up."),
        T("Why don't apples gossip? Too many cores to keep."), T("The ferryman's always cross. Literally."), T("I tried to read about glue. Couldn't put it down."),
        T("What's brown and sticky? A stick."), T("The clinic's out of patience. Get it?"), T("Want to hear a joke about paper? Never mind, it's tearable."),
        T("I'd tell you a fog joke, but you wouldn't see it coming.", c => c.Sky == "fog"), T("Lovely weather for ducks. And I'm no duck.", c => c.Wet),
        T("It's so cold the kettle asked for a scarf.", c => c.Celsius < 3), T("Hot enough to bake bread on the pavement.", c => c.Celsius > 24),
        T("I'd tell a {hobby} joke but you'd groan.", c => c.Hobby != null), T("The {place}? More like the {place} of chaos.", c => c.Place != null),
        T("What do you call a sleepy goose? A snooze goose."), T("I'm reading a book about anti-gravity. Can't put it down... wait."),
    };

    static readonly Template[] TEASE_FRIEND =
    {
        T("Oh, {them}, you would."), T("Still losing at cards?"), T("Nice hat. Very brave."), T("Did you dress in the dark, {them}?"),
        T("You're never on time, you know that?"), T("Who taught you to walk like that?"), T("Is that your singing voice I hear at night?"),
        T("Still hopeless at {theirhobby}?", c => c.Fill.ContainsKey("theirhobby")), T("Slacking off from the {theirplace} again?", c => c.TheirPlace != null),
        T("Fancy seeing you out of bed before noon.", c => c.Part == "morning"), T("You look like the rain got to you.", c => c.Wet),
    };

    static readonly Template[] TEASE_FEUD =
    {
        T("Nice shoes, {them}. Not."), T("Still here, are you?"), T("Who let you out?"), T("Oh look, it's {them}. Lovely."),
        T("Don't strain yourself, {them}."), T("Heard the {theirplace} is desperate these days.", c => c.TheirPlace != null), T("Off you pop, {them}."),
        T("Oh, it's you."), T("Lovely weather for it. Shame you're here.", c => !c.Wet), T("Rain suits you, {them}.", c => c.Wet),
        T("Bold of you to show your face."), T("Some of us have work to do, {them}."),
    };

    /// <summary>Reaction banks: (topic group, kind) → what a listener says.</summary>
    static readonly Dictionary<string, string[]> REACT = new()
    {
        ["lands:funny"] = new[] { "Ha!", "Hah, stop it!", "Ha! ♥", "Oh, that's good.", "*snorts*", "You're awful. Ha!", "Brilliant." },
        ["lands:warm"] = new[] { "Aw.", "That means a lot.", "Oh, me too.", "I know.", "*smiles*", "Really?" },
        ["lands:flirt"] = new[] { "*blushes*", "Oh, you.", "Stop it... no, go on.", "Maybe I am.", "*grins*", "Charmer." },
        ["lands:news"] = new[] { "No!", "Really?", "Go on...", "I knew it.", "Well, well.", "You don't say!" },
        ["lands:plain"] = new[] { "So true.", "Right?", "Mm, exactly.", "Same here.", "Ha, yes.", "Tell me about it.", "Nods along" },
        ["flat"] = new[] { "Hm.", "Right.", "Mm-hm.", "If you say so.", "Okay.", "Huh.", "Sure." },
        ["awkward"] = new[] { "Oh… um.", "Er.", "Well...", "Right then.", "*looks away*", "Ah." },
        ["offends"] = new[] { "Excuse me?", "How dare you.", "Wow.", "Really?!", "Not funny.", "Rude!" },
    };

    // ---- choosing and filling

    static Ctx Context(World world, Agent me, Agent them, TopicOption topic)
    {
        var c = new Ctx { World = world, Me = me, Them = them, Topic = topic };
        var weather = Weathers.WeatherOf(world);
        c.Sky = weather.Kind;
        c.Wet = weather.Wet || c.Sky == "snow";
        c.Celsius = world.Town != null ? Seasons.TemperatureOf(world) : 12;
        c.Feel = Seasons.FeelOf(c.Celsius);
        var date = world.Town != null ? Seasons.DateOf(world) : null;
        c.Season = date?.Name ?? "Spring";
        c.Weekday = Calendar.WeekdayName(world.Clock.Day);
        var hour = Commute.MinuteOfDay(world.Clock.Minute) / 60;
        c.Part = hour < 5 ? "night" : hour < 12 ? "morning" : hour < 17 ? "afternoon" : hour < 22 ? "evening" : "night";
        if (date != null)
        {
            if (date.DayOfSeason < 2) c.Fill["dayOfSeason"] = "early";
            else if (date.DayOfSeason >= date.SeasonDays - 2) c.Fill["dayOfSeason"] = "late";
            c.Fill["next"] = Seasons.NAMES[(date.Index + 1) % 4].ToLowerInvariant();
        }
        c.Place = Workplace(world, me);
        c.TheirPlace = Workplace(world, them);
        c.SameWork = c.Place != null && c.Place == c.TheirPlace;
        var hobbies = Topics.HobbiesOf(world, me);
        var shared = Topics.SharedHobby(world, me, them);
        c.Hobby = topic.Id == "hobby" ? topic.About ?? hobbies[0] : shared ?? hobbies[0];
        c.SharedHobby = shared != null && shared == c.Hobby;
        c.Fill["theirhobby"] = Topics.HobbiesOf(world, them)[0];
        var happening = Topics.EventToTalkAbout(world);
        if (topic.Id == "event" && topic.About != null) happening = Happenings.EventById(world, topic.About) ?? happening;
        if (happening != null)
        {
            c.Event = Happenings.Named(world, happening);
            c.EventState = happening.State;
        }
        if (topic.Id == "gossip") c.About = Life.NameOf(world, topic.About);
        if (topic.MemoryId != null) c.Memory = me.Memory.FirstOrDefault((m) => m.Id == topic.MemoryId);
        if (topic.Id == "gossip" && c.Memory?.Participants?.FirstOrDefault((id) => id != me.Id && id != c.Memory.About) is { } third) c.Fill["other"] = Life.NameOf(world, third);
        var want = me.Life?.Wants.OrderByDescending((w) => w.Pinned).FirstOrDefault();
        if (want != null && want.Label.Length > 1) c.Want = char.ToLowerInvariant(want.Label[0]) + want.Label[1..];
        c.Fear = (me.Life?.Fears.FirstOrDefault()) switch
        {
            "alone" => "I'm scared of ending up alone.",
            "job" => "I keep worrying I'll lose my job.",
            "rejection" => "I hate being turned away. It stays with me.",
            "mess" => "A messy house makes me feel like I'm drowning.",
            "dark" => "I still don't like the dark. Silly, isn't it?",
            _ => null,
        };
        var cause = me.Life?.Shown.Where((m) => m.Value < 0 && !Secrets.Is(me, m)).OrderBy((m) => m.Value).FirstOrDefault()
            ?? me.Life?.Moodlets.Where((m) => m.Value < 0 && !Secrets.Is(me, m)).OrderBy((m) => m.Value).FirstOrDefault();
        if (cause != null && cause.Label.Length > 1)
        {
            c.Cause = cause.Label;
            c.Fill["lcause"] = char.ToLowerInvariant(cause.Label[0]) + cause.Label[1..];
        }
        var feeling = me.Life?.Feeling is { Strength: >= 0.3 } f ? f.Name : "content";
        c.Hungry = me.Needs.Hunger < 30;
        c.Tired = me.Needs.Energy < 25;
        c.Sad = feeling == "sad";
        c.Angry = feeling == "angry";
        c.Happy = feeling is "happy" or "cheerful";
        c.Romance = Life.RomanceOf(world, me.Id, them.Id);
        c.Feud = Life.FeudOf(world, me.Id, them.Id);
        var standing = me.Life?.Standing ?? 0;
        if (c.Place != null && standing >= 4) c.Fill["doingWell"] = "1";
        if (c.Place != null && standing <= -2) c.Fill["doingBadly"] = "1";
        if (me.Money >= 600) c.Fill["flush"] = "1";
        if (SocialModel.Feelings(world, me.Id, them.Id).Closeness >= 45) c.Fill["close"] = "1";
        if (them.Needs.Energy < 25) c.Fill["theyTired"] = "1";
        var home = world.Households.FirstOrDefault((h) => h.Id == them.HouseholdId);
        if (home != null && home.Name.Length > 0) c.Fill["household"] = home.Name;
        return c;
    }

    static string? Workplace(World world, Agent agent)
    {
        var job = Careers.JobNow(world, agent.Id);
        return job != null ? Workplaces.WorkSiteById(job.WorkplaceId)?.Name : null;
    }

    static Template[] Bank(Ctx c) => c.Topic.Id switch
    {
        "weather" => WEATHER,
        "work" => WORK,
        "hobby" => HOBBY,
        "event" => c.EventState == "on" ? EVENT_ON : EVENT_LATER,
        "gossip" => (c.Memory?.Slant ?? 0) < 0 ? GOSSIP_BAD : GOSSIP_GOOD,
        "memory" => MEMORY_EXTRA,
        "flirt" => FLIRT,
        "deep" => DEEP,
        "complain" => COMPLAIN,
        "joke" => JOKE,
        "tease" => c.Feud?.Length > 0 ? TEASE_FEUD : TEASE_FRIEND,
        _ => SMALL_TALK,
    };

    static string Fill(Ctx c, string text)
    {
        if (text.IndexOf('{') < 0) return text;
        string Hole(string key) => key switch
        {
            "them" => Life.First(c.Them),
            "me" => Life.First(c.Me),
            "place" => c.Place ?? "work",
            "theirplace" => c.TheirPlace ?? "work",
            "hobby" => c.Hobby ?? "books",
            "season" => c.Season,
            "weekday" => c.Weekday,
            "part" => c.Part,
            "celsius" => Math.Round(c.Celsius).ToString(System.Globalization.CultureInfo.InvariantCulture),
            "event" => c.Event ?? "the happening",
            "about" => c.About ?? "someone",
            "want" => c.Want ?? "change something",
            "fear" => c.Fear ?? "",
            "cause" => c.Cause ?? "",
            _ => c.Fill.TryGetValue(key, out var v) ? v : key,
        };
        var output = new System.Text.StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '{')
            {
                var close = text.IndexOf('}', i);
                if (close > i)
                {
                    output.Append(Hole(text[(i + 1)..close]));
                    i = close;
                    continue;
                }
            }
            output.Append(text[i]);
        }
        var said = output.ToString();
        return said.Length > 0 ? char.ToUpperInvariant(said[0]) + said[1..] : said;
    }

    static string PairKey(string a, string b) => string.CompareOrdinal(a, b) < 0 ? $"{a}|{b}" : $"{b}|{a}";

    /// <summary>The templates the pair heard lately (keys like "joke.7").</summary>
    public static IReadOnlyList<string> HeardLately(World world, string a, string b) =>
        world.Life?.Said != null && world.Life.Said.TryGetValue(PairKey(a, b), out var keys) ? keys : Array.Empty<string>();

    /// <summary>Note that a pair heard a template.</summary>
    public static void Heard(World world, string a, string b, string key)
    {
        if (world.Life == null || a == b) return;
        world.Life.Said ??= new OrderedMap<List<string>>();
        var pair = PairKey(a, b);
        if (!world.Life.Said.TryGetValue(pair, out var keys)) world.Life.Said[pair] = keys = new List<string>();
        keys.Remove(key);
        keys.Add(key);
        while (keys.Count > RECENT) keys.RemoveAt(0);
    }

    /// <summary>
    /// The line the speaker says on this topic, and its template key: a template that fits the moment and
    /// that the speaker and listener have not shared lately, picked by a hash of the pair, topic and beat.
    /// </summary>
    public static (string Line, string Key) Say(World world, Agent speaker, Agent listener, TopicOption topic, double salt)
    {
        if (topic.Id == "event" && SocialStories.EventWords(world, speaker, listener, topic, salt) is { } eventLine) return eventLine;
        var c = Context(world, speaker, listener, topic);
        var heard = HeardLately(world, speaker.Id, listener.Id);
        var candidates = new List<(string Key, string Text)>();
        if (topic.Id == "small_talk")
            foreach (var d in Disposition.Of(speaker))
            {
                candidates.Add(($"trait.{d.Id}.0", d.Line));
                candidates.Add(($"trait.{d.Id}.1", d.Aside));
            }
        if (topic.Id == "memory" && c.Memory != null)
        {
            if (SocialStories.Known(c.Memory.Kind))
            {
                var phrases = SocialStories.Recall(c.Memory, speaker);
                var index = (int)(Life.Hash(world, speaker.Id, c.Memory.Id ?? "", salt) * phrases.Length) % phrases.Length;
                return (phrases[index], $"memory.{c.Memory.Kind}.{index}");
            }
            foreach (var (text, i) in Remembering(c.Memory).Select((t, i) => (t, i))) candidates.Add(($"memory.{c.Memory.Kind}.{i}", text));
        }
        var bank = Bank(c);
        var prefix = topic.Id == "event" ? (c.EventState == "on" ? "event_on" : "event") : topic.Id == "gossip" ? ((c.Memory?.Slant ?? 0) < 0 ? "gossip_bad" : "gossip_good") : topic.Id == "tease" && c.Feud?.Length > 0 ? "tease_feud" : topic.Id;
        for (var i = 0; i < bank.Length; i++)
        {
            if (bank[i].When != null && !bank[i].When!(c)) continue;
            candidates.Add(($"{prefix}.{i}", bank[i].Text));
        }
        // The complaints that say what is actually wrong come first when they fit.
        if (topic.Id == "complain" && (c.Hungry || c.Tired) && Life.Hash(world, speaker.Id, "need-first", salt) < 0.5)
            candidates = candidates.Where((x) => x.Text.Contains("starving") || x.Text.Contains("eat") || x.Text.Contains("tired") || x.Text.Contains("sleep")).DefaultIfEmpty(candidates[0]).ToList();
        var fresh = candidates.Where((x) => !heard.Contains(x.Key)).ToList();
        var pool = fresh.Count > 0 ? fresh : candidates;
        if (fresh.Count == 0 && heard.Count > 0)
        {
            // All heard lately: the one heard longest ago.
            var oldest = pool.OrderBy((x) => { var at = IndexOf(heard, x.Key); return at < 0 ? -1 : at; }).First();
            return (Fill(c, oldest.Text), oldest.Key);
        }
        var pick = pool[(int)Math.Floor(Life.Hash(world, speaker.Id + listener.Id + topic.Id, "line", salt) * pool.Count) % pool.Count];
        return (Fill(c, pick.Text), pick.Key);
    }

    static int IndexOf(IReadOnlyList<string> list, string key)
    {
        for (var i = 0; i < list.Count; i++) if (list[i] == key) return i;
        return -1;
    }

    /// <summary>A shared memory as said: "Remember the bonfire?", and other ways to bring it up.</summary>
    static List<string> Remembering(Memory memory)
    {
        var text = memory.Text;
        var list = new List<string>();
        string? what = null;
        if (text.StartsWith("Went to ", StringComparison.Ordinal))
        {
            var rest = text["Went to ".Length..];
            var with = rest.IndexOf(" with ", StringComparison.Ordinal);
            what = with > 0 ? rest[..with] : rest;
        }
        else if (text.StartsWith("Had people round for ", StringComparison.Ordinal)) what = text["Had people round for ".Length..];
        if (what != null)
        {
            list.Add($"Remember {what}?");
            list.Add($"I still think about {what}.");
            list.Add($"{char.ToUpperInvariant(what[0])}{what[1..]} was something, wasn't it?");
            return list;
        }
        list.AddRange(memory.Kind switch
        {
            "meal" or "cooked" => new[] { "Remember that meal we had?", "I still dream about that dinner.", "We should cook together again." },
            "good_talk" or "confided" => new[] { "I keep thinking about our talk.", "That chat we had really helped.", "You listened, the other day. Thank you." },
            "first_kiss" => new[] { "Remember our first kiss?", "I think about that kiss, you know.", "Who'd have thought, that night?" },
            "gift" => new[] { "I still have that gift.", "I use that present every day.", "That gift was so thoughtful." },
            "friends" => new[] { "Glad we're friends, you know.", "Remember when we hardly knew each other?", "We've come a long way, us two." },
            "kind" => new[] { "You were so kind the other day.", "I haven't forgotten what you did for me.", "That was good of you, the other day." },
            "together" => new[] { "Still can't believe we're together.", "Best thing I ever did, saying yes.", "Remember when we made it official?" },
            "moved_in" => new[] { "Remember moving all those boxes?", "Home feels like home with you." },
            "kept_promise" => new[] { "You kept your word. I won't forget it.", "You came through for me." },
            "home_admired" => new[] { "Your place looked lovely, that time.", "I still think about your new rooms." },
            _ => new[] { "Remember that?", "Good times, weren't they?", "We should do that again sometime." },
        });
        return list;
    }

    /// <summary>What a listener says back, for the bubble: varied by topic, kind and a hash of the beat.</summary>
    public static string React(World world, Agent listener, string topic, string kind, double salt)
    {
        var bank = kind == "lands"
            ? REACT[topic switch
            {
                "joke" or "tease" => "lands:funny",
                "flirt" => "lands:flirt",
                "deep" or "memory" => "lands:warm",
                "gossip" or "event" => "lands:news",
                _ => "lands:plain",
            }]
            : REACT.TryGetValue(kind, out var found) ? found : REACT["flat"];
        return bank[(int)Math.Floor(Life.Hash(world, listener.Id + topic, "react", salt) * bank.Length) % bank.Length];
    }

    /// <summary>How many templates a topic has in all (for tests and tuning).</summary>
    public static int BankSize(string topic) => topic switch
    {
        "weather" => WEATHER.Length,
        "work" => WORK.Length,
        "hobby" => HOBBY.Length,
        "event" => EVENT_ON.Length + EVENT_LATER.Length,
        "gossip" => GOSSIP_BAD.Length + GOSSIP_GOOD.Length,
        "flirt" => FLIRT.Length,
        "deep" => DEEP.Length,
        "complain" => COMPLAIN.Length,
        "joke" => JOKE.Length,
        "tease" => TEASE_FRIEND.Length + TEASE_FEUD.Length,
        "memory" => MEMORY_EXTRA.Length,
        _ => SMALL_TALK.Length,
    };
}
