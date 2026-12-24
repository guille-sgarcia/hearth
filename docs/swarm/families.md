# Families: what shipped, how it works, known faults

The design (what happens, how long, what the player decides) is in `docs/families.md`. This page is for whoever
folds it into README, PORT-STATUS and status.md, or builds on it.

## Where things are

- `core/Sim/Family/`: `Grown` (the one adults-only gate for romance), `Lifespan` (the calendar and its setting), `Expect` (wanting,
  asking, pregnancy, adoption, birth), `Care` (babies and toddlers), `Upbringing` (school, homework, what home leaves behind),
  `Passing` (birthdays, death, grief, what is left), `Lodging` (moving out, newcomers), `Family`/`FamilyTree` (kin and
  the tree), `FamilySave`, `LittleView` (what the view is told of the smallest). State: `LifeState.Family`, `AgentLife.Youth`.
- `core/Sim/Look/YoungLook.cs`: the body and clothes of someone under eighteen, laid over any finished look in `LookApply`. The
  render key `years` carries their age; grown people do not have it, so their figures are unchanged.
- `src/People/Growth.cs`: the same mesh and rig with shorter limbs, a larger head and a straight trunk. `person.glb` is untouched.
- `src/Play/LittleOnes.cs`: babies in the cot (a wrapped bundle), two to four year olds as small figures. In arms a baby is
  `Held` "baby" (`HeldProps`, `Posing.Cradle`).
- `src/Hud/FamilyPanel.cs`, `FamilyCapture.cs`: the Family sheet (F) and the question card.
- Props: `npm run model:cot`, `npm run model:baby` (Sculta), then `game/tools/sync-models.sh` and an import.

## Trying it

- Studio: `--row=ages` (5 to 17 and grown), `--variants="years:7;years:12"`, `--held=baby`.
- HudPreview: `--family --open=family` (the sheet), `--family=ask` (a partner asks).
- Play script: `given couple A B`, `given child A B YEARS [name]`, `given hungry ID`; `scripts/family.txt` runs the whole path.
- `HEARTH_MEASURE=1` with `--filter FamilyTests` prints a long run.

## For other work

- Ask `Grown.Is`, `Grown.Allows` or `LifeStages.RomanceFits` for anything romantic; never compare ages again elsewhere.
- Under-fives are not in `world.Agents`; from five they are, with `Life.Youth` set. Jobs must skip anyone `!Grown.Is`.
- `Family.Relation(world, a, b)` gives "daughter", "aunt"...; `Family.Private` marks memories that are not gossip.

- The society's kept index (`SocialModel.Settled`) nudges equal feelings apart. It must go on asking `Grown` for attraction.
- `Actions.StepClear`: someone pressed into a corner tighter than their body steps to free floor on their own side of the wall.

## Measured

Four lanes of 120 days (seeds 3, 7, 11, 42; the played person answers a partner's question by chance):

| Seed | Born | Adopted | Died | Newcomers | Fewest grown | Most people, little ones too | Homes at the end |
|---|---|---|---|---|---|---|---|
| 3 | 0 | 4 | 5 | 1 | 9 | 14 | 7 |
| 7 | 1 | 4 | 6 | 3 | 9 | 16 | 6 |
| 11 | 4 | 0 | 4 | 2 | 9 | 14 | 7 |
| 42 | 2 | 5 | 4 | 2 | 9 | 18 | 7 |

Nobody stood still for sixteen hours, and no crush, tie or other romance touched anyone under eighteen. Little ones cried 4 to 5 % of
the time, the longest for 134 minutes.

## Known faults, and not done

- The lane starts with no children, and a first one usually comes after day 20 unless the player asks for one.
- Toddlers keep the shape of a small child: a face too old for two to four. They do not roam; they stand by the cot, walk beside whoever
  has them, and can jump when let go. Under two they are a wrapped bundle.
- Children on adult-height chairs and beds use the adult pose.
- The creator shows a child being made over at an adult's size.
- Elders tire and retire, but walk no slower.
- The Family sheet covers the corner of the lane where notices rise.
- More children are adopted than born in some lanes.
