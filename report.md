# Independent Critic Report: `swarm/crime` (`257d0733`)

**Verdict: FIX FIRST**

Commit reviewed: `257d0733f6332954e91baed3dd20da42288dec81` (compared against `b6927d3a`).
All tests and logs are archived alongside this report in `critic-crime-report/` (`CriticCrimeTests.cs`, `dumps/*.txt`, `artifacts/`).

The investigation scoring, fairness, and core dark-off cleanup are genuinely strong: across **323 natural cases** on 360 fresh critic seeds (`801001..801360`), there were **0 wrong convictions** across all four officer styles (`careful`, `resident`, `hasty`, `town`), **0 wrong settlements** across **310 small cases** (`820001..820024`, 207 player + 103 staff), and **0 clue truth errors**. However, **17 targeted tests failed** exposing concrete blockers across rules, broken lives, scenes/station reachability, saves/conservation, and the player-facing police/threat loops—and in **12 full game years (1,344 simulated days)** of unstaged ordinary play with Dark stories on `"Everyone (rare)"`, residents produced **0 sworn enemies, 0 dark plans, 0 attempts, and 0 killings**.

---

## Blocking Faults (Ordered by What a Player Notices)

### 1. All 6 south-side houses place `"By the front door"` (`/way`) behind the back wall, causing hundreds of blocked routes
- **Status:** **RAN** (`CriticCrimeTests.Scenes_SouthSideHouseWaySpotsAndAllChunkSpotsReachable` — FAILED; also observed 372 blocked routes in `careful` across 323 sealed trial cases)
- **File & line:** `game/core/Sim/Crime/Detecting.cs:61`
- **Steps / test:** Run `CriticCrimeTests.Scenes_SouthSideHouseWaySpotsAndAllChunkSpotsReachable`. Inspect `Detecting.Around(world, item, houseId)` for any south-side house (`maple-house`, `willow-house`, `moss-house`, `orchard-house`, `alder-house`, `hazel-house`), where `MaxZ = -12` (north-facing front door) and `MinZ = -23` or `-24` (back wall).
- **Expected:** `{house}/way` ("By the front door") sits outside the house's actual front door (`Households.DoorStep`, at `Z ≈ -10.8`), and every search spot is unobstructed and reachable within the 2.0 m `Investigation.Complete` threshold.
- **Seen:** `Detecting.cs:61` hardcodes `house.MinZ - 0.8` for every structure, placing `"By the front door"` 13–14 m away behind the back wall on all 6 south-side houses:
  - `maple-house/way` at `(10.0, -24.8)` vs front door `(10.0, -10.8)` (14.0 m off)
  - `willow-house/way` at `(-12.5, -24.8)` vs `(-12.5, -10.8)` (14.0 m off)
  - `moss-house/way` at `(-29.0, -23.8)` vs `(-29.0, -10.8)` (13.0 m off)
  - `orchard-house/way` at `(26.0, -23.8)` vs `(26.0, -10.8)` (13.0 m off)
  - `alder-house/way` at `(42.0, -24.8)` vs `(42.0, -10.8)` (14.0 m off)
  - `hazel-house/way` at `(58.0, -24.8)` vs `(58.0, -10.8)` (14.0 m off)
  - In addition, `cedar-house/cedar-bench` at `(-31.27, 5.99)` has `blocked=True, route=False` and `cedar-house/cedar-cupboard` at `(-33.97, 8.24)` has `blocked=True`.

### 2. Upstairs scenes and spots (`Story > 0`) cannot be answered or searched by any officer on shift
- **Status:** **RAN** (`CriticCrimeTests.Scenes_UpstairsCaseBlockedForOfficerOnShift` — FAILED)
- **File & line:** `game/core/Sim/Work/Investigation.cs:168`, `game/core/Sim/Work/PoliceTravel.cs:12-27`
- **Steps / test:** Create an open case with `Story = 1` (e.g. Ash House loft) and start a ground-floor detective's shift at the station (`Story = 0`). Call `Investigation.Start(w, officer, item.Id, "search", "ash-house/ground")` or `"answer"`.
- **Expected:** The officer routes to the house, climbs the stairs, and searches/answers the upstairs scene (or arrests/settles with an upstairs person).
- **Seen:** Both `"search"` and `"answer"` immediately refuse with `"Go to the same floor first"`. `PoliceTravel.Route` only routes on `a.Story ?? 0` and cannot traverse stairs, so resident officers can never touch an upstairs scene or upstairs suspect, and a played officer cannot act from the duty board.

