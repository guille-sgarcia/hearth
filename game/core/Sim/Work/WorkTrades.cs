using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

// What comes up at each of the ten workplaces, out of its own trade and its own two people: the one who runs it ({B})
// and the one who works beside you ({M}). Some of it comes back, days later.
public static partial class WorkMoments
{
    /// <summary>What an answer does: to the boss, the crew, the day's work (a share of it), their rest, the purse, and the trade's own skill.</summary>
    sealed record Gain(double Boss = 0, double Crew = 0, double Day = 0, double Tire = 0, double Marks = 0, double Skill = 0, double Fun = 0)
    {
        public string? Mood { get; init; }
        public double Felt { get; init; }
    }

    /// <summary>What comes of it later: when, how likely, what is said, what it does, and what they remember of it. <c>Else</c> is the other way it may fall.</summary>
    sealed record Echo(double From, double To, string Line, Gain Gain, string Memory, double Slant, double Chance = 1, Echo? Else = null);

    static Gain G(double boss = 0, double crew = 0, double day = 0, double tire = 0, double marks = 0, double skill = 0, double fun = 0) => new(boss, crew, day, tire, marks, skill, fun);

    static string Say(string text, string careerId, Agent? agent = null)
    {
        var crew = Careers.CrewOf(careerId)!;
        var said = text.Replace("{B}", crew.Boss, StringComparison.Ordinal).Replace("{M}", crew.Mate, StringComparison.Ordinal);
        return agent == null ? said : said.Replace("{me}", Life.First(agent), StringComparison.Ordinal);
    }

    static void Take(World w, Agent a, WorkBook b, string careerId, Gain gain)
    {
        if (gain.Boss != 0) Boss(b, gain.Boss);
        if (gain.Crew != 0) Crew(b, gain.Crew);
        if (gain.Day != 0 && b.At != null) DayGoes(b, gain.Day);
        if (gain.Tire != 0) Tire(a, gain.Tire);
        if (gain.Fun != 0 && a.Motives is { } side) side.Fun = Needs.ClampNeed(side.Fun + gain.Fun);
        if (gain.Marks > 0) { Link.DepositWage(w, a, gain.Marks); Feedback.Money(w, a.Id, gain.Marks, "At work"); }
        else if (gain.Marks < 0) Link.SpendPurse(w, a, -gain.Marks, a.HomeChunkId, "work");
        if (gain.Skill > 0 && Careers.CrewOf(careerId) is { } crew && Skills.Practice(a, crew.Main, gain.Skill)) LiveOffers.LevelUp(w, a, crew.Main);
        if (gain.Mood != null) Life.AddMoodlet(w, a, "work-turn", gain.Mood, gain.Felt, gain.Felt >= 0 ? "happy" : "tense", 720);
    }

    /// <summary>One way of taking it that simply happens.</summary>
    static Answer Way(string careerId, string label, string hint, string line, Gain gain, Echo? later = null) =>
        new(label, hint, (w, a, b) => { Take(w, a, b, careerId, gain); return Say(line, careerId, a); }) { Later = later };

    /// <summary>One way that may go right or wrong, by luck and the trade's skill (or talking, or strength).</summary>
    static Answer Try(string careerId, string label, string hint, double chance, string won, Gain good, string lost, Gain bad, Echo? later = null, string? by = null) =>
        new(label, hint, (w, a, b) =>
        {
            var ok = Roll(w, a, "try-" + label, chance + Skills.Level(a, by ?? Careers.CrewOf(careerId)!.Main) * 0.13);
            went = ok;
            Take(w, a, b, careerId, ok ? good : bad);
            return Say(ok ? won : lost, careerId, a);
        }) { Later = later };

    static Moment Trade(string careerId, string id, string text, Answer first, Answer second, Func<Agent, bool> takesFirst, Func<World, Agent, WorkBook, bool>? fits = null, double weight = 1) =>
        new($"{careerId}.{id}", weight, fits ?? ((_, _, _) => true), (_, _, me) => Say(text, careerId).Replace("{me}", me, StringComparison.Ordinal), first, second, (_, a) => takesFirst(a)) { At = careerId };

    /// <summary>What an answer costs and brings, with the names of the place in it.</summary>
    static string Hint(string careerId, string text) => Say(text, careerId);

    static Moment[] Bakery()
    {
        const string C = "bakery";
        return new[]
        {
            Trade(C, "starter", "The starter has not risen. {M} swears it was fed. {B} will be down in an hour, and has had that starter longer than {B} has had {M}.",
                Way(C, "Feed the starter and wait", Hint(C, "The bread will be late. {B} will like it done properly"), "The first loaves went out at eight, and were worth it", G(boss: 4, day: -0.05, skill: 2),
                    new(2, 4, "{B} says the starter has never been livelier, and has told {me} its name, which is not told to everybody", G(boss: 9), "{B} told me the name of the starter", 0.5)),
                Try(C, "Use yeast from the tin instead", Hint(C, "The bread is on time, unless {B} tastes the difference"), 0.4, "Nobody noticed but {M}, who ate two rolls and said nothing", G(boss: 2, crew: 6, day: 0.04), "{B} bit into one, and put it down, and looked at the tin", G(boss: -10, day: -0.04)),
                (a) => Dil(a) > 0.45),
            Trade(C, "burnt", "Forty rolls have caught at the bottom. {M} was at the back door talking to the ferry boy, and is now the colour of the flour.",
                Way(C, "Take the blame off Pim: say the oven ran too hot", Hint(C, "{M} will be grateful. {B} will be a little annoyed with you"), "The oven has been blamed. {M} has been up the chimney of it with a brush, by way of thanks", G(boss: -4, crew: 13),
                    new(2, 4, "{M} came in an hour early all week and did {me}'s trays as well, and never said what for", G(crew: 8, tire: -10), "{M} did my trays for me", 0.5)),
                Way(C, "Tell Odile it was Pim's tray", Hint(C, "{B} will respect it. {M} will not"), "{B} said nothing to {M} until noon, and then said all of it", G(boss: 5, crew: -12)),
                (a) => Soc(a) > 0.42),
            Trade(C, "wedding", "A cake for a wedding on the Green: three tiers, by tomorrow. {B} has a bad wrist, and is looking at {M}, and then, longer, at {me}.",
                Try(C, "Bake the wedding cake yourself", Hint(C, "Hard work, and extra pay if it goes well"), 0.4, "Three tiers, and level. {B} walked round it twice, and found one thing, and it was small", G(boss: 12, tire: 12, skill: 5, marks: 8), "It leaned. {B} turned it so that it leaned toward the bride", G(boss: -3, tire: 14, skill: 5),
                    new(3, 5, "Two people have stopped {me} on the lane to talk about the cake. One of them wept", G(boss: 5) with { Mood = "They are still talking about the cake", Felt = 6 }, "People stopped me about the cake", 0.55)),
                Way(C, "Let Pim bake it, and help", Hint(C, "Easier, and good for the two of you"), "{M} did the roses. They are very nearly roses", G(crew: 7, boss: -1, tire: 4)),
                (a) => Dil(a) > 0.5, (w, a, b) => Skills.Level(a, "cooking") >= 1),
            Trade(C, "flour", "The flour has come in short again: nineteen sacks, and a slip that says twenty. The carter is in a hurry. {M} has already signed one corner of it.",
                Way(C, "Make the carter count the sacks", Hint(C, "It takes time, and {B} will like it"), "Nineteen. He found the twentieth under a tarpaulin, and was amazed", G(boss: 8, day: -0.03),
                    new(4, 6, "The flour came with twenty-one sacks. {B} has written the date on the wall, and {me}'s name by it", G(boss: 6), "The carter counts his sacks out loud now", 0.4)),
                Way(C, "Sign for twenty sacks", Hint(C, "Quick, but {B} may count them later"), "Signed for. {B} counted them at closing, and then counted {M}, and then them", G(boss: -5, crew: 2, day: 0.02)),
                (a) => Dil(a) > 0.45),
            Trade(C, "hungry", "There is somebody at the back door who has been smelling the bread since five and has not got the price of it. {B} is in the front. {M} is looking at the ceiling.",
                Way(C, "Give them yesterday's loaf", Hint(C, "A kindness, and {B} may not like it"), "It went under a coat, still a little warm. It was not, now that they think of it, yesterday's", G(crew: 5, boss: -2) with { Mood = "A loaf under a coat", Felt = 5 },
                    new(4, 7, "A crate of herring was left at the bakery's back door, for \"the one who was up early\". {B} has looked at {me}, and at the herring, and cooked it for everybody", G(boss: 7, crew: 7), "Herring, for a loaf", 0.65)),
                Way(C, "Send them to the front, to pay", Hint(C, "Those are the rules, and you may feel bad about it"), "They did not go round to the front", G(boss: 1) with { Mood = "They did not go round to the front", Felt = -4 }),
                (a) => Soc(a) + Dil(a) * 0.3 > 0.5),
            Trade(C, "recipe", "{B} has left the seed-cake card out on the bench, face up. In eleven years nobody has seen both sides of it. {M} has gone very quiet.",
                Way(C, "Put the card away without reading it", Hint(C, "{B} will trust you more. {M} wanted to look"), "They put the card back in the tin without looking, and {M} has not forgiven it", G(boss: 6, crew: -3),
                    new(3, 6, "{B} took down the seed-cake card, and read the back of it aloud to {me}, once, at an ordinary speed", G(boss: 8, skill: 8), "The back of the seed-cake card", 0.6)),
                Way(C, "Read the secret recipe", Hint(C, "You will learn something, unless {B} comes in"), "It says caraway. Then it says something else. Then {B} was in the doorway", G(boss: -9, crew: 6, skill: 6)),
                (a) => Dil(a) > 0.5),
        };
    }

