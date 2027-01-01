using System.Collections.Generic;

namespace Hearth.Core.Sim;

// What comes of the answers that had nothing coming: the careful one, the unpopular one, and the attempt that failed. A
// quiet answer is as good a beginning as a bold one, and what went wrong comes back as what went wrong.
public static partial class WorkMoments
{
    /// <summary>For a moment: what comes of the first answer (as it went well, or badly) and of the second. Null leaves what the moment itself says.</summary>
    sealed record Returning(Echo? First = null, Echo? FirstLost = null, Echo? Second = null, Echo? SecondLost = null);

    static Echo E(double from, double to, string line, Gain gain, string memory, double slant) => new(from, to, line, gain, memory, slant);

    static readonly Dictionary<string, Returning> RETURNS = new()
    {
        // The bakery: Odile, and Pim.
        ["bakery.starter"] = new(
            Second: E(2, 4, "{B} has asked {me}, over the scales, how long yeast keeps in a tin. {M} has started feeding the starter twice, out loud", G(boss: 7, crew: 12, skill: 3), "{M} feeds the starter out loud now", 0.35),
            SecondLost: E(2, 4, "{B} has given {me} the starter to look after for a week. It is not a punishment, says {B}. It has a name, and {me} has been told to use it", G(boss: 12, skill: 6), "A week with the starter, by name", 0.4)),
        ["bakery.burnt"] = new(Second: E(3, 5, "{M} has had a clean week, and then another tray, a perfect one, and has put it down in front of {me} without a word. {B} saw", G(boss: 12, crew: 15, skill: 2), "{M} put a perfect tray in front of me", 0.4)),
        ["bakery.wedding"] = new(
            FirstLost: E(3, 5, "The bride has been in. It leaned toward her in every one of the pictures, and she would like it known that she is having another like it, leaning, for the christening", G(boss: 9, crew: 4) with { Mood = "She wants another, leaning", Felt = 6 }, "She wants another cake, leaning", 0.5),
            Second: E(3, 5, "{M} has been asked for roses, by name, twice. {M} says that it was {me} who held the bowl still, and {B} says that that is most of it", G(boss: 11, crew: 13, skill: 4), "{M}'s roses, and my bowl", 0.45)),
        ["bakery.flour"] = new(Second: E(4, 6, "{B} counts every sack now, with {M} on one side and {me} on the other. The carter has stopped being in a hurry. It is, {me} finds, rather a good way to learn flour", G(boss: 12, crew: 8, skill: 5), "Learned to count sacks", 0.25)),
        ["bakery.hungry"] = new(Second: E(3, 6, "{B} has put a basket by the back door, before light, with a cloth on it. {B} had heard about it from {me}, who had only been answering a question", G(boss: 14, crew: 9) with { Mood = "There is a basket by the back door", Felt = 6 }, "There is a basket at the back door now", 0.5)),
        ["bakery.recipe"] = new(Second: E(3, 6, "{B} has left the card out again. On the back, in pencil, under the something else, it says: \"Well?\" {me} made the cake. {B} had two pieces", G(boss: 16, skill: 9, crew: 3), "\"Well?\" it said, on the back of the card", 0.45)),

        // The harbour: Berrin, and Cal.
        ["harbor-clerk.blot"] = new(Second: E(3, 5, "{B} has had the blot framed. Under it is written \"Tuesday\". {M} was cross about it until people began to come in and ask to see it", G(boss: 12, crew: 14, fun: 4), "Tuesday is in a frame", 0.45)),
        ["harbor-clerk.tides"] = new(Second: E(3, 5, "The people who print the tide table have written back. {B} had sent them {me}'s note, with the hour on it, and they have thanked the harbour for its care, in print", G(boss: 17, crew: 6), "Thanked in the tide table, for being careful", 0.45)),
        ["harbor-clerk.lost letter"] = new(Second: E(5, 8, "Somebody came for the letter. They had walked up from the ferry to see whether, after nine years, there might be anything. It was in the box, where {me} had put it back", G(boss: 14, crew: 10) with { Mood = "It was where I had put it", Felt = 9 }, "They came for the letter, after nine years, and it was there", 0.7)),
        ["harbor-clerk.queue"] = new(
            First: E(3, 5, "The one who went off whistling has come back with nine others, and they all want {me}'s end of the desk. {B} has given it a lamp", G(boss: 6, crew: 3), "My end of the desk has a lamp", 0.4),
            FirstLost: E(3, 5, "The two who were given each other's boats have gone into business together. They came in to say so to {me}. {B} has let the matter drop", G(boss: 8, fun: 6), "Two people with each other's boats", 0.35),
            Second: E(3, 5, "It has been noticed that nobody came back to complain, not one of the eleven. {B} has had {me}'s way of doing it written out and pinned up", G(boss: 16, crew: 7), "My way of doing the queue is pinned up", 0.4)),
        ["harbor-clerk.fog bell"] = new(Second: E(3, 6, "The skipper came in to say that he had counted nineteen lamps, and steered by the gap. {B} has put {me} down for lamps, which has never been a post before", G(boss: 16, crew: 9), "He steered by the gap in my lamps", 0.55)),

        // The print shop: Lorne, and Wes.
        ["print-shop.misprint"] = new(
            First: E(3, 5, "The four hundred bad handbills have been used to wrap fish. The Harvest Marker has gone the length of the lane on haddock. {B} says that at least they did not send it out themselves", G(boss: 5, crew: 7, fun: 6), "The Harvest Marker, on haddock", 0.35),
            Second: E(3, 5, "{M} has told {B} about the Harvest Marker after all, weeks being too long to hold a thing in. {B} knew. {B} has been waiting to see which of them it would be", G(boss: 0, crew: 12), "{B} knew about the Marker all along", 0.05),
            SecondLost: E(3, 5, "The Harvest Marker is what everyone calls it now. {B} has had to print it that way on purpose, and has charged for it", G(boss: 11, marks: 4, fun: 6), "The Harvest Marker", 0.35)),
        ["print-shop.poem"] = new(Second: E(5, 8, "The shy person has been back, with another poem, and a pencil, and a question. They would like {me} to look at it before it is finished, and not after", G(boss: 9, crew: 7, skill: 6, marks: 4), "Asked to look at a poem before it was finished", 0.5)),
        ["print-shop.ribbon"] = new(
            First: E(2, 4, "The hairpin has turned out to be from the first week the shop was open. {B} has it on a card, in the window, and has told {me} the whole of who wore it", G(boss: 8, crew: 3), "{B} told me about the hairpin", 0.45),
            FirstLost: E(2, 4, "The eleventh screw has been found, in {M}'s sandwich. The press says \"tick\" again. {B} has asked {me} to do the side off, from now on, since {me} knows where they all go", G(boss: 12, skill: 4, fun: 4), "The eleventh screw was in {M}'s sandwich", 0.35)),
        ["print-shop.apprentice"] = new(Second: E(4, 7, "{M} has learned the stick, and hates it, and is now faster with it than {B}. {M} says somebody had to, and that it was {me}, and bought the buns", G(boss: 12, crew: 18), "{M} learned the stick, and bought the buns", 0.4)),
        ["print-shop.late news"] = new(Second: E(2, 4, "By keeping it a day they had it right: the boat's name, and who was on it, which nobody else had. {B} has sold out, and has told {me} there is such a thing as second", G(boss: 14, marks: 5, crew: 3), "Second, and right", 0.4)),

        // The stall: Bram, and Moll.
        ["stall-keeper.cheese"] = new(
            FirstLost: E(3, 5, "The dog has been back for the cheese, with another dog. {B} has begun to give {me} the odd purchases to deal with, as somebody who has seen the worst", G(boss: 7, crew: 5, fun: 6), "The dog came back for the cheese", 0.35),
            Second: E(3, 5, "Something is growing where they buried the cheese. {M} has put a small fence round it. {B} has asked {me}, for the first time in the history of the stall, before buying another", G(boss: 16, crew: 9, fun: 5), "{B} asks me before buying cheese", 0.4)),
        ["stall-keeper.small thief"] = new(Second: E(3, 6, "The very small customer comes every day now, and stands in front of {B}, and waits. There is always a plum. {B} says to {me} that this is what comes of principles", G(boss: 14, crew: 8, fun: 5), "What comes of principles", 0.4)),
        ["stall-keeper.rival"] = new(
            First: E(3, 6, "The striped awning is for sale, cheap. {B} has bought it, and has had {me} stand under it to see. It is quite a good awning", G(boss: 5, crew: 3), "{B} bought the awning", 0.35),
            FirstLost: E(3, 6, "The striped awning came over with something for {me}'s throat. They had been worried, they said, by the quiet. {B} had to be introduced", G(boss: 9, crew: 5, skill: 3), "The awning brought me something for my throat", 0.4)),
        ["stall-keeper.tab"] = new(Second: E(4, 7, "Old Nettie has come to an arrangement: she minds the stall on market mornings, by the hour, against the eggs. She is frightening at it. {B} says {me} had only to say no, and look what happens", G(boss: 17, crew: 11), "Old Nettie minds the stall, against the eggs", 0.45)),
        ["stall-keeper.early frost"] = new(Second: E(3, 6, "The sign has done better than the vegetables. People come to read what it says today. {B} has bought {me} a pot of paint", G(boss: 14, crew: 8, skill: 4, marks: 3), "People come to read my sign", 0.45)),

        // The ferry: Hask, and Jory.
        ["ferry.overfull"] = new(
            Second: E(3, 6, "The fourteen have kept in touch. They mean to do it again, on the day, every year, with a cake. {B} has said twelve, and {me} has been asked to talk to {B}", G(boss: 7, crew: 12, fun: 6), "Fourteen of them, every year, with a cake", 0.45),
            SecondLost: E(3, 6, "{B} has painted a line on the inside of the boat, and a 12, and has given {me} the brush for the second coat. Neither of them has said a word about it. It is a good straight line", G(boss: 15, crew: 3), "The line on the inside of the boat", 0.3)),
        ["ferry.current"] = new(
            FirstLost: E(2, 5, "It was a boy. They have not called him after the ferry, nor the tree, but both were talked of, and {me} is to have the first slice at the christening", G(crew: 6, boss: 8) with { Mood = "Got the doctor over", Felt = 9 }, "Got the doctor across, and it was a boy", 0.8),
            Second: E(2, 5, "It was a boy, and the doctor was in time for him, by an hour. The doctor has told {me} about another ferry, on another river, that did not wait", G(boss: 15, crew: 12) with { Mood = "In time, by an hour", Felt = 8 }, "We waited, and the doctor was in time", 0.6)),
        ["ferry.hat"] = new(Second: E(4, 7, "The hat has called. It went eleven miles, and was handed in, and there was the address, in {me}'s writing, over the kettle. The owner has sent a very good bottle of something, to be shared", G(boss: 16, crew: 12, fun: 6), "The hat called", 0.5)),
        ["ferry.goat"] = new(First: E(3, 5, "The goat has come back over. It would not get on for {M}, nor for {B}. It stood on the landing until {me} came and said something to it, about nothing", G(boss: 7, crew: 6, fun: 7), "The goat waited for me", 0.45)),

        // The dye works: Ilse, and Rue.
        ["dye-works.wrong blue"] = new(
            First: E(4, 7, "The choir has sung in \"ten past midnight\". {B} has written the name in the book of colours, in ink, and {me}'s initials after it", G(boss: 9, crew: 3, skill: 3), "Ten past midnight is in the book of colours", 0.5),
            FirstLost: E(4, 7, "The mud has been bought, all eighty yards, by a man who makes sails. He says it is exactly the colour that does not show it. {B} has been very quiet, and then, to {me}, very nearly pleasant", G(boss: 14, marks: 4), "Eighty yards of mud, sold for sails", 0.35)),
        ["dye-works.hands"] = new(Second: E(3, 5, "There are gloves on every hook now, and {B} has found out what {M} was hiding, and has sat {M} down with a pot of something that smells of sheep. {M} has told {me} it was worth being told on", G(boss: 12, crew: 16), "{M} said it was worth being told on", 0.45)),
        ["dye-works.own colour"] = new(
            First: E(4, 7, "{B} has hung a yard of {me}'s colour in the front window, with no price on it. People keep coming in to ask", G(boss: 8, marks: 6) with { Mood = "My colour, in the window", Felt = 8 }, "My colour is in the window", 0.7),
            FirstLost: E(4, 7, "{M} has had a waistcoat made out of {me}'s brown, and wears it with great pride, and it is truly awful", G(crew: 9, boss: 4, fun: 6), "{M}'s brown waistcoat", 0.4),
            Second: E(4, 7, "{M} has been trying to get back the colour that went down the drain, and has got it, nearly, on the ninth go. {M} has called it after what {me} said on the way out, which was \"good night\"", G(boss: 9, crew: 15, fun: 5), "{M} made a colour called Good Night", 0.45)),

        // The orchard: Corin, and Tam.
        ["orchard.ladder"] = new(Second: E(3, 5, "{B} has bought a new ladder, a dear one, with a rail. {M} has been up it with a basket and a cushion. \"I ran,\" says {B} to {me}. \"I had forgotten that I could\"", G(boss: 16, crew: 9), "{B} ran, and bought a ladder", 0.45)),
        ["orchard.bees"] = new(
            FirstLost: E(4, 7, "The stings have gone down. {B} has shown {me} how it is done, slowly, with {B}'s own hand in up to the wrist, and has said that nine is about usual, the first time", G(boss: 10, skill: 7), "Nine is about usual, the first time", 0.4)),
        ["orchard.graft"] = new(
            First: E(8, 12, "There is a leaf on {B}'s pear. It is the size of a mouse's ear. {B} fetched {me} from the other end of the orchard to see it", G(boss: 15) with { Mood = "A leaf the size of a mouse's ear", Felt = 10 }, "The old mill pear is alive", 0.85),
            FirstLost: E(8, 12, "{B}'s pear did not take. {B} has kept the twig, in a jar, and has told {me} it was an old twig, and that it was good to have had somebody to try it with", G(boss: 8, crew: 3) with { Mood = "It was an old twig", Felt = -2 }, "The old mill pear did not take", -0.15)),
        ["orchard.scrumpers"] = new(Second: E(3, 6, "Three small people have been to the front gate, with a clean face each, to ask if there was any picking. {B} has put them on the low branches, and {me} in charge of them. They can count to well over forty", G(boss: 13, crew: 11, fun: 6), "Three small people, on the low branches", 0.45)),

        // The kiln: Dagny, and Esk.
        ["kiln-tender.crack"] = new(
            Second: E(2, 4, "{M} has cracked, and told {B} about the brick. {B} said, \"I know. It was in crooked,\" and has shown both of them how to put one back", G(boss: 9, crew: 11, skill: 4), "It was in crooked", 0.3),
            SecondLost: E(2, 4, "{B} has made something out of the eleven pings: it is all the pieces, set in a wall by the gate. People stop at it. {B} has let {me} do a corner", G(boss: 17, crew: 6, skill: 5), "A corner of the wall of pings", 0.45)),
        ["kiln-tender.glaze"] = new(Second: E(5, 8, "The forty white cups are all in one house, on one long table, and {B} took {me} to see. Every one was the same as the next. {B} said nothing for some time, and then said that it was much harder", G(boss: 18, crew: 7) with { Mood = "Forty alike", Felt = 6 }, "Forty alike, on one long table", 0.55)),
        ["kiln-tender.fire"] = new(Second: E(3, 5, "{M} has said that the music was not much, anyway, and that the pots from that fire are the best of the year. {B} has marked them all with both their names", G(boss: 14, crew: 16), "Both our names on the best fire of the year", 0.45)),
        ["kiln-tender.handle"] = new(First: E(3, 6, "The tall customer has been back for four more jugs, and lifted each of them by the handle, and looked at {me}. All four held. {M} was behind the door", G(boss: 6, crew: 6, marks: 3), "Four jugs, by the handle", 0.4)),
        ["kiln-tender.commission"] = new(
            FirstLost: E(4, 7, "The one who was leaving has kept the plate. They say it is the only likeness of them that was not trying to be kind. {B} has asked {me} to do {B}", G(boss: 12, crew: 5, skill: 4), "The only likeness that was not trying to be kind", 0.45),
            Second: E(4, 7, "Everyone at the leaving knew at once whose back it was. They have written to say that they look at it, and look where it is looking. {B} wants a set", G(boss: 16, crew: 9, marks: 5), "The back of a head, looking out to sea", 0.5)),

        // The clinic: Amsel, and Linnet.
        ["clinic.nothing wrong"] = new(Second: E(4, 7, "The man with nothing wrong has taken it to heart, and has joined the choir, the draughts, and something with ropes. He put his head in to tell {me}. He has not had time to be ill", G(boss: 14, crew: 11) with { Mood = "He has not had time to be ill", Felt = 6 }, "Nothing wrong with him, and he believed it", 0.45)),
        ["clinic.dose"] = new(Second: E(2, 4, "{B} has thought about it, and has had printed labels made, with the doses on them, so that nobody need ever write one again. {M} has thanked {me}. It took {M} until today", G(boss: 14, crew: 17), "Printed labels, and {M} thanked me", 0.4)),
        ["clinic.splinter"] = new(
            First: E(3, 5, "There is a drawing on the clinic wall of {me}, very tall, with a matchbox. {B} has had it framed, and the hand has six fingers, all of them well", G(boss: 5, crew: 5) with { Mood = "Framed, with six fingers", Felt = 7 }, "A drawing of me, and Gerald", 0.65),
            FirstLost: E(3, 5, "She has been back, to show {me} that it is better, and to say that it did have a name, and that she had not wanted to say it in front of {B}. She has told {me} what it was", G(boss: 6, crew: 7, fun: 5) with { Mood = "It did have a name", Felt = 7 }, "The splinter did have a name", 0.6),
            Second: E(3, 5, "She has told everybody how brave she was. In the telling the needle is as long as an arm. Four children have been in with splinters, asking for {me}, and for the needle", G(boss: 14, crew: 8, skill: 5), "The needle was as long as an arm", 0.5)),
        ["clinic.bill"] = new(Second: E(4, 7, "The mark has come, every week, on the day. This week it was brought in by the whole family, in good coats, and {B} got up and shook hands with each of them. {B} says that that is what {me} gave them", G(boss: 17, crew: 9), "They paid it, every week, in good coats", 0.55)),
        ["clinic.fainted"] = new(
            First: E(3, 5, "The ninth, who had only been there for the warmth, has brought a scuttle of coal. {B} has let {me} sign the day-book for that morning, in ink", G(boss: 6, crew: 5), "Signed the day-book, in ink", 0.5),
            FirstLost: E(3, 5, "{B} has been through the book with {me}, and has stuck the two wrong pages together. Both patients are well. One of them says it was the best advice about goats that they ever had", G(boss: 12, skill: 8), "The wrong page, about goats", 0.35)),

        // The reading room: Petra, and Fenn.
        ["reading-room.overdue"] = new(Second: E(4, 7, "She has paid another mark, and another. It gives her a reason to come up the hill. {B} has told {M} to be in no hurry with the sum, and has moved a chair, and has thanked {me} for not making a fuss", G(boss: 17, crew: 10) with { Mood = "It gives her a reason to come", Felt = 6 }, "She pays a mark at a time, and stays for tea", 0.5)),
        ["reading-room.window seat"] = new(Second: E(4, 7, "The one from the window seat has come back, dry, and has read the sign properly. It said, underneath, that there was a warm room at the back. {B} had forgotten it was there. {me} has aired it", G(boss: 15, crew: 10), "There was a warm room at the back", 0.4)),
        ["reading-room.torn page"] = new(Second: E(4, 7, "{B} has seen the list, and the map, and the one name not crossed off, and has crossed it off, and put the page on the table in front of {M} and {me}. It was about {B}'s brother", G(boss: 15, crew: 9) with { Mood = "It was about Petra's brother", Felt = 3 }, "The last page was about {B}'s brother", 0.35)),
        ["reading-room.class"] = new(
            FirstLost: E(3, 5, "All fourteen have written about it. Thirteen have written about the frog. The other says that {me} was \"kind, and mostly wet\". {B} has given it full marks", G(boss: 11, crew: 5, fun: 6), "\"Kind, and mostly wet\"", 0.5),
            Second: E(3, 5, "One of the fourteen has finished the book from the silent reading, and has asked {me}, in a whisper, what one does then. {B} says that that is the only one she has got in a year", G(boss: 17, crew: 7) with { Mood = "What does one do then", Felt = 7 }, "One of them finished the book", 0.6)),
        ["reading-room.banned"] = new(Second: E(4, 7, "The novel has worn a groove in the dust behind the sermons. It has been out nineteen times, and nobody has signed for it. {B} has said to {me} that it was the cleverest thing to do with it", G(boss: 16, crew: 12, fun: 5), "It has been out nineteen times, and nobody signed", 0.5)),
    };

    static Moment WithReturns(Moment moment) => !RETURNS.TryGetValue(moment.Id, out var more) ? moment : moment with
    {
        First = moment.First with { Later = more.First ?? moment.First.Later, Lost = more.FirstLost },
        Second = moment.Second with { Later = more.Second ?? moment.Second.Later, Lost = more.SecondLost },
    };
}