### 3. Threat cases on the player's police duty board cannot be investigated, and a warned player cannot re-report new threats for 5 days
- **Status:** **RAN** (`CriticCrimeTests.Life_OfficerConflicts_CulpritRelativeWitnessConstableThreat` — FAILED; also observed in `dumps/ThePlayerSeesItComingAndTellsThePolice.txt`)
- **File & line:** `game/core/Sim/Work/PoliceDay.cs:107-111`, `game/core/Sim/Crime/Danger.cs:62-63,83-94`, `game/core/Sim/Crime/Casework.cs:156-168`
- **Steps / test:**
  1. Victim notices a suspect watching the house (`watched` sign, stored as a witness clue on the victim) and calls `Danger.TellPolice`. Inspect `PoliceDay.View(w).Choices` for a played Constable or Detective.
  2. As the threatened target (`CrimePlayTests.ThePlayerSeesItComingAndTellsThePolice`), report a threat on Day 2; police have a word on Day 3 (`"Tell them if it goes on"`); receive new threatening notes on Days 7, 10, 11, 12.
- **Expected:**
  1. A played Constable or Detective sees `"Call/Ask {victim} · What they saw"` and `"Take case"` on the duty board for a threat case so they can learn who was watching and have a word with them.
  2. When new signs arrive after `"Tell them if it goes on"`, the target can tell the police immediately.
- **Seen:**
  1. `PoliceDay.CaseChoices` skips the `take`/`statement`/`note` block for `file.Kind == "threat"` (it only runs for `"killing" or "attempt"`). A player Constable sees **zero choices** for a watched threat; a Detective only sees `search` spots and can never interview the victim to get the `watched` clue.
  2. After the police have a word on Day 3, the threat case stays `"open"` doing nothing until `Constable.Warn` closes it 5 days later (`Casework.cs:167`). Meanwhile, on Days 7, 10, 11, and 12—despite four threatening notes under the door—the Danger Card stays locked on `"The police know — They are looking into it, and will have a word with whoever it is"`, refusing to let the player tell the police it goes on.

### 4. A player Constable can take lead on a killing/attempt and permanently deadlock the case
- **Status:** **RAN** (`CriticCrimeTests.Life_OfficerConflicts_CulpritRelativeWitnessConstableThreat` — FAILED)
- **File & line:** `game/core/Sim/Work/PoliceDay.cs:86,114`, `game/core/Sim/Work/Investigation.cs:33,73`, `game/core/Sim/Crime/Casework.cs:126`
- **Steps / test:** Give a played Constable (rank 1) an open `"killing"` case while a resident Detective is on shift. Click `take|{caseId}` from `PoliceDay.View(w)`.
- **Expected:** Constables cannot take lead of a dark killing/attempt (or taking lead does not block a Detective/Town Constable from working it).
- **Seen:** `PoliceDay.CaseChoices` offers `"Take case · The killing of ..."` to a Constable (`Required("take", "killing") == PoliceDuty.Calls`). Once `item.Lead == constable.Id`, `Investigation.Decide` (`file.Lead != a.Id && file.Lead != Crime.TOWN`) blocks resident Detectives (`detectiveCanWork=False`) and `Constable.HalfHour` (`Careers.HasPoliceRank(world, lead, PoliceDuty.Calls)`) blocks the Town Constable—while the Constable lacks rank to search, use the lab, interview, or arrest.

### 5. Officer conflicts of interest broken: culprit can lead & stall own murder case; relatives can lead & arrest family on dark cases; officer holding non-`seen` clues cannot disclose them
- **Status:** **RAN** (`CriticCrimeTests.Life_OfficerConflicts_CulpritRelativeWitnessConstableThreat` — FAILED)
- **File & line:** `game/core/Sim/Crime/Crime.cs:239-247`, `game/core/Sim/Crime/Law.cs:104-119`, `game/core/Sim/Crime/Detecting.cs:143-155,180`, `game/core/Sim/Work/PoliceDay.cs:96-103`
- **Steps / test:**
  - **(A) Culprit officer:** Detective commits a killing (`CrimeSample.Stage`) and takes lead (`Crime.Lead`). Another Detective is on shift with all clues found.
  - **(B) Relative of suspect:** Detective is the parent/daughter of the named suspect on a killing (`Family.Relation != ""`). Check `Crime.MayLead` and `Law.MayArrest`.
  - **(C) Officer witness (non-`seen`):** Detective holds a `quarrel` (or `bought`/`manner`/`slip`) clue and leads the case.
- **Expected:** No officer runs a case of their own family (`crime-contract.md`: *"Nobody runs a case of their own family or one they are named in"*); a culprit officer cannot stall their own case; an officer's own witness knowledge is not trapped.
- **Seen:**
  - **(A)** `Crime.MayLead` allows the culprit officer (`mayLead=null`, `took=True`), blocking every other detective (`otherDetWorked=False`) and the town constable, while `PoliceRound`/`Investigation`/`PoliceDay` all skip `who == a.Id` so the culprit never names themselves and the case simply goes cold.
  - **(B)** `Crime.MayLead` only checks `Family.Relation` against `item.Victim`, not `item.Suspects`, and `Law.MayArrest` never checks family relation at all (`relation=daughter`, `mayLead=null`, `mayArrest=null`). `PoliceDay.cs:96-103` prints a `NoteOnly` `"Conflict of interest"` line but still permits leading and arresting one's own family member on a dark case (unlike `Settling.May`, which blocks family on small cases).
  - **(C)** `Detecting.OwnAccount` only extracts `c.Kind == "seen"` on initial `Lead` assignment; `quarrel` stayed `"there"` and `Detecting.Ask` refused self-questioning (`"They cannot do police work now"`).

