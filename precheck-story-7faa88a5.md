# situations
## An open card stays on screen, and can be answered, after the player has moved to another household
game/core/Sim/Story/Director.cs:321 — claimed should fix; second reader: yes / should fix

1. The played household is Mira's. The loan card opens for Mira: Nia, of another house, asks for marks. It waits 24 hours. 2. The player presses Tab until Nia is controlled (PlaySession.Control changes roles, whatever the household). 3. Tick (93-106), Waiting (321) and Answer (338) never ask whether ask.Me is still in the played household; the goal cards at line 324 do ask. So Mira's card is still shown while playing Nia. 4. Choosing 'Give Nia the money as a gift' makes a neighbour hand her marks to the household now played. In the same way a neighbour can be made to take another job (poach) or take in a cousin (relative). While that card lies there the new household gets no story of its own (line 112 needs Open to be empty). The same happens with no switch at all when the card's person moves out, for instance in with a partner. Read from source, not run.

Second reader: Followed by reading. PlaySession.ControlNext (338-348) goes through every household, and Control (320-336) only swaps roles. Director.Tick 96 keeps a card on `view.Def.Still(view) && now < ask.Until`. Waiting 321 takes `Open.FirstOrDefault()` and Answer 338-343 looks it up by id; none of the three asks LifeGoals.Played, though the goal cards at 324 do. HudCapture:222 and StoryCardView.Paint add no filter. The loan's Still (Lane 225) looks only at the other one's purse. Both 'lend' and 'give' are answerable, and Asks is checked only in ByNature, so a neighbour's marks go to the household now played. Tick 112 needs `state.Open.Count == 0`, so the new household gets no story until the card closes (up to a day). Relocate (Bonds 846) does not touch Open either, so somebody moving out has the same effect. I found no test or guard for it.

## A keepsake is lost for good when the search or the errand to ask about it is missed
game/core/Sim/Story/Situations.Home.cs:144 — claimed should fix; second reader: yes / small

1. The keepsake card is open. The player picks 'Search the whole house' (144) or 'Ask Nia about it' (151). Both call Gone() at once, which sets Keepsake.Holder to an empty string (482). 2. The errand does not come off: the player keeps the person busy, or answers at 23:30 and sleep and a shift fill the 600 minutes the search has (174). 3. Errands.Tick ends it with Missed, which has Follows=false, so the later result that could give it back (144-150) is never scheduled. Nothing else in the code sets Holder again. 4. The player reads 'did not get round to searching', and the keepsake belongs to nobody for ever. The card cannot come back, because Find needs Holder == Me. Not answering at all does better: it 'turned up behind the shelf'. The same loss follows if 'brings' (184-191) is missed ('Nia has found it, but has not managed to bring it'), or if Nia dies or leaves during the 'lane' answer. Read from source, not run.

Second reader: Path confirmed. Home.cs 144 and 151 call Gone(v) at once, and 482 sets `thing.Holder = ""`. A missed errand ends with `new Told(doing.Missed(view), false, false)` (Errands 195), and Director.Done 391 schedules the result only `if (told.Follows ...)`. Holder is given back only at 146, 179 and 186, all of which need the errand or its result. A missed 'brings' has nothing after it either. Find (138) needs `item.Holder == v.Me.Id`, so the card cannot return. I lower the severity because losing it is also an ordinary outcome of the search (30% not found, then 40% late), and Holder is read nowhere in game/core or game/src except this card and the save clean-up. The harm is a wrong and silent ending, not a lost working item.

## A story errand cancels the orders of a household member the player has just tabbed away from
game/core/Sim/Story/Errands.cs:130 — claimed should fix; second reader: yes / should fix

1. Mira has an errand open, from her own answer or from a neighbour's story that needs her there (own_company 'over', hardly_known 'evening'). 2. The player gives Mira orders, say cook and then shower, and presses Tab to control Jonah of the same house. Control() leaves Mira's current use and her queue alone, so those orders would normally carry on. 3. Ordered() returns false for anybody whose Role is not 'player', so the errand is not held. 4. On the next life minute Send (337) calls SendAbout, which calls CancelAction. That stops the cooking and empties the queue (Actions.cs:261), and Mira walks off on the errand. The rule that an order always comes first holds only while she is the controlled one. Read from source, not run.

Second reader: Control() clears only a walk to nowhere (`Type == "go" && Next?.Type == "idle"`), so her use and queue stay. Errands.Ordered 130: `if (agent.Role != "player" || ...) return false`. In Send, Kept covers sleep, eating, toilet, bathing, shifts and the like, but not cooking or a waiting queue. `steered` is false for her, so 337 calls SendAbout, which does `if (RunningActivities(agent).Count > 0) CancelAction`, and CancelAction sets `agent.Queue = new List<QueuedUse>()` (Actions.cs 261). One correction: if the errand was already being held by her orders, errand.Held gives it 10 more minutes (GRACE) after the switch, so it is not always the very next minute.

## Somebody whose autonomy is off is walked across the lane by a neighbour's story
game/core/Sim/Story/Errands.cs:224 — claimed should fix; second reader: yes / should fix

1. The player sets Mira, a household member not being controlled, to autonomy 'off', which means nothing self-started. 2. Neighbour Nia gets own_company and chooses 'Ask Mira over'. That answer is not marked Asking, so no question is put to the player. The errand's Who is Nia and Mira. 3. In Tick, Away(Mira) is true because she is off, but that only counts Waited while somebody is already there, and stops the errand only after more than 45 such minutes. Until then the code goes on to line 224. 4. Send() checks Kept() and whether the person is steered, never Autonomy.Acts, so SendAbout cancels what she was doing and walks her to Nia's. If she arrives in time the evening happens; if not, she is left standing on the way. Wait() at 314 does respect 'off' for a host. Read from source, not run.

