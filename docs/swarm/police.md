# Police handoff

## Station options and approved site A

Approved A stands across from the ferry and dye works, nearer the homes. B leaves that frontage for the club. World metres, both on the south walk, within the current grid and paved length. Neither touches Alder or Hazel (Hazel ends at x 64).

| Site | Shell X | Shell Z | Door | Approach | Outside board |
|---|---|---|---|---|---|
| A | 68…84 | −25…−13 | (76, −13) | (76, −10) | (79, −12.4) |
| B | 98…114 | −25…−13 | (106, −13) | (106, −10) | (109, −12.4) |

Use the **max Z** door here. Mirror the usual workplace opening and approach. Join the door to the street graph at the same X on z −4.2. Keep the walk clear. The approved club is across the street at X 41–49.

Local coordinates from the front left, increasing X and depth toward negative Z. Front strip 4.5 m deep has office with two desks and case board (x 0–5), public lobby with bench and staffed counter (5–11), interview room (11–16). Staff passage at depth 4.5–6.5 connects all rooms. Rear strip has evidence and lab (0–5), lockers (5–8), then two separate 4 × 5.5 cells with individual wash corners. Separate cell doors off the passage. Public visitors enter interviews from the lobby.

## Clips for the action maker

Metres from floor, adult reference rig. Scale body targets to the actor, keep furniture targets fixed. Feet planted except on walks. Paired clips share start and release cues. All contacts gentle.

| Clip | Contact and timing cue |
|---|---|
| Write notes | Left hand holds pad 0.30 forward at 1.15 high. Right pen tip meets page during looping strokes. |
| Take prints | Standing at 0.90 high lab bench, 0.35 from edge. Left steadies card, right dabs sample 0.15 beyond edge, lifts clear. |
| Photograph | Right grip, left under lens, viewfinder at right eye. Pause at shutter, lower. Include crouch for low targets. |
| Cuff and receive | Adults facing 0.85 apart. Recipient offers wrists together in front at waist. Officer hands meet wrist sockets on close cue and withdraw. No struggle. |
| Escort and follow | Walk in sync 0.75 apart, officer on left, half a step behind. Right palm near other adult’s left elbow, release on turns. |
| Cell sit | Bench 0.46 high, hips 0.22 behind edge, feet flat, hands on thighs. Sit, idle, rise. |
| Interview and listen | Opposite seats 0.46 high, centres 1.55 apart, tabletop 0.76 high and 0.80 deep. Forearms on near edge. Open palm, nod, pause for reply. |
| Salute | Right fingertips to own temple, hold one beat, return to side. |
| Board review | Stand 0.55 off board, right fingertip touches card 1.45 high, trace sideways 0.20, lower. |
| Patrol | Reuse walk with brief left and right glances. Reuse notes on stops. |

## Approved career audit

Today the first rung gives the workplace task and choices below, practice and shift styles. The second gives work colours when an outfit slot is free and allows showing a new hand around even below 10 crew approval. The third adds dark trousers and a hat for active sites or chain elsewhere, and raises the attendance allowance from 8% to 20% before the day score falls. These two promotion benefits are shared across all ten places. Current board choices remain available from entry.

| Workplace | First rung today, keep | Second rung, proposed addition | Third rung, proposed addition |
|---|---|---|---|
| Harbor | Slip runner clears slips or waits for a boat | Desk clerk corrects a manifest | Tide officer changes departure order |
| Print shop | Apprentice prints notices or tides | Compositor lays out a page | Press foreman selects tomorrow’s run |
| Stall | Keeper serves or delegates | Stall buyer orders stock | Stall partner sets prices |
| Bakery | Oven hand chooses whom to serve | Loaf baker chooses a batch | Master baker accepts catering orders |
| Ferry | Pole hand takes a passenger or waits | Coxswain organises boarding | Ferry pilot adds a crossing |
| Dye works | Vat hand chooses a vat | Colorist mixes a custom shade | Master dyer approves a commission |
| Orchard | Picker routes fruit | Row keeper assigns rows | Orchard steward plans replanting |
| Kiln | Kiln hand sets out or refires a piece | Glazer chooses a finish | Kiln master books the kiln for others |
| Clinic | Visitor handles a visit | Ward keeper organises rounds | Clinic steward schedules home visits |
| Reading room | Reader chooses a lesson | Cataloguer orders books | Head reader starts a class series |

Extend clinic first if home visits gain a roster (fourth, rounds lead pairs staff, fifth, director opens evening hours). Stall merits two more with shared trade (fourth, market organiser allocates stalls, fifth, market chair schedules fairs). Keep the other eight at three until they have distinct responsibilities.

