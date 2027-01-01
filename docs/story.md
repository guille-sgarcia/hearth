# Stories: who you begin with, what comes up, how it ends

What the `story` stream added, and what the view can read and send. The rules live in `game/core/Sim/Story/`, `Sim/Work/WorkMoments.cs`, `WorkTrades.cs` and `WorkEchoes.cs`, `Sim/Life/LifeGoals.cs` and `GoalForks.cs`, `core/Creator/HouseholdPlan.cs` and `core/Menu/NewGames.cs`.

The rule under all of it: **what a story says has happened has happened in the world.** Whoever pays has paid. Whoever goes round has walked there. What has moved on since is said to have.

## Beginning

- **Lanes.** `NewGames.CLASSIC` (seed 7, the nine people the game always had) or `NewGames.FRESH` with any whole number. `Casts.CreateLane(seed)` makes five or six households of 10 to 16 people. The same seed is the same lane, whatever was played before it.
- **Your own household.** `HouseholdPlan` is an immutable plan: `Add`, `Remove`, `Edit`, `Relate(a, b, kind)`, `Options(a, b)`, `KinOf(a, b)` (what they are by way of somebody else), `Posts(career)`, `Problem()` (why it cannot begin, in words, or null), `Purse` (nought is allowed), `House`. One to eight people, 0 to 90 years. The whole house is checked after every edit, and the lane reads the same family out of it (`Kinship`).
- **Houses.** `NewGames.Houses(world)` lists all seven. `NewGames.Beds(house, plan)` says in words who will lack a bed, now and as the little ones turn five; "" when nobody will. A workplace has two posts; a neighbour who had one the plan takes never did. Nobody of seventy or more is given one.
- **Fitted out.** A new game on a new lane ends with `LaneInteriors.Live`: every lived-in house gets the classic lane's plan for it (kitchen, bathroom, inner walls), a sofa, a lamp in every room, a bed for each person and a cot for a little one, colours no other house on the lane has, and pictures and a pastime by who lives there. It is free. The extra beds stand in places worked out beforehand with build mode's rules (`PLACES`), so nothing is searched for at the start, and as anybody would set them (`HousePlanTests`): a bed's head to a wall, no bed or cot within 1.5 m of a stove or fridge, half a metre from a bed to a sofa, a chair at the table for each of up to six. So they sleep eight at Ash, seven at Willow, six at Birch, Maple, Moss and Orchard, four at Cedar. Nobody on the lane has a first name of the household the player made. `Casts.CreateLane` by itself stays bare; saves and empty houses are left alone.
- **Starting it.** `NewGames.Begin(new NewGame(lane, seed) { HouseholdId, AgentId }, chance)`, or `{ Own = plan, Play = index }`. Somebody old at the start has at least 24 days (`Lifespan.Settle`).
- **The page** is `src/Menu/MenuLayer.NewGame.cs` (`HudPreview --menu=new`, `new:fresh`, `new:own`). A fresh lane shows its number, to type and to copy.

## What comes up

`Director` runs on the life minute. It looks for a situation (`Situations`, 32 of them) whose facts hold for somebody now. The played household has a clock of its own, 1.8 to 4 days between one and the next; the rest of the lane has another. None comes twice in 24 days (11 when the played household has gone three and a half days without, 7 after five). Nothing comes to somebody asleep, at work, on the ferry or at a wedding, to a house with a child two days old, or for two days after a death. Residents answer by their nature at once; the played household is asked, and has a day (less for a storm or a loud neighbour).