    static Moment[] Harbor()
    {
        const string C = "harbor-clerk";
        return new[]
        {
            Trade(C, "blot", "{M} has upset the ink over Tuesday. All of Tuesday: nine boats and their dues. {B} will want the page by four.",
                Way(C, "Write the whole page out again", Hint(C, "Two hours' extra work, and it saves {M}"), "Tuesday is as good as new, and rather easier to read", G(crew: 12, tire: 7, skill: 3),
                    new(2, 5, "{M} has found the box of slips from the bad winter and put them in order, all of them, because {me} had once said they wanted doing", G(crew: 6, boss: 5), "{M} put the slips in order for me", 0.45)),
                Way(C, "Show Berrin the spoiled page", Hint(C, "Honest, and {M} will not thank you"), "{B} held it to the light and said it looked like the estuary", G(boss: 2, crew: -9)),
                (a) => Soc(a) > 0.42),
            Trade(C, "barge", "A bargeman wants his dues put down as gravel. It is tea. He has set a small packet of gravel on the desk, and it smells wonderful. {M} is studying the tide table.",
                Way(C, "Write down tea", Hint(C, "Honest, and {B} will like it"), "Tea, at the tea rate. He took it well, and took the packet", G(boss: 9),
                    new(3, 6, "The revenue man came, unannounced, about the tea. {B} opened the ledger at {me}'s page, and turned it round, and folded both arms", G(boss: 12, marks: 6), "The ledger was right, and they checked", 0.6)),
                Way(C, "Write down gravel", Hint(C, "You are paid for it, and may be found out"), "Gravel. {M} brewed some at eleven", G(crew: 5, marks: 5, fun: 6),
                    new(3, 6, "The revenue man put his nose to the ledger and asked {me} what sort of gravel comes in chests. {B} is waiting to hear, too", G(boss: -18, crew: -3) with { Mood = "It smelled of tea", Felt = -7 }, "{B} knows about the gravel", -0.65, 0.55, new(3, 6, "The bargeman waved to {me} from the water. It was a very particular wave", G() with { Mood = "He waved", Felt = -3 }, "A bargeman thinks we are friends", -0.25))),
                (a) => Dil(a) > 0.38),
            Trade(C, "tides", "The new tide table has high water at two. {M} says two. The harbour steps, which are under it, say about half past twelve.",
                Way(C, "Run down and turn the boats round", Hint(C, "Tiring, and it may save the boats"), "They got the last one off the sill with a boathook and a good deal of shouting", G(boss: 10, tire: 10, day: -0.02),
                    new(2, 4, "The skipper of the last boat has sent {me} a crab, alive, with his regards. {B} has it in the fire bucket, and is calling it the auditor", G(crew: 5, boss: 4, fun: 8), "A crab, with regards", 0.5)),
                Way(C, "Send up to ask {B}".Replace("{B}", "Berrin"), Hint(C, "By the rules, but it takes time you may not have"), "{B} came down, looked at the water, looked at the table, and took off a shoe", G(boss: -3, day: -0.02)),
                (a) => Dil(a) > 0.4),
            Trade(C, "lost letter", "There is a letter in the unclaimed box for somebody who left the lane nine years ago. The ferry stamp on it is from yesterday. {M} wants to steam it.",
                Way(C, "Find out where the letter should go", Hint(C, "It takes your lunch hour, and may mean a lot to somebody"), "It took the lunch hour and four old ledgers: a street across the water, and a number", G(day: -0.02, skill: 3),
                    new(5, 8, "An answer has come to the harbour, for \"the clerk who sent it on\". There is a photograph in it. {B} read it standing up, and has put it on the wall by {me}'s hook", G(boss: 10, crew: 6) with { Mood = "It found them", Felt = 9 }, "The letter found them, after nine years", 0.75)),
                Way(C, "Put the letter back in the box", Hint(C, "No extra work, and nobody finds out"), "{M} says it was probably only a bill", G(day: 0.02, crew: -1)),
                (a) => Soc(a) * 0.5 + Dil(a) * 0.5 > 0.45),
            Trade(C, "queue", "Eleven people at the desk, one pen, and {B} has shut the inner door, which means a headache. {M} is counting out change very, very slowly.",
                Try(C, "Serve two people at a time", Hint(C, "Fast, if you do not mix them up"), 0.42, "All eleven gone by ten, and one of them whistling", G(boss: 9, tire: 7, crew: 3), "Two of them were given each other's boats", G(boss: -6, tire: 8), by: "charisma"),
                Way(C, "Serve them one at a time", Hint(C, "Slow and safe"), "It took till noon, and nobody could say it was wrong", G(boss: 2, day: -0.02, tire: 3)),
                (a) => Soc(a) > 0.5),
            Trade(C, "fog bell", "Fog, sudden, right down to the bollards, and the bell-rope has parted. There is one boat out. {M} has gone up to look at the rope, and shouted down that it is a short rope now.",
                Way(C, "Climb up and strike the bell by hand", Hint(C, "Three cold hours, and it may bring the boat in"), "They hit the bell every minute for three hours. The boat came in on it like a dog to a whistle", G(boss: 11, crew: 6, tire: 16) with { Mood = "Still hearing the bell", Felt = 4 },
                    new(3, 6, "Somebody has hung a new rope on the harbour bell, plaited, with a knot in it at just the height of {me}'s hand. Nobody at the desk will own to it", G(crew: 7, boss: 3), "A new rope on the bell, at my height", 0.7)),
                Way(C, "Light the lamps along the wall", Hint(C, "Less tiring, and it may be enough"), "Nineteen lamps. The boat came in, slowly, asking which of them was the harbour", G(boss: 5, tire: 7, crew: 2)),
                (a) => Dil(a) > 0.42, (w, _, _) => Weathers.WeatherOf(w).Kind == "fog"),
        };
    }

