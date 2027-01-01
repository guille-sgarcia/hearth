FIX FIRST

# Fourth check of swarm/crime at 7faf01e9

Most of it is good, and the numbers hold. One thing stops it: a single click in the People menu still tells who is dead (fault 1). With it goes one line of the same kind (fault 2). Both are small.

My tests are on `review/crime-7faf01e9` (`ReviewFourthTests.cs`). My 64 older test cases all pass.

## Fix before the merge

**1. "Look at them" gives the dead away.** `Main.cs`, `Watched()`
People menu, "Friends and neighbours", press a name. For anybody living the camera goes to them. For somebody lying unfound it stays where it is. I clicked it in the running game: Nia, and the camera goes; Hugo, dead for some minutes, and nothing happens (`4-look.jpg`). It works in every case, from the first minute.
To mend: for everybody whom nobody of the played house can see now, living or dead, send the camera to where they were last seen, or to their front door.

**2. "They cannot be played just now" is only ever said of a dead person's home.** `HudSimCommands.cs`, `SwitchHome`
Homes menu, the house of somebody who lived alone. A living one answers "Playing Adele at Birch House". Every house with somebody in it can be played, so the line means death.
To mend: say the same of some living people too, for instance whoever is out of sight or asleep. Or leave houses with one person out of the menu while that person is out.
Test: `AButtonDoesTheSameForTheDead`, two lanes.

## Should be fixed, need not hold the merge

**3. "Not seen since" reads as nonsense in daily life.** You were right to ask.
20 lanes of ten days, nobody harmed, dark stories set to "everyone": on 160 of 220 days a housemate has the line at some time, mostly from ten to five. Typical: Jonah leaves for the bakery before dawn, and from ten o'clock the menu says "Not seen since 03:30". Of all those moments he was at work in 45 %, and at home in 45 %, because the player was out.
In a game where nothing dark was ever begun, the line never appears (12 lanes).
Better words, worked out from what the house knows and never from where they really are:
- in their working hours: "At work until 13:00", for the living and the dead;
- otherwise, once out of sight for six hours: "Last seen at 20:00". It is the same fact without the alarm.

**4. "Where were you?" gives more away than the other two questions.** `Detecting.cs`, `Where`. Old, and I had let it pass.
If somebody names a place that is not their home and "sounded unsure", it is the culprit 247 times and somebody else 15 times. That comes up in 47 % of cases. Asking everybody this one question lifts the weight on the culprit from 12 % to 77 %.
A lie about the alibi is fair evidence. That almost nobody else tells one about another place is not. Let some frightened innocents name another place too.

**5. Small.** "Have people round" says "7 asked" instead of "8 asked" while one of them lies unfound.

## Your questions

**1. What they saw and heard: good.** 525 cases, three hours after the deed, asked by me:

| | the culprit | others |
|---|---:|---:|
| tells what they saw | 198 of 525, 38 % | 1,599 of 3,784, 42 % |
| tells what they heard | 18 of 525, 3 % | 318 of 3,784, 8 % |

The lean in "heard" cannot be used. One answer makes the culprit 0.4 times as likely, silence 1.05 times. Asking everybody both questions moves the weight on the culprit from 12.2 % to 12.7 %.
What the culprit says is as true as what others say: where I could check, 174 of 184 sightings fit, others 1,013 of 1,059. The sentences are the same ones. They name only innocent people, as nobody names themselves. Two weak leans: "by the house" or "near there" in 54 % of their sightings (others 28 %), and hardly any from the ten minutes before the deed, when they were busy. Neither names anybody.

**2.** See fault 3.

**3. The dead person's things: good but for faults 1, 2 and 5.** Job, wishes, gossip, goals, change of clothes, pins and lists are the same, after a load too. Somebody lying unfound, saved and read back: the same a day and a half later, in three lanes. The phone names nobody.
- A supper they were to give leaves the list at its hour. I find that right.
- The played person killed: play goes to somebody else with "Mira is gone. You carry on as Adele". The house stays on the list, and they are found. With housemates, alone and with a child: nothing stuck.
- Not tested: bills over a month's end, and a birthday while somebody lies unfound.

