# Glass panels · corrections first

[HUD 37c2185d](https://github.com/guille-sgarcia/hearth/commit/37c2185d91c0d86a424dcf4f6ab44968061a503f) · [Previous review](https://github.com/guille-sgarcia/hearth/tree/7805ac2f1738bb31599b2588be5301269a634ab4) · [Shared glass](https://github.com/guille-sgarcia/hearth/tree/6e805e7ab8c119f14830ac4b0b20aa52496bea57)

Select a frame for the full-size JPEG. Noon and night use normal text. Largest is 130% at noon. Start with Family at night, the large Journal and Why.

The main [gallery](https://github.com/guille-sgarcia/hearth/blob/2987bf98/game/tools/justice/frames.py) and care checks ran on 2987bf98 (451 + 66 steps at each size). The night and largest Why frames and the final timings are from 37c2185d. The Jonah hover check passed all 128 steps in rendered and headless modes.

## Corrections

[Care and apology checks](https://github.com/guille-sgarcia/hearth/blob/37c2185d91c0d86a424dcf4f6ab44968061a503f/game/scripts/glass-care.txt) · [Settled timings](#first-openings)

The night row names the person already feeding Otto. The separate hurt example shows what happened, the mood effect, and the apology the simulation allows: [720p](1280x720/hurt.jpg) · [1080p](1920x1080/hurt.jpg).

### 1280x720

| View | Noon | Night | Largest |
|---|---|---|---|
| At home and care | [![noon-family](1280x720/noon-family.jpg)](1280x720/noon-family.jpg) | [![night-family](1280x720/night-family.jpg)](1280x720/night-family.jpg) | [![large-family](1280x720/large-family.jpg)](1280x720/large-family.jpg) |
| Journal | [![noon-journal](1280x720/noon-journal.jpg)](1280x720/noon-journal.jpg) | [![night-journal](1280x720/night-journal.jpg)](1280x720/night-journal.jpg) | [![large-journal](1280x720/large-journal.jpg)](1280x720/large-journal.jpg) |
| Wants | [![noon-wants](1280x720/noon-wants.jpg)](1280x720/noon-wants.jpg) | [![night-wants](1280x720/night-wants.jpg)](1280x720/night-wants.jpg) | [![large-wants](1280x720/large-wants.jpg)](1280x720/large-wants.jpg) |
| Why | [![noon-why](1280x720/noon-why.jpg)](1280x720/noon-why.jpg) | [![night-why](1280x720/night-why.jpg)](1280x720/night-why.jpg) | [![large-why](1280x720/large-why.jpg)](1280x720/large-why.jpg) |
| Family tree | [![noon-tree](1280x720/noon-tree.jpg)](1280x720/noon-tree.jpg) | [![night-tree](1280x720/night-tree.jpg)](1280x720/night-tree.jpg) | [![large-tree](1280x720/large-tree.jpg)](1280x720/large-tree.jpg) |
| Jonah | [![noon-person](1280x720/noon-person.jpg)](1280x720/noon-person.jpg) | [![night-person](1280x720/night-person.jpg)](1280x720/night-person.jpg) | [![large-person](1280x720/large-person.jpg)](1280x720/large-person.jpg) |
| Mood | [![noon-mood](1280x720/noon-mood.jpg)](1280x720/noon-mood.jpg) | [![night-mood](1280x720/night-mood.jpg)](1280x720/night-mood.jpg) | [![large-mood](1280x720/large-mood.jpg)](1280x720/large-mood.jpg) |
| Life story | [![noon-story](1280x720/noon-story.jpg)](1280x720/noon-story.jpg) | [![night-story](1280x720/night-story.jpg)](1280x720/night-story.jpg) | [![large-story](1280x720/large-story.jpg)](1280x720/large-story.jpg) |
| Memories | [![noon-memories](1280x720/noon-memories.jpg)](1280x720/noon-memories.jpg) | [![night-memories](1280x720/night-memories.jpg)](1280x720/night-memories.jpg) | [![large-memories](1280x720/large-memories.jpg)](1280x720/large-memories.jpg) |
| Fears | [![noon-fears](1280x720/noon-fears.jpg)](1280x720/noon-fears.jpg) | [![night-fears](1280x720/night-fears.jpg)](1280x720/night-fears.jpg) | [![large-fears](1280x720/large-fears.jpg)](1280x720/large-fears.jpg) |
| People | [![noon-people](1280x720/noon-people.jpg)](1280x720/noon-people.jpg) | — | — |

### 1920x1080

| View | Noon | Night | Largest |
|---|---|---|---|
| At home and care | [![noon-family](1920x1080/noon-family.jpg)](1920x1080/noon-family.jpg) | [![night-family](1920x1080/night-family.jpg)](1920x1080/night-family.jpg) | [![large-family](1920x1080/large-family.jpg)](1920x1080/large-family.jpg) |
| Journal | [![noon-journal](1920x1080/noon-journal.jpg)](1920x1080/noon-journal.jpg) | [![night-journal](1920x1080/night-journal.jpg)](1920x1080/night-journal.jpg) | [![large-journal](1920x1080/large-journal.jpg)](1920x1080/large-journal.jpg) |
| Wants | [![noon-wants](1920x1080/noon-wants.jpg)](1920x1080/noon-wants.jpg) | [![night-wants](1920x1080/night-wants.jpg)](1920x1080/night-wants.jpg) | [![large-wants](1920x1080/large-wants.jpg)](1920x1080/large-wants.jpg) |
| Why | [![noon-why](1920x1080/noon-why.jpg)](1920x1080/noon-why.jpg) | [![night-why](1920x1080/night-why.jpg)](1920x1080/night-why.jpg) | [![large-why](1920x1080/large-why.jpg)](1920x1080/large-why.jpg) |
| Family tree | [![noon-tree](1920x1080/noon-tree.jpg)](1920x1080/noon-tree.jpg) | [![night-tree](1920x1080/night-tree.jpg)](1920x1080/night-tree.jpg) | [![large-tree](1920x1080/large-tree.jpg)](1920x1080/large-tree.jpg) |
| Jonah | [![noon-person](1920x1080/noon-person.jpg)](1920x1080/noon-person.jpg) | [![night-person](1920x1080/night-person.jpg)](1920x1080/night-person.jpg) | [![large-person](1920x1080/large-person.jpg)](1920x1080/large-person.jpg) |
| Mood | [![noon-mood](1920x1080/noon-mood.jpg)](1920x1080/noon-mood.jpg) | [![night-mood](1920x1080/night-mood.jpg)](1920x1080/night-mood.jpg) | [![large-mood](1920x1080/large-mood.jpg)](1920x1080/large-mood.jpg) |
| Life story | [![noon-story](1920x1080/noon-story.jpg)](1920x1080/noon-story.jpg) | [![night-story](1920x1080/night-story.jpg)](1920x1080/night-story.jpg) | [![large-story](1920x1080/large-story.jpg)](1920x1080/large-story.jpg) |
| Memories | [![noon-memories](1920x1080/noon-memories.jpg)](1920x1080/noon-memories.jpg) | [![night-memories](1920x1080/night-memories.jpg)](1920x1080/night-memories.jpg) | [![large-memories](1920x1080/large-memories.jpg)](1920x1080/large-memories.jpg) |
| Fears | [![noon-fears](1920x1080/noon-fears.jpg)](1920x1080/noon-fears.jpg) | [![night-fears](1920x1080/night-fears.jpg)](1920x1080/night-fears.jpg) | [![large-fears](1920x1080/large-fears.jpg)](1920x1080/large-fears.jpg) |
| People | [![noon-people](1920x1080/noon-people.jpg)](1920x1080/noon-people.jpg) | — | — |

## Plan and warning

**Sample** means a read-only view of a separate game fixture, not a claim about the household behind the glass. The [fixture](https://github.com/guille-sgarcia/hearth/blob/37c2185d91c0d86a424dcf4f6ab44968061a503f/game/tools/justice/Program.cs) ran against [the combined station and crime core](https://github.com/guille-sgarcia/hearth/tree/d967fd11). The HUD branch has no crime rules of its own. Journal links appear when the corresponding rules and player state are available.

### 1280x720

| View | Noon | Night | Largest |
|---|---|---|---|
| The plan | [![noon-case-plan](1280x720/noon-case-plan.jpg)](1280x720/noon-case-plan.jpg) | [![night-case-plan](1280x720/night-case-plan.jpg)](1280x720/night-case-plan.jpg) | [![large-case-plan](1280x720/large-case-plan.jpg)](1280x720/large-case-plan.jpg) |
| Risk factors | [![noon-case-risk](1280x720/noon-case-risk.jpg)](1280x720/noon-case-risk.jpg) | [![night-case-risk](1280x720/night-case-risk.jpg)](1280x720/night-case-risk.jpg) | [![large-case-risk](1280x720/large-case-risk.jpg)](1280x720/large-case-risk.jpg) |
| A warning | [![noon-case-warning](1280x720/noon-case-warning.jpg)](1280x720/noon-case-warning.jpg) | [![night-case-warning](1280x720/night-case-warning.jpg)](1280x720/night-case-warning.jpg) | [![large-case-warning](1280x720/large-case-warning.jpg)](1280x720/large-case-warning.jpg) |

### 1920x1080

| View | Noon | Night | Largest |
|---|---|---|---|
| The plan | [![noon-case-plan](1920x1080/noon-case-plan.jpg)](1920x1080/noon-case-plan.jpg) | [![night-case-plan](1920x1080/night-case-plan.jpg)](1920x1080/night-case-plan.jpg) | [![large-case-plan](1920x1080/large-case-plan.jpg)](1920x1080/large-case-plan.jpg) |
| Risk factors | [![noon-case-risk](1920x1080/noon-case-risk.jpg)](1920x1080/noon-case-risk.jpg) | [![night-case-risk](1920x1080/night-case-risk.jpg)](1920x1080/night-case-risk.jpg) | [![large-case-risk](1920x1080/large-case-risk.jpg)](1920x1080/large-case-risk.jpg) |
| A warning | [![noon-case-warning](1920x1080/noon-case-warning.jpg)](1920x1080/noon-case-warning.jpg) | [![night-case-warning](1920x1080/night-case-warning.jpg)](1920x1080/night-case-warning.jpg) | [![large-case-warning](1920x1080/large-case-warning.jpg)](1920x1080/large-case-warning.jpg) |

## Police

The search list includes the whole public list of spots. The file begins empty; the sample names nobody until the lab result. Evidence is not a verdict.

### 1280x720

| View | Noon | Night | Largest |
|---|---|---|---|
| Desk and shift | [![noon-case-desk](1280x720/noon-case-desk.jpg)](1280x720/noon-case-desk.jpg) | [![night-case-desk](1280x720/night-case-desk.jpg)](1280x720/night-case-desk.jpg) | [![large-case-desk](1280x720/large-case-desk.jpg)](1280x720/large-case-desk.jpg) |
| Next rank | [![noon-case-career](1280x720/noon-case-career.jpg)](1280x720/noon-case-career.jpg) | [![night-case-career](1280x720/night-case-career.jpg)](1280x720/night-case-career.jpg) | [![large-case-career](1280x720/large-case-career.jpg)](1280x720/large-case-career.jpg) |
| Reports | [![noon-case-files](1280x720/noon-case-files.jpg)](1280x720/noon-case-files.jpg) | [![night-case-files](1280x720/night-case-files.jpg)](1280x720/night-case-files.jpg) | [![large-case-files](1280x720/large-case-files.jpg)](1280x720/large-case-files.jpg) |
| Case board | [![noon-case-case](1280x720/noon-case-case.jpg)](1280x720/noon-case-case.jpg) | [![night-case-case](1280x720/night-case-case.jpg)](1280x720/night-case-case.jpg) | [![large-case-case](1280x720/large-case-case.jpg)](1280x720/large-case-case.jpg) |
| Search spots | [![noon-case-search](1280x720/noon-case-search.jpg)](1280x720/noon-case-search.jpg) | [![night-case-search](1280x720/night-case-search.jpg)](1280x720/night-case-search.jpg) | [![large-case-search](1280x720/large-case-search.jpg)](1280x720/large-case-search.jpg) |
| Clues | [![noon-case-clues](1280x720/noon-case-clues.jpg)](1280x720/noon-case-clues.jpg) | [![night-case-clues](1280x720/night-case-clues.jpg)](1280x720/night-case-clues.jpg) | [![large-case-clues](1280x720/large-case-clues.jpg)](1280x720/large-case-clues.jpg) |
| Statements | [![noon-case-statements](1280x720/noon-case-statements.jpg)](1280x720/noon-case-statements.jpg) | [![night-case-statements](1280x720/night-case-statements.jpg)](1280x720/night-case-statements.jpg) | [![large-case-statements](1280x720/large-case-statements.jpg)](1280x720/large-case-statements.jpg) |
| Ask someone | [![noon-case-ask](1280x720/noon-case-ask.jpg)](1280x720/noon-case-ask.jpg) | [![night-case-ask](1280x720/night-case-ask.jpg)](1280x720/night-case-ask.jpg) | [![large-case-ask](1280x720/large-case-ask.jpg)](1280x720/large-case-ask.jpg) |
| People of interest | [![noon-case-people](1280x720/noon-case-people.jpg)](1280x720/noon-case-people.jpg) | [![night-case-people](1280x720/night-case-people.jpg)](1280x720/night-case-people.jpg) | [![large-case-people](1280x720/large-case-people.jpg)](1280x720/large-case-people.jpg) |
| Evidence | [![noon-case-person](1280x720/noon-case-person.jpg)](1280x720/noon-case-person.jpg) | [![night-case-person](1280x720/night-case-person.jpg)](1280x720/night-case-person.jpg) | [![large-case-person](1280x720/large-case-person.jpg)](1280x720/large-case-person.jpg) |
| Before an arrest | [![noon-case-charge](1280x720/noon-case-charge.jpg)](1280x720/noon-case-charge.jpg) | [![night-case-charge](1280x720/night-case-charge.jpg)](1280x720/night-case-charge.jpg) | [![large-case-charge](1280x720/large-case-charge.jpg)](1280x720/large-case-charge.jpg) |

### 1920x1080

| View | Noon | Night | Largest |
|---|---|---|---|
| Desk and shift | [![noon-case-desk](1920x1080/noon-case-desk.jpg)](1920x1080/noon-case-desk.jpg) | [![night-case-desk](1920x1080/night-case-desk.jpg)](1920x1080/night-case-desk.jpg) | [![large-case-desk](1920x1080/large-case-desk.jpg)](1920x1080/large-case-desk.jpg) |
| Next rank | [![noon-case-career](1920x1080/noon-case-career.jpg)](1920x1080/noon-case-career.jpg) | [![night-case-career](1920x1080/night-case-career.jpg)](1920x1080/night-case-career.jpg) | [![large-case-career](1920x1080/large-case-career.jpg)](1920x1080/large-case-career.jpg) |
| Reports | [![noon-case-files](1920x1080/noon-case-files.jpg)](1920x1080/noon-case-files.jpg) | [![night-case-files](1920x1080/night-case-files.jpg)](1920x1080/night-case-files.jpg) | [![large-case-files](1920x1080/large-case-files.jpg)](1920x1080/large-case-files.jpg) |
| Case board | [![noon-case-case](1920x1080/noon-case-case.jpg)](1920x1080/noon-case-case.jpg) | [![night-case-case](1920x1080/night-case-case.jpg)](1920x1080/night-case-case.jpg) | [![large-case-case](1920x1080/large-case-case.jpg)](1920x1080/large-case-case.jpg) |
| Search spots | [![noon-case-search](1920x1080/noon-case-search.jpg)](1920x1080/noon-case-search.jpg) | [![night-case-search](1920x1080/night-case-search.jpg)](1920x1080/night-case-search.jpg) | [![large-case-search](1920x1080/large-case-search.jpg)](1920x1080/large-case-search.jpg) |
| Clues | [![noon-case-clues](1920x1080/noon-case-clues.jpg)](1920x1080/noon-case-clues.jpg) | [![night-case-clues](1920x1080/night-case-clues.jpg)](1920x1080/night-case-clues.jpg) | [![large-case-clues](1920x1080/large-case-clues.jpg)](1920x1080/large-case-clues.jpg) |
| Statements | [![noon-case-statements](1920x1080/noon-case-statements.jpg)](1920x1080/noon-case-statements.jpg) | [![night-case-statements](1920x1080/night-case-statements.jpg)](1920x1080/night-case-statements.jpg) | [![large-case-statements](1920x1080/large-case-statements.jpg)](1920x1080/large-case-statements.jpg) |
| Ask someone | [![noon-case-ask](1920x1080/noon-case-ask.jpg)](1920x1080/noon-case-ask.jpg) | [![night-case-ask](1920x1080/night-case-ask.jpg)](1920x1080/night-case-ask.jpg) | [![large-case-ask](1920x1080/large-case-ask.jpg)](1920x1080/large-case-ask.jpg) |
| People of interest | [![noon-case-people](1920x1080/noon-case-people.jpg)](1920x1080/noon-case-people.jpg) | [![night-case-people](1920x1080/night-case-people.jpg)](1920x1080/night-case-people.jpg) | [![large-case-people](1920x1080/large-case-people.jpg)](1920x1080/large-case-people.jpg) |
| Evidence | [![noon-case-person](1920x1080/noon-case-person.jpg)](1920x1080/noon-case-person.jpg) | [![night-case-person](1920x1080/night-case-person.jpg)](1920x1080/night-case-person.jpg) | [![large-case-person](1920x1080/large-case-person.jpg)](1920x1080/large-case-person.jpg) |
| Before an arrest | [![noon-case-charge](1920x1080/noon-case-charge.jpg)](1920x1080/noon-case-charge.jpg) | [![night-case-charge](1920x1080/night-case-charge.jpg)](1920x1080/night-case-charge.jpg) | [![large-case-charge](1920x1080/large-case-charge.jpg)](1920x1080/large-case-charge.jpg) |

## Custody and settings

Interview time is the active order. Hearing and sentence come from custody. Available jail actions depend on the household and contacts. The switches are the standalone row for Options, not a new menu.

### 1280x720

| View | Noon | Night | Largest |
|---|---|---|---|
| Being questioned | [![noon-case-question](1280x720/noon-case-question.jpg)](1280x720/noon-case-question.jpg) | [![night-case-question](1280x720/night-case-question.jpg)](1280x720/night-case-question.jpg) | [![large-case-question](1280x720/large-case-question.jpg)](1280x720/large-case-question.jpg) |
| Under arrest | [![noon-case-held](1280x720/noon-case-held.jpg)](1280x720/noon-case-held.jpg) | [![night-case-held](1280x720/night-case-held.jpg)](1280x720/night-case-held.jpg) | [![large-case-held](1280x720/large-case-held.jpg)](1280x720/large-case-held.jpg) |
| In jail | [![noon-case-jail](1280x720/noon-case-jail.jpg)](1280x720/noon-case-jail.jpg) | [![night-case-jail](1280x720/night-case-jail.jpg)](1280x720/night-case-jail.jpg) | [![large-case-jail](1280x720/large-case-jail.jpg)](1280x720/large-case-jail.jpg) |
| Story switches | [![noon-case-options](1280x720/noon-case-options.jpg)](1280x720/noon-case-options.jpg) | [![night-case-options](1280x720/night-case-options.jpg)](1280x720/night-case-options.jpg) | [![large-case-options](1280x720/large-case-options.jpg)](1280x720/large-case-options.jpg) |

### 1920x1080

| View | Noon | Night | Largest |
|---|---|---|---|
| Being questioned | [![noon-case-question](1920x1080/noon-case-question.jpg)](1920x1080/noon-case-question.jpg) | [![night-case-question](1920x1080/night-case-question.jpg)](1920x1080/night-case-question.jpg) | [![large-case-question](1920x1080/large-case-question.jpg)](1920x1080/large-case-question.jpg) |
| Under arrest | [![noon-case-held](1920x1080/noon-case-held.jpg)](1920x1080/noon-case-held.jpg) | [![night-case-held](1920x1080/night-case-held.jpg)](1920x1080/night-case-held.jpg) | [![large-case-held](1920x1080/large-case-held.jpg)](1920x1080/large-case-held.jpg) |
| In jail | [![noon-case-jail](1920x1080/noon-case-jail.jpg)](1920x1080/noon-case-jail.jpg) | [![night-case-jail](1920x1080/night-case-jail.jpg)](1920x1080/night-case-jail.jpg) | [![large-case-jail](1920x1080/large-case-jail.jpg)](1920x1080/large-case-jail.jpg) |
| Story switches | [![noon-case-options](1920x1080/noon-case-options.jpg)](1920x1080/noon-case-options.jpg) | [![night-case-options](1920x1080/night-case-options.jpg)](1920x1080/night-case-options.jpg) | [![large-case-options](1920x1080/large-case-options.jpg)](1920x1080/large-case-options.jpg) |

## First openings

Final build [37c2185d](https://github.com/guille-sgarcia/hearth/commit/37c2185d91c0d86a424dcf4f6ab44968061a503f), five independent settled games. Peak frame / peak HUD milliseconds, including the outlier. Same procedure as below.

| Panel | 1080p | 720p | 1080p | 720p | 1080p |
|---|---:|---:|---:|---:|---:|
| Family | 32.4 / 29.3 | 5.7 / 2.2 | 5.0 / 1.9 | 3.9 / 1.6 | 5.5 / 2.3 |
| Journal | 30.8 / 28.2 | 2.7 / 0.3 | 3.7 / 0.4 | 19.1 / 0.3 | 4.0 / 0.6 |
| People | 38.2 / 34.9 | 3.6 / 0.4 | 5.3 / 0.6 | 4.0 / 0.3 | 12.2 / 0.5 |
| Jonah | 4.0 / 0.6 | 4.2 / 0.4 | 6.7 / 2.4 | 2.6 / 0.3 | 14.7 / 1.2 |
| Mood | 5.4 / 2.8 | 11.2 / 5.2 | 8.2 / 4.0 | 7.0 / 3.3 | 9.4 / 4.1 |
| Needs | 45.8 / 42.4 | 4.5 / 0.6 | 3.9 / 0.6 | 2.9 / 0.4 | 3.5 / 0.9 |
| Goals | 4.9 / 0.6 | 4.0 / 0.3 | 4.7 / 0.6 | 2.7 / 0.4 | 3.9 / 0.5 |

**The HUD target is still missed.** Family and Journal stayed under 33 ms in all five and under 3 ms of HUD script in four. In the first trial the lamp prompt was present. Family, Journal, People and Needs peaks all show the same 2.24 MB main-thread allocation signature seen separately in [ReachLabel.Place](https://github.com/guille-sgarcia/hearth/blob/37c2185d/game/src/Hud/Rest/ReachLabel.cs) → [BedFinder.TopOf](https://github.com/guille-sgarcia/hearth/blob/37c2185d/game/src/Play/BedFinder.cs). Family and Journal incurred zero managed GC time at those peaks. Needs included 14.93 ms GC. Journal's fourth peak included 15.95 ms GC. Mood misses even without the large allocation. The shared label and scene lookup are outside the panel change.

### Before the shared glass merge

Five fresh rendered games on [635ec3b8](https://github.com/guille-sgarcia/hearth/commit/635ec3b804d0243f9431acd2b06e9090e3ed7985), before merging the new glass compositor. VSync off, same populated household on each run. The [script](https://github.com/guille-sgarcia/hearth/blob/635ec3b804d0243f9431acd2b06e9090e3ed7985/game/scripts/glass-settled.txt) waits 360 frames after setup, pauses, waits another 240 frames, then uses the game's `first` check. These are the **maximum frame / maximum HUD script** milliseconds in each 40-frame window, not averages. The two maxima need not coincide. The frame measurement runs from process-frame to pre-draw, not GPU presentation.

| Panel | 1080p | 720p | 1080p | 720p | 1080p |
|---|---:|---:|---:|---:|---:|
| Family | 5.3 / 1.8 | 27.7 / 2.4 | 14.2 / 2.3 | 4.7 / 1.6 | 24.4 / 2.0 |
| Journal | 3.8 / 0.6 | 4.8 / 0.8 | 6.9 / 0.8 | 4.0 / 0.3 | 5.8 / 0.7 |
| People | 37.7 / 0.6 | 5.2 / 0.7 | 25.6 / 1.0 | 4.5 / 0.7 | 12.6 / 0.3 |
| Jonah | 9.2 / 0.6 | 6.4 / 0.8 | 22.5 / 0.3 | 4.8 / 0.4 | 7.6 / 1.8 |
| Mood | 7.9 / 4.3 | 11.7 / 4.5 | 12.1 / 4.4 | 8.7 / 4.1 | 28.0 / 4.9 |
| Needs | 3.9 / 0.8 | 4.5 / 0.8 | 3.9 / 0.6 | 4.5 / 0.7 | 20.3 / 16.6 |
| Goals | 3.9 / 0.6 | 4.1 / 0.5 | 5.0 / 0.8 | 5.0 / 0.5 | 10.5 / 0.7 |

Family and Journal met both limits in these five runs. Neither showed managed GC at the frame peaks. Other panels still miss: People had 34.71 ms of managed GC in its 37.7 ms frame, Mood exceeded the 3 ms HUD budget on all five opens and Needs on one.

### Earlier five runs

| Panel | 1080p | 720p | 1080p | 720p | 1080p |
|---|---:|---:|---:|---:|---:|
| Family | 4.5 / 1.6 | 4.3 / 0.9 | 122.8 / 1.4 | 3.3 / 1.0 | 5.6 / 2.1 |
| Journal | 14.6 / 0.6 | 4.1 / 0.2 | 13.7 / 0.5 | 3.9 / 0.5 | 83.2 / 0.6 |
| People | 5.1 / 0.4 | 24.3 / 0.3 | 45.8 / 5.6 | 4.6 / 0.3 | 18.8 / 0.7 |
| Jonah | 25.8 / 23.3 | 3.5 / 0.2 | 40.1 / 0.3 | 4.6 / 0.2 | 30.1 / 0.6 |
| Mood | 7.5 / 3.3 | 6.4 / 3.5 | 12.7 / 4.6 | 4.9 / 2.2 | 11.8 / 6.6 |
| Needs | 4.1 / 0.6 | 4.1 / 0.7 | 12.6 / 1.2 | 5.0 / 0.5 | 4.0 / 0.8 |
| Goals | 3.7 / 0.7 | 5.2 / 0.3 | 3.9 / 0.5 | 4.1 / 0.6 | 59.7 / 0.7 |

Family and Journal measure wrapping before display and prefill on a quiet frame after household or journal changes. Both stayed below 3 ms of HUD script, but the earlier trials missed the 33 ms frame target. The two long frames were 5 and 9 frames in, with 6,624 and 8,192 main-thread bytes allocated and 0 ms managed GC in each. The remainder is outside measured HUD processing; the exact source of those two spikes is not established.

Separate issue: profiling each HUD phase found repeated 2.2 MB allocations in `ReachLabel.Place` even before opening a panel. Its object lookup goes through `BedFinder.TopOf`, whose two-second refresh can fall back to traversing the entire scene with `GetChildren`. The live label and shared parts are untouched. A separate Goals spike included 55.51 ms of managed GC; this does not prove which allocation triggered that collection.

The rendered hover failure was real: the script held the pointer at x=713 as Jonah moved from x=734 to x=765, beyond the picker's 34 px tolerance before the 250 ms label delay. The check now holds simulation time and keeps the pointer over the drawn person while the camera settles. No change to picking or the label.