    static Moment[] Press()
    {
        const string C = "print-shop";
        return new[]
        {
            Trade(C, "misprint", "Four hundred handbills for the market, dry and stacked, and every one of them says \"Harvest Marker\". {M} set it. {B} is putting on a coat to deliver them.",
                Way(C, "Tell Lorne about the misprint now", Hint(C, "A long evening's work for everybody, and {B} will respect it"), "{B} took off the coat. They were at it until the lamps were lit, all three", G(boss: 8, tire: 11, crew: -2, skill: 3)),
                Try(C, "Say nothing about the misprint", Hint(C, "No extra work, unless somebody notices"), 0.45, "Nobody has mentioned it. {M} has stopped breathing through a handkerchief", G(crew: 8), "The very first person read it aloud, to a crowd", G(boss: -12, crew: 2),
                    new(3, 5, "The Harvest Marker is what everyone calls it now. {B} has had to print it that way on purpose, and has charged for it", G(boss: 6, marks: 4, fun: 6), "The Harvest Marker", 0.35)),
                (a) => Dil(a) > 0.45),
            Trade(C, "poem", "A shy person wants twelve copies of a poem, and has the money in coppers. It rhymes \"harbour\" with \"barber\". {M} is behind the paper stacks, shaking.",
                Way(C, "Print the poem in the best type", Hint(C, "It takes longer, and makes somebody happy"), "Twelve copies, on the laid paper, with a border. The shy person could not speak", G(boss: 2, skill: 4, day: -0.02) with { Mood = "Twelve copies, with a border", Felt = 5 },
                    new(5, 8, "The poem was read out at somebody's supper, and there has been a run on poems. {B} has six on the hook, and all of them have asked for {me}", G(boss: 10, marks: 6), "Six more poems on the hook", 0.55)),
                Way(C, "Suggest a better rhyme", Hint(C, "A better poem, and perhaps a hurt poet"), "It scans now. The shy person said thank you, and looked at it as if at a dog that had been washed", G(boss: 1, skill: 3)),
                (a) => Soc(a) > 0.4),
            Trade(C, "ribbon", "The press has begun to say \"tock\" where it used to say \"tick\". {B} is out. {M} is for hitting it.",
                Try(C, "Open the press and look inside", Hint(C, "It may mend the press, or make it worse"), 0.4, "A hairpin. Nobody at the press has worn one since {B}'s mother", G(boss: 9, skill: 2, crew: 5), "There were eleven screws, and now there are ten, and it says \"tack\"", G(boss: -9, day: -0.06), by: "handiness"),
                Way(C, "Let Wes hit the press", Hint(C, "Quick. It may work, or break something"), "\"Tick,\" said the press. {M} bowed", G(crew: 7),
                    new(2, 4, "The press has stopped altogether, in the middle of a funeral card. {B} has found a dent the shape of a mallet, and is asking {me} about it kindly", G(boss: -9, crew: 3), "{B} found the dent", -0.4, 0.5, new(2, 4, "The press still says \"tick\". {M} has offered to have a look at the clock", G(crew: 4, fun: 4), "{M} can mend anything with a mallet", 0.3))),
                (a) => Dil(a) > 0.45),
            Trade(C, "slander", "Good money, in advance, for fifty sheets about a neighbour. It is all lies, or most of it. {M} has weighed the money in one hand. {B} says it is up to whoever sets it.",
                Way(C, "Refuse the job, and hand back the money", Hint(C, "Honest, and it costs the shop an order"), "They pushed the money back over the counter with one finger", G(boss: 5, crew: 2) with { Mood = "Pushed it back with one finger", Felt = 5 },
                    new(3, 6, "The neighbour has heard who would not print it. There was a ham at the shop door, with a label on it for {me}, set, rather badly, in capitals", G(crew: 6, boss: 5), "A ham, for not printing something", 0.65)),
                Way(C, "Print the lies, in small type", Hint(C, "The shop is paid, and you may regret it"), "Fifty sheets, in six point, in a pale ink", G(marks: 9, boss: -1) with { Mood = "In a pale ink", Felt = -4 },
                    new(3, 6, "The sheets are all along the lane, and the name at the foot of them is the shop's. {B} has taken the sign in to be cleaned until it is over", G(boss: -10, crew: -5), "Our name was at the foot of it", -0.6)),
                (a) => Dil(a) + Soc(a) > 0.7),
            Trade(C, "apprentice", "{M} has set the whole front page mirror-fashion, by feel, without the stick, and faster than {me} could, and has not noticed that this is unusual.",
                Way(C, "Tell Lorne how good the page is", Hint(C, "Good for the learner. {M} may be jealous"), "{B} came and looked for a long time, and gave {M} the front page to keep", G(crew: 13, boss: 3),
                    new(4, 7, "{M} has been written about in the trade paper, and has named {me}, and spelled it right, backwards", G(crew: 9, boss: 6) with { Mood = "In the trade paper", Felt = 6 }, "{M} thanked me in the trade paper", 0.6)),
                Way(C, "Tell Wes to do it the usual way", Hint(C, "Everybody learns it the proper way"), "{M} used the stick. The page took until three", G(crew: -9, boss: 1)),
                (a) => Soc(a) > 0.4),
            Trade(C, "late news", "The page is locked and inked, and somebody has run in with news: a boat, overdue, seen off the point, all well. {B} looks at the clock. {M} looks at the page.",
                Way(C, "Open the page and add the news", Hint(C, "An hour's work, and the news is in on time"), "One line, at the foot, a little crooked. People read that first", G(boss: 6, tire: 7, skill: 3, day: -0.02),
                    new(1, 3, "One of the crew's mothers has cut the line out of the paper and had it framed. {B} has offered her a straight one, and been refused", G(boss: 5) with { Mood = "One crooked line", Felt = 7 }, "My crooked line is in a frame", 0.6)),
                Way(C, "Leave the news until tomorrow", Hint(C, "No rush, and the news comes a day late"), "It kept. Everybody had heard by breakfast, from everybody else", G(day: 0.03, boss: -2)),
                (a) => Dil(a) * 0.5 + Soc(a) * 0.5 > 0.42),
        };
    }

    static Moment[] Stall()
    {
        const string C = "stall-keeper";
        return new[]
        {
            Trade(C, "cheese", "{B} has bought a cheese. It was cheap. {M} has put it at the downwind end, and customers are approaching the stall in a curve.",
                Try(C, "Sell the cheese as a rarity", Hint(C, "It may sell well, or be brought back"), 0.4, "Gone by noon, to a man with a cold, who has asked when there will be more", G(boss: 12, marks: 5, skill: 2), "A dog took it, and brought it back", G(boss: -4, crew: 5),
                    new(3, 5, "{B} has bought four more of the cheese, on the strength of {me}, and {M} is standing well back", G(boss: 4, crew: -3, fun: 4), "Four more of the cheese", 0.2)),
                Way(C, "Bury the cheese", Hint(C, "No money for it, and no trouble either"), "{M} said a few words", G(crew: 9, boss: -5, tire: 4)),
                (a) => Soc(a) > 0.48),
            Trade(C, "weights", "The pound weight has been weighing fourteen ounces. {M} found it out. {B} says it has always been that one, and looks honestly surprised.",
                Way(C, "Give a little extra until there is a new weight", Hint(C, "Fair to customers, and it costs the stall a little"), "Every customer went off with more than they paid for, and one came back to say so", G(boss: -2, skill: 3),
                    new(4, 6, "Word has gone round that you get full measure at the stall now. There was a queue. {B} asked it what it was for, and it said {me}", G(boss: 13, marks: 5), "Full measure, and a queue", 0.6)),
                Way(C, "Hide the false weight, and say nothing", Hint(C, "It costs nothing, until the inspector is back"), "The weight is under the turnips, and nobody has asked for it", G(boss: 2) with { Mood = "Fourteen ounces", Felt = -3 },
                    new(4, 7, "The inspector of weights has been to the stall with a small brass box. {B} has paid two marks and is not surprised at all, this time, but looking at {me}", G(boss: -8), "Fined for two ounces", -0.4)),
                (a) => Dil(a) > 0.42),
            Trade(C, "small thief", "A very small customer has put a very large plum down a very small shirt. {M} has seen. {B} has not. The plum shows.",
                Way(C, "Offer them a bag for the plum", Hint(C, "Kind, and they may remember it"), "They took the bag, and paid with a button, and it was a good button", G(crew: 5) with { Mood = "Paid with a button", Felt = 5 },
                    new(3, 6, "The small customer has come back to the stall with a mother and a second button, and an account has been opened", G(boss: 5, crew: 3, fun: 6), "An account, in buttons", 0.5)),
                Way(C, "Call Bram to deal with it", Hint(C, "{B} will deal with it, and not gently"), "{B} came round the stall with a face like thunder, bent down, and gave them another plum", G(boss: 1, crew: -4)),
                (a) => Soc(a) > 0.35),
            Trade(C, "rival", "Somebody has set up across the way with a striped awning, and carrots a penny under. {M} says the carrots are painted. {B} has not said anything since eight o'clock.",
                Try(C, "Shout louder than the new stall", Hint(C, "Tiring. It may win the customers back"), 0.42, "By three they had folded the awning. {B} bought everybody a pie", G(boss: 12, crew: 6, tire: 11, skill: 3), "They lost their voice by eleven, and the carrots by noon", G(boss: -3, tire: 13, skill: 2)),
                Way(C, "Go across and buy a carrot", Hint(C, "You learn what they are up to. {B} may see you"), "It was a perfectly good carrot. They had quite a nice talk about awnings", G(boss: -4, skill: 3, fun: 5),
                    new(3, 6, "The striped awning has come to an arrangement: carrots there, onions here, and {me} to settle any quarrel. {B} says it was all {B}'s idea", G(boss: 11), "Peace with the striped awning", 0.55)),
                (a) => Soc(a) > 0.55),
            Trade(C, "tab", "Old Nettie's tab is past counting, and she has asked for eggs. {M} has the box open. {B} said, only this morning, no more tabs, and said it loudly, for courage.",
                Way(C, "Give her the eggs on the tab", Hint(C, "Kind, and {B} loses the money"), "Six eggs. {M} has started a different book", G(crew: 7, boss: -4),
                    new(5, 8, "Old Nettie has paid. All of it, out of a stocking, in coin that has not been struck for thirty years. {B} had to sit down. She asked for a receipt from {me}, by name", G(boss: 14, marks: 6), "Old Nettie paid, out of a stocking", 0.65)),
                Way(C, "Tell her there are no more tabs", Hint(C, "{B} gets the money, and it will be unpleasant"), "She said she quite understood. {B} went after her down the lane with the eggs", G(boss: -2, crew: -5) with { Mood = "She quite understood", Felt = -5 }),
                (a) => Soc(a) > 0.36),
            Trade(C, "early frost", "Frost on the shutters, and everything green has gone like glass. {M} is for throwing it out. {B} is for a lie-down.",
                Way(C, "Make soup of it, and sell the soup", Hint(C, "A lot of work, and it may make money"), "Gone by one o'clock. People were asking what was in it, and it was everything", G(boss: 11, marks: 7, tire: 10, crew: 4),
                    new(3, 6, "There is to be soup at the stall on frosty days, by demand. {B} has painted a sign for it, and spelled it with an e, after {me}'s", G(boss: 5, crew: 4), "Soupe", 0.45)),
                Way(C, "Sell it cheaper, and say why", Hint(C, "Less money, and customers will trust you"), "They sold about half, to people who liked the sign", G(boss: 3, skill: 3)),
                (a) => Dil(a) > 0.42, (w, a, b) => Seasons.TemperatureOf(w) < 6),
        };
    }

