# Crime and police: what the two sides share

Code: `game/core/Sim/Crime`. Records in `CrimeTypes.cs`; calls in `Crime` (records, setting), `Detecting` (finding out), `Law` (what follows). Saved under `world.life.crime`, absent until used. All luck comes from `Life.Hash`, never `world.Rng`.
**Two rules.** Fields marked TRUTH (`Case.Doer/PlanId/Alibi/Stays`, `Clue.Maker/Planted/Source`, `Statement.False/Kept`) are never read by police code or the interface: read `Crime.File(world, caseId)`. Only side A makes clues; a call that finds nothing means there is nothing (yet) to find.

## Who writes what
| Record | Written by | Notes |
|---|---|---|
| `Case` | A makes it (`hidden`); after that only the calls below change it | kinds `killing attempt threat` (dark), `theft vandalism brawl noise lost` (small); states `hidden open cold charged solved closed`; small ones also have `Marks` and `Settled` |
| `Clue` | A, as it happens | kinds `seen quarrel bought thing print cloth trace`; shows `motive chance means`; state `there found faded cleaned`; `Holder` set: a witness has it; `Lab`: points to nobody until read |
| `Statement`, `Suspect` | the calls | a false alibi is a statement; it shows as a `Clash` once something found contradicts it |
| `Custody`, `Hearing` | `Law` | states `held jail parole over`; `Ended`: `released served fined acquitted gone` |
| `CrimeEvent` | the calls | safe to show; `Crime.EventsSince(world, serial)`; kinds in `Crime.EVENTS` |

## Calls for B (on the sim thread; `by` is an officer's agent id, or `Crime.TOWN`; `skill` 0..1 is yours to work out)
| Do | Call |
|---|---|
| Cases to work on, one file | `Crime.Files(world)`, `Crime.File(world, id)` → `CaseFile` (clues, statements, suspects with `Weight`, clashes, hearing) |
| Tell the police | `Crime.Report(world, caseId, byAgent)` |
| Take, put away, take up again | `Crime.MayLead`, `Lead`, `Close`, `TakeUp` (a cold one, and lead it) |
| Search a spot | `Detecting.Spots(world, id, place?)` → `MaySearch(world, id, place)` → `Search(world, id, spotId, by, minutes, skill)`: effort adds up over visits, no luck; spots are listed whether or not anything lies there |
| Lab | `Detecting.ReadInLab(world, clueId, by)`; how long it takes is yours |
| Ask a witness | `Detecting.MayAsk`, `Ask(world, id, who, by, topic, way, skill, about?)`; topics `where saw heard about`, ways `calm firm clever`; the same question the same way once a day |
| Compare | `Detecting.Clashes(world, id)` |
| Name, clear a suspect | `Detecting.Name(world, id, who, by)` (null: done), `Clear` |
| How much is against them | `Law.Weigh(world, id, who)` → motive, chance, means 0..1, `Total` 0..100 (found and read clues only) |
| Arrest | `Law.MayArrest`, `Arrest(world, id, who, by)`: a suspicion. Takes `Total` ≥ 30 and something that points at them by name (`Weight.Named`), the same for everybody; and nobody else as likely (`Weight.Ahead`, below); sets the hearing for 10:00 next day. An officer who can wait waits for `Weight.Holds` |
| Hearing | runs by itself (`Law.Tick`): guilty at ≥ 60 and with nobody else as likely. More can be found until then |
| Let go, put a wrong right | `Law.Release(world, custodyId, by, wrong)`: wrong reopens the case |
| Who is locked in | `Law.Kept(world, id)`, `Law.CustodyOf(world, id)` |

Calls that can say no return the reason in words (`Refused`, or a string that is null for yes).