Second reader: own_company picks its other from Neighbours with no check on autonomy or on the played household, and 'ask' (Everyday 37) has no Asking(). Its errand 'over' has Who = Me and Other. In Errands.Tick 202-206 Away() is true for a resident set to off, but it only does `if (errand.Waited > PATIENCE) {...continue;}` and `if (there.Count > 0) Waited++`, then falls through to Send at 224. Send checks Kept and steered only, never Autonomy.Acts, so SendAbout cancels what she is at and walks her over. A walk fits well inside the 45 minutes, so the evening normally happens. The off check in Simulate.MaybeDecide is not on this path. Autonomy.cs says off is 'nothing self-started'.

## The pie contest can be accepted after it is over
game/core/Sim/Story/Situations.Lane.cs:792 — claimed should fix; second reader: yes / should fix

1. two_cooks comes up on Friday at 18:00 (Find only asks that Saturday is at least a day off) and waits 24 hours. It has no Still. 2. On Saturday at 16:00 the card still says 'A pie each, on the Green, on Saturday'. The player picks 'Take part'. 3. Table() (827) calls HostGathering for today, 12:00 to 15:00. HostGathering does not check that the time has passed, so it adds the event and posts it. 4. The errand's Until is EndsAt - 15, already gone, so on the next tick it ends with 'The pie contest did not happen'. 5. The event closes as over with nobody come and everybody on the lane invited, which then fits the nobody_came card: 'Mira had people round today, or meant to ... and nobody went'. 'Offer to be the judge' does the same. Read from source, not run.

Second reader: two_cooks has no Still (the default is always true) and no Waits of its own, so it waits WAITS = 1440. Its Find needs only `Saturday(v) - Today(v) >= 1`, and Hours run to 20:30, so a card from Friday after 15:00 is still open after the contest's end at 15:00 on Saturday. Table (827) calls HostGathering for day Marks(v), 12:00 to 15:00. HostGathering checks only host, duplicates and end after start, not whether the time is past, and posts it to the board. Pies finds the event, Until = EndsAt - 15 is past, so Errands.Tick 195 ends it with 'did not happen'. Happenings.Advance 237-241 marks it over with Came empty. That meets nobody_came's Find (kind 'gathering', Invited contains them, `Came.All` true when empty). 'judge' goes the same way.

## A neighbour can put a supper or a pie table on the calendar in the name of the player's own person
game/core/Sim/Story/Situations.Lane.cs:331 — claimed should fix; second reader: yes / should fix

1. A supper of the played household's draws nobody. 2. nobody_came fits neighbour Ren, with v.Other being the player's host Mira. Ren is not played, so he answers by nature. 3. 'Get the others to come tomorrow' (331-339) is not marked Asking(), so ByNature may choose it. It calls HostGathering with Mira as host, at her house, tomorrow, with every grown person outside her household invited. 4. The player was never asked. The board says Mira is having people round, and the guests come to her house. If nobody comes she also gets 'Nobody, twice' at -10 (348). two_cooks 'Offer to be the judge' (785) has the same gap: Table(v, v.Other) makes the player's person host a table on the Green on Saturday. Read from source, not run.

Second reader: nobody_came's Find does not exclude a host of the played household. 'shame' (Lane 331-344) has no Asking(), so ByNature 350 (`!(answer.Asks && Touches(view))`) lets a neighbour choose it. It calls HostGathering with host v.Other!.Id for tomorrow, inviting every grown person of other houses, and Town.Post says '{first} is having people round'. The 'again' result can then give the host 'Nobody, twice' at -10. two_cooks 'eat' (785) calls Table(v, v.Other!) with no Asking() either. In mitigation, at the base MaybeHost could already make an uncontrolled housemate a host, but it skips the controlled person (`if (agent.Role == "player") continue`), and this does not. No marks are lost.

## Keeping the love note adds attraction days later without checking whether either has a partner by then
game/core/Sim/Story/Situations.Heart.cs:40 — claimed should fix; second reader: yes / small

1. Mira answers the note card with 'Keep it, and say nothing'. The result is due in 4 to 6 days. 2. In between Mira becomes a couple with Jonah, or Ren, thought to have written the note, becomes a couple with somebody else. 3. The result (40-46) does not call Free(v), as the other two answers do (28, 33). It gives Mira +6 attraction and +5 closeness toward Ren, a memory each, and the line 'Mira is more and more sure that Ren wrote the note, and likes the idea'. If Mira and Ren are themselves a couple by then, the line is just as wrong. Read from source, not run.

Second reader: Heart.cs 40-46: the Later of 'keep' goes straight to `Feel(v, v.Me, v.Other!, ("attraction", 6), ("closeness", 5))`, two memories and the line, with no Free(v). The 'answer' result (28) and the date offer in 'ask' (33) both ask Free(v). Still = Free covers only the open card. Director.Come 412-428 checks only that the people exist and never asks Still. So a partner found within the 4 to 6 days is ignored. The effect is a small nudge and a wrong line, so small rather than should fix.

## Results and choices about a partner are still told after the couple has broken up
game/core/Sim/Story/Situations.Heart.cs:129 — claimed small; second reader: yes / small