    static Moment[] Ferry()
    {
        const string C = "ferry";
        return new[]
        {
            Trade(C, "overfull", "Fourteen on the landing, and the boat is for twelve. The last two are holding hands and a cake. {M} says it is a light cake. {B} is at the pole, not turning round.",
                Way(C, "Take twelve, and come back for the other two", Hint(C, "Safe, and it means an extra crossing"), "They went over by themselves, in state, with the cake on a coil of rope", G(boss: 7, tire: 10),
                    new(3, 6, "The two with the cake have named a rowing boat after {me}. {B} has been to see it, and says that it floats", G(boss: 4, crew: 4) with { Mood = "There is a boat with my name on", Felt = 7 }, "A rowing boat named after me", 0.65)),
                Try(C, "Take all fourteen at once", Hint(C, "Quicker, if nothing goes wrong"), 0.45, "Nobody breathed until the far side. The cake was shared out", G(crew: 8, fun: 6), "They shipped water at the bend, and {B} turned round", G(boss: -13, crew: 2) with { Mood = "{B} turned round".Replace("{B}", "Hask"), Felt = -5 }, by: "fitness"),
                (a) => Dil(a) > 0.42),
            Trade(C, "current", "The river has come up brown in the night, with a tree in it. There is a doctor's bag on the landing, and somebody attached to it. {B} looks at the tree. {M} looks at {B}.",
                Try(C, "Take the doctor over", Hint(C, "Risky. The doctor may be in time"), 0.42, "They let the tree go by, like a lady at a door, and put the doctor ashore dry", G(boss: 13, crew: 9, tire: 14, skill: 4), "They got there, by way of the tree", G(boss: 1, crew: 5, tire: 20, skill: 4),
                    new(2, 5, "It was a boy. They have not called him after the ferry, but it was talked of, and {me} is to have the first slice at the christening", G(crew: 6, boss: 6) with { Mood = "Got the doctor over", Felt = 9 }, "Got the doctor across, and it was a boy", 0.8), "fitness"),
                Way(C, "Wait until the river goes down", Hint(C, "Safe, but it could take an hour or two"), "{B} nodded. The doctor walked up and down. It was an hour and forty minutes", G(boss: 3, crew: -2) with { Mood = "An hour and forty minutes", Felt = -3 }),
                (a) => Dil(a) > 0.5, (w, a, b) => Weathers.WeatherOf(w).Wet, 1.3),
            Trade(C, "hat", "A passenger's hat is in the river. It is a very good hat, and it is making better time than {me} is. {M} has started to laugh, and cannot stop.",
                Way(C, "Jump in after the hat", Hint(C, "You get soaked, and make somebody happy"), "They came up with the hat on. {M} had to be sat down", G(crew: 11, tire: 9, fun: 10, boss: -1),
                    new(4, 7, "The owner of the hat turns out to own the far landing. The far landing is to have a roof, and a bench, and {me} was asked what colour", G(boss: 14), "A bench on the far side, for a hat", 0.6)),
                Way(C, "Write down whose hat it is", Hint(C, "You stay dry, and it may still turn up"), "Written down. {B} has pinned it up over the kettle", G(boss: 4, crew: 3)),
                (a) => Fun(a) > 0.5),
            Trade(C, "secrets", "People will say anything on a ferry; they look at the water and out it comes. Two of them have just said something about a neighbour, and {M} has heard it too, and is bursting.",
                Way(C, "Keep it to yourself", Hint(C, "The passengers will trust you. {M} will be disappointed"), "{M} went and told it to the horse", G(boss: 6, crew: -2),
                    new(3, 6, "One of the passengers has thanked {me} for not hearing something. {B} says that is the whole of the job, and the rowing is extra", G(boss: 10) with { Mood = "Did not hear a thing", Felt = 4 }, "Thanked for not hearing something", 0.45)),
                Way(C, "Gossip about it with Jory", Hint(C, "Fun with {M}, and it may get out"), "It was better with both halves", G(crew: 10, fun: 10, day: -0.02),
                    new(2, 5, "It has got about, and it has \"ferry\" written all over it. {B} rowed the whole of the last crossing without a word, facing {me}", G(boss: -12, crew: 2), "{B} rowed facing me", -0.45)),
                (a) => Dil(a) > Fun(a)),
            Trade(C, "goat", "The fare is a goat's, and the goat is travelling alone. There is a label on it. {B} says a label is a ticket. {M} is on the wrong side of the goat.",
                Way(C, "Talk to the goat all the way over", Hint(C, "It may keep the goat calm"), "It ate the label, and then the timetable, and stepped ashore like a duchess", G(boss: 6, crew: 5, fun: 7)),
                Way(C, "Make Jory look after the goat", Hint(C, "Easier for you, and not for {M}"), "{M} went over backwards, twice, and the goat not at all", G(crew: -7, boss: 2, fun: 9),
                    new(3, 5, "{M} has put the goat's owner in touch with {me} about the goat's return journey. It is a Thursday goat, apparently", G(crew: 6, tire: 5, fun: 5), "I have Thursdays, with a goat", 0.3)),
                (a) => Soc(a) > 0.38),
            Trade(C, "rope", "The bow line is worn through to three strands. {B} said on Monday it would do. It is Thursday's rope now, and {M} is leaning on it.",
                Way(C, "Mend the rope in your dinner hour", Hint(C, "You lose your break, and the rope is safe"), "A good long splice. {M} leaned on it, and went on leaning", G(crew: 7, tire: 7, skill: 2),
                    new(3, 6, "It blew hard, and every line on the landing went but one. {B} has been showing people the splice", G(boss: 13, crew: 6), "Mine was the rope that held", 0.65)),
                Way(C, "Leave the worn rope as it is", Hint(C, "You keep your break. {B} may regret it"), "It did. It did all day", G(day: 0.03),
                    new(3, 6, "The line went, with nobody on it but a crate of hens, and they are halfway to the sea. {B} says, \"I said it would do.\" It is hard to know what to say to that", G(boss: -5, crew: -5), "Three strands, and I knew", -0.45, 0.6, new(3, 6, "{B} has replaced the bow line without a word, and has hung the old one, all three strands of it, over {me}'s hook", G(boss: -3), "The old rope, on my hook", -0.2))),
                (a) => Dil(a) > 0.45),
        };
    }