### 6. Jailed prisoners still earn wages from running shifts, move out to empty houses, host/get invited to parties & funerals, receive workday reviews, join conversations, and find bodies
- **Status:** **RAN** (`Life_JailedPersonDoesNotGetPaidByRunningShifts`, `Life_JailedPersonCannotMoveOutToEmptyHouse`, `Life_JailedPersonCannotHostOrBeInvitedToGatheringsOrFunerals`, `Life_PrisonerInCellCanFindBodyWhenChildApproaches` — ALL FAILED; workday review and joining talks observed in `dumps/ThePlayerPlansItIsSeenPaysIsCaughtServesAndComesHome.txt`; `Lodging.Work` hiring/retiring in jail — **READ**)
- **File & line:**
  - Running shifts while jailed: `game/core/Sim/Shift.cs:142-174` (`Jobs.SettleRunningShifts` never checks `Law.Kept`)
  - Moving out while jailed: `game/core/Sim/Family/Lodging.cs:99-111` (`MoveOut` never checks `Law.Kept`)
  - Hiring/retiring while jailed: `game/core/Sim/Family/Lodging.cs:54-76` (`Work` never checks `Law.Kept` — **READ**; note `Jail.Job` clears `LostCareer = null` on day 2, making jailed prisoners immediately eligible for `Lodging.Work`)
  - Hosting/inviting while jailed: `game/core/Sim/Town/Happenings.cs:111-145,175,187-221`, `game/core/Sim/Family/Passing.cs:127-137` (`HostGathering`, `FriendsOf`, `MaybeHost`, and funeral `Passing.Mourn` never exclude `Law.Kept`)
  - Finding a body from a cell: `game/core/Sim/Crime/Aftermath.cs:45-51` (`nearest` fallback when a child approaches a body does not exclude `Law.Kept`)
  - Workday summary & joining talks in cell: observed in `dumps/ThePlayerPlansItIsSeenPaysIsCaughtServesAndComesHome.txt` (Day 16 `11:31` arrested → Day 16 `16:01` `NOTICE: A so-so day at the Kiln market`; Day 17 `19:19` `NOTICE: You join Mira.`; Day 20 `18:52` `NOTICE: You join Tess.`)
- **Expected:** A jailed person (`Law.Kept`) cannot earn shift wages, get hired/retired, move into a new house, host or be invited to gatherings/funerals, join passing chats, or find a body outside the station.
- **Seen:**
  - `Jobs.SettleRunningShifts` paid `+6` marks (`27 → 33`) to a jailed prisoner.
  - `Lodging.MoveOut` moved a jailed prisoner out of `willow` into empty `birch` house while locked in jail (`movedInJail=True`).
  - `Happenings.HostGathering` let a jailed prisoner host `"Prison Party"` (`hosted=True`), `FriendsOf` invited the prisoner to a neighbour's party (`invitedToParty=True`), and `Passing.Mourn` picked the jailed prisoner to **host the funeral** (`jailedHostedFuneral=True`).
  - `Aftermath.Minute` had jailed prisoner `jonah` (sitting in cell at `77.55, -21.5`) find a body outside when a child walked nearby (`foundBy=jonah, prisonerKept=True`).