**Causes.** An open card knows the very thing it came of (`StoryAsk.Ref`: a memory, a promise's hour, a broken piece). `Situation.Still` asks after it every minute, when the card is shown, when the answer comes, and results look at the world again on their day. A card whose cause has gone closes by itself with a line (`Past`, with an empty `Answer`), and an answer to it returns `Ok: false` with that line. Somebody who dies or leaves ends it with a line, too.

**No answer.** A card nobody answers does nothing (`Situation.Unanswered`), and says so beforehand (`Situation.Else` where something does follow: a parent stays at home). 

**Whose say.** `Consent` is the one place that knows who may be moved, or signed up, without being asked. What the player has told somebody to do is done to the end, also after Tab (`AgentLife.Told`). Only the player's Stop ends it (`Consent.Stop`), the list with it. Whatever would break into it asks `Consent.Yields` first: only hunger under 18 or energy under 6, a danger, or a later order does. And since every stop goes through `Actions.StopAction` or `CancelAction`, and those through `Consent.SetAside`, what was left is kept (`AgentLife.Aside`) and taken up again after. No neighbour's story sends for anybody of the played household or hosts in their name (`Consent.Settles`, and `StoryAnswer.Asks` where the errand cannot say it). Whoever has autonomy off goes only where the player has answered that they go. A card belongs to the household it came to: while another is played it is neither shown nor answered; it waits for as long as it said, and then they settle it themselves. Tab goes round the household the player set out from, then house by house, and Shift+Tab back the same way (`Consent.Next`).

**Who lives here.** Nobody of the played household moves out, or takes a child along, unless the player answers the card that asks ("A place of one's own"): not for being grown, not for want of a bed, not after a parting. Without an answer they stay. A house has room while it has a place for another bed, and a little one in a cot takes up none (`Lodging.Why`).

**The little ones** (`Care.Days.cs`). Where everybody grown has work on a day, one stays at home; they take turns. The played household is asked before the first such day ("Who is with the little ones?"): one of them, on half pay for five days; somebody who likes them and is free; or a childminder for three marks a day, and they are out with them until somebody is home. Pay and fee are settled at the end of the day, by the part of it that was used, so changing back and forth gains nothing. It holds until it is changed at the cot ("Arrange who minds them"). The last one grown in the house does not go out of their own accord, and with nobody in, whoever is out for no reason comes home. Only the player's own neglect counts at their house: first a word from whoever heard the crying, then two days' notice, then the little one is fetched for a day, and not at all if it has stopped, or if the player has not had both cards before them in that house (`Neglect.Shown`). At a house nobody plays there is a word and no more. A little one who comes while everybody is at work brings one of them home for the day. `Care.StandIn(world, household, who)` has somebody mind them, in their own home and for nothing, while whoever brings them up cannot be there: it is no neglect and moves nobody.

**Errands.** Most answers are something to go and do. `StoryErrand` says who has to be there, where (`person:`, `home:`, `door:`, `piece:`, `event:`, `spot`), how long, and what they carry. People walk there after work, sleep and food; the played person goes when the player has nothing else for them to do: an order always comes first, and the errand waits ten minutes after it, or lapses and says so. One errand at a time each; and nobody waits more than three quarters of an hour for somebody asleep or at work. When all are there they talk, or lay hands on the thing, for as long as it takes; then it has happened, and is told. If it does not come about, that is told, and nothing comes of it.

| Read | What |
|---|---|
| `Director.Waiting(world)`, `HudState.Story` | The card to answer, or null: `Title`, `Cause`, `Text`, `Choices` (id, label, hint; in no telling order), `Me`, `Other`, `Until`, `By` ("Without an answer by 14:20 tomorrow, nothing is done"). The clock drops to its ordinary pace while a card that waits four hours or less is up, and goes back after (`Director.Pace`). `Kind == "goal"` is a goal at a turning (`Until` 0, and `By` says that it waits) |
| `Errands.Of(world, id)` | What somebody is about for a story now: "Taking a loaf to Nia", or null |
| `Director.Lately(world, all)` | What has been going on, newest first: `Line`, `Came` once it is known, and `Done` (true, false, or null: nothing to go and do, or not yet) |
| `Endings.Of(world, id)` | What the lane remembers of a person: `Text` ("that Mira burned things for 24 days, and then one evening did not"), `Good` |
| `world.Life.Story` | All of it: `Open`, `Errands`, `Later`, `Past`, `Endings` |

| Send | What |
|---|---|
| `HudCommand.StoryReply(askId, answerId)` | Answers the card, situation or turning. What was said comes back as a notice; what comes of the errand is a notice when it is done |
| `HudCommand.Work(agent, "answer", "first" or "second")` | As before, for a moment at work: the first or second **as shown** |

The journal's kinds are `story`, `legend` (an ending told again) and `goal_lost`. The card is `src/Hud/Story/StoryCardView.cs`: a question like the boss's and the partner's, seated by `GameHud.SeatQuestions`; put by with its x, it waits among the notices (`scripts/story-cards.txt`). `HudPreview --story=relative` or `--story=goal` shows one, and `Director.Start(world, kind, agentId)` puts one up at once if it holds.

What an errand came to is a `Told`: a plain sentence is something done that has its results; `Fell(...)` is a meeting that came to nothing (no debt, no thanks, no follow-up); `Went(line, well)` keeps how it went for whoever tells what came of it. `While` and `Moot` on an errand end it when somebody else has settled it. Texts are plain: a hint says what the answer costs and brings, a line says only what happened, and one that did not happen gives no reason nobody checked.

No card comes to one person twice in 84 days, nor to one household more than twice while anything else fits. Somebody on their own has fewer that fit, so `Situations.Neighbours.cs` holds causes that need nobody else at home. Situations of weight 3 and up seldom fit and need not wait for the household's next turn.

To add a situation: one entry in a `Situations.*.cs` with `Find`, `Cause`, `Text`, its answers, `Still` and its `Errands`, and its facts in `tests/Sim/SituationsTests.cs`, which then has every answer carried out in the running lane. A card changes nothing by coming up: everything is done by an answer. What is bought to be taken to somebody has a `Price`, kept on the errand (`StoryErrand.Paid`), and goes back to the shop once if it is not given, however the errand ends. Marks move only by that, `Hand` (purse to purse), `Pay` (off the lane) and `Sold` (the shop); `StoryTruthTests` counts them. Whoever is quoted speaks through `Voice.Say`: child, teen, gruff, old, shy, keen, wag or plain.

Asking out, vows and partings belong to the social stories (`Sim/Social/SocialStories.cs`), not here.

## Going without

`Hunger`: somebody starving eats before anything else, sets out in time from the far end of the lane (out of company, off an evening out, and with the cupboard still spoken for), gets up for it at night, is let go first, and in a house with an empty larder is brought a plate out of a neighbour's. `Care`: a little one's neglect is counted by the need, asleep or awake, and brings somebody.

## Work

Each workplace has six moments of its own, told in its trade with its own two people. Every answer has something to come of it (`WorkEchoes`), and what comes back follows how the try went (`StoryLater.Well`). Which answer is put first changes by the day. What comes up is put to the player for everybody of their household (`WorkMoments.Waiting(world)`, `HudState.WorkAsk`; `Name` is empty for the one being steered), and without an answer nothing is decided. A household of several earners is asked no more often than one earner is.

## Goals

Eight goals turn one of two ways after a step or two, with other steps and another ending (`GoalForks.cs`). Five can be lost and may be tried again after twenty days. The player's own household is never turned for them: the goal waits. `LifeGoals.Turning(world, agent)` is the choice and `LifeGoals.Turn(world, agent, "a" or "b")` takes it. How a goal ended is kept, and somebody brings it up of an evening now and then, in their own way.

## Saves

Everything is optional under `life.story`, `life.goals.held[]` and `life.work.asks`, and repaired on load. An older save grows it on its first tick; a card of a kind there no longer is, is dropped. `life.feeling` and `life.mood` are saved as they were felt, so a loaded day goes the way it would have gone.
