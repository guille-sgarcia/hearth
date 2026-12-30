# Crime and police: what the two sides share

Code: `game/core/Sim/Crime`. Records in `CrimeTypes.cs`; calls in `Crime` (records, setting), `Detecting` (finding out), `Law` (what follows). Saved under `world.life.crime`, absent until used. All luck comes from `Life.Hash`, never `world.Rng`.
**Two rules.** Fields marked TRUTH (`Case.Doer/PlanId/Alibi/Stays`, `Clue.Maker/Planted/Source`, `Statement.False/Kept`) are never read by police code or the interface: read `Crime.File(world, caseId)`. Only side A makes clues; a call that finds nothing means there is nothing (yet) to find.

## Who writes what
| Record | Written by | Notes |
|---|---|---|
| `Case` | A makes it (`hidden`); after that only the calls below change it | kinds `killing attempt threat` (dark), `theft vandalism brawl noise lost` (small); states `hidden open cold charged solved closed` |
| `Clue` | A, as it happens | kinds `seen quarrel bought thing print cloth trace`; shows `motive chance means`; state `there found faded cleaned`; `Holder` set: a witness has it; `Lab`: points to nobody until read |
| `Statement`, `Suspect` | the calls | a false alibi is a statement; it shows as a `Clash` once something found contradicts it |
| `Custody`, `Hearing` | `Law` | states `held jail parole over`; `Ended`: `released served fined acquitted gone` |
| `CrimeEvent` | the calls | safe to show; `Crime.EventsSince(world, serial)`; kinds in `Crime.EVENTS` |

## Calls for B (on the sim thread; `by` is an officer's agent id, or `Crime.TOWN`; `skill` 0..1 is yours to work out)
| Do | Call |
|---|---|
| Cases to work on, one file | `Crime.Files(world)`, `Crime.File(world, id)` → `CaseFile` (clues, statements, suspects with `Weight`, clashes, hearing) |
| Tell the police | `Crime.Report(world, caseId, byAgent)` |
| Take, put away, take up again | `Crime.MayLead`, `Lead`, `Close`, `Reopen` |
| Search a spot | `Detecting.Spots(world, id, place?)` → `MaySearch(world, id, place)` → `Search(world, id, spotId, by, minutes, skill)`: effort adds up over visits, no luck; spots are listed whether or not anything lies there |
| Lab | `Detecting.ReadInLab(world, clueId, by)`; how long it takes is yours |
| Ask a witness | `Detecting.MayAsk`, `Ask(world, id, who, by, topic, way, skill, about?)`; topics `where saw heard about`, ways `calm firm clever`; the same question the same way once a day |
| Compare | `Detecting.Clashes(world, id)` |
| Name, clear a suspect | `Detecting.Name(world, id, who, by)` (null: done), `Clear` |
| How much is against them | `Law.Weigh(world, id, who)` → motive, chance, means 0..1, `Total` 0..100 (found and read clues only) |
| Arrest | `Law.MayArrest`, `Arrest(world, id, who, by)`: takes `Total` ≥ 45, sets the hearing for 10:00 next day |
| Hearing | runs by itself (`Law.Tick`): guilty at ≥ 60. More can be found until then |
| Let go, put a wrong right | `Law.Release(world, custodyId, by, wrong)`: wrong reopens the case |
| Who is locked in | `Law.Kept(world, id)`, `Law.CustodyOf(world, id)` |

Calls that can say no return the reason in words (`Refused`, or a string that is null for yes).

## Agreed limits, held in the calls and in tests
Children are never doer, victim, suspect, officer or witness. Nobody is arrested if that would leave a child without a home. Nobody runs a case of their own family or one they are named in.

## Setting
`Crime.DarkOf/SetDark`: `off`, `mine`, `everyone`. New games: `everyone`; saves without it: `mine`. Off drops every dark case, clue and cell.
The small cases have a switch of their own, `Crime.Petty/SetPetty`: on in new games, off in old saves until the station is given to them (B then calls `SetPetty(world, true)`). Otherwise Off would leave a police player with no work.

## Before and after a case (A, there now)
| What | Where |
|---|---|
| What somebody has against others, from their own memories | `Wrongs.Of`; who did a thing to whom is `Wrongs.Did` alone (to become `SocialStories.Parties` of swarm/join) |
| Grudges, sworn enemies (`PairBond.Sworn`) | `Brooding` |
| The path: `habits way thing alibi`, then the hour | `Plots`; the player's card: `PlotCards.Thoughts`, `Of`, `Do`, `Plots.Begin`, `Plots.Drop` |
| The one it is meant for | `Danger.Cards(world)`, `Lock`, `TellPolice` (makes a `threat` case) |
| The moment, its traces, finding, mourning, rumours, guilt, hush money | `Deed`, `Traces`, `Aftermath` |
| What the view draws there | `Crime.Scenes(world)`: `dust`, `sheet`, `outline`; never who |

**New for B.** `Danger.Word(world, caseId, who, by)`: an officer has a word with the suspect of a `threat`; it often ends the plan. A statement with topic `confess` can turn up by itself: name that person, and `Weigh` counts it. An `attempt` is reported by its victim at once; a `killing` opens when somebody grown finds the body, or the constable does after 14 hours. Clues of a sale lie at `ellison-stall`, things thrown away at `cinder-street`: search beyond the scene. Other visitors' prints and other enemies' quarrels are real clues too, and point the wrong way.

## Not there yet (A, next)
A person who is `Kept` is only on record: they still walk about. Children, fines, sentence, life after and flight follow with that, then the constable (`Crime.TOWN`) and the small cases. Until then nobody works a case on a lane without police, and it goes cold.
**From B:** `Station.Cells/Bench/Interview`, as on swarm/police.

## For tests
`CrimeSample.Stage(world)` (game/tests/Sim) sets up a solvable case with real witnesses, a fading print and a lab clue.