**4. Prints: good.** At houses 42 shoe prints by culprits and 33 by others, in cases that also have a hand print. Hand 0.5 and shoe 0.38 for everybody, in 525 cases.

**5. The new rule: good, keep it.**
- **Right arrests:** it holds back none. I took the rule out and ran the same 318 cases with four kinds of officer for 14 days. Every result is the same.
- **A culprit who lays a false trace:** it helps, but it is no sure way out. In 29 cases, worked by the constable and by a resident officer, 52 of 116 investigations still convicted the right one; without the rule 59. With no trace laid, 33 of 58.
- **The framed person** was convicted three times, all in one case (981096). That is what laying a trace is for. Without a false trace nobody innocent was ever convicted.

**6. Both changes to my tests are fair.**
- Leaving the talk first: `Deed.cs` ends both people's talks before it strikes, and only strikes when they are alone. My test did something the game cannot do.
- The six hours: the rule itself changed, and the test follows it. It hides nothing, but it sets by hand when they were last seen. My game run shows the real thing works (`4-unseen.jpg`).

**7. Neither the merge nor the mends made the big drop. My old seeds were lucky.**
Killings solved, seeds 981001 to 981360 and 996001 to 996480 together:

| | before (b8c33f74) | only the merge | merge and mends |
|---|---:|---:|---:|
| resident, day 7 | 37 % | 31 % | 29 % |
| constable, day 7 | 30 % | 29 % | 26 % |
| careful player, day 7 | 69 % | 67 % | 66 % |
| resident, day 14 | 54 % | 50 % | 46 % |
| constable, day 14 | 54 % | 54 % | 50 % |
| careful player, day 14 | 77 % | 77 % | 75 % |

(228 killings before, 236 after; each figure can be off by about 6.)
On the second set alone the old version solves only 29 % and 23 % by day 7. So the 47 % and 39 % of last time were the luck of the first set.
- **The merge** changes how people walk, so the cases are drawn anew. It makes no difference I can prove.
- **The mends** cost a little, about 4 in 100 by day 14: on the very same cases 7 more were solved and 35 fewer, over the four kinds of officer. I think that is the lighter hand print, but did not test it.
- With 60 more killings on a third set, day 14 stands at 47 % for the resident and 51 % for the constable. That is where you want it, at its lower edge.
- **Wrong convictions: none. Innocents arrested: none**, in every version.

**8. In the running game.** By mouse, except where I say so.
- **As an officer:** the killing of Nia. Took the case, put names on the board, read samples in the lab, called neighbours, searched the street, two homes under warrant and the scene. All of it works and reads well (`4-officer.jpg`).
  Then Jonah was asked where he was. He lives with Mira, and right after his answer the file went to somebody else, as your rule for relatives has it. The board had said "Enough for a hearing" against Ren two days earlier, but my player asks everybody first. Next morning Ren was in jail, and it was Ren. So I did not press an arrest by mouse myself.
  Going to work in the morning was done by command, not by mouse. One oddity: the officer is told about herself. Jonah tells Mira "Mira has not been right since that night", and the lab finds "It is Mira's".
- **As a housemate:** the evening Hugo is killed. Nothing on the People menu changes. Tess comes home (set there by command), finds him, and the notices, the cover, the list and the cordon next morning are right (`4-housemate.jpg`).
- Until he is found the room looks empty from above. That was so before.
- **Old saves:** nine from swarm/next and two older states of this branch, and three in the middle of a case or with somebody unfound. All open and go on for four days. My saves from `main` did not get made, so for those I rely on your own tests, which pass.
- **A save in the middle of a case:** four by test, all the same two days later. And one in the running game: saved from the menu on the first afternoon, the game closed, loaded again, and the case went on from there to its end.

## Not checked
Exported builds, Windows, speed, and the full suite (taken from your CI run). Small crimes only in passing.