## Agreed limits, held in the calls and in tests
Children are never doer, victim, suspect, officer or witness. Nobody is arrested if that would leave a child without a home.
**Whose case it cannot be.** Neither whoever did it, nor close family of the victim or of a suspect, nor anybody named in it leads or arrests. `Crime.MayLead` and `Law.MayArrest` say no with the same neutral sentence, "It is too close to home for them", so the refusal gives nothing away. When it turns out later (somebody is named, somebody marries), `Crime.HandOn` gives the lead on by itself, to the town constable if nobody else can. An officer who saw or heard something gives it as a statement like anybody else, whoever leads. A suspect of one's own counts from 30 points on (`Law.ARREST`): a name alone takes the file from nobody. In a small case it counts at once.
**First at the scene.** `Crime.Secure(world, caseId, by)` (allowed by `Crime.MaySecure`): any officer may keep a killing or an attempt as it was, once (`Case.Secured`, event `secured`). Leading it takes a detective (`Crime.LeadRank(kind)`), else the town.
**Who is locked in is out of everything.** One question, `Law.Kept`; the list of who asks: [crime-kept.md](crime-kept.md).
**Where two are as likely, neither is proved.** For an arrest and at a hearing they have to be `Law.LEAD` (10) ahead of the next one the file speaks against; and as long as the living victim says that it was somebody else, nobody but that one is charged, unless that one was cleared or has an alibi from somebody who is nothing to them. Who has owned up needs neither. `MayArrest`, `Weight.Lacks` and the board say it in words: "Nia says that it was Ren"; "Maren is as likely"; "Somebody else is as likely", where the board does not have them. Nor is anybody charged whom nothing ties to how it was done, while that points at another: "What it was done with points to Soren" (or "to somebody else").
**Nothing tells by the way it is put.** A clue, a sighting, a mood reads the same whoever it is of, weighs by what can be seen (how near, how long before), and is handed over in no order that says anything (`Detecting.Mixed`). `TellsTests` counts every sentence for the one who did it and for everybody else, and fails on what is only ever said of one side; what truly shows a deed stands there by name, with the reason. New sentences go through it.
**A conscience is private.** What somebody did, was paid or told to keep, and what they mean to do is nobody else's: [crime-secrets.md](crime-secrets.md). Ask `Secrets.Is` before a memory or a mood of somebody goes on screen for anybody but the person who is played.
**Putting it right.** However it comes out that it was somebody else, `Law.SetRight` is the one place that sees to it, whether they are held, in jail, on parole or long out. Nobody is found guilty of what somebody else has owned up to.
**Play goes on** with another grown-up at home, else with whoever is closest; never with the one who did it, while there is anybody else.
**"Only if I start it" is absolute.** `Plots.Forbidden` asks again every minute and at the moment itself; so for the only carer of a child.

## Setting
`Crime.DarkOf/SetDark`: `off`, `mine`, `everyone`. Off drops every dark case, clue and cell, and children who lived elsewhere because of it come home. From `everyone` to `mine`, residents let go of what they held against each other: old grudges fade, and nobody new is sworn an enemy but with the player's person.
**What new games begin with is one line: `Crime.NEW_GAMES`.** It says `mine`, with the small cases off, until the settings row and the crime cards are on screen. The panel maker then turns it to `everyone`, which turns on the small cases of new games too, and gives the station to old saves as they are opened.
The small cases have a switch of their own, `Crime.Petty/SetPetty`. `Crime.PettyAsked` tells a no (`false`, kept in the save) from nobody having been asked (`null`). Never asked, they come with the first who takes work at the station; after a no they do not. Turning them off drops every small case and all that came of it.

