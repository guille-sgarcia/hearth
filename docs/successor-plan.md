# Plan: Hearth as the successor to The Sims 4

30 December 2026, against `claude/core-loops-1797745750` at `cde8794`. This replaces `docs/roadmap.md` as the order of work once accepted.

## The bet

> **They remember, they react, and you can see why.** One neighbourhood, no loading, one price, playable offline on Mac and Windows.

Hearth should not try to out-content The Sims 4. It should be the game where people feel like people. That is where Hearth's code is already deepest: feelings on seven axes, witnessed scenes, gossip that loses strength as it spreads, reputation with reasons, a journal that names causes, and generations that carry on without the player.

Today that depth is almost invisible. Nobody can hug, nobody has a voice, small smiles do not read at play distance, and the person you play has no will of their own. **Most of this plan is about making existing depth visible, then giving it more to work with.**

### Why there is an opening, and why it will not stay open

- The Sims 4 is steady, not collapsing: about 22,700 average players on Steam in November 2026, 86% positive reviews. It lists 118 DLC entries at $1,621 before discounts. Its base game is free, so Hearth's price competes with $0.
- EA paused "Project Lotus" (reported to be Project Rene) in October 2026 to put "Project Evergreen" first for The Sims. A September 2027 target exists only as an insider rumour.
- Paralives sold 1 million copies in its first month at $39.99 with a small team. Its average player count then fell from 35,442 to about 1,000. The cause is not proven, but reviews mention bugs and thin features.
- inZOI and Paralives both now say they are working on personality and reactions. The position is not unclaimed; Hearth has to do it better, on screen.

**What "successor" should mean here:** players who start a second week, not a launch spike.

## Where the game stands

Run on 30 December on a GTX 1050 Ti (a 2016 budget card), i5-9400F, 8 GB memory, Linux, 1920x1080.

| | Result |
|---|---|
| Core tests | 1,261 of 1,261 pass |
| Scripted first day, real mouse and keyboard input | 53 of 53 steps pass |
| Mac and Windows export | Both export without errors after adding presets. Not yet opened on a Mac or a PC |
| Exported build (Linux, same settings) | Starts, loads people, plays |
| GPU time per frame, Low | 12 to 16 ms (60 fps needs under 16.7) |
| GPU time per frame, High | 52 to 70 ms. **High is the default on every machine** |
| Frame rate measured | 30 to 45 on Low, 11 to 15 on High. Pessimistic: debug build, virtual display, auto-scaling off |
| Everyone on screen | 20 s on High, 8 s on the later Low run. Both had people cached by an earlier run, so a first launch is slower |
| Sim cost | 0.15 ms per step for nine residents. Not a problem today |

What costs the time on High: rendering at 70% scale saves 19.8 of 54.9 ms, sun shadows cost 9.5, bounced light (SDFGI) 9.1, SSIL 2.7, 4x MSAA 2.3, glow 1.4.

**Strong:** social memory and consequence, families and generations, room scoring, safe saves, the creator's body and face controls, light and weather, "why did they do that" explanations.

**Weak:** what there is to do, who you can be, where you can go, and how people look and move at the moments that matter.

## The plan

Each phase has a gate. The next one starts when the gate passes, not on a date.

### Phase 0. Make it real: one branch, one click to play

Everything else depends on people being able to open the game.

1. **Land the stack.** `main` holds an early prototype; the game is 383 commits away in draft PRs #190 and #191. A trial merge shows four conflicts, all in retired files. Merge, tag, and make `game/` the only game.
2. **Ship builds from CI.** Add Windows x86_64 and universal macOS presets, an icon and a version number. `*.bin` must be in the export filter or there are no people, and macOS needs ETC2/ASTC textures switched on. Every merge to `main` should produce both downloads.
3. **Pick the picture setting by a short GPU test** at first launch. Ship pre-cut starting residents, and stop dropping the people cache on every build.
4. **Find the unexplained 10 ms** a frame on Low (GPU 14 ms, frame 26 ms), using a release build on a real screen. Trace the repeated `indexing did not unpair geometries from light` renderer errors, and the process that hangs on exit after a still.
5. **Fix what costs trust:** autosaves of different games overwrite each other; a person added in the creator inherits someone else's skills, traits and life record (`core/Creator/Draft.cs:94`).
6. **Clear the ground for agents.** Remove the retired TypeScript, Tauri and Electron trees once the layout generator and building kit are moved out of `src/`. Correct `risks.md`, `PORT-STATUS.md` and `engine.md`, which contradict the code.