### 7. Switching `"Dark stories"` from `"Everyone"` to `"Only if I start it"` mid-plan does not stop an active resident plan
- **Status:** **RAN** (`CriticCrimeTests.Rule_DarkChangedFromEveryoneToMineMidResidentPlan` — FAILED)
- **File & line:** `game/core/Sim/Crime/Crime.cs:54-60`, `game/core/Sim/Crime/Brooding.cs:71`, `game/core/Sim/Crime/Plots.cs:260-280`
- **Steps / test:** A resident starts a plan under `"everyone"`, reaches `"ready"`. The player switches Dark stories to `"mine"` (`"Only if I start it"`).
- **Expected:** Residents stop carrying out autonomous killings once `"Only if I start it"` is chosen (matching the setting's contract).
- **Seen:** `Crime.SetDark(w, "mine")` returns immediately on line 60 without ending resident plans, and `Plots.Minute`/`Deed.Hour` never check `DarkOf(w)`. The resident carried out the killing (`plan.End=killing, cases=1`).

### 8. An only carer can be killed if they become an only carer during the 2-minute `moment`
- **Status:** **RAN** (`CriticCrimeTests.Rule_OnlyCarerCreatedDuringMomentCannotBeKilled` — FAILED)
- **File & line:** `game/core/Sim/Crime/Plots.cs:267`, `game/core/Sim/Crime/Deed.cs:126-163`
- **Steps / test:** Plan enters `State == "moment"`. Target becomes the sole carer of an infant (e.g. adoption/birth arrival or other carer dies/moves out during `moment`). Let `Deed.Moment` finish.
- **Expected:** Fixed rule (*"the only carer of a child cannot be a target"*) aborts the deed in `Deed.Moment` as well as earlier stages.
- **Seen:** `Plots.Minute:267` explicitly exempts `plan.State != "moment"`, and `Deed.Moment` does not re-check `Plots.OnlyCarer`. The only carer was killed (`plan.End=killing, targetAlive=False`; the infant was then relocated by `Passing.TakeIn`, breaking the fixed decision).

### 9. Crime scenes (`sheet`/`outline`) remain on the lane for up to 4 days after a killing case is solved or closed
- **Status:** **RAN** (`CriticCrimeTests.Scenes_LeftBehindAfterCaseSolvedOrClosed` — FAILED)
- **File & line:** `game/core/Sim/Crime/Crime.cs:231`
- **Steps / test:** Stage a killing, discover the body (`item.Found = now`), then solve or close the case (`item.State = "solved"` or `"closed"`). Call `Crime.Scenes(w)`.
- **Expected:** Once a case is solved or closed, the sheet/chalk outline/tape markers are cleared.
- **Seen:** `Crime.Scenes` checks only `now - found < 4 * 1440` and ignores `item.State`, leaving `sheet`/`outline` behind (`solved=1 (sheet), closed=1`).

### 10. Outdoor `"A shove in the dark"` can occur inside the Police Station or any workplace, and scene meshes clip through walls
- **Status:** **RAN** for Police Station deed (`CriticCrimeTests.Station_AllUsePointsAndHearingSeatsAndPatrolClear` — FAILED); **READ** for mesh wall-clipping & visibility through workplace shells (`game/src/View/CaseViews.cs:35-38,100-199`)
- **File & line:** `game/core/Sim/Crime/Deed.cs:54`, `game/src/View/CaseViews.cs:35-38`
- **Steps / test:** Run a `"dark"` (`Place == "out"`) plan when target and doer are inside the Police Station lobby at 20:05.
- **Expected:** `"out"` deeds happen out of doors (not inside closed buildings/workplaces), and indoor scene meshes do not clip through walls or render through closed workplace roofs.
- **Seen:** `Deed.cs:54` checks only `Layout.InsideClosedHouse(target.X, target.Z) == null`, ignoring `Workplaces.InsideWorkplace`. The killing occurred inside the Police Station (`plan.End=killing`). Furthermore, `CaseViews.cs:35-38` hides scenes only for `InsideClosedHouse` (so scenes inside workplaces/station remain visible through the closed roof/walls) and builds a ~2.1 m × 1.5 m outline + tape posts centered on `(scene.X, scene.Z)` with zero wall clamping.

### 11. Hearing seat 5 (`n = 4`) is outside the Police Station front wall and blocked
- **Status:** **RAN** (`CriticCrimeTests.Station_AllUsePointsAndHearingSeatsAndPatrolClear` — FAILED)
- **File & line:** `game/core/Sim/Crime/Hearings.cs:34-38`, `game/core/Sim/Work/Station.cs:45,75`
- **Steps / test:** Compute `Hearings.Seat(w, 0..4)` from `Station.Bench(w)` = `(74.4, -14.35)`.
- **Expected:** All 5 hearing seats lie inside the station lobby (`Z < -13.1`) on unobstructed tiles.
- **Seen:** Seat `n = 4` is at `(74.40, -12.75)`—outside the front wall (`Z = -13`) and `Grid.BodyBlocked == true` (`outsideStation=True, blocked=True`). (All `Station.Pieces` use points and cell visitor spots `(cell.X, -18.5)` passed reachability!)

### 12. Money conservation exploits: reopening a solved `lost` purse case mints infinite marks; vandalism victim can profit if purse drops before noticing
- **Status:** **RAN** (`Conservation_ReopenLostCaseInfiniteMoneyExploit` and `Conservation_VandalismPurseDropAndGoodsTheftAndHush` — BOTH FAILED)
- **File & line:** `game/core/Sim/Crime/Crime.cs:261`, `game/core/Sim/Crime/Settling.cs:141-148`, `game/core/Sim/Crime/Scrapes.cs:239,363`
- **Steps / test:**
  1. Solve a `lost` purse case (`item.Marks = 9`) via `Settling.Return`, call `Crime.Reopen(w, item.Id, Crime.TOWN)`, and call `Settling.Return` again.
  2. Vandalism sets `item.Marks = 12` when owner has 12 marks; owner spends 10 marks before noticing; `Noticed` spends 12 (clamped to 2 actual marks lost); `Settling.Do("amends")` transfers 12 from vandal to owner.
- **Expected:** Money is conserved; an already-returned lost item cannot be returned and refunded again; vandalism amends match actual cost paid.
- **Seen:**
  1. `Crime.Reopen` allows `"solved"` cases and `Settling.MayReturn` does not check `item.Settled == null`, minting `+9` marks on every reopen+return (`start=40, after1=40, after2=49`), plus repeated `Careers.Settled` promotion credit and relationship boosts.
  2. Owner started with 2 marks before noticing, lost 2, received 12 in amends (net `+10` profit). (Hush money conservation passed: `72 -> 72`.)

### 13. `PlotCards.Do` throws `NullReferenceException` if called with `step="way", way=null` when step `"way"` is already done
- **Status:** **RAN** (`CriticCrimeTests.Rule_PlotCardsDoWayNullWhenAlreadyDoneDoesNotThrow` — FAILED)
- **File & line:** `game/core/Sim/Crime/PlotCards.cs:91-92`
- **Steps / test:** Finish step `"way"`, then call `PlotCards.Do(w, me, "way", null)` (e.g. a double-click or stale HUD callback).
- **Expected:** Returns `"That is done"` (via `Plots.Start` / `MayStep`).
- **Seen:** Line 91 skips the `Way.Of(way) == null` guard when `step.State != "todo"`, and line 92 dereferences `Way.Of(way)!.Places[0]`, throwing `NullReferenceException`.

### 14. Killer dying before verdict leaves `Suspect.State == "charged"` on an `"open"` case with no hearing
- **Status:** **RAN** (`CriticCrimeTests.Life_KillerDiesBeforeVerdict_SuspectStateAndCaseClean` — FAILED)
- **File & line:** `game/core/Sim/Crime/Crime.cs:139`
- **Steps / test:** Arrest and charge a suspect (`item.State = "charged"`, `suspect.State = "charged"`), then kill/age-die them (`Passing.Die`) before the hearing.
- **Expected:** `Crime.Gone` resets both `item.State = "open"`, `item.Hearing = null`, AND `suspect.State = "named"` (matching `CrimeSave.Clean:75`).
- **Seen:** `case.State=open, hearing=False`, but `suspect.State` remains `"charged"` until a save/reload cleans it.

### 15. Damaged saves: `CrimeSave.Clean` allows a child as `Case.Lead` or `Statement.Who`; `PoliceBook` and `Action.PoliceOrder` are never sanitized on load
- **Status:** **RAN** (`CriticCrimeTests.Save_DamagedCrimeAndPoliceFieldsAreCleanedSafely` — FAILED)
- **File & line:** `game/core/Sim/Crime/CrimeSave.cs:27,158`, `game/core/Sim/Life/LifeSave.cs` (no `PoliceBook` cleaner), `game/core/Sim/Save.cs:397` (`Whole` does not check `shift.Waypoints` or `shift.PoliceOrder`)
- **Steps / test:** Load a damaged save JSON where `Case.Lead` and `Statement.Who` point to a child agent, `PoliceBook.Standing` is `"NaN"` and `PoliceBook.Post` is `null`, and `shift.PoliceOrder` has null fields.
- **Expected:** Children are stripped from `Lead` and `Statements`; `PoliceBook` and `PoliceOrder` bad fields are repaired cleanly.
- **Seen:** `CrimeSave.Clean` kept the child as `Case.Lead` (`Officer` checks `Known(id)` without `!Young(id)` or `here.Contains(id)`) and in `Case.Statements` (`!young(said.Who)` missing). `PoliceBook.Post` remained `null` and `PoliceBook.Standing` remained `NaN`.

### 16. Ordinary play almost never produces autonomous dark stories (0 in 12 full game years on `"Everyone (rare)"`)
- **Status:** **RAN** (`CriticCrimeTests.Critic_OrdinaryGamesUnstaged` across 24 × 28d + 12 × 112d lanes — 2,016 total lane-days!)
- **File & line:** `game/core/Sim/Crime/Brooding.cs:14,16,80-100`, `game/core/Sim/Crime/Plots.cs:348-360`
- **Expected:** Per brief: *"Residents doing it alone: rare, about one attempt a game year on a lane of normal size, far fewer that succeed."*
- **Seen:** Across **24 unstaged 28-day lanes** and **12 unstaged 112-day (1-year) lanes** on `"Everyone (rare)"`, there were **0 sworn enemies, 0 resident plans, 0 threats, 0 attempts, and 0 killings** (total across 12 full game years = **0**). Every test in the repo (`CrimePlayTests`, `CrimePathTests`, `CrimeDeedTests`, `NaturalCases`, `PoliceMixedTests`, `ALaneAtBoilingPoint`) stages a 12–21 day feud, forces `grudge.Heat = 90–95`, mutates traits, and clamps doubt. Without staging, ordinary life does not sustain feuds long enough to reach `Brooding.DARK` (38) / `RESOLVED` (41).

---

## Sealed Trial Table (360 Fresh Critic Seeds: `801001..801360`, 7-Day Investigation Window)

Run via `CriticCrimeTests.Critic_SealedTrial` using `NaturalCases.Natural(seed, 1)` on 360 brand-new seeds outside all maker ranges (`63001..66999`, `401001..401120`).
- **360 seeds → 323 qualifying cases** (37 empty within 45-day horizon, 0 unstaffed): **99 killings** (77 provable `Best ≥ 60` = **77.8%**) and **224 attempts** (211 provable = **94.2%**). All 323 occurred on `Story = 0`.

| Approach | Killings solved | Attempts solved | Total solved | Wrong arrests (of arrests) | Wrong convictions | Right acquitted | Wrong acquitted | Pending (held) | Open / Cold | Median days to solve | Blocked routes |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| **Careful** (`PoliceRound` played) | 62/99 (62.6%) | 200/224 (89.3%) | 262/323 (81.1%) | 0/264 (0.0%) | **0** | 0 | 0 | 2 | 59 | 2.54 | **372** |
| **Resident** (`Investigation.Decide`) | 32/99 (32.3%) | 162/224 (72.3%) | 194/323 (60.1%) | 0/198 (0.0%) | **0** | 0 | 0 | 4 | 125 | 2.53 | **130** |
| **Hasty** (`RunHasty` on ≥ 30) | 14/99 (14.1%) | 143/224 (63.8%) | 157/323 (48.6%) | 16/302 (5.3%) | **0** | 109 | 5 | 17 | 35 | 4.46 | **207** |
| **Town** (`Constable`) | 28/99 (28.3%) | 147/224 (65.6%) | 175/323 (54.2%) | 1/270 (0.4%) | **0** | 48 | 0 | 46 | 54 | 5.48 | 0 |

**Assessment of fairness:** The evidence/hearing math meets the maker's goals well (`careful` 62.6% killings / 89.3% attempts, `resident` 32.3% / 72.3%, `hasty` 14.1% / 63.8% with 5.3% wrong arrests and 0 wrong convictions). The glaring operational problem is the **372 blocked routes** in `careful` (1.15 per case!) driven by Fault #1 (`MinZ - 0.8` behind south-side houses).

### Small Cases Fairness & Clue Truth (24 Fresh Critic Seeds: `820001..820024`, 28 Days, Half Dark-On / Half Dark-Off)

| Mode | Lanes × Days | Total small cases | Settled right | Settled wrong | Lost returned | Unsolved | Clue truth errors | Breakdown by kind |
|---|---:|---:|---:|---:|---:|---:|---:|---|
| **Player Constable** | 24 × 28 | 207 | 77 | **0** | 78 | 52 | **0** | lost 88, noise 59, theft 34, brawl 16, vandalism 10 |
| **Staff (unplayed)** | 24 × 28 | 103 | 63 | **0** | 16 | 24 | **0** | noise 38, lost 23, theft 20, vandalism 16, brawl 6 |

---

## Ordinary Games Without Staging (`NewGames.Begin`, `Dark = "everyone"`, `Petty = true`)

| Experiment | Seeds | Days | Lanes | Peak Grudges (sum) | Sworn Enemies | Resident Plans | Threats / Attempts / Killings | Small cases (in save at end*) | Small wrong | Invariant errors | Final pop (avg) |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| **Ordinary 28d** | `810001..810024` | 28 | 24 | 1 | **0** | **0** | **0 / 0 / 0** | 109 (4.5/lane) | 0 | 0 | 11.3 |
| **Ordinary 112d (1 yr)** | `810001..810012` | 112 | 12 | 15 | **0** | **0** | **0 / 0 / 0** | 73* | 0 | 0 | 11.1 (8–14) |

*\*`Crime.Tick` purges solved/closed small cases after `KEEP_SMALL = 28` days, so the 112-day end-of-run snapshot only counts the final ~28 days of small cases.*

### Player Who Actively Wants to Carry Out a Plan (Unstaged New Games, `810001..810024`, 35 Days)
Default player `mira` (`ambitious + bookish`, temper `0.58`) deliberately provokes an eligible target (`adele`) via real `SocialOffers` (`insult`/`argue`) every 4 hours, starts a plan as soon as `PlotCards.Thoughts` opens, and completes all steps without cheats:

| Metric | Count / 24 | Share |
|---|---:|---:|
| Temper allows dark thoughts (`> 0.3`) | 24 / 24 | 100% |
| Reached `PlotCards.Thoughts` & began plan | 24 / 24 | 100% |
| Completed all steps (`ready`) | 23 / 24 | 95.8% |
| Reached a deed (`killing` + `attempt`) | 6 / 24 | 25.0% |
| — **Killing** (seeds `810006, 810014, 810016`) | 3 / 24 | 12.5% |
| — **Attempt** (seeds `810017, 810020, 810021`) | 3 / 24 | 12.5% |
| Ended by police warning (`warned`) | 6 / 24 | 25.0% |
| Fizzled (`passed` — heat faded below 12 while waiting) | 6 / 24 | 25.0% |
| Change of heart at the last moment (`heart`) | 4 / 24 | 16.7% |
| Still stuck in `ready` at day 35 (no moment alone) | 2 / 24 | 8.3% |
| Caught & convicted (of 6 deeds) | 6 / 6 | 100% |

*(Note: in `Critic_PlayerWantsToKill_Unstaged`, the loop broke immediately when `!w.Agents.Contains(target)` on the 3 killings before updating the `killed` counter, logging `outcome=ready|case:solved` on seeds `810006, 810014, 810016`; all 3 were real killings solved against `mira`, giving 3 killings + 3 attempts = 6 deeds and `caught=6`.)*

---

## Player Critique (From Full Playthrough Text Dumps in `dumps/`)

The writing voice itself is remarkably well-suited to a cosy whodunit—restrained, human, zero gore (`"It is done. Hugo is dead, and nobody knows it yet"`, `"There was not enough against Maren, who is free to go"`, `"A button, with a thread still in it"`). The problems are **contradictions, repetition, bloated duty boards, and dead stretches with nothing to do**:

1. **Duty board bloat & misattributed quotes (`dumps/ThePlayerWorksACaseToTheEndAndIsRight.txt`, Day 15 & Day 17):**
   - Day 15 opens with **67 choices** on one board (`… 41 more`); Day 17 explodes to **86 choices** (`… 60 more`)—every neighbour gets separate `What they saw` and `What they heard` buttons, and every follow-up gets **three buttons** (`calm`, `firm`, `clever`) where `firm` and `clever` have no detail line at all.
   - **Misattributed quote contradiction (Day 17 `08:37`):**
     > `> Ask Juno again about Maren · calm — “I saw nothing out of the way” Maren had a sleeve torn and a button gone, the day after. Said it was the gate`
     > `> Ask Jonah again about Maren · calm — “I saw nothing out of the way” Maren had a sleeve torn and a button gone, the day after. Said it was the gate`
     Neither Juno nor Jonah said anything about Maren's torn sleeve—**Tess** said that! `PoliceRound.Compare` (`PoliceRound.cs:62`) blindly concatenates any later clue onto every earlier witness's quote, making it read as if Juno and Jonah contradicted themselves.
   - **Case-mixing ambiguity (Day 15 `08:41`–`15:08`):** With three open cases on the board, actions like `Search · Where it happened`, `Read the sample in the lab`, and `Call Hugo · It was done to them · What they saw` don't name which case they belong to in the action label.
   - **Tedious 80% search double-tap (Day 15 `08:41`–`11:48`):**
     > `Search · Where it happened` → `NOTICE: Nothing yet. Something small could still be missed` → `Search · Where it happened · 80% gone through` → `NOTICE: There is nothing there`
     Because `Investigation.Start("search")` hardcodes 25 minutes against `THOROUGH = 32`, even a skilled detective hits ~80% on every single empty spot and must issue a second full 25-minute search just to clear the last 20%.

2. **Constable's shift opens with 11 consecutive empty phone calls (`dumps/AConstablesOrdinaryWeeks.txt`, Day 15 `08:07`–`09:21`):**
   - Taking choices top-down on `Theft: 14 marks from the tin at Birch House`, Mira makes **11 straight calls** (`Adele`, `Ren` ×2, `Finn` ×2, `Nia` ×2, `Jonah` ×2, `Hugo` ×2) and gets 11 straight `"I saw nothing out of the way"` / `"Nothing that I heard of"` before finally reaching `Search · Where it happened` (which immediately finds the hand print!). Putting `"Search · Where it happened"` below 12 speculative neighbour calls makes the board feel like busywork.

3. **Killer playthrough: contradictory plan card, flickering after-card, and 12 empty days in jail (`dumps/ThePlayerPlansItIsSeenPaysIsCaughtServesAndComesHome.txt`):**
   - **Contradiction on Day 2 `17:54`:** After picking `"The heavy candlestick"`, the Plan Card simultaneously says `[planning, way candlestick] ... Get what it takes: done ... + It will not be quiet` AND `+ Nothing is decided yet`!
   - **Simultaneous Plan Card + After Card (Day 4 `22:10`):** Immediately after the murder, both `PLAN CARD` (`"Maren is getting away from there"`, still showing `risk 0.4`) and `AFTER CARD` (`"What you did to Hugo"`) appear together for 36 minutes.
   - **Flickering `"“Find” Hugo"` option (Day 4 `22:10`–Day 5 `07:42`):** Toggles between available and `[not now: You would have to be there]` **six times** as Maren moves in and out of the 12 m radius.
   - **Broken immersion in jail (Day 16–29):**
     - `16:01` (4.5 h after arrest): `NOTICE: A so-so day at the Kiln market`
     - Day 17 `19:19` & Day 20 `18:52` (locked in a cell): `NOTICE: You join Mira.`, `NOTICE: You join Tess.`
     - **Nothing to do for 12 straight days:** Maren chooses `"Work in the laundry"` on Day 17 and writes 1 letter; zero visitors ever arrive (`visitors ` empty for 12 days), no letters come back, and the Custody Card just prints identical rows twice a day until Day 29.

4. **Warned / attacked target playthrough: frustratingly unresponsive police & weird 3rd-person survivor wording (`dumps/ThePlayerSeesItComingAndTellsThePolice.txt`, `dumps/ThePlayerIsAttackedAndLives.txt`):**
   - In `ThePlayerIsAttackedAndLives`, the player (`Hugo`) survives a murder attempt and gets:
     > `NOTICE: Somebody went for Hugo, who got away`
     > `feeling: Got away with my life (-12)`
     > `feeling: It could have been any of us (-7)`
     First, `"It could have been any of us"` is odd on the actual victim (`Aftermath.Fear` applies it to the survivor too!). Second, for 31 minutes after the attack (`23:00`–`23:31`), `DANGER CARD HUGO` stays on screen still offering `Tell the police` and `Make peace with Maren`. Third, after Hugo explicitly identifies Maren on Day 10, the player receives **zero updates for 12 full days** until Day 22 `13:33` (`NOTICE: Maren has been arrested`).
   - In `ThePlayerSeesItComingAndTellsThePolice`, Day 13 logs `doubt 136` (unclamped above 100 in `Danger.Word`) and leaves the threat case `open` even after `"It was enough"`.

---

## Non-Blocking Wishes (Do Not Block Merge)

1. **Deduplicate `calm`/`firm`/`clever` on the duty board:** Show one follow-up row per witness/subject with a tone picker (or show tone hints on `firm`/`clever`), and clarify whose quote is being referenced in `PoliceRound.Compare` (e.g. `"New evidence: ..."` instead of gluing another witness's quote directly onto the first witness's quote).
2. **Put scene search ahead of cold neighbour canvassing on small cases** (`SmallWork.Choices`) so a Constable doesn't wade through 10–12 `"I saw nothing"` phone calls before checking the broken window or money tin.
3. **Give jailed players something small to experience over a 12-day sentence** (e.g. replies to letters, a higher chance of a friend visiting, or a fast-forward/summary option when `MayGoOn == false`).
4. **Slightly warmer `Aftermath.Fear` / survivor notice wording:** Exclude the living victim from `"It could have been any of us"`, and delay `Passing.Depart` inheritance memory (`"{target} left us {marks} marks"`) until the body is actually found (`Aftermath.Found`) rather than immediately at `Aftermath.Killed` before anyone knows they are dead.
5. **Clamp `plan.Doubt` to `100` in `Danger.Word`** and auto-close the `"threat"` case when `"It was enough"` ends the plan.
6. **Tune `Detecting.Search` / `Investigation.Start("search")` duration** (e.g., 30 min or slightly higher base factor) so a skilled detective doesn't finish empty spots at 80% and have to double-search every single one.

---

## What I Did Not Check

- **Live Godot 3D rendering, frame times, and visual screenshots:** Local machine memory was `BUSY` (`613–1801 MB` available vs 2500 MB required by `tower-load`), so I did not launch Godot locally or inspect rendered frames of the Police Station shell, cutaway, uniforms, or `CaseViews` meshes; visual issues in `CaseViews.cs` and `StationShell.cs` were checked by code inspection (**READ**) only.
- **Bit-identical `"Off"` hash regression against `b6927d3a`:** I verified `Rule_DarkTurnedOffMidEveryStageCleansEverything` (0 dark events/plans/grudges/memories after turning Dark off), but did not re-run `LaneHashTests` comparing `257d0733` against `b6927d3a` directly.
- **Future glass HUD cards:** Not yet built (explicitly noted as known in the brief).
- **Save/load determinism stages 6–8 with `Detecting.Take`:** Stages 1–5 (`planning`, `ready`, `moment`, `scene/body`, `investigation/PoliceOrder`) were **RAN** and verified **100% bit-identical** before and after simulating forward; stages 6–8 (`custody/hearing`, `jail`, `parole/release`) had a test-setup artifact (our test set `clue.State = "found"` directly without `FoundAt`, so `CrimeSave.Clean` backfilled `FoundAt`), so stages 6–8 were not cleanly re-verified without that artifact.