## Before and after a case (A, there now)
| What | Where |
|---|---|
| What somebody has against others, from their own memories | `Wrongs.Of`; who did a thing to whom is `Wrongs.Did` alone (to become `SocialStories.Parties` of swarm/join) |
| Grudges, sworn enemies (`PairBond.Sworn`) | `Brooding`. What was done stays as a `Wound` (`Grudge.Wounds`) and heals over weeks: half is left after 30 days (slights) to 90 (a death). The same again opens it, an apology takes half away, once. No wrong, no wound, no plan |
| The path: `habits way thing alibi`, then the hour | `Plots`; the player's card: `PlotCards.Thoughts`, `Of`, `Do`, `Plots.Begin`, `Plots.Drop`. A plan that ends says why in `Plan.Because`, and the player gets it as a notice: "The plan is off. ..." |
| The one it is meant for | `Danger.Cards(world)`, `Lock`, `TellPolice` (makes a `threat` case) |
| The moment, its traces, finding, mourning, rumours, guilt, hush money | `Deed`, `Traces`, `Aftermath` |
| What the view draws there | `Crime.Scenes(world)`: `dust`, `sheet`, `outline`; never who |

**New for B.** `Danger.Word(world, caseId, who, by)`: an officer has a word with the suspect of a `threat`; it often ends the plan. If it does not, a new sign after the word (`Case.Worded`) can be reported at once. A statement with topic `confess` can turn up by itself: name that person, and `Weigh` counts it. An `attempt` is reported by its victim at once; a `killing` opens when somebody grown finds the body, or the constable does after 14 hours. Clues of a sale lie at `ellison-stall`, things thrown away at `cinder-street`: search beyond the scene. Other visitors' prints and other enemies' quarrels are real clues too, and point the wrong way.

## Custody in the world (A, there now)
`Law.Kept` people sit in `Station.Cells`, fed, slept and out of their day; `Family.GrownAt` leaves them out, so children go by the present rules and come home after (not to a killer). `Jail.Card(world, who)` is the custody view; `Jail.Do(world, me, id, to?)` with `quiet work trouble letter confess`; `Jail.Visit(world, visitor, who)`; `Jail.GoOn(world)` to go on with the household. Fines are paid, or sat out as a day.

## Working a case (A, there now)
- **An alibi takes somebody's word.** Naming the same place is not enough. After the suspect's `where`, ask others `about` them: `Backs` (they say they were together; it may be a lie out of love) or `Denies` (they were there and the suspect was not: a `Clash`). `Weight.Vouched` and `Detecting.MayClear` go by `Backs`.
- `Detecting.Clear` returns null for done, else the reason why not.
- `Weight.Holds` (enough for the hearing) and `Weight.Lacks` (what is missing, in words). After an acquittal the case is open again; the same person can be charged only on more than that hearing had (`SuspectView.Acquitted`). It costs: they and theirs hold it against the officer, and the station loses standing.
- `ClueView.Fits`: a description that fits several people. The living victim of an attempt names the attacker, or describes a shape and says no more was seen.
- A witness may be honestly mistaken in the dark, and an innocent may lie about where they were out of fright.
- `Casework.Next/Do` is the constable's way of working, from the file alone. `Constable` takes a case (`Lead` = `Crime.TOWN`) when the lane has no detective, or nobody has taken it for three days.
- **B does:** own sightings at `Crime.Lead` (through `Detecting.Take`, so that `FoundBy`, `Stirred` and the event stay right) and searches at home after the warrant check.
- Measuring: `docs/swarm/crime-trial.md`.

## After the deed (A, there now)
| What | Where |
|---|---|
| Somebody saw, and wants an answer | `After.Waiting(world)` → `CrimeCard` or null; answer `After.Do(world, me, "pay" or "refuse")`. No answer by `Until` is a no |
| What the player's person can do about it | `After.Of(world, me)` → `CrimeCard` or null; `After.Do(world, me, choice.Id, choice.To)` with `alarm clean burn plant tell confess flee`. Null: done or on the way. Else the reason, in words. `CrimeChoice.Not` says beforehand why it cannot be done |
| Leaving for good | `Flight`: the case closes with `Case.Fled`, `CrimeEvent` kind `fled`, `TreePerson.Left` (the tree says "left the lane on day N"). Whoever sat for it goes free. Residents may go too, at the earliest 16 days on |
| Who comes to a hearing | `Hearing.Goers`, `Hearing.Came`; they sit on the station's benches |
| What stays on the lane | `Mourning`: the empty post at work, the house nobody takes for a week, "Nobody has answered for ...", work that turns a convicted person down, parole |
| The name it leaves | `Repute` rule `jailed`: "Has been in jail" on the person card |