    static Moment[] Dyes()
    {
        const string C = "dye-works";
        return new[]
        {
            Trade(C, "wrong blue", "Eighty yards for the choir, and it was to be midnight. It has come out the blue of a very cheerful pond. {M} had the timings. {B} is on the stairs.",
                Try(C, "Dye the cloth again, darker", Hint(C, "It may save the cloth, or ruin it"), 0.42, "Midnight. A little deeper than midnight. About ten past", G(boss: 9, tire: 7, skill: 4), "Mud", G(boss: -11, tire: 7, skill: 3)),
                Way(C, "Show the choir the blue as it is", Hint(C, "They may come to like it, with no extra work"), "The altos cried out. They are having it made up as it is", G(boss: 6, crew: 7, skill: 1),
                    new(4, 7, "The choir has sung in the blue. {B} has had three orders for \"that pond\", and wants the timings from {M}, who cannot remember them, and from {me}, who can", G(boss: 11, marks: 5), "They call it Pond", 0.6)),
                (a) => Dil(a) > Soc(a)),
            Trade(C, "madder", "There is a new sack of madder, and half of it is brick dust. {M} rubbed some between two fingers and said a word. The merchant is a friend of {B}'s.",
                Way(C, "Tell Ilse the madder is half brick dust", Hint(C, "Honest, and {B} may lose a friend over it"), "{B} looked at the red on their fingers, and put on a hat, and went out", G(boss: 8, tire: 2),
                    new(2, 5, "{B} has a new merchant, and one friend fewer, and has said to {me} that it comes to a profit", G(boss: 6), "{B} is one friend down, and not sorry", 0.3)),
                Way(C, "Use twice as much madder, and say nothing", Hint(C, "No trouble today, but the colour may suffer"), "It is red. It is a sort of red", G(crew: 4, day: 0.02),
                    new(5, 8, "The red has begun to come off: on collars, on a dog, on a bishop. {B} has the last of the sack on the table, and is rubbing it between two fingers, looking at {me}", G(boss: -13, crew: -3), "It came off on a bishop", -0.55)),
                (a) => Dil(a) > 0.42),
            Trade(C, "hands", "{M}'s hands are cracked raw from the mordant, and {M} is hiding them in a jersey. {B} has not seen, because {M} is fast.",
                Way(C, "Take over the mordant vat yourself", Hint(C, "Hard on your hands, and {M} will be grateful"), "{M} stirred the yellow all day, which is only onions, and hummed", G(crew: 14, tire: 9),
                    new(3, 6, "{M} has knitted {me} a pair of gloves, in five yellows. The left has six fingers, in case", G(crew: 6) with { Mood = "Gloves, in five yellows", Felt = 7 }, "Gloves from {M}, in five yellows", 0.65)),
                Way(C, "Tell {B} to buy gloves".Replace("{B}", "Ilse"), Hint(C, "It costs {B} money, and everybody is safer"), "{B} said gloves, did they think it was a hospital, and came back with gloves", G(crew: 6, boss: -4)),
                (a) => Soc(a) > 0.45),
            Trade(C, "river", "The rinse water has turned the ditch crimson as far as the bridge, and there are people on the bridge. {B} says it will be clear by three. {M} says it was the ducks {M} was thinking of.",
                Way(C, "Bail the red water into the tank", Hint(C, "Hard work, and the river stays clean"), "It took till four. Somebody on the bridge clapped", G(tire: 14, crew: 6, boss: -1),
                    new(3, 5, "Things are growing in the ditch that nobody has seen there before. Petra has brought the school to look, and made {me} explain the tank", G(boss: 7, fun: 5) with { Mood = "Explained the tank", Felt = 5 }, "Explained the settling tank to eleven children", 0.45)),
                Way(C, "Leave the river to clear by itself", Hint(C, "No extra work, if nobody complains"), "It was clear by five. There are pink ducks", G(boss: 3),
                    new(2, 5, "There has been a letter about the ducks. {B} has read it out, and asked {me} for ideas, and has not liked any of them", G(boss: -5, crew: -3), "The matter of the ducks", -0.25)),
                (a) => Dil(a) + Neat(a) > 0.9),
            Trade(C, "secret", "A stranger at the gate, with clean nails and a long purse, would dearly love to know how {B} gets the green. {M} says nobody knows, and that is the point of it.",
                Way(C, "Lie, and say it is grass", Hint(C, "The secret is safe, if he believes you"), "He wrote it down. He has bought a field", G(crew: 9, fun: 10),
                    new(4, 7, "The stranger is back, with green trousers, and a grievance. {B} laughed until {B} had to hold the mangle, and has told {me} how the green is really done", G(boss: 12, skill: 8), "How the green is done", 0.65)),
                Way(C, "Sell him the secret for ten marks", Hint(C, "Ten marks for you, unless {B} finds out"), "He paid in new notes, and shook hands", G(marks: 10) with { Mood = "Ten new marks", Felt = -4 },
                    new(4, 7, "The green is in every window across the water, at half the price. {B} has turned out the vat and has not asked who. {B} has only looked round the room, once, and stopped at {me}", G(boss: -20, crew: -8), "The green was not mine to sell", -0.75)),
                (a) => Dil(a) + Soc(a) > 0.55),
            Trade(C, "own colour", "There is a vat over, at the end of the day, with a bit of everything in it. {B} says, not turning round, that somebody might as well see what they can do. {M} has moved back to give {me} room.",
                Try(C, "Stay late and dye something of your own", Hint(C, "A late evening, and you may make something new"), 0.45, "It is the colour of the sky just after the lamplighter has gone by. {B} has asked what went into it, and they do not entirely know", G(boss: 9, tire: 8, skill: 7, fun: 10), "It is brown. It is a very sincere brown", G(tire: 8, skill: 6, crew: 3),
                    new(4, 7, "{B} has hung a yard of {me}'s colour in the front window, with no price on it. People keep coming in to ask", G(boss: 8, marks: 6) with { Mood = "My colour, in the window", Felt = 8 }, "My colour is in the window", 0.7, 0.75, new(4, 7, "{M} has had a waistcoat made out of {me}'s brown, and wears it with great pride, and it is truly awful", G(crew: 7, fun: 6), "{M}'s brown waistcoat", 0.4))),
                Way(C, "Go home, and leave the vat", Hint(C, "You keep your evening"), "{M} tipped it away. It was, for a moment, going down the drain, extraordinary", G(tire: -5)),
                (a) => Fun(a) + Dil(a) > 0.8),
        };
    }

