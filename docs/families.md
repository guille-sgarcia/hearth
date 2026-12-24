# Families

How people on the lane have children, raise them, grow old and are missed. One page: what happens, how
long it takes, and what the player decides. Everything here comes from the state the sim already keeps
(feelings, memories, needs, the purse, the beds in the house). Nothing starts a scene.

Code: `game/core/Sim/Family`. It runs in the lane the game opens (`Family.On`), never in the parity world.

## The calendar

A year is no longer a week for everyone. Ages run at the pace of the stage, so the stages worth playing
last and the long middle of a life does not. On **normal**:

| Stage | Years | Days | At 3x speed |
|---|---|---|---|
| Baby | 0 to 1 | 3 | 16 min |
| Toddler | 1 to 5 | 5 | 27 min |
| Child | 5 to 13 | 14 | 75 min |
| Teen | 13 to 18 | 14 | 75 min |
| Young adult | 18 to 30 | 28 | 2.5 h |
| Adult | 30 to 65 | 84 | 7.5 h |
| Elder | 65 to a last year between 78 and 94 | 26 to 58 | 2.5 to 5 h |

From a birth to that child's own first child is about 55 to 60 days: some five hours at 3x.
**Short** halves the days, **long** doubles them, **off** stops ageing and deaths of old age (babies still
grow to school age; nobody wants a baby for ever). Birthdays worth a party are the new stage and the round
numbers: 5, 10, 13, 16, 18, 21, 30, then every ten years, every five from 70.

## Adults only

Romance has one gate, `Grown`: both must be 18 or more, not kin, and near enough in age. Every offer,
answer, topic, crush, tie, backstory and goal asks it. Attraction toward or from a minor is always zero;
a guard clears it on load and as the sim runs.

## A child

A couple that is partners or lives together may come to it. Each has a leaning of their own, for or against,
from their nature, the children they have, the purse, the beds and how close the two are. A strong leaning is a
want ("Talk to Ren about a child") or a fear. They raise it as they raise anything, in talk, and the
other may say no; a no stings, and it can be asked again some days later.

- **The player decides** for the person they play: raise it (having a baby, or adopting), or answer when a partner does.
- **Neighbours decide for themselves**, slowly, and only while the lane has room (18 people, two little ones at once).

Pregnancy or adoption is open to every couple. A pregnancy lasts three days: tired, hungry, moody, off work
for the last one. An adoption takes two days of papers and a visit. The pair tell family and close friends
first, in talk; on the last day the lane knows. Closeness is a kiss and the lights off.

## Babies and toddlers

They are people in the family tree with a cot, not yet residents: they get hungry, tired, wet and lonely, and
cry when it is bad. Someone feeds, comforts, changes or puts them to bed. The parent who did it last
leaves it to the other if they can; nights are broken; one parent stays home from work by turns. Grandparents
and friends who are in the house help, and hold the baby.

If nobody comes for a long while, somebody does: a relative or friend walks over and takes care of it, and
talks with the parents. If it keeps happening, the child stays with them for a day. No harm is ever shown.

## Children and teens

At five they become residents, with looks from both parents (`Genetics.ChildOf`) and a nature half theirs and half their own.
School is weekday mornings at the reading room; homework, better beside a parent; play; early bed. Cooking or writing near a
parent teaches them. What the home is like (rows, meals, talks, help) is counted, and at eighteen it leaves its
mark: a trait nudged, a fear kept or not. They have goals and fears for their age.

## Growing up, growing old, loss

At eighteen they take open work, and in time move to an empty house, alone or with a partner. Elders slow
down and retire at seventy. Death is of old age, at night, asleep. The lane gathers the next afternoon; grief
follows how close people were, is heavy for three days and eases over two weeks. The marks go to the family with a
keepsake that comforts whoever holds it. A child left alone is taken in by kin, a friend or a neighbour. If
the played person dies, play passes to family.

An empty house draws newcomers when the lane has few adults, so it neither empties nor overflows.

## What the player sees

A family tree (F), relations on the person card, family moments in the recap and journal, a cot in the
house, beds and costs for each child, and goals for a family. The lifespan setting is in the tree panel.
