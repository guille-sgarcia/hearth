# Stories: who you begin with, what comes up, how it ends

What the `story` stream added, and what the view can read and send. The rules live in `game/core/Sim/Story/`, `Sim/Work/WorkMoments.cs` and `WorkTrades.cs`, `Sim/Life/LifeGoals.cs` and `GoalForks.cs`, `core/Creator/HouseholdPlan.cs` and `core/Menu/NewGames.cs`.

## Beginning

- **Lanes.** `NewGames.CLASSIC` (seed 7, the nine people the game always had) or `NewGames.FRESH` with any whole number. `Casts.CreateLane(seed)` makes five or six households of 10 to 16 people, always with children and somebody old, one post each or none, and a handful of old ties between houses. The same seed is the same lane.
- **Your own household.** `HouseholdPlan` is an immutable plan: `Add`, `Remove`, `Edit`, `Relate(a, b, kind)`, `Options(a, b)` (only what could be: romance is for the grown, and never within a family), `Problem()` (why it cannot begin, in words, or null), `Purse`, `House`. One to eight people, 0 to 90 years. Under five is an infant with a cot. Somebody has to be eighteen.
- **Houses.** `NewGames.Houses(world)` lists all seven, empty ones first, with who has each and how many it sleeps. Choosing a lived-in house means its people were never on this lane. Maple, Willow, Moss and Orchard now have places for eight beds.
- **Starting it.** `NewGames.Begin(new NewGame(lane, seed) { HouseholdId, AgentId }, chance)`, or `{ Own = plan, Play = index }`.
- **The menu** asks through `IMenuHost.Homes(lane, seed)`, `Houses(lane, seed)` and `Begin(game, makeOver)`. The plain page is `src/Menu/MenuLayer.NewGame.cs` (`HudPreview --menu=new`, `new:fresh`, `new:own`). `StartHome.About` says who a household are to each other.

## What comes up

`Director` runs on the life minute. It looks for a situation (`Situations`, 41 of them) whose facts hold for somebody now. There are 0.8 to 4.4 days between one and the next, none comes twice in 24 days, nobody is in another within four days, and nothing comes up for two days after a death. The played household is five times likelier to be the one. Residents answer by their nature at once. The played household is asked, and has a day; after that they do as they would have.

Each answer does something now, and something again days later that somebody remembers. A cousin who is asked to stay really comes to live there.

| Read | What |
|---|---|
| `Director.Waiting(world)`, `HudState.Story` | The card to answer, or null: `Title`, `Cause`, `Text`, `Choices` (id, label, hint), `Me`, `Other`, `Until`. `Kind == "goal"` is a goal at a turning (`Until` is 0) |
| `Director.Lately(world, all)` | What has been going on, newest first: `Line`, and `Came` once it is known |
| `Endings.Of(world, id)` | What the lane remembers of a person: `Text` ("how Mira came to cook for the whole lane"), `Good` |
| `world.Life.Story` | All of it: `Open`, `Later`, `Past`, `Endings` |

| Send | What |
|---|---|
| `HudCommand.StoryReply(askId, answerId)` | Answers the card, situation or turning. What happened comes back as a notice |
| `HudCommand.Work(agent, "answer", "first" or "second")` | As before, for a moment at work |

The journal has new kinds: `story`, `legend` (an ending told again) and `goal_lost`. The plain card is `src/Hud/Story/StoryCardView.cs`; it can be put by and opened again. `HudPreview --story=records` or `--story=goal` shows one, and `Director.Start(world, kind, agentId)` puts one up at once if it holds.

To add a situation: one entry in a `Situations.*.cs` with `Find`, `Cause`, `Text` and its answers, and its facts in `tests/Sim/SituationsTests.cs`, which then tries every answer of it.

## Work

Each workplace has six moments of its own, told in its trade with its own two people. Most have an answer that comes back days later (`Echo`), if they still work there. The eight that could happen anywhere come up about a fifth as often as they did.

## Goals

Eight goals turn one of two ways after a step or two (cook, work, mend, love, save, street, write, mind), with other steps and another ending (`GoalForks.cs`). Five can be lost (work, love, friend, mend, save) and may be tried again after twenty days. `LifeGoals.Turning(world, agent)` is the choice and `LifeGoals.Turn(world, agent, "a" or "b")` takes it. How a goal ended is kept, and somebody brings it up of an evening now and then.

## Saves

Everything is optional under `life.story`, `life.goals.held[]` (`path`, `turned`, `asked`, `failed`) and `life.work.asks`, and repaired on load. An older save grows it on its first tick, and a goal it was in the middle of goes on as it was.