First case: Mira answers 'A jealous partner' with 'See less of Ren', 'Ask Ren to supper' or 'you choose your own friends'. The couple breaks up in the 2 to 5 days before the result. The results at 129-135, 136-142 and 143-149 do not check PartnerOf, so the lane says 'Jonah feels more sure of Mira now', or 'is not jealous any more', about his ex. Second case: the card 'An ex wants to talk' stores the partner as Third when it opens. Mira breaks up with Jonah while it is open. Still (105) only checks the ex, so the card goes on offering 'Tell Jonah, and go together' with the hint 'Your partner will trust you more', and choosing it gives trust and an errand for three. Read from source, not run.

Second reader: The three 'jealous' results (Heart 129-135, 136-142, 143-149) never ask PartnerOf, and Director.Come does not ask Still, which is what holds the partner check (151). So '{O} feels more sure of {M} now' or 'is not jealous any more' is told about an ex. For 'ex', Third is stored when the card opens. Still (105) is only `Tie(v, v.Me, v.Other!) == "ex"`, and 'tell' is offered on `v.Third != null` (85) with the hint 'Your partner will trust you more', so it stays on offer after that partner has gone, gives +12 trust and starts the errand for three.

## After borrower and lender move in together, paying back is told as not having enough money
game/core/Sim/Story/Situations.cs:144 — claimed small; second reader: yes / small

1. Mira lends Nia 20 marks, and the repayment is due in 5 to 7 days. 2. Nia moves in with Mira, for instance as her partner. 3. The result only checks the purse, which is now the same one, so Nia sets out to pay (Situations.Lane.cs:197). 4. Hand() returns false because both are in one household. The line at Situations.Lane.cs:243 then says 'Nia came to pay Mira back, but did not have enough. The 20 marks are still owing', and Mira gets a memory of it, although the shared purse is full. The twenty marks borrowed for the rent do the same at Situations.Home.cs:321. No marks are lost. Read from source, not run.

Second reader: Lane 197: `if (good && Purse(v, v.Other) >= Marks(v)) return Off(v, "back")`. Purse goes by HouseholdId, so it reads the shared purse. The 'back' errand has no While, and as it is no answer's Goes, the Still check at Errands 185 is skipped. Hand (Situations.cs 144) begins `if (from.HouseholdId == to.HouseholdId || ...) return false`, so 243 records '{O} still owes me' and says '{O} came to pay {M} back, but did not have enough'. Bonds.Relocate does change HouseholdId on moving in and leaves the Later rows alone. The rent loan does the same through Home 303 and 321. No marks are lost.

## Cards about somebody at home close with a false reason when that person moves out or leaves school
game/core/Sim/Story/Situations.Heart.cs:309 — claimed small; second reader: yes / small

Still becomes false for more than one reason, but Past gives only one. 'Trouble at school': the child turns 18 while the card is open, Youth becomes null, and the lane says the child 'has caught up at school without help' (Heart.cs:308-309). The same is said if the child moves to another house. 'A quarrel at home': one of the two moves out, and it says they 'have made it up between them' while the resentment is unchanged (Home.cs:265-266). 'The state of the kitchen': the other one moves out, and it says the house 'is tidy again' when it is not (Home.cs:226-227). Read from source, not run.

Second reader: Director.Tick 100-102 calls Overtaken, which says Def.Past(view) whatever made Still false. 'report': Still is `HouseholdId == ... && Youth is { Grade: < 70 }`, but Past is always 'has caught up at school without help'. Youth is set to null in Upbringing 363. house_row: Still includes both living there, but Past is always 'have made it up between them'. chores: Still includes the other living there, but Past is always 'is tidy again'. Bonds.Relocate changes HouseholdId while cards are open, and Farewells does not step in because the person still exists. It is a wrong line only.

# words
## School result card says the child was not at school while they are sitting in class, and the grade change is lost
game/core/Sim/Story/Situations.Heart.cs:401 — claimed should fix; second reader: yes / should fix

The answers card comes after the school day; Marks holds youth.SchoolDays at that time. Both answers use Then(1,1), which Director.cs:405-406 makes due the next day at 9:00 plus a hash of up to 10 hours. SchoolDays only goes up at the 14:30 bell (Family/Upbringing.cs:145,220). When the result falls before 14:30 (about 55% of draws) and the child is in class, SchoolDays <= Marks still holds: the player reads 'X was not at school that day, and the answers were no use' (401) or 'X studied, but was not at school that day' (411). Both are untrue, and the +14/-8 or +8 grade never comes.

Second reader: Followed whole path. Card comes only 14:36-20:00 (Heart.cs Hours = (14.6, 20)), and What stores SchoolDays, already raised by that day's 14:30 bell. The errand is normally done the same evening, then Director.Schedule: day = floor(Day)+1, Due = day*1440 + (9 + Hash*10)*60, i.e. 9:00-19:00 the next day. SchoolDays rises only in Upbringing.Marked, called when ofDay >= SCHOOL_END (14:30). Come() has no in-class check and fires on the half hour from 8:00. So for a due time before 14:30 (5.5 of 10 hours, about 55%) 'youth.SchoolDays <= Marks(v)' holds at Heart.cs:401/411, the false line is told, the function returns before the Grade change, and the Later row is already removed. Nothing retries it. Exception: an errand finished after midnight moves the result a day on. New on this branch.

## People who live in the same house are asked to 'come over'
game/core/Sim/Story/Situations.Home.cs:76 — claimed should fix; second reader: yes / should fix (wording only)