`CrimeCard` has the shape of a story card (title, cause, text, choices with a hint, until, by), so one view can draw both. The cards are for the played person alone and never say what police have or what was missed.

**New for B.** `SuspectView.Risks` (from `Law.Risks(world, caseId, who)`): what one takes on by charging them now, in words, such as "Only one witness, not checked". Show it before the arrest is made. It changes no odds. After an acquittal the person goes home at once, with their work and their day back.

When somebody leaves or dies, `LifeSave.LetGo(world)` drops what still names them, by the same rules as loading.

## Small cases (A, there now)
Each comes of something a person of the lane does just then: `Scrapes`. A row that comes to blows (`brawl`), music, a television or guests while a neighbour sleeps (`noise`), somebody short of money alone by a tin or past goods on a step (`theft`), somebody sore passing that house unseen (`vandalism`), a tired or absent-minded person out with a purse, keys, book, glove, ring or umbrella (`lost`). What is gone is truly gone.

| Do | Call |
|---|---|
| Who may work it | `SmallWork.Rank(kind)`: `lost` is a cadet's (`LostProperty`), the rest a constable's (`Calls`). Searching, asking, naming and the lab are included |
| Settle it on the spot | `Settling.May(world, caseId, who, how, by)`, `Settling.Do(...)`; `how` is `word`, `fine` or `amends`. Labels: `Settling.Label`, `Settling.Note`, `Settling.FineFor(kind)`. Takes a named suspect and `Total` >= 30. Under 40 (`Settling.SURE`) they may say it was not them; then it takes more. Never with one's own household. No cell, no hearing |
| Hand a found thing back | `Settling.MayReturn`, `Settling.Return(world, caseId, by)` |
| What to do next, best first | `SmallWork.Leads(world, file, by)`: the constable from the town and resident officers go by it. A new case is left to a played officer for 26 hours |
| How it ended | `CaseFile.Settled`: `word fine amends returned`; events `settled denied returned`. After 5 quiet days it is put away |