    static Moment[] Orchard()
    {
        const string C = "orchard";
        return new[]
        {
            Trade(C, "frost", "The sky is clear, and the glass is dropping, and the blossom is out. {B} is standing in the top row with a wet finger up. {M} has brought matches.",
                Way(C, "Keep fires burning all night", Hint(C, "A night without sleep, and the blossom may be saved"), "They walked the rows till five with their faces black, and the frost lay down in the ditch instead", G(boss: 11, crew: 8, tire: 24, skill: 4),
                    new(5, 9, "The top row has set. Every tree in it. {B} took {me} up to see, and did not say anything, and picked a leaf, and put it in a pocket", G(boss: 10) with { Mood = "The top row has set", Felt = 10 }, "The top row set, because we sat up", 0.8)),
                Way(C, "Go to bed, and hope", Hint(C, "You sleep, and the frost may kill the blossom"), "They lay and listened to nothing happening, which is what frost sounds like", G(tire: -4),
                    new(4, 7, "The top row is brown at the edges, and there are no bees in it. {B} has said that it cannot be helped, very evenly, to {me}, three times", G(boss: -9), "The top row went", -0.45, 0.55, new(4, 7, "It did not come, that night. {B} says it was luck, and looks at {me} as though they had spent it", G(boss: -2), "Slept through a frost that never came", -0.1))),
                (a) => Dil(a) > 0.42, (w, a, b) => Seasons.TemperatureOf(w) is > -2 and < 9 && Weathers.WeatherOf(w).Kind == "clear"),
            Trade(C, "ladder", "{M} is at the top of the long ladder, picking with both hands, and the third rung has just said something.",
                Way(C, "Hold the ladder, and talk Tam down", Hint(C, "Slow, and it may keep {M} from falling"), "{M} got down, and looked up, and sat on the grass for a bit", G(crew: 12, day: -0.02),
                    new(3, 5, "{M} has mended the ladder, and carved a very small M and the first letter of {me}'s name on the third rung", G(crew: 7), "There is a rung with our letters on", 0.6)),
                Way(C, "Call Corin to bring the other ladder", Hint(C, "Safer, if it comes in time"), "{B} came at a run with it. {M} was by then hanging from the tree, and still picking", G(boss: 2, crew: 3)),
                (a) => Soc(a) > 0.35),
            Trade(C, "bruised", "One basket in five is bruised, and the cart for the city is at the gate. {B} says the city cannot tell. {M} says the city can tell, it just doesn't say.",
                Way(C, "Take out every bruised one", Hint(C, "A lot of work, and nobody can complain"), "Four good baskets and a barrow of windfalls. The cart had things to say", G(boss: 3, tire: 8, skill: 3),
                    new(4, 7, "The city has written to say it will take all it can get, at a penny more, if it is sorted by the same hand. {B} has shown {me} the letter, holding it by the corner", G(boss: 14, marks: 6), "\"The same hand\" was mine", 0.65)),
                Way(C, "Put the good ones on top", Hint(C, "Quick, unless the buyer looks underneath"), "Off it went. It looked splendid, from above", G(boss: 4, day: 0.03),
                    new(4, 7, "A barrel has come back from the city, carriage unpaid. It is all the ones from underneath. {B} is reading the note aloud to the row {me} is in", G(boss: -9, marks: -3), "They sent back the ones from underneath", -0.45, 0.6, new(4, 7, "Nothing has come back from the city. {M} says that is what \"it just doesn't say\" means", G(crew: -4), "The city just doesn't say", -0.2))),
                (a) => Dil(a) > 0.44),
            Trade(C, "bees", "The bees have gone up in a body and settled on the clothes line, round {B}'s good trousers. {B} is in the other trousers. {M} can hear them from here.",
                Try(C, "Climb up and catch the bees in a basket", Hint(C, "You may be stung, or bring the bees home"), 0.45, "In they went, like water into a jug. One of them walked across their hand and was in no hurry", G(boss: 10, crew: 6, skill: 5), "They were stung nine times, and so were the trousers", G(boss: 2, tire: 12, crew: 5, skill: 4),
                    new(5, 8, "{B} has given {me} the first comb of the year, still warm, on a cabbage leaf. The bees, says {B}, asked for it to go there", G(boss: 6) with { Mood = "The first comb", Felt = 8 }, "The first comb of the year", 0.65)),
                Way(C, "Leave the bees until evening", Hint(C, "Safer for you, and the bees may be gone"), "They hung there all day, sounding like a distant argument", G(boss: -1),
                    new(1, 2, "The bees have moved into the pavilion clock. It is keeping better time, and {B} has asked {me} not to mention whose they are", G(boss: -4, fun: 6), "The bees are in the clock", 0.1)),
                (a) => Dil(a) > 0.44),
            Trade(C, "graft", "{B} has the last twig of a pear that grew behind the old mill, and wants it put on a new root, and {B}'s hands have begun to shake. {M} has looked carefully at something else.",
                Try(C, "Cut the graft yourself", Hint(C, "You learn from it. There is only one try"), 0.5, "It went in like a key. They bound it, and none of them breathed much", G(boss: 10, skill: 7), "It slipped, a very little. They bound it anyway", G(boss: 1, skill: 6),
                    new(8, 12, "There is a leaf on {B}'s pear. It is the size of a mouse's ear. {B} has fetched {me} out of bed to see it", G(boss: 15) with { Mood = "A leaf the size of a mouse's ear", Felt = 10 }, "The old mill pear is alive", 0.85, 0.7, new(8, 12, "{B}'s pear did not take. {B} has kept the twig, in a jar, and has told {me} it was an old twig, and nobody could have", G(boss: 5) with { Mood = "It was an old twig", Felt = -5 }, "The old mill pear did not take", -0.35))),
                Way(C, "Steady Corin's hands for the cut", Hint(C, "{B} will be grateful, and gets to do it"), "It took two of them, and it was {B}'s. {B} blew {B}'s nose for some time afterwards", G(boss: 12, crew: 4),
                    new(8, 12, "There are two leaves on the pear from behind the mill. {B} has called it after {B}'s mother, with {me}'s name on the label, underneath, smaller", G(boss: 9) with { Mood = "Underneath, smaller", Felt = 9 }, "My name is on the label of a pear", 0.8)),
                (a) => Dil(a) > Soc(a)),
            Trade(C, "scrumpers", "Three small people are over the wall in the far corner, with a sack. {M} says that corner is all cookers anyway. {B} has asked what {M} and {me} are looking at.",
                Way(C, "Say it is only a heron", Hint(C, "The children get away with it, and {B} may find out"), "{B} looked for it for quite a time. By then the sack was over the wall, and squeaking", G(crew: 9, fun: 7),
                    new(3, 6, "Somebody has left a pie on the orchard wall. It is made of cookers, with a good deal of pastry, and the letters T H R E E in the crust. {B} is wondering aloud, near {me}, how a heron makes pastry", G(boss: 3, crew: 4, fun: 6), "A pie, from three people and a heron", 0.6)),
                Way(C, "Chase them back over the wall", Hint(C, "No more stolen fruit, and some angry children"), "They said they were only counting them. They had got to forty", G(boss: 6, crew: -2, tire: 4)),
                (a) => Fun(a) + Soc(a) > 0.85),
        };
    }

