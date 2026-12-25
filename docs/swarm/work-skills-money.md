# Work, skills and money

Code: `game/core/Sim/Work/`, panel in `game/src/Hud/Work/`. All of it is on only in a game with the day's costs
(`HomePurse.Costs`); older saves and the parity world are as they were.

## Working lives (`Careers`)

- Each paid minute at one's own job counts toward how the day went (`EffortNow`): rest, food, mood, diligence, the two
  skills the place is about, how well the crew likes them, and the way they go about it (steady, push, easy, help, learn).
- At closing the day gets a score. It moves standing, the boss's view and the crew's. A pleased boss now and then pays extra.
- Every workplace has three posts. Where the economy's catalogue stops short, the higher ones are in `Careers.MORE`
  (`WorkBook.Above` counts them; the catalogue and its saves are untouched).
- The next post asks for a level of the main skill (1, then 3), the boss's good opinion, good standing and days served.
  They are asked up, or ask themselves. A post is worn: a shirt in the place's colour for the shift, with a hat or a
  chain at the top (`WorkWear`), and named under the portrait.
- Standing at -3 is a word, at -5 a last warning, at -7 the door, never two steps at once. The stall always takes people on.
- Children and teens never work, are never offered work, and practise nothing there.

## Turns at work (`WorkMoments`)

On about four working days in ten something comes up, picked by how things stand (a tired one nods off, one doing badly
has made a slip). Two answers, each with a price. The played person has two sim hours to answer on a card; the rest
answer by their nature. Unanswered, nothing happens.

## Skills (`Skills`, `Crafts`)

Nine, 0 to 5, learnt by doing: cooking, talking, writing, logic, handiness, gardening, music, painting, fitness. The first
practice of a day teaches the most. `Crafts.Perks` is what the panel says each level brings; every line is a rule.
New things to do: paint and do the accounts at a desk, sing along at a record player, sing on a public bench for tips,
pick herbs from a plant, carve and put up preserves at a counter, exercise by the bed, mend and look over most pieces.

## Trade (`Selling`)

What is made sells to a dealer at 60%, or at full price to buyers while standing at the Saturday market. The lane pays
less for each more of a kind; that ebbs in days. A neighbour's broken piece is a job for a handy person: paid, and liked for.

## Money (`HomePurse.Dues`, `Upkeep`)

- Dues: a third of a day's wages over 24, half over 72, two thirds over 120.
- Rates: 4% a day of marks over 200, 10% more over 500. The accounts take 8% a level off both for four days.
- Pieces wear and may break; a broken one works badly. Mend it by hand for nothing, or pay from the purse.
- The table: plain, well (4 a head a day) or fine (10), with a mood for each. Plain on a full purse is felt too.
- Lessons: 18 marks and 8 more a level, every other day.
- Nothing here is ever owed.

## Checking it

- `CareersTests`; `WorkBalanceTests` with `HEARTH_BALANCE=1` (28 days, 5 seeds; `HEARTH_BALANCE_OUT=FILE`).
- `HudPreview --work[=ask] --open=work --tab=work|skills|trade|home`; ten lines of `tools/hud-tour.txt`.
- `scripts/work.txt` in the running game.

## Balance, 28 days, means of 5 seeds

Marks at the end of each week. "Saves" only works and eats; "spends" buys all it can; "strives" also uses the panel
and makes things. "Post" is the played person's, of three.

| Home | Before | Now | Post, now | Skills at day 28, now |
|---|---|---|---|---|
| Two earners, saves | 157, 615, 1201, 1870 | 161, 550, 720, 797 | 2 from week 2 | writing 2.9, talking 5.0 |
| Two earners, spends | 21, 26, 32, 48 | 21, 30, 35, 49 | 2 from week 2 | writing 2.9, talking 5.0 |
| Two earners, spends and strives | not run | 37, 65, 87, 90 | 2 from week 2; 3 in one seed of five | painting 4.9, handiness 4.2 |
| Poor single, spends | 2, 3, 5, 11 | 2, 3, 2, 1 | 2 in week 4, three seeds of five | gardening 2.6, talking 3.2 |
| Poor single, saves and strives | not run | 40, 120, 202, 401 | 2 from week 2 or 3 | handiness 4.3, fitness 3.2 |
| Big household, spends | 0, 0, 0, 0 | 0, 0, 0, 0 | 2 from week 3 | writing 2.6, talking 4.5 |
| Big household, saves and strives | not run | 171, 478, 641, 708 | 2 by week 4 | handiness 5.0, painting 3.6 |

## Known faults

- Painting is drawn with a pen and paper at the desk; there is no easel, and a finished picture cannot be hung.
- Singing has no instrument. Carving and preserves share one act.
- The turns at work are eight texts, the same at every workplace.
- `LifeGoals`' work goal still counts shifts; it does not point at the panel's list of what the next post asks.