## The duty board
`PoliceDay.View(world).Choices`: `DutyChoice(Id, Label)` with `Detail`, `NoteOnly` and **`Group`** (the case's title). Lines of one group stand together, the gravest case first; within a case what decides it, then whom to ask, where to look, then what has been said. A line without `Group` is ordinary duty, and comes after the cases. `DutyView.Waiting` has the cases with something in them for the played person: the panel opens by itself for a new one, and stays folded when it was folded (`PanelFold`). All case lines come from `PoliceBoard.For`. The id is `task|caseId|...`; send it back as it is:

| Id | What it is |
|---|---|
| `take` `secure` `reopen` | take it; or, below a detective, be the first there; or take up again what has gone cold |
| `return` `settle` `arrest` `word` `name` `lab` | what decides it |
| `statement|case|who|both` | everything that person saw and heard, in one go |
| `search|case|spot` | one go finishes a spot; `Detail` says why there |
| `tone|case|who|topic|about` | a follow-up question. Pressing it opens three lines right under it, `compare|case|who|topic|way|about`: "Calmly", "Firmly", "With a clever question" |
| `more|case` | shows the people and spots further off, or puts them away again. `tone` and `more` take no time |
| `note` `clue` `thin` `recused` | `NoteOnly` |

What came of an order is a notice in its own words (`Hugo: “It was Maren. I looked Maren in the face”`, `Found: A shoe print in the flower bed under the window`, `There is nothing there`).

## Somebody killed and not found yet
For the sim they are gone at once. Nobody knows it, so **no screen may change in the minute they die**, nor after a load, until they are found.
- **Read for a screen through `Believed.In(world, () => ...)`.** It puts everything of theirs back for as long as the reading takes (the person, their seat in the household, job, bonds, feelings, promises, what others wish for with them, what they had asked others to), and takes it out again. It costs nothing when nobody lies unfound. What it keeps is `Body.Left`, saved with the game.
- **`HudCapture.Capture` and `CardFor` do so themselves**, so whatever they read is right without doing anything. `swarm/glass` changes what is read inside them, not how they are called: keep the two wrappers when the two meet.
- **Outside it stays what can be seen to be so:** an empty chair, who is within reach, the card of a thing.
- **`Believed.Unfound(world, id)`** is the person as they were, for what is done *to* them from a menu (change clothes, a goal, the creator).
- **Their household** stays, empty, when they lived alone (`Crime.Unfound(world, house)`), and is closed when they are found.

**What the house can say of somebody out of sight** (`Believed.Out`; `HudMember.Missing`, `HudBond.Activity`), the same of the living and the dead: "At work until 13:00" in their hours, by the timetable; else, six hours after one of the house last saw them, "Last seen at 20:00". With dark stories off it is never said.
**Looking for them** (`Believed.Seek`, the People menu, the family, the journal): to them, if one of the house has them before their eyes, and after them. Else to where they work in their hours, where they were last seen, or their door, and a notice says which. With dark stories off and nobody unfound: to them.
**Playing another house** (`Believed.NobodyAnswers`): a house with somebody left in it is played. A house of one may not answer: "Nobody answers at Orchard House just now. Try again later". It is said of the living as well: two times in three when they are asleep, at work, out, in the bath or with a guest, and nearly every other time otherwise, for two hours at a stretch. Only with "Everyone", or while somebody lies unfound.

**What was looked through** for changes in that minute:
| Where | How |
|---|---|
| everything in `HudState` (people, household, purse, wishes, goals, work and the places that are free, family and tree, homes, journal, talk, duty board), the card of every person, the notice board | word by word, before and after, with somebody of the house, somebody alone and somebody else (`NoWordOnAnyScreenChangesWithTheDeed`, `NothingIsSaidOfWhoeverLiesUnfound`); the second also after a load |
| "Move house", the creator's household and its "who knows whom", the duty panel | the same test |
| applying for their job | counted as held (`Careers.Holders`) |
| looking for them, playing their house, having people round | as above, and they are counted among those asked. Ringing them: they do not answer, and whoever rings finds that out |
| the lane itself | they are not to be seen on it. That is so, and can be found out |

**For the new HUD:** a picture of them needs `HudPerson.Portrait` (right by itself) and, in `FaceStudio`, `Believed.Unfound(world, id)` for its `Sitter`, or after a load there is a pale figure for them alone.

## How an officer gets there
**On foot, for now.** Until cars kept to the road an officer drove along the middle of the lane by themselves (`PoliceTravel.Drive`); that is gone, because it would have gone through cabs and people. `PoliceTravel.Route` is a way on foot, `null` when there is none, and changes nothing: it is also asked only to see whether there is a way.

What the road's part 3 puts in its place, as agreed: `PlanDrive` (the two kerbs, or null) asked from `Route`; `DriveOn` from `PoliceDay.Walk`, inside the shift and its order; `TakeAway` after `Jail.Taken`, which may say no, and then they walk as now (`Jail.Minute`); `SetPolice` for the livery (`TownLife` asks for it already, for whoever rides on a shift).

## Who looks after a child
Today: whoever grown lives in the same household. Crime asks it in these places; when the story side's card (who minds a baby on working days) changes the meaning, they all have to ask that instead, best through one call in `Family`:

| Where | What it decides |
|---|---|
| `Plots.OnlyCarer` (beginning a plan, going through with it, `Flight`) | nobody is killed, and nobody leaves the lane, whom a child depends on alone |
| `Law.Minded` (`MayArrest`, residents' plans) | no arrest while there is nobody to take the child in |
| `Jail.Taken` → `Passing.TakeIn`; `Jail.Home` has them back | **today the child moves to somebody else at once.** In the played household this is where the card belongs |
| `Passing.Depart` → `Passing.TakeIn` | the same after a death. For somebody killed it must wait until they are found: a card at once would give it away |
| `Hearings` | who stays at home with a little one while others go to a hearing |

## Settings rows
| Row | Values | Calls |
|---|---|---|
| Dark stories | Off / Only if I start it / Everyone (rare) | `Crime.DARK`, `Crime.DarkLabel(dark)`, `Crime.DarkOf(world)`, `Crime.SetDark(world, dark)`. Off with a case open closes it and drops all of it |
| Small crimes | On / Off | `Crime.Petty(world)`, `Crime.SetPetty(world, on)` |

## One example of each card
From the scripted playthroughs (`CrimePlayTests`; run with a detailed logger for whole stories). The words are the game's.

**Plan card**, `PlotCards.Of(world, me)` → `PlotCard`; before there is one, `PlotCards.Thoughts(world, me)` gives whom and why, and `Plots.Begin` begins.
```
Target "hugo"   Over "Hugo and I have been enemies for 21 days"   State "planning"   Doing false
Next   "Choose what to do next"
Steps  Learn their habits: done | Choose a way, a place and an hour: todo | Get what it takes: todo | Have somewhere to have been: todo   (Plots.StepName(step.Id))
Choices (Step, Way, Label, Note, Not)
  way candlestick  "The heavy candlestick"  "The oldest one in the book. With a heavy candlestick of their own"  Not "Go home first: nobody looks over your shoulder there"
  thing            "Get what it takes"  "From the stall, for 4 marks. They write it down"  Not "Choose a way first"
  alibi            "Have somewhere to have been"  "Look in where people would say they had seen you"  Not null
  drop             "Let it go"  "Nothing has happened, and nobody need ever know"  Not null
Risk 0.6   Why  + "Everybody knows how things are between the two"  - "Knows when nobody is about"  + "Nothing is decided yet"
```
When all is ready: `Next` "All is ready. Tonight at 20:26 Maren goes by themselves, to where Hugo lives. Until then it can be let go". Do: `PlotCards.Do(world, me, step, way)`; let go: step `drop` (or `Plots.Drop(world, me)`), always offered in `planning` and `ready`. When ready there is also `now` "Go now" ("It need not wait for the evening. By day there are more eyes"), and once a way is chosen `rethink` "Another way after all". While they are away doing it there is no card.

**Danger card**, `Danger.Cards(world)` → one `DangerCard` for each of the played household who has cause.
```
Target "hugo"
Signs  "Maren stood across the way for a good while, watching the house" | "A note under the door: “You know what you did”"
Out (Id, Label, Note)
  lock     "Lock the door"          "Nobody comes in who does not live here"               Danger.Lock(world, householdId)
  company  "Stay with others"       "Nothing is tried where anybody could see"             advice, nothing to press
  peace    "Make peace with Maren"  "An apology that is meant takes the ground from under it"   the ordinary apology
  police   "Tell the police"        "They look into it, and have a word"                   Danger.TellPolice(world, who)
```
The police line changes to "The police know", and to "Tell the police that it goes on" when they have put it away and there are new signs.

**Somebody saw**, `After.Waiting(world)` → `CrimeCard`; `After.Do(world, me, "pay" | "refuse")`.
```
Kind "press"   Title "Somebody saw"   Cause "Ren was about that night"
Text  "Ren takes Maren aside. “I know what I saw. It would be easy to forget, for 12 marks now and then.”"
Choices  "Pay 12 marks" - "It will not be the last time" | "Refuse" - "They may go to the police with it, or may not dare"
By  "Without an answer by 10:00 tomorrow, it counts as a no"
```

**What you did**, `After.All(world, me)` → one `CrimeCard` for each deed nobody has answered for, the latest first (`After.Of`: that one alone); `After.Do(world, me, choice.Id, choice.To, caseId)`, the case being what `card.Id` has before the stroke.
```
Kind "after"   Title "What you did to Hugo"   Cause "Nobody knows yet"   Text "It does not keep you awake"
Choices (Id, Label, Hint, Not)
  alarm    "Go there and “find” Hugo"            "Somebody has to. The police will ask what you were doing there"   (they walk there first)
  clean    "Go back and put things straight"     "Whoever sees you there will remember it. Nobody can say what you have missed"
  burn     "Go through your own things"          "At home, where nobody looks over your shoulder"
  plant    "Leave something of Ren's there"      "They had their own quarrel. If it is believed, they pay for it"     To "ren"
  tell     "Tell Nia"                            "It is a weight off. What they do with it is up to them"             To "nia"
  confess  "Go to the police"                    "It ends there, and it counts for you"
  flee     "Leave the lane tonight"              "For good. Everybody will know why, and you go on as somebody else"
```

**Custody card**, `Jail.Card(world, who)` → `JailCard`; `Jail.Do(world, me, id, to)`, `Jail.GoOn(world, to)`.
```
State "jail"   Days 20   Served 3.1   Conduct 30   Way "work"   Early true (may be let out early)   Visitors ["Nia"]   MayGoOn false
Choices  quiet "Keep your head down" | work "Work in the laundry" | trouble "Make trouble" | letter "Write to Tess" Not "One letter a day"
While held for the hearing: State "held", Until the hearing, only the letters and confess "Say that it was you".
A letter to somebody who still cares is mostly answered: a memory and a notice, `Tess has written back: “Eat something. Sleep. The days do pass”`.
```

**Duty board, a small case** (`Group` "Noise at night: voices and laughing from Ash House"):
```
> settle|c3|jonah|word    "Have a word with Jonah · 36/100"   Detail "They may still say it was not them. Costs nobody anything. It may not be the last time"
> settle|c3|jonah|fine    "Fine Jonah 8 marks · 36/100"       Detail "They may still say it was not them. They will think twice, and think less of you"
> settle|c3|jonah|amends  "Have Jonah say sorry · 36/100"     Detail "They may still say it was not them. It clears the air between the two of them"
> statement|c3|adele|both  "Call Adele · It was done to them"
> search|c3|ash-house/ground "Search · Where it happened"
· note|c3|s1               "Mira · “Jonah was still up at 22:00. I did say something”"   NoteOnly
```

**Duty board, a dark case** (`Group` "The attempt on Hugo"):
```
> arrest|c2|maren  "Arrest Maren · 70/100 · Weakest: means"   Detail "Enough for a hearing as it stands"
  on too little:   Detail "Only one witness, not checked. You can arrest now, but the evidence won’t hold at a hearing. A hearing needs 60. Nothing ties Maren to how it was done"
> tone|c2|maren|where|          "Ask Maren where they were"   Detail "They have not said yet where they were at 20:09"
    pressed, it is followed by
> compare|c2|maren|where|calm|  "    Calmly"
> compare|c2|maren|where|firm|  "    Firmly"
> compare|c2|maren|where|clever|  "    With a clever question"
> more|c2                       "Ask further along the lane (6)"
· note|c2|s4       "Maren · “I was on Cinder Green” Conflict · Maren says: “I was on Cinder Green”. But: It was Maren. I looked Maren in the face"   NoteOnly
```

**Lane scenes**, `SimSnapshot.Scenes` / `Crime.Scenes(world)`: `CrimeScene(CaseId, Kind, Place, X, Z, Story, At)`, for example `sheet` at `orchard-house` for three hours after they are found, then `outline` for four days.

**Person card:** "Has been in jail", "10 people have not forgotten what you did". **Family tree:** "left the lane on day 31".

## Left out on purpose
- Residents never plant clues on somebody else. The player can. (Decided by the lead, 31 December 2026.)
- The player's own person cannot begin a small crime. They can have a small case against them for noise they really make.

## For tests
`CrimeSample.Stage(world)` (game/tests/Sim) sets up a solvable case with real witnesses, a fading print and a lab clue.