    static Moment[] Kiln()
    {
        const string C = "kiln-tender";
        return new[]
        {
            Trade(C, "crack", "There was a ping from inside the kiln at ten to three. {B} has gone still. {M} says it was probably the big jar, or possibly only everything.",
                Way(C, "Leave the kiln shut until morning", Hint(C, "Safe, and {M} has to be patient"), "They sat with their backs to the warm brick, not opening it, until it got dark", G(boss: 9, crew: 4),
                    new(1, 2, "They unbricked it at dawn. One small bowl had gone, right at the back, and in going had saved the big jar. {B} has given {me} both halves of the bowl", G(boss: 6) with { Mood = "Both halves of a bowl", Felt = 6 }, "The bowl that saved the jar", 0.5)),
                Try(C, "Take one brick out and look", Hint(C, "You will know at once, and may crack the pots"), 0.35, "All well. They put the brick back, and none of them has told anybody", G(crew: 8), "The cold went in like a cat. There were eleven more pings", G(boss: -15, day: -0.08), by: "handiness"),
                (a) => Dil(a) > 0.44),
            Trade(C, "glaze", "The new glaze was to be white. It has come out like the inside of a shell, on nine cups out of forty, and not one of them can say why those nine. {B} wants forty alike.",
                Way(C, "Stay late and study the nine odd cups", Hint(C, "A late evening. You may learn a new glaze"), "It is something to do with the draught, and the wood, and possibly {M}'s sandwich", G(tire: 8, skill: 7),
                    new(5, 8, "{me} has got the shell glaze twice running. {B} has put the price up, and then stood and looked at the cup for a while, and put it up again", G(boss: 14, marks: 7), "I can do the shell glaze on purpose", 0.7)),
                Way(C, "Make all forty cups alike", Hint(C, "What the customer ordered"), "Forty white cups. {M} has taken the nine home, and is not using them for anything", G(boss: 5, day: 0.03)),
                (a) => Dil(a) * 0.5 + Fun(a) * 0.5 > 0.46),
            Trade(C, "fire", "The fire wants feeding every quarter of an hour until midnight, and it is {M}'s turn, and there is dancing on the Green. {M} has not said anything, in clean boots.",
                Way(C, "Keep the fire yourself, and let Esk go dancing", Hint(C, "A tiring night for you. {M} will be grateful"), "{M} was gone before the second word. They could hear the fiddle from the stoke-hole, when the wind was right", G(crew: 14, tire: 13),
                    new(2, 5, "{M} has taken {me}'s next two fires, and is walking out with somebody met at the dancing, and says it is all owing to the draught that night", G(crew: 8, tire: -12), "{M} met somebody, the night I kept the fire", 0.6)),
                Way(C, "Make Esk keep the fire", Hint(C, "You keep your evening. {M} will be disappointed"), "{M} kept the fire. It was kept very hot", G(crew: -7, boss: 1)),
                (a) => Soc(a) > 0.44),
            Trade(C, "handle", "A tall customer has picked up {B}'s best jug by the handle, and is still holding the handle. The jug is on the floor, in the way that jugs are. {M} put that handle on.",
                Way(C, "Say the jug was only for show", Hint(C, "You may still sell one, if they believe it"), "The customer bought the sound one, and paid for the other, and apologised to the pieces", G(boss: 7, crew: 11, marks: 3)),
                Way(C, "Admit that the handle was bad", Hint(C, "Honest, and you may lose the sale"), "{B} turned the handle over and looked at the join. {M} looked at the join as well", G(boss: 4, crew: -8),
                    new(3, 6, "{M} has put on two hundred handles since, and swung on every one. {B} says that it was the making of {M}, and that somebody had to say it, and that it was {me}", G(boss: 6, crew: 9), "{M} swings on the handles now", 0.35)),
                (a) => Soc(a) > 0.42),
            Trade(C, "commission", "A plate, to be given at a leaving, with a likeness on it. {B} cannot do faces. {M}'s faces are all of them {M}. Both look at the brush, and then at {me}.",
                Try(C, "Paint the face", Hint(C, "Everybody will see whether it looks like them"), 0.45, "It is them. It is them about to say something", G(boss: 11, skill: 5, marks: 6), "It has come out surprised. So, when they saw it, were they", G(boss: -2, skill: 4, crew: 5),
                    new(4, 7, "The plate has been held up at the leaving, and there was a silence, and then a noise. {B} was there, and has told {me} about the noise twice", G(boss: 6, crew: 4) with { Mood = "There was a noise", Felt = 7 }, "The plate, and the noise they made", 0.6), "painting"),
                Way(C, "Paint the back of the head", Hint(C, "Easier, and nobody can say it is a bad likeness"), "Nobody could say it was not like", G(boss: 5, fun: 6)),
                (a) => Dil(a) > 0.45),
            Trade(C, "clay", "The clay from the new bank has a shine to it, and a smell, and it has just thrown the best bowl any of them have made. It is also, {M} has worked out, the bank that is holding up the road.",
                Way(C, "Tell Dagny to go back to the old bank", Hint(C, "Better pots, and a longer walk for clay"), "{B} said a number of things about the road. They are digging at the old bank", G(boss: -4, tire: 5, crew: 4),
                    new(5, 8, "The road slipped, in the wet, exactly as far as where they had stopped digging. {B} has walked along it with {me}, and back, without speaking, and has bought the ale", G(boss: 15, crew: 6), "The road stopped where we stopped", 0.6)),
                Way(C, "Dig a few more sacks of it", Hint(C, "Quick, and the bank may not hold"), "Beautiful stuff. The road seems a little lower than it was, but that may be the light", G(boss: 7, skill: 5),
                    new(5, 8, "The road has gone into the bank, with a cart on it, and some geese. Nobody hurt. {B} has told the lane it was the rain, and {me} not to help", G(boss: -10, crew: -6) with { Mood = "It was not the rain", Felt = -7 }, "The road, and the geese", -0.6, 0.6, new(5, 8, "The road is holding. {M} walks to work by the fields, all the same, and has asked {me} to as well", G(crew: -4), "{M} goes round by the fields", -0.25))),
                (a) => Dil(a) > 0.44),
        };
    }

    static Moment[] Clinic()
    {
        const string C = "clinic";
        return new[]
        {
            Trade(C, "nothing wrong", "There is nothing wrong with him. {B} has looked. {M} has looked. He has come every day this week, at the same hour, in a clean shirt, and there is nothing wrong with him.",
                Way(C, "Have him sit, and make tea", Hint(C, "He feels heard, and everybody else waits longer"), "He told them about his wife's hands. It took two cups", G(day: -0.03, skill: 3) with { Mood = "Two cups of tea", Felt = 5 },
                    new(4, 7, "The man with nothing wrong has started winding the clinic's clock, and fetching the coal, at the same hour. {B} has put him on the list as staff. It was {me} who asked him where the key was", G(boss: 9, crew: 6), "He winds the clock now", 0.7)),
                Way(C, "Tell him that nothing is wrong", Hint(C, "Quick, and he may not feel heard"), "He thanked them, very much, and did not get up for a moment", G(boss: 3, day: 0.02) with { Mood = "He did not get up for a moment", Felt = -4 }),
                (a) => Soc(a) > 0.4),
            Trade(C, "dose", "The label says two spoons. {M} wrote it. It ought, {me} is nearly sure, to say two drops. The patient left ten minutes ago, on a bicycle.",
                Way(C, "Run after the patient", Hint(C, "Tiring, and it may prevent a mistake"), "They caught him at the pavilion, uncorking it", G(crew: 11, tire: 13, boss: 5) with { Mood = "He was uncorking it", Felt = 4 },
                    new(1, 3, "{M} has rewritten every label in the clinic, in red, and read each one aloud to {me}. {B} asked what had brought this on, and they both said \"spring\"", G(crew: 9, boss: 6), "Two drops. We said it was spring", 0.45)),
                Way(C, "Tell Amsel about the label first", Hint(C, "By the rules, and it takes longer"), "{B} was out of the door before the end of the sentence, and is faster than {B} looks", G(boss: 4, crew: -8)),
                (a) => Dil(a) * 0.6 + Soc(a) * 0.4 > 0.4),
            Trade(C, "splinter", "She is six. It is a splinter, and she has told {B} to go away, and has told {M} that the needle is stupid. She is holding the hand in the other hand as if it were a bird.",
                Try(C, "Make a game of it", Hint(C, "It may take her mind off it"), 0.5, "It was called Gerald. Gerald is in a matchbox, and she has taken him home", G(boss: 9, crew: 8, skill: 4, fun: 6), "She said it had not got a name, it was a splinter, and then she screamed", G(tire: 6, skill: 3, crew: 2),
                    new(3, 5, "There is a drawing on the clinic wall of {me}, very tall, with a matchbox. {B} has had it framed, and the hand has six fingers, all of them well", G(boss: 5, crew: 5) with { Mood = "Framed, with six fingers", Felt = 7 }, "A drawing of me, and Gerald", 0.65), "charisma"),
                Way(C, "Pull the splinter out quickly", Hint(C, "Over in a moment, and it will hurt"), "It was over in a moment. She has not finished telling people", G(boss: 3, tire: 2)),
                (a) => Fun(a) + Soc(a) > 0.75),
            Trade(C, "bill", "A long bill, a thin envelope, and somebody at the desk counting it again to see if it has grown. {B} does the accounts on Fridays. {M} has found something to do in the linen.",
                Way(C, "Write \"paid\" on it, and pay part yourself", Hint(C, "It costs you four marks, and {B} may not like it"), "They wrote it quite large", G(boss: -5, marks: -4),
                    new(3, 6, "{B} did the accounts, and came to the \"paid\", and took off {B}'s glasses. There is a tin on the desk now, for bills like that. {B} put in the first ten marks, and has said it was {me}'s idea", G(boss: 13, crew: 6), "There is a tin for it now", 0.65)),
                Way(C, "Let them pay a little every week", Hint(C, "They can afford it, and the clinic waits for its money"), "A mark a week until the spring after next. They both signed", G(boss: 5, skill: 2)),
                (a) => Soc(a) > 0.5),
            Trade(C, "fainted", "It was only a small cut, and it was {M}'s, and {M} is on the floor. There are nine people in the waiting room, all of them now interested. {B} is out with a birth.",
                Try(C, "See the nine patients yourself", Hint(C, "Nine patients on your own. You may make a mistake"), 0.42, "Eight of the nine were better by noon, and the ninth was only there for the warmth", G(boss: 14, tire: 14, skill: 6), "They did what the book said. It was, in two cases, the wrong page", G(boss: -5, tire: 14, skill: 5), by: "logic"),
                Way(C, "Shut the door and see to {M}".Replace("{M}", "Linnet"), Hint(C, "{M} is looked after. The patients must come back tomorrow"), "{M} came round and asked who had fainted", G(crew: 11, boss: -2),
                    new(3, 5, "{M} has gone in for a course in cuts, looking at them only, to begin with, and has asked {me} to hold a hand", G(crew: 7, fun: 4), "{M} is learning not to faint", 0.45)),
                (a) => Dil(a) > 0.5),
            Trade(C, "secret illness", "Somebody has asked {me}, on the way out, very lightly, not to say to anyone at home what {B} has just said. {M} was at the door, and heard, and has a cousin in that house.",
                Way(C, "Keep the secret, and tell Linnet to", Hint(C, "The secret is safe, and it is not your business"), "{M} said of course not, and then stood for some time folding one towel", G(boss: 6, crew: -1),
                    new(4, 7, "They told the family themselves, in the end, on a Sunday, after the plates were cleared. They came to the clinic to tell {me} so, and that it had been the right way round", G(boss: 6, crew: 5) with { Mood = "It was the right way round", Felt = 6 }, "They told it themselves, in their own time", 0.6)),
                Way(C, "Advise them to tell the family today", Hint(C, "Good advice, and it may not be welcome"), "They nodded, and did up the coat one button wrong", G(boss: -2),
                    new(3, 6, "They have moved to the doctor across the water. {B} has the letter, and has read a line of it out to {me}: \"I did ask\"", G(boss: -8), "\"I did ask\"", -0.45, 0.5, new(3, 6, "They did tell them, that same day, and it was a bad evening, and then not such a bad one. There is a jar of plums on the desk, for {me}", G(boss: 4), "A jar of plums, for some advice", 0.4))),
                (a) => Dil(a) > 0.36),
        };
    }