**Gate:** you open a downloaded build on your own Mac and your own PC, play a day, save, quit and reload. Low holds 60 fps at 1080p on the GTX 1050 Ti, and Medium holds 60 on a base Apple Silicon Mac.

### Phase 1. My story: the first hour

1. **Let the played person live.** `Decisions.cs:209` returns "wander" for whoever you control, so an idle played person stands still while their needs run down. Give them the residents' chooser when idle, obeying Full, Low and Off, with any click overriding at once. They never start a breakup, a big purchase or a child alone.
2. **Start from your own people.** New game always loads the same nine adults on the same lane. Add "New household": make one to eight people of any age, with relations, and move them into a house. `Lodging.NewPerson` and `Found` already build people and households from nothing.
3. **A different lane each time.** Generated starting casts, some with children. Keep the current cast as "Cinder Lane classic".
4. **Close the skill loophole.** Study and Write skip the daily limit other skills use, so logic or writing can go from nothing to mastery in about half a sim day.
5. **Watch five newcomers** play for 30 minutes, without helping.

**Gate:** four of five newcomers make a person they like, reach the end of day one without help, and ask to continue. A played person left alone for seven days on Full never starves.

### Phase 2. Seen and felt: people you care about

This is the phase that decides whether Hearth is loved. It is mostly judgement, so it needs your eye more than any other.

1. **Choose the look.** `vision.md` says stylised; the people work moved to life-size realism, and close up they read as mannequins. Render the same four residents three ways (current, mildly stylised, strongly stylised) at portrait, talking and play distance. You pick one. It becomes a one-page look guide.
2. **Touch.** A paired-action system: two roles, one clock, hands that find the other person's body. First set: hug, kiss, comfort, hold hands, cuddle, high five, pick up a child, slow dance, shove. Today a kiss is two people swaying separately.
3. **Voice.** An invented language, with laughs, sighs, cries and a baby. The mouths already move. This is the cheapest large gain in charm.
4. **Readable feeling.** Mood carried in posture and walk first, then face. Stronger expressions with distance.
5. **Toddlers and children who move like it.** Toddlers stand by the cot today. They need to toddle, fall, reach up, throw a tantrum and be carried.
6. **Show the memory.** When someone acts on a memory, show it: a glance, a line that names it, a journal link back to the scene.

Pilot the animation route before committing: six clips made by a human animator or from retargeted motion capture, compared blind with the code-typed ones.

**Gate:** from unlabelled clips at play distance, ten strangers name the right mood out of six 75% of the time. After 20 minutes, four of five can describe two residents' personalities and one consequence of something that happened earlier.

### Phase 3. Home: build it, own it, move

1. **One building per lot.** The whole world holds a single editable house (`Types.cs:497`), so after editing Ash House, pressing Build in Birch reopens Ash. Store buildings by lot, with a save migration. Everything below needs this.
2. **Move house, and two empty plots** that can become real homes: owned, slept in, visited, commuted from.
3. **More to build with:** 12 doors and 16 windows (one of each today), 20 wall finishes, 12 floors, free rotation, search and price filters, and 250 placeable objects (100 today; some of the 257 existing prop models may be usable).
4. **More to wear:** 60 garments and shoes (23 today) and 25 hairstyles (10 today), including coily, braided and covered hair. Hide the 41 catalogue items that are not drawn yet.
5. **Share a home or a person as a file.** No server needed.

**Gate:** a first-time player builds and furnishes a two-room house in under 20 minutes. A household moves lots with its money, furniture and memories intact.

### Phase 4. A life worth a second week

Depth on the one lane, before any new place.

1. **Traits that change behaviour.** Personality is five sliders that nudge scores. Add 12 traits, then 24, each with its own action, a blocked action, a different reaction and a mood rule: jealous, hot-headed, romantic, loner, ambitious, generous, gossip and so on.
2. **Situations.** A story director that picks from 30 to 40 events using facts already in the world: a secret comes out, two friends want the same evening, a relative asks to stay, a rival goes for your post. Each has a cause, two answers and a later result.
3. **Social moves:** plan a date, propose, a wedding on the Green, ask a favour, tell or keep a secret, lie, insult, warn someone about someone.
4. **Work that surprises.** Eight moments per workplace that use its trade and people, against eight shared by all ten today.
5. **Things to do that develop:** real recipes, two-player chess and cards, a garden that grows, paintings that hang on your wall.
6. **Goals with forks and failure,** and a three-generation family as the showpiece.