The illness card picks its helper with GrownOf(Others(v)), and Others includes housemates; the warmest is usually the partner at home. The card then offers 'Ask Ren to come over' (111) and the results say 'Ren came over and looked after Mira' (131) or that Ren could not come over (132), though they share the house. The same lack of a household check: Situations.Heart.cs:118-136 (jealous: 'Shall we just let T move in?', 'Ask T to supper' about a housemate), Situations.Lane.cs:705-753 (old_row: 'left the letter at O's door', which is their own door), Situations.Lane.cs:598-604 (pupil coming to the house for a first lesson).

Second reader: Home.cs:76 'One(v, GrownOf(Others(v)).Where((a) => Warm(v, v.Me, a) >= 40 && !Working(v, a)))'; Others only leaves out Me (Situations.cs, Neighbours is the filtered one). No household check in the answer's When, the errand or the text, so a partner at home gives 'Ask Ren to come over' and 'Ren came over and looked after Mira'. Correction: the pick is random by day among all warm enough, not 'the warmest'. The siblings hold too: jealous uses Others(v) minus partner and kin (a lodger or friend in the house), old_row uses Who(v, m.About) with no household test and goes to 'door:' + Other.HomeChunkId, pupil uses Others(v) (its fee answer tests HouseholdId, so housemates are expected) and says 'is coming to M this evening'.

## Unanswered rent card says 'it came to nothing' while the rent is still owing
game/core/Sim/Story/Situations.Home.cs:277 — claimed should fix; second reader: yes / small

The household is behind with the rent and the rent card comes. The player leaves it until it lapses. The rent situation has no Unanswered text, so Director.Silent (Director.cs:191) writes the default from Situations.cs:67: 'X did nothing about it, and it came to nothing'. The arrears are unchanged and still being counted.

Second reader: The rent definition sets Still and Past but no Unanswered. On timeout Director.Tick: 'if (view.Def.Still(view)) Silent(...)', and Still is Arrears > 0, so Silent is reached only while rent IS owing. It writes the default 'X did nothing about it, and it came to nothing' to the journal and Past. Arrears are untouched. That nothing changes is settled; the sentence is what misleads. No money effect, so small.

## 'Leave work' answer and 'left work early' for somebody who has not gone to work yet
game/core/Sim/Story/Situations.Home.cs:367 — claimed should fix; second reader: yes / small to should fix

Director.Taken (Director.cs:211-217) rules out anyone on shift or travelling, so the promise card can only be raised before the shift, usually at home in the morning. The player answers at once with 'Leave work, and go to O'. The lines read 'X is leaving work early' and later 'X left work early and went to see O', with 'the rest of the day's pay' lost, though X never went to work. It is only true if the card waited until X had arrived.

Second reader: Director.Taken excludes anybody with a 'shift' or 'ride' action, so the card is raised only off shift. promise.Find asks only for a work day and Minute <= End-90, with no check that they are at work. Hours start at 8:30; dye works and reading room start at 10, ferry and clinic at 9 (Catalog.cs:118-132), and a played person who did not go in also qualifies. Answering at once runs WalkOut, which sets OffDay (the whole day off, not the rest of it) and says 'is leaving work early', then 'left work early and went to see O'. True only if the card waits (up to 240 minutes) until they are at work. The choice itself, losing the shift, is real; only the words are false.

## Answer to 'Hide the false weight' talks about a slip nobody mentioned
game/core/Sim/Work/WorkTrades.cs:192 — claimed small; second reader: yes / small

At the stall, the false weight moment comes up and the player picks 'Hide the false weight, and say nothing'. The reply is 'The slip is under W. The weight is under the turnips.' Neither the card nor the answer mentions a slip; it is left over from an older label.

Second reader: WorkTrades.cs:192 returns 'The slip is under W. The weight is under the turnips'. The prompt at 189 mentions no slip. Commit e0d9aaee changed the label from 'File the slip under W' to 'Hide the false weight, and say nothing' and left the reply as it was.

## 'An evening alone' card is untrue with a party planned or a full house
game/core/Sim/Story/Situations.Everyday.cs:34 — claimed small; second reader: yes / small

own_company's Find checks only Social < 45 and that there is a friend. A person with low Social who has an invitation for that evening, an evening shift, or housemates at home gets the card 'An evening alone', with 'There is nothing planned for this evening' and 'Too many evenings by myself'.

Second reader: Everyday.cs:34 Find is only 'v.Me.Needs.Social < 45 && Friendly(v, 12) is { } other'. Director.Begin/Taken add only: not asleep, in class, on shift or riding, not at a wedding, farewell, birthday or date now running, no birth due soon. None looks at invitations for this evening, own hosted events or housemates (Alone() exists but is not used here). The text then states flatly 'There is nothing planned for this evening', and the home answer can record 'Too many evenings by myself'. The evening shift part is weak: jobs end at 18:00 at the latest.

## Stale cards give a reason that did not happen
game/core/Sim/Story/Situations.Everyday.cs:56 — claimed small; second reader: yes / small

Still fails for several reasons but Past always gives one. own_company (56-57): the two fall out while the card waits, and it says the person has had company since. fine_day (347-348): a falling-out in the morning gives 'The day is nearly over'. Also Situations.Home.cs:226-227 (chores: the housemate moves out, and it says the house is tidy again), Home.cs:265-266 (house_row: one moves out, and it says they made it up), Heart.cs:308-309 (report: the child leaves school or home, and it says they caught up without help).

Second reader: Checked each pair. own_company Still = Social < 65 && !BadBlood, Past always 'has had company since'. fine_day Still includes !BadBlood, Past with fine weather always 'The day is nearly over'. chores Still includes same household, Past always 'is tidy again'. house_row Still includes both living there, Past always 'have made it up between them'. report Still includes same household and Youth not null, Past always 'has caught up at school without help'. Director.Tick and Answer both print Past whenever Still fails; only a person leaving the lane is caught elsewhere (Farewells). The falling-out cases are the likely ones, moving out during a one-day card is rare.

## 'Fine day' and 'sat in the sun' under a cloudy sky, and a 'day off' for people without a job
game/core/Sim/Story/Situations.Everyday.cs:27 — claimed small; second reader: yes / small

Fine accepts 'cloudy' weather (Weather.cs:18). On a cloudy day the card says 'It is a fine day' (325), offers to sit out in the sun (334) and reports that they sat in the sun on the Green (360). DayOff (30) is also true for somebody with no job, who then 'has the day off'.

Second reader: Everyday.cs:27 Fine excludes only rain, storm, snow, fog, wet and below 8 degrees. 'cloudy' is a normal kind (Weather.cs:18, about a quarter of days, Wet false), so it passes, and the text says 'It is a fine day' and 'sat in the sun on the Green'. DayOff starts 'Commute.Schedule(v.World, a) is not { } job ||', true for anyone without employment, so a jobless or retired person 'has the day off'. The cloudy part is arguable as 'fine', but 'sun' is wrong; the test only uses clear weather.

## Old row card contradicts the memory it quotes
game/core/Sim/Story/Situations.Lane.cs:707 — claimed small; second reader: yes / small

Mira has an 'argument' memory such as 'Had it out with Nia' (SocialOffers.cs:351) or 'Had a row with Nia' (SocialStories.cs:228). old_row picks it and quotes it, then goes on to say that Nia has never heard how Mira feels. She was told in the row being quoted.

Second reader: Lane.cs old_row takes any 'argument' memory of its own aged 2-40 days and quotes row.Text. SocialOffers.cs:351 gives the one who argues 'Had it out with {target}' as 'argument', and SocialStories.cs:228 gives 'Had a row with {b}'. The plain text then says '{O} has never heard how {M} feels'. Only the plain voice says so; the gruff, old, teen, keen and shy variants do not, so it depends on who has the card. It also needs Resentment >= 6.

## 'Go and have supper with them now' happens in the evening or the next day
game/core/Sim/Story/Situations.Lane.cs:314 — claimed small; second reader: yes / small

The nobody_came card is answered in the morning with 'Go and have supper with them now'. The errand is set for 18:12 that evening, or for the next evening if answered after 17:36. Nobody goes now.

Second reader: The label at Lane.cs:314 says 'now', but the errand uses Round, From = Evening(v) = 18:12 today, or tomorrow when the clock is past 17:36. Cards come from 8:30. The answer's own line then says 'is going to have supper at O's this evening' or 'tomorrow evening', contradicting the button but telling the player the truth at once.

## Storm thanks speak of 'that night' for a daytime storm
game/core/Sim/Story/Situations.Lane.cs:452 — claimed small; second reader: yes / small

The storm card can come from 6:30 in the morning (Hours 6.5-23.5). The player answers it with the lamps by day; the later line still says the other person has thanked X for the lamps 'that night'.

Second reader: storm has Hours = (6.5, 23.5) and Find checks only the weather, being at home and somebody outside. The lamp answer needs only that lamps exist. Its Later always returns '{O} has thanked {M} for the lamps that night'. Nothing checks the hour.

## Peacemaker 'Stay out of it' may say two people are no nearer making up after they have
game/core/Sim/Story/Situations.Lane.cs:155 — claimed small; second reader: yes / small

The player picks 'Stay out of it'. In the 3 to 5 days before the result the two make up by themselves. If the letter branch is not drawn, the line still says they are no nearer to making it up, because BadBlood is not looked at again.

Second reader: Lane.cs Later for 'out': 'return wrote ? ... : $"{v.O} and {v.T} are no nearer to making it up"', where wrote is only Luck(stamp, 0.45). BadBlood is not asked, unlike in the 'table' and 'post' answers of the same card. Director.Come does not call Still before a result. A feud can end by itself or by the player in the 3-5 days between.

## Bed warning says 'there are only one to spare'
game/core/Menu/NewGames.cs:78 — claimed small; second reader: yes / small

In a new game, make a household with two or more under-fives and exactly one bed left over, for example five people over five and two little ones in a house that sleeps six. The warning reads 'and there are only one to spare: one more will go without'.

Second reader: NewGames.cs:78: 'house.Sleeps - grown <= 0 ? "is none" : $"are only {Count(house.Sleeps - grown)}"', and Count(1) is 'one'. With 5 aged five or over, 2 under five and 6 beds: short_ 0, later 1, so the block runs and reads 'there are only one to spare: one more will go without'.

## 'Teach somebody' goal step is done at once by a skill the other person already had
game/core/Sim/Life/GoalForks.cs:33 — claimed small; second reader: yes / small to should fix

BestPupil takes the highest skill of anyone close, with no starting point kept. Choose the teaching path of the cooking goal while a housemate or friend already has cooking level 2: the step 'Somebody close to them at cooking level 2' is complete at once, and the ending says X has taught somebody else to cook, naming a person X never taught. The logic goal does the same (98-104, 150, 158).

Second reader: GoalForks.cs:33 BestPupil is the highest current Skills.Points of any housemate or friend (>= 40), with no baseline. LifeGoals.Check marks a step as soon as have >= need, so a friend already at 40 cooking points finishes it on the next check and pays 10 marks. The second step (cook on 8 days) still has to be met, though it counts all earlier days too. On finishing, SecondLine 'has taught somebody else to cook' and Told with {pupil} = the most skilled one close are told whoever taught them. The logic goal has the same code with a lower bar (20 points).

## After 'Stand by the crew', losing the job is told as missing the promotion
game/core/Sim/Life/GoalForks.cs:128 — claimed small; second reader: yes / small

At the work goal's fork the player gives up the climb and picks 'Stand by the crew'. The person then loses the job or retires. The line says they lost the job before getting the promotion, or retired before reaching the top, which is the path they turned down.

Second reader: GoalForks.cs Lost: 'case "work" when CareerOf(v) == null: return ... "retired before reaching the top" : "lost the job before getting the promotion"'. It never reads v.Held.Path, and Check calls Lost before anything about the path. The same line is told, noted and spread as news to friends. The long ending ('had plans at the work, and nothing came of them') is neutral.

## Keepsakes with plural names break the grammar
game/core/Sim/Story/Situations.Home.cs:142 — claimed small; second reader: yes / small

The household keeps something of a dead relative whose name is plural in Passing.cs:14 (reading glasses, garden gloves). When the keepsake card comes it reads 'Nia's reading glasses means a lot to Mira. This morning it is not on its shelf', and later that the glasses 'has not turned up' (178).

Second reader: Passing.cs:14 THINGS contains 'reading glasses' and 'garden gloves'. keepsake What = "{name}'s {kept.What}" and the texts are fixed singular: '{What} means a lot to {M}.', 'This morning it is not on its shelf.', '{What} has not turned up'. No plural handling.

## Rent card reads '1 mark of rent are owing'
game/core/Sim/Story/Situations.Home.cs:278 — claimed small; second reader: yes / small (rare)

While the rent card waits, or after a part payment, the arrears come down to exactly 1 mark. The text has a fixed 'are': '1 mark of rent are owing' (278) and '1 mark are still owing' (330).

Second reader: Text confirmed: Home.cs Cause is '{Word(ceil arrears)} of rent are owing', and the agent's refusal is '{Word(ceil owed)} are still owing', while the neighbouring branch does choose 'is'/'are'. The card needs Arrears >= 2 to come up, so 1 is reachable only if the weekly rent falls due while the card (one day) or the agent errand (up to two days) is open and the purse pays the week plus all but one mark of the back rent (Simulate.ChargeRent: Arrears = back.Unpaid). Possible but very rare.

# start
## After typing a name, the next click anywhere on the page is lost, including Begin; with keyboard or pad the focus jumps back to the top
game/src/Menu/MenuLayer.NewGame.cs:330 — claimed should fix; second reader: yes / should fix

New game > Your own household > click into First name (typing is optional) > click Begin, Dress them first, +1, Add someone, a trait or a house. Mouse-down moves focus from the LineEdit to that button. FocusExited queues Later(...), which runs before the mouse is released. The focus owner is now a Button and not a LineEdit, so Redraw() calls DrawStart(), and that runs Clear(body) and Clear(sheetFoot) (lines 64-65). The button being pressed is removed from the tree. These buttons fire on release (HudParts.Button sets no ActionMode), so Pressed never comes and the first click does nothing. It happens every time a name field is left, even when nothing was changed. The lane number field does the same after a new number (line 124: Take, then DrawStart). By keyboard or pad: open the second person, go through both name fields and one step on. The focused button is freed, Redraw() was given no focus name, and the next press lands on FirstFocus(body), the first person's card. Going forward therefore never gets past the name fields of any person but the first; only going backwards (Shift+Tab) reaches the ages, traits and ties. Found by reading, not run.

Second reader: I followed the whole path by reading and found no guard. MenuLayer.NewGame.cs:330: `line.FocusExited += () => Later(this, () => { if (IsInsideTree() && page == "new" && start == "own" && GetViewport().GuiGetFocusOwner() is not LineEdit) Redraw(); });`. It does not check whether anything changed or whether a mouse button is down. HudParts.Later is CallDeferred, so it runs at the end of the press frame. HudParts.Button sets FocusMode.All and leaves ActionMode alone, so buttons fire on release. Redraw calls DrawStart, which runs `Clear(body); Clear(sheetFoot);`, and Clear does RemoveChild plus QueueFree. The pressed button, Begin included, has left the tree before the release, and Godot drops mouse focus for a removed control, so Pressed never fires. A second click works. The exception is a press and release handled in the same frame. Lane number: Take redraws only if the number changed (line 118 returns early otherwise). Keyboard and pad: Redraw() gets no focus name, so line 98 restores nothing. The next key finds no focus owner, and MenuLayer.cs:346-349 grabs FirstFocus(body), the first BaseButton. With person 2 or later open, that is the first person's shut card, so going forward loops. Correction: with the first person open, focus lands on their own trash or -10 button, so only one key press is lost. New in this branch, and not in the earlier reports.

## On 'A new lane' every house but Ash is nearly bare, and a household of the player's own goes into one of those by default
game/core/Menu/NewGames.cs:45 — claimed should fix; second reader: yes / small to should fix (content gap: playable, nothing breaks)

New game > Your own household. The lane defaults to 'A new lane' (MenuLayer.NewGame.cs:43). Lane() uses Worlds.CreateFurnishedLane (LaneInteriors.Arrange) for the classic lane only; a fresh lane is Casts.CreateLane, which never fits the houses out. Ash House is always lived in there (Casts.cs:97), so HouseFor picks an empty Birch, Cedar, Maple, Willow, Moss or Orchard. In LayoutData.g.cs:192-207 plus Furnish.PIECES these have a cupboard, a sink, a bed and a few comforts: no toilet, no shower or tub, no counter, stove or fridge. The same house on the classic lane has a kitchen, a bathroom and inner walls. The tab's tip promises 'The same houses, and other people in them'. People can still eat from the cupboard and wash at the sink, so it is playable. The commit text speaks of fitting out only the classic lane, so this may be a known limit, but it is not on the settled list and nothing tells the player.

Second reader: NewGames.cs:45: `lane == FRESH ? Casts.CreateLane(seed) : Worlds.CreateFurnishedLane(seed)`. LaneInteriors.Arrange has one caller, CreateFurnishedLane (Town/Lane.cs:19). Casts.CreateLane runs Casting.Empty, Place, Between and Open. Open only calls Furnish.Ensure, Enjoy and SettleBath, and no Furnish list holds a toilet, shower, counter, stove or fridge. In LayoutData the non-Ash houses have only a bed, a cupboard, a sink or a bench. ownLane defaults to NewGames.FRESH (MenuLayer.NewGame.cs:43). Casts.cs:97 always fills ash-house and takes 5 or 6 of the 7 houses, so the default pick, an empty house first (HouseFor), is one of the bare ones. The tab's tip says 'The same houses, and other people in them'. In mitigation, merge e5f89364 says 'New games on the classic lane begin with the houses fitted out', so the limit looks deliberate, but it is not on the settled list and the player is not told. Cupboard, sink and beds work, and there is no bladder need, so nobody is stuck.

## A new lane can begin its first day in a storm, fog or rain: the fair first day is not set for it
game/core/Sim/Story/Casting.cs:284 — claimed small; second reader: yes / small

Casting.Empty sets Rhythm, AshBath and Costs on the town but not FairStart, which Worlds.CreateLane does set (Town/Lane.cs:34). TownState.cs:29 says 'New lanes start clear or cloudy'. Begin any game on 'A new lane', with its own people or a household of the player's own. Weathers.WeatherAt gets fairStart false, so each three-hour block of day 1 takes the seed's raw roll: about 36 in 100 are rain, fog or storm in spring. The same number always gives the same bad morning. On the classic lane this cannot happen.

Second reader: Casting.cs:284 sets `(town.Rhythm, town.AshBath, town.Costs) = (true, true, true);` and no FairStart. The only assignment in game/core is Town/Lane.cs:34, inside CreateLane, which Casts.CreateLane never calls. Casting.Empty uses CreateWorld and resets world.Town to null first. Weather.cs:91 is the only softener: `if (fairStart && Math.Floor(day) == 1 && kind != "clear") return TABLE["cloudy"];`, and WeatherOf passes `world.Town?.FairStart == true`. The clock starts on day 1 at 9:24. The spring branch gives rain from 64, fog from 82 and storm from 92, so 36 in 100 per three-hour block. This goes against TownState.cs:29, 'New lanes start clear or cloudy', and docs/swarm/looks/second/README.md:19. The effect is only a wet or foggy first day. The fresh lane is new in this branch.

## Somebody of seventy or more can be given a post in the plan and loses it at the first midnight
game/src/Menu/MenuLayer.NewGame.cs:349 — claimed small; second reader: yes / small

Your own household > add a person of 70 to 90 > Work: pick a place. The button is offered to anyone grown, and HouseholdPlan.Edit and Problem set no upper age. Begin, played as somebody else in the house. Casting.Employ gives them the post, and Casting.Spare may first take it from a neighbour. At the first new day Lodging.Work (Family/Lodging.cs:65-71) sees years >= RETIRES (70) and a role other than player. It removes the job, tells the lane they have retired and gives them the memory 'Hung up my coat ... for good'. A household that counted on that pay loses it after one day, and the menu gave no warning.

Second reader: The Work button is gated only by `if (Grown.Is(person.Years))` (MenuLayer.NewGame.cs:349). HouseholdPlan.Edit clears a career only for `made.Years < Grown.YEARS` or an unknown career, Problem() has no upper age, and OLDEST is 90. Casting.cs:127 employs anyone grown, and NewGames.cs:101 may Spare a neighbour out of that post first. On the first new day Family.Tick calls Lodging.NewDay, then Work. Lodging.cs:65: `if (years < RETIRES || agent.Role == "player") continue;` with RETIRES = 70, then SetEmployment to null, the 'retired' memory and the notice. The made-up cast avoids this on purpose (Casts.cs:120: `years[k] < Lodging.RETIRES - 2`), but the player's plan does not. It needs a person of 70 or more with a post who is not the one being played at midnight; the played person keeps the job. Retirement at 70 is an existing rule and the player is told when it happens. The fault is that the menu offers the post without warning.

# life
## A baby who is asleep and only needs changing gets the parents out of bed again and again. They cannot help, then a neighbour steps in and it counts as neglect
game/core/Sim/Family/Care.cs:136 — claimed should fix; second reader: yes / should fix

Found by reading, not run. The branch changed the trigger from `if (infant.Crying is since) Hear(...)` to `if ((infant.Low ?? infant.Crying) is since) Hear(...)`, and Low keeps counting while the baby sleeps.

1. At 19:30 or later a baby drops off when Rest < 82, Fed > 40 and Comfort > 40 (line 124). Clean is not checked, so it can be at 45, for example.
2. Asleep, Clean falls 0.09 a minute, so it passes 28 (CRIES) after about 3 hours. The baby only wakes when Clean < 16 or Fed < 26 (line 116). It therefore sleeps up to 133 more minutes (about 185 for a toddler) with Low set and Crying null.
3. Six minutes in, Hear calls Rouse on a sleeping adult (lines 188-199). Their sleep is cancelled, they lose 3 energy, get the "Up in the night" moodlet, and Tend is set for 30 minutes.
4. That adult chooses what to do next, but Care.Offer returns at once because `infant.Asleep` (line 352), so no care is offered and they go back to bed. The next minute Tend excludes them, so the second parent is woken the same way. Both are woken again every 30 minutes.
5. After 80 minutes (130 if an adult at home is awake) SeenTo runs (line 213). A neighbour "heard them crying" although nobody cried, the parents get "Stretched thin", and Missed goes up by 1.
6. Only 0.4 is forgiven each midnight, so about four such nights in a row pass TOO_OFTEN (2.5) and the baby is taken away for a day (line 282).

In the player's own household the notice at line 187 also reads "<name> is asleep". On the base commit a sleeping baby never reached Hear. Possible fixes: do not rouse or count a miss while the baby is asleep, or let Offer give the change to a sleeping baby whose Low is set.

Second reader: I followed the whole path by reading and found no guard. It was not run, so how often it happens is unmeasured.

Falling asleep ignores Clean: Care.cs:124 `(night ? infant.Rest < 82 : infant.Rest < 24) && infant.Fed > 40 && infant.Comfort > 40`. Asleep, Clean falls 0.09 a minute (line 112) and only `infant.Fed < 26 || infant.Clean < 16` wakes the baby at night (line 116). From 28 down to 16 takes about 133 minutes, about 185 for a toddler. A baby fed at bedtime with middling Clean stays above Fed 26 for all of it.

Lines 130-136: `if (infant.Asleep) infant.Crying = null;`, then `infant.Low ??= infant.Crying ?? now; if ((infant.Low ?? infant.Crying) is { } since) Hear(...)`. Hear never tests Asleep. Only the 'is crying' moodlet checks Crying.

From 6 minutes, line 198 calls Rouse on a sleeping non-player adult: broken-night moodlet, Energy -3, CancelAction, Tend = now + 30. The only source of a care intent is Care.Offer (called from Decisions.cs:691), and line 352 is `if (infant.Asleep) return;`. So Tend does nothing and nobody can tend the baby. The next adult is roused a minute later, and each again once Tend runs out after 30 minutes.

At 80 minutes with everybody asleep, or 130 with an adult awake, line 213 calls SeenTo, which does `infant.Missed += 1` and gives the parents 'Stretched thin'. The 130-minute case is only just inside the 133-minute window for a baby. Midnight forgives 0.4, so four such nights in a row give 2.8, which is over TOO_OFTEN 2.5, and TakenIn follows.

It is new on this branch: the base had `if (infant.Crying is { } since) Hear(...)`, and Crying is null while asleep. The nearby tests cover a hungry baby who drops off (WantTests ALittleOneDroppingOffHungry...) and an awake baby (LongRunFixesTests), not this one.

Small correction: SeenTo resets Clean to 88, so it is about one miss a night. Being taken away needs several bad nights in a row; the pointless waking needs only one.

## Neighbours who rent can choose "Buy the house" for the savings goal, but no neighbour can ever buy, so the goal never ends
game/core/Sim/Life/GoalForks.cs:76 — claimed should fix; second reader: yes / minor

Found by reading, not run.

1. A renting neighbour (Adele or Ren at Birch House in Classic, or any rented home in a cast lane) takes the "save" goal and finishes its first two steps.
2. LifeGoals.Check calls Waits, which turns neighbours by itself. The lean is 0.3 + neatness * 0.5 + chance * 0.5 > 0.55 (GoalForks.cs lines 79 and 236), so a person of average neatness takes way "b" about half the time or more.
3. The next step needs `Home.Tenure == "own"`. Tenure only becomes "own" through HomeHousing.SetTenure or MoveHome, and their only callers are the player's commands (src/Hud/HudSimCommands.cs lines 147 and 156), or when the lane is first cast. No simulation code buys a house for a neighbour.
4. The goal stays open however much they save. After 24 days GIVE_UP drops it (LifeGoals.cs lines 607-609), and ChooseAlone picks again in the same call. Suggest adds 40 to any goal already begun (line 509), so "save" normally comes out on top and is taken up again with Path still "b".

The neighbour is held on an impossible goal for most of the game, keeps being pushed toward shifts, and rarely gets to another goal or an ending. On the base commit the third step was a sum of marks they could reach. Possible fixes: offer this fork only to the played household, or let a neighbour actually buy when the purse covers it.

Second reader: I followed the whole path by reading and nothing blocks it. The severity is lower than claimed.

The fork is offered to anyone who rents: GoalForks.cs:79 `If = (v) => Home(v)?.Tenure != "own"`, with no check for the played household. For a neighbour, Waits (line 236) turns at once: `LeansSecond(view) + Hash * 0.5 > 0.55 ? "b" : "a"`. With LeansSecond = 0.3 + neatness * 0.5, a neatness of 0.5 already gives 0.55, so nearly everyone of average or higher neatness goes to 'b'. That is more often than the claim says.

The next step needs `Home(x)?.Tenure == "own"` (line 76). In game/core and game/src, Tenure becomes "own" only in HomeHousing.SetTenure, HomeHousing.MoveHome and Casting.Own. The first two are called only from the player's commands (HudSimCommands.cs:147 and 156), and Own only when a household is cast (Casting.cs:84). Lodging.cs:149 only makes rented homes. GoalBalanceTests buys the house for its own test driver, so it hides this.

After 24 days GIVE_UP only does `held.Since = now; Choose(world, agent, null)` (LifeGoals.cs:608-609). Path stays 'b', nothing marks the goal as failed, and Suggest adds 40 for a goal already begun (line 509), so it can be picked again in the same call.

The base had no fork, and its third step was a sum of marks (SaveFor 7) that could be reached.

Why lower: the neighbour is not truly locked in. A started romance replaces the goal (lines 601-604), rent arrears lose it (GoalForks.cs:138), and the goal pick takes the second or third offer about 40% of the time (lines 617-618). The player sees a neighbour announce they will buy the house and never do it, with a goal stuck for 24 days or more. No crash and no harm to the save.