    static Moment[] Reading()
    {
        const string C = "reading-room";
        return new[]
        {
            Trade(C, "overdue", "A book has come back that was due before {me} was born. The fine, {M} has worked out with real joy, is a hundred and six marks. The borrower is eighty, and has brought it in a shawl.",
                Way(C, "Let the old fine go", Hint(C, "A kindness, and {B} may notice"), "{M} looked for it everywhere, except in their pocket", G(crew: 2, fun: 7) with { Mood = "It was in my pocket", Felt = 5 },
                    new(4, 7, "She has left the reading room her other books: two hundred of them, in a cart, with a shawl over. {B} is walking about among them touching the spines, and has asked {me} what was said to her", G(boss: 15, crew: 5), "Two hundred books, for a hundred and six marks", 0.75)),
                Way(C, "Let {M} explain the fine".Replace("{M}", "Fenn"), Hint(C, "By the rules, and {M} will do it nicely"), "She paid a mark on account. It was {B} who saw her to the gate", G(boss: -5, crew: 6)),
                (a) => Soc(a) > 0.38),
            Trade(C, "window seat", "Somebody has been asleep in the window seat since ten, with a book on their face, and it is raining. {M} has pointed to the sign. {B} is upstairs.",
                Way(C, "Let them sleep, and keep the fire in", Hint(C, "A kindness, and it breaks the rules"), "They woke at three, and read the last chapter as if they had been awake for the rest", G(day: 0.01) with { Mood = "Another log on", Felt = 4 },
                    new(4, 7, "The person from the window seat turns out to write for a newspaper, and has written about \"the last civil room on this coast\". {B} has read it aloud twice, looking at {me}, and {M} has taken down the sign", G(boss: 12, crew: 3), "\"The last civil room on this coast\"", 0.55)),
                Way(C, "Wake them, and point to the sign", Hint(C, "By the rules, and somebody has to leave"), "They went off under a newspaper. {M} straightened the cushion", G(crew: 5, boss: -1)),
                (a) => Soc(a) > 0.42, (w, _, _) => Weathers.WeatherOf(w).Wet),
            Trade(C, "torn page", "The last page of the harbour history has been torn out, neatly, along a ruler. {M} has a list of suspects. {B} has gone rather pink, for {B}.",
                Way(C, "Say the page must have come loose", Hint(C, "It protects {M}, and {B} may not believe you"), "\"It must have,\" said {B}, after a while. {M} is still working on the list", G(boss: 9, crew: -2),
                    new(4, 7, "The last page is back in the harbour history, pasted, by somebody who can paste. It has a drowning in it, and a name that is {B}'s. {B} has shown {me} which", G(boss: 13) with { Mood = "{B} showed me the page".Replace("{B}", "Petra"), Felt = 5 }, "{B} showed me the page", 0.55)),
                Way(C, "Help Fenn find out who did it", Hint(C, "Extra work, and you may find out who did it"), "By four they had cleared everyone but one, and neither of them would say it", G(crew: 9, boss: -7)),
                (a) => Soc(a) * 0.6 + Dil(a) * 0.4 > 0.45),
            Trade(C, "slow reader", "A big man, with a harbourman's hands, has taken out the same thin book for the fifth week. {M} has noticed that he holds it, sometimes, the wrong way up.",
                Way(C, "Ask him to read some of it aloud", Hint(C, "It may help him, or embarrass him"), "It was one line. It took ten minutes. He wiped his face afterwards, as if he had been rowing", G(tire: 5, skill: 4) with { Mood = "One line, in ten minutes", Felt = 7 },
                    new(6, 10, "The harbourman read aloud in the reading room tonight, a whole page, to {me} and {M} and {B} and the cat. It was the thin book. It turns out to be very good", G(boss: 13, crew: 8), "He read us a whole page", 0.85)),
                Way(C, "Leave a picture book where he will find it", Hint(C, "Tactful, and he may not notice"), "He found it. He looked at who might have seen, and put it under his coat", G(skill: 2, crew: 3),
                    new(5, 8, "He has brought back the picture book, and asked {me}, looking at the door, if there is \"one like that, but with more in it\"", G(boss: 6), "\"One like that, but with more in it\"", 0.55)),
                (a) => Soc(a) > 0.48),
            Trade(C, "class", "{B} has lost {B}'s voice, and there are fourteen of them in there, and one of them has a frog. {M} says {M} only does the index.",
                Try(C, "Teach the class yourself", Hint(C, "Tiring, and it may go very well or very badly"), 0.42, "They did the tides, with the frog as the moon. {B} listened at the door, with a scarf on", G(boss: 12, tire: 11, skill: 4, fun: 7), "It was the frog's class, really, from about ten past nine", G(boss: -1, tire: 14, skill: 3),
                    new(3, 5, "All fourteen have asked for {me} again. {B}, who has {B}'s voice back, says that it is good for the character to be second", G(boss: 6) with { Mood = "They asked for me again", Felt = 7 }, "Fourteen of them asked for me again", 0.55), "charisma"),
                Way(C, "Have them read in silence", Hint(C, "A quiet hour, and not much learned"), "It was silent for eleven minutes, which {M} says is the record", G(boss: 4, tire: 5)),
                (a) => Soc(a) > 0.48, (w, a, b) => Upbringing.SchoolDay(w.Clock.Day)),
            Trade(C, "banned", "There has been a letter, signed by four people, about a novel. It should not be in the reach of the young. {B} has not read it. Nor, says {M}, have any of the four. It has not been out since the bad winter.",
                Way(C, "Put the novel in the window", Hint(C, "Everybody will read it, and some will complain"), "There were eleven names down for it by closing. Three of them were on the letter", G(crew: 9, boss: 3, fun: 8),
                    new(4, 7, "Everyone has read the novel. It is about a man who breeds pigeons. All four of the letter have been in to say so to {me}, rather bitterly", G(boss: 9, crew: 5, fun: 5), "It was about pigeons", 0.5)),
                Way(C, "Put the novel on the top shelf", Hint(C, "No complaints, and hardly anybody will find it"), "It has been put behind the sermons. {M} has never been so tall", G(boss: 1, crew: -4)),
                (a) => Fun(a) + Soc(a) > 0.8),
        };
    }
}