## Police progression

Each rank retains earlier duties. Shift credit alone cannot advance a police officer. The usual review, standing and raise request rules apply. Base days precede individual review offsets. Fitness 1 from Constable onward, earned through exercise or patrol on a police shift.

| Rank | Marks/hour | Logic / charisma | Boss / base days | New duties |
|---|---|---|---|---|
| Cadet | 5 | — | — | Desk, patrol, lost property |
| Constable | 7 | 1 / 1 | 6 / 5 | Calls, fines, statements |
| Sergeant | 9 | 2 / 1 | 18 / 7 | Lead a pair, plan shifts |
| Detective | 11 | 3 / 2 | 32 / 9 | Search, lab, interview, compare suspects, arrest subject to law |
| Inspector | 13 | 4 / 3 | 45 / 11 | Run cases and assign officers |
| Chief | 15 | 5 / 4 | 60 / 14 | Set priorities and review station standing |

## Implementation checkpoint

Site A uses the approved shell. The site is a public service in Workplaces.AllSites. The original WORK_SITES list still determines retail footfall. The route to every pre-existing workplace stays on its old graph. Station.Pieces supplies the solids, furniture and use points. Station.Cells(world) returns two walking targets at (77.55, −21.5, 0) and (81.55, −21.5, 0) in X, Z, story order. Station.Bench, Station.Interview and Station.Lab return one Waypoint each. The cells have screened wash corners. The interview door opens directly off the lobby.

On a new lane with petty cases enabled, recruitment runs at the day change. Eligible adults without jobs are hired first. If there are vacancies on opening, visiting officers lodge only where there is an unused bed in an unplayed, single-adult home. There are no further automatic lodgers. Existing staff keep their workplaces. Kit and Nell are relief desk faces when no local officer covers the counter. The paid local shift is 08:00–16:00. The relief desk uses the workplace face mechanism.

| Controlled trial, seed 1 | Cadet | Constable | Sergeant | Detective | Inspector | Chief |
|---|---:|---:|---:|---:|---:|---:|
| Keen | 0 | 12 | 20 | 29 | 44 | 64 |
| Normal | 0 | 12 | 24 | 37 | 54 | 75 |
| Lazy | 0 | 12 | 33 | 54 | 78 | 108 |
| Keen, interrupted | 0 | 17 | 25 | 37 | 52 | 72 |
| Normal, interrupted | 0 | 18 | 33 | 48 | 75 | 102 |
| Lazy, interrupted | 0 | 20 | 43 | 68 | — | — |

