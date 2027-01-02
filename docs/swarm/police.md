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

## Second station pass

The room and the yard share the station model. A printed atlas carries the maps, cards and faces. The household basin and toilet generators now also feed the room mesh. The [last bake](https://github.com/guille-sgarcia/hearth/actions/runs/52847127166) has 54,960 non-degenerate triangles across the entire asset and seven materials. Only the exposed side of the cutaway draws. WallArt follows Walls Up. The wall behind the desk goes back to a stub on Cut and Down. The two sliding grilles share one mesh. The board replaces the rota with disclosed clues and joins readings that identify the same person. The front windows use the lane's glass, with two short-range unshadowed porch lights. The night desk and office stay lit.

The [controlled shutdown check](https://github.com/guille-sgarcia/hearth/actions/runs/52843270733) also saw a texture RID warning with the station absent. The comparison without reflection probes did not produce it. House reflections remain enabled. These captures do not establish frame times for an exported release.

## Measuring an investigation

The [real-clue check](https://github.com/guille-sgarcia/hearth/actions/runs/52844238471) used the same feud, weapon and absence of bystanders in 60 matched killings and 60 matched attempts with different plan IDs. Four visits, five visits and five visits with the stall and street gave 5, 5 and 11 arrests for killings and 1, 2 and 4 correct convictions. Attempts gave 46, 50 and 60 arrests and 14, 19 and 48 correct convictions. There were no wrong convictions. This excludes travel, time at work and competing calls. PoliceLeads.Places now gives the duty panel and residents the same next places from a disclosed sale, a street account or a missing object after a search. The suggestion is identical whether or not a clue is there.

To reproduce the [matched baseline](https://github.com/guille-sgarcia/hearth/actions/runs/52846863102), use the simulation at 28ea5994 and the tests from d5451536. Run each of 701, 751, 801, 851, 901 and 951 as FIRST with the command below. Concatenate the six detailed logs and pipe them into game/tools/police-loss.py.

```sh
POLICE_MIXED="$FIRST,50,10" dotnet test game/tests -c Release --filter FullyQualifiedName~PoliceMixedTests --logger "console;verbosity=detailed"
```

PoliceMixedTests sets up a 21-day feud between the same two people, varies the traits, then starts planning. Normal life determines whether, when and where the plan goes ahead, what method is used, who sees it and when it is reported. Take the first ten publicly reported killings or attempts in each group, copy each save twice and allow seven days of shifts. Both detectives start with equal skills. One follows a scripted choice of orders, the other is a resident acting on the half hour. This samples discovered files, not all plans, and the pair and their normal routines limit the places represented.

PoliceLoss runs after each investigation on a world that is then discarded. The all_read score uses Law.Weigh with every real trace marked found and read, including faded or cleaned traces. Statements already given, confessions, contradictions and checked alibis stay as recorded. No hypothetical testimony is invented. This measures the weight of existing traces, not the best outcome of every possible conversation. A plus in the trace list marks evidence pointing to the perpetrator. Each trace gives an ID, kind, sign, result and holder or spot. An unasked witness never answered the relevant topic. A withheld trace remained after the relevant question. Partial means the spot was searched without recovering that trace. The hearing column is proof at the last decided hearing. Acquittal leaves a named suspect on the board. Officer clearance is recorded separately. Shift, walking, blocked and moved columns are nine-minute samples, so brief orders may fall between samples. Interrupted orders were still outstanding when the shift disappeared. Repeated orders include returns to partly searched spots and attempts to reach somebody who moved.

The [audited replay](https://github.com/guille-sgarcia/hearth/actions/runs/52847606689) reproduced all 60 original outcomes, counts and walking samples. See [one row per discovery](police-loss.csv). In 14 of 18 killings the existing traces reached 60 when read. Only three careful files and no resident files did. Of 42 attempts, 30 careful and 31 resident copies could reach 60 with their existing testimony. Six careful files and no resident files did. Unasked witnesses held 231 traces against the perpetrator for the careful detective and 267 for the resident. A call or search was the most frequently issued order in 44 careful files and 42 resident files. In seed 705 the careful detective tried to answer 115 times, recorded 110 blocked samples and never found a clue. No officer cleared a suspect. Six resident hearings ended in acquittals with proof between 49 and 55. One careful killing and three attempts ended in correct convictions. Three careful suspects and two resident suspects were still awaiting a hearing at the cutoff.

The final 1080p check counted 12 visible colour surfaces and 22,504 near triangles closed by day, and 11 surfaces and 37,330 triangles with the rooms cut open and rota shown. This counts source surfaces under the station node before LOD and culling, without shadow passes or separately batched street foliage.

## Twenty killings below 60 at the end of careful play

[Per-file audit](police-thin.csv) of the [three approaches](https://github.com/guille-sgarcia/hearth/actions/runs/52849797460) at 2487f96d. The [replay](https://github.com/guille-sgarcia/hearth/actions/runs/52852091436) pins that simulation. Set POLICE_PROOF to the comma-separated seeds to replay. All 44 killings matched on place, method, minute, sightings, final score, all-read score and every trace. The table keeps the 20 with careful_all_read below 60. The hasty arm had 35 acquittals in 120 files (4 killings, 31 attempts), careful had three (1 and 2), residents none.

* Opening uses the crime trial's Most at disclosure, with all remaining traces found and read. The three opening fractions are motive, chance and means. Peak available repeats the measurement at event changes, omitting cleaned and faded evidence. Peak collected measures the actual file at those samples. Samples are nine sim minutes apart. A hearing dash means none decided. The end-of-run all_read also restores vanished evidence and retains later alibis, so it can differ from the peak in either direction.
* At opening, 23 of 44 killings reached 60, including 8 of 21 stairs cases, 6 of 14 dark cases and all nine candlestick cases. Peak available reached 60 in 26, peak collected in 19. No innocent grown resident reached 45 on the opening evidence. The highest was 30.
* Of the 20, 16 never reached 60 in the sampled available evidence. Seventeen had zero means at opening. Four crossed 60 before corroborating alibis (816, 904, 1770, 1853). Only 816 reached a hearing, where the same Law.Weigh calculation produced 37 after support for the alibi. No found evidence expired. Of the unasked sightings, all five belonged to the investigator, who cannot interview herself. Four missing home searches were at Willow House.
* The [crime trial at 18211228](https://github.com/guille-sgarcia/hearth/actions/runs/52848246725) printed 18 of 24 natural killings at 60 or more on opening and 44 of 53 attempts. [The later diagnostic run](https://github.com/guille-sgarcia/hearth/actions/runs/52849633856) printed 13 of 19 and 38 of 44. Both runs had incomplete jobs. Their lanes had a week of relationships before selecting different adult pairs, accelerated planning and different methods, including cups. Our two groups kept one feud and one pair, did not accelerate errands, and had no cup killings. These samples cannot establish a universal solve rate. No third group was examined.

## Varied towns, seven days after discovery

The [frozen pilot](https://github.com/guille-sgarcia/hearth/actions/runs/52855638369) at 70ee4e7e used NaturalCases.Natural(seed, 1) on 64101–64160. Four towns had no discovery. Each of the other 56 was saved once, then loaded three times with the same detective, skills and starting file. This is a calibration sample. It predates the new early arrest rule. The separate sealed set remains unopened.

| Approach | Killings solved | Attempts solved | Wrong charges including those repaired | Acquitted | Pending | Open without a charge |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Careful | 18/24 | 27/32 | 0 | 0 | 0 | 11 |
| Resident | 8/24 | 25/32 | 0 | 0 | 1 | 22 |
| Hasty | 6/24 | 23/32 | 0 | 14 | 1 | 12 |

All 14 acquittals were of the actual offender. An acquittal means the case fell short at the hearing. For an arrest that fails there, ReviewArrest deducts two shifts of progress towards promotion and six points of trust with the boss. The desk distinguishes legal permission to arrest from the proof still needed for a hearing.

The first [movement replay](https://github.com/guille-sgarcia/hearth/actions/runs/52854547937) took careful play from 13 to 16 solved killings. Duty travel uses the usual headroom around obstacles, tries a bounded detour and follows a changed address once. A second miss tells the officer where the person was seen and stops another trip there that shift. The [next replay](https://github.com/guille-sgarcia/hearth/actions/runs/52855155754) stopped counting a corroborated alibi twice. The careful script checks it and uses the same discounted score the desk displays. Resident detectives speak to the reporter, survivor, household and people nearby, check the scene, and follow leads in public places. A player can widen the interviews and apply for a home search.

For approved replays set POLICE_VARIED to a comma-separated seed list and run PoliceMixedTests.MatchedInvestigations with detailed console logging. Feed the output to game/tools/police-loss.py. The last audit reads a disposable world only after play ends. The score with all traces read there can include information that was never available to the officer.

[Four uncharged files at or above 60](https://github.com/guille-sgarcia/hearth/actions/runs/52856781099) were replayed on the frozen build with timing diagnostics. In 64107 Ren confessed 1,089 minutes after the last duty sample in both resident and hasty play. In resident 64156 Jonah had 18 minutes of shift samples left when the score reached 68, short of another half-hour decision. In hasty 64119 Hugo confessed with 351 minutes to the final duty sample. The trial officer only looked for names in the clue list and missed the statement. The live desk already offered the name. The hasty script now handles that statement too, covered by a staged test. The table preserves the original observations.

## The closed building and the bounced light

The bounced light (SDFGI) stores still geometry as it stood when the camera came near, and keeps it after it is hidden. On the Mac, picture "medium", a loaded game that began at the station had the closed shell in that store, and a fifth of the opened front office drew black. So `StationShell.Prepare` marks the facade and frontage as moving (`GIMode.Dynamic`), as `LaneIndex` does with the lane's roofs, ceilings and awnings. Anything new that is hidden when a building opens needs the same; `ModelAudit` checks it for the station.