**Gate:** 20 outside players have the build for two weeks. At least 40% come back in week two, and median play passes 10 hours. **If this fails, stay here.**

### Phase 5. Grow the town

Only after people stay.

1. Turn the compiled-in lane into town data: streets, lots and workplaces loaded, not hard-coded across many files.
2. Evening places: a tavern, baths, a library, the shore. Then a second street, still without loading.
3. Several posts per workplace (each career holds one resident today), so grown children can find work.
4. Remove the every-pair social upkeep and create figures only near the camera, so 40 and then 100 residents stay affordable.
5. Pets, starting with one very good cat.

**Gate:** 40 residents, 60 fps on Medium on the target machines, and a 28-day unattended run with no one stuck.

### Phase 6. Release

Order matters: Steam's Next Fest takes unreleased games only, so Early Access must come after it.

1. Private test, public demo, store page with real footage, one Next Fest, Early Access.
2. Move to .NET 10 before the public build (.NET 8 support ended in November 2026).
3. Signing and Apple notarisation, credits and licences, opt-in problem reports.
4. After Early Access: data mods (furniture, clothes, dialogue), then languages, then gamepad play.

## What Hearth will not do

- Compete on realism, city size or live AI chat. inZOI has more money for all three.
- Add a system while a daily loop (eat, sleep, talk, work, family) still looks wrong.
- Sell the basics separately. Seasons, families and pets belong in the game.
- Need an account or a connection.
- Add pets, 100 residents, script mods or a second district before the Phase 4 gate.

## How to work

- **Small merges.** No branch over about 2,000 changed lines or a week old. A 70,000-line pull request cannot be reviewed.
- **Watch the game weekly.** Agents can write and test code; they cannot tell whether a hug looks tender or a line is funny. Reserve that time.
- **Every visual change comes with stills or a clip from the running game.** Every rule change comes with a soak run.
- **New simulation events store an id and arguments, not English text,** starting now. It costs little today and makes translation possible later.
- **People for the parts that need them:** an animator, two to four voice actors, a composer.

## Decisions for the owner

| Decision | Recommendation | Needed by |
|---|---|---|
| Art direction | Mild stylisation, confirmed from side-by-side stills | Phase 2 |
| Business model | One price, no paid basics, Early Access on Steam | Phase 3 |
| Licence | Settle how contributors, mods and your own store release fit PolyForm Noncommercial | Phase 3 |
| Signing | Apple Developer account. Windows signing for individuals is limited to the US and Canada through Microsoft; elsewhere use a company, a certificate or Steam | Phase 4 |
| AI-made content | Keep a register of which art, sound and text is AI-made, for Steam's disclosure | Now |
| Name | Check that "Hearth" is free to use for a game | Before a store page |

## How sure this is

- **Measured here:** tests, exports, frame times, stills.
- **Read in code and cross-checked by a second reviewer:** the gaps above. The wrong-house bug and the cloned-person bug were read, not reproduced.
- **Judgement:** the bet itself, the phase order, and the player-test thresholds.
- **Unknown:** performance on any Mac or modern PC, how sound comes across, and whether strangers find it fun. Nobody outside the project is known to have played it.

## Sources

Read on 30 December 2026.

- The Sims 4: [Steam page](https://store.steampowered.com/app/1222670/The_Sims_4/), [Steam DLC data](https://store.steampowered.com/api/dlcforapp/?appid=1222670&cc=us&l=english), [SteamCharts](https://steamcharts.com/app/1222670), [EA, 21 October 2026](https://www.ea.com/news/building-eas-next-chapter)
- Paralives: [Steam page](https://store.steampowered.com/app/1118520/Paralives/), [Steam news](https://store.steampowered.com/news/app/1118520), [player figures](https://simscommunity.info/2026/10/01/the-sims-4-pc-charts-revenue-aug-26/)
- inZOI: [Steam page](https://store.steampowered.com/app/2456740/), [developer posts](https://store.steampowered.com/news/app/2456740)
- Release: [Next Fest rules](https://partner.steamgames.com/doc/marketing/upcoming_events/nextfest), [Steam platform rules](https://partner.steamgames.com/doc/store/application/platforms), [.NET support](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core), [Microsoft signing](https://learn.microsoft.com/azure/artifact-signing/quickstart)