[36 checks passed](https://github.com/guille-sgarcia/hearth/actions/runs/52831277436). Interrupted profiles take every eighth shift off sick, finish other fourth shifts after three hours and receive an adverse review every seventh scheduled shift once eligible. Clinic top days were 58, 62, 88 steady and 72, 75, unreached interrupted. Stall top days were 54, 62, 85 steady and 61, 68, 108 interrupted.

These are elapsed calendar days from the PoliceCareerTrialTests shift harness. Each profile starts without practice, works scheduled weekdays with identical rest and meals, and relies on regular reviews with no vacancies blocked. Normal lifespan allows 28 + 84 days from age 18 to 65. This checks attainability under steady attendance. It does not estimate the distribution across autonomous lives. A full senior post blocks the review, direct promotion and asking the boss.

For the panel, ask Duties.DutyViewOf(world, Station.Id) for the desk and available non-case choices. Send the chosen id through Actions.PerformDuty. Use Crime.Files and Crime.File for the board and Detecting.Spots for search locations. Investigation.Start takes the file id, task, target and optional question details and returns a refusal or null. Tasks are answer, search (spot id), lab (found clue id), statement, ask (person id, topic, way and optional subject), name, clear, arrest, release (person id), assign (officer id), close and reopen. The order belongs to the shift and time only counts down after the walk. All legal decisions go through Law.

The other workplaces keep their entry choices. Once promoted, a played worker on shift may spend one additional decision each day on any unlocked responsibility. The pair of options per promotion appears through DutyView. The daily limit, goods, shift effects and market decisions use the existing save records.

## Shared contract check

The crime branch at a67d0883 is integrated. For a live station use Station.Cells(world), Station.Benches(world) and Station.InterviewChairs(world). Each returns a list of Waypoint values with X, Z and Story. These lists are empty outside paid lane play. Opening an older played slot installs the police career and place and calls Crime.SetPetty(world, true). Copying a world in memory does not change its settings.

[Hosted check](https://github.com/guille-sgarcia/hearth/actions/runs/52830250081) passed 30 tests and built Godot. On 60 matched staged cases (seeds 101–160), interviewing five neighbours solved 43 (71.7%), interviewing four solved 26 (43.3%). Both officers searched the same ground, read the sample at the lab, named the person indicated by the reading and asked the same two questions in a seeded order. The fifth visit costs 30 minutes. Each trial used the actual hearing result. The harness moved the officer between contacts and excluded travel and meals. This measures the benefit of checking one more neighbour on CrimeSample.Stage. Natural cases, common witnesses, travel and interrupted shifts may produce different rates.

The source check scans the station, police and investigation files under Sim/Work for the nine private fields and direct record access. The night relief is a duty face. The detailed glass case panel, escort animation and long simulation and rendering budgets are separate verification steps.

## Station model and checks

Rebuild with `python3 -B art/fittings/station.py`, sync with `bash game/tools/sync-models.sh` and reimport in Godot. Local origin is (76, 0, −19) in world X, Y, Z. The Yard mesh stays outside the cutaway. Facade includes the roof, clock and porch. Rooms and the single batch of partitions appear only when the focus enters the station and the camera is within 34 m. The blue lamps and desk shades use emissive surfaces. Godot imports mesh LODs and keeps the same material groups at distance. The [model check and full suite](https://github.com/guille-sgarcia/hearth/actions/runs/52832237570) passed all 1,632 tests. The [finished porch model](https://github.com/guille-sgarcia/hearth/actions/runs/52840239795) has 34,508 non-degenerate triangles, five materials and 62.9% softened corners. The exterior door disappears with the facade when the player enters. It has no separate swing animation.

The [shutdown comparison](https://github.com/guille-sgarcia/hearth/actions/runs/52835020135) reproduced the same unpaired light errors without StationShell, with it and after hiding the scene for a frame. [Godot 4.7.2](https://github.com/godotengine/godot/blob/4.7.2-stable/servers/rendering/renderer_scene_cull.cpp#L288-L294) tests the current mask when removing a light pair. LaneLayers now makes a rendering instance invisible under its old mask before changing the mask, preserving the node visibility that the cutaway watches. [Both software Vulkan checks](https://github.com/guille-sgarcia/hearth/actions/runs/52836218092) entered and left the cutaway and closed without renderer errors at 13 and 22 hours. These runs do not measure graphics card performance.

## Glass case panel handoff

Start with “Take the desk”. Show the current rank, shift time remaining and the duties from DutyViewOf. List Crime.Files by state and report time. Select by Id and refresh Crime.File after each order. Keep Title, Place, At, Victim, Lead and State visible. Offer “Answer call” (answer) if eligible. Show the current PoliceOrder.Task, walking state and Left in minutes. An order can be refused on arrival. Preserve the selection and show the reason.

| Next prompt | Read | Send to Investigation.Start |
|---|---|---|
| 1. Go to the scene and search a spot | Detecting.Spots with Label, Place, X, Z, Story and Done. Mark unfinished spots, including partially searched ones. Show the result even when nothing was found. | search with spot Id |
| 2. Read a sample at the lab | Clues with NeedsLab, Text, Place, FoundBy and FoundAt. After analysis show Points, Shows and Strength. If there are no samples, suggest talking to neighbours. | lab with clue Id |
| 3. Ask what happened | Residents and Statements by Who. Show Topic, About, Way, Text and At. Use Detecting.MayAsk for refusals. | statement with person and calm saw or heard, or ask with person, TOPICS, WAYS and optional About |
| 4. Compare accounts | Pair each Clashes entry by StatementId and ClueId. Display both texts and the clash. Let the player explore Law.Weigh for a selected resident, showing Motive, Chance, Means, Vouched and supporting Clues. | Return to search or ask for missing support |
| 5. Name or clear a suspect | Suspects by Who and State with Weight.Total out of 100. Keep contradictory evidence and alibis visible. | name or clear with person id |
| 6. Decide whether to arrest | Show Law.MayArrest verbatim if blocked and suggest the weakest evidence category. On success show Law.CustodyOf and the file Hearing when available. An arrest can end in release. | arrest or release with person id |

Gate each command by PoliceDuty. Constables can take statements and call for a detective. Never label a suspect guilty from a score. Reopen a cold case with reopen. An inspector may assign a detective by officer id or close a file. The interface should issue orders only, leaving changes to evidence and custody to the simulation.
