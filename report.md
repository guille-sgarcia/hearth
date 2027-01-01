**MERGE**

# Re-check of swarm/people-touch at 87309286, merged locally into swarm/next 47e10992

Both faults that blocked are mended, seen in the running game. Nothing new that blocks. The first report is [report-1-c51a992f.md](report-1-c51a992f.md).

## My earlier points

| Point | Now | How I know |
|---|---|---|
| 1. Arms hang still below 60 fps | Mended. At 15 and 30 fps hug, kiss, high five and shove are right ([pictures](pictures/7-15fps-mended.jpg)). Palms meet from 240 down to 10 fps as on the base | seen, and probe |
| 2. A load in a hug is not sudden | Mended. She sits from the first picture ([pictures](pictures/8-load-mended.jpg)) | seen, and probe |
| 3. Leak at `Touch.cs:57` | Mended. 2 of 40 touches still in memory, as on the base; it was 40 | probe |
| 4. Foot jump when a pick-up is dropped with an order to sit | Mended for sitting: at most 102 mm in a frame at 60 fps, it was 480. Not for lying down, see below | probe |
| 5. No test for the step goal and the paint | Mended, see Tests | run |
| 6. Movement tests at 60 fps only | Mended: 60, 30, 20, 15 fps, uneven, far off, one long frame | read and run |
| Dark dots at the corners of the mouth | Gone in all eight faces, open and laughing ([pictures](pictures/9-laugh-base-left-merge-right.jpg), base left, merge right) | seen |
| Hands too slow on people far off; creator's stored pictures; feet after `Put()` | Mended in the code; the load film and the probe show nothing of it any more | read, partly run |

Hands against the same touch at 240 fps, worst over all pairs of bodies, touches that end by themselves (mm, merge / base):

| | 60 fps | 30 fps | 20 fps | 15 fps |
|---|---|---|---|---|
| hug | 63 / 269 | 267 / 268 | 265 / 266 | 263 / 264 |
| kiss | 81 / 114 | 80 / 122 | 80 / 114 | 150 / 148 |
| dance | 10 / 10 | 22 / 22 | 34 / 34 | 47 / 47 |
| cuddle | 35 / 183 | 43 / 181 | 69 / 222 | 85 / 261 |
| high five | 42 / 59 | 144 / 391 | 158 / 491 | 143 / 486 |
| shove | 33 / 26 | 96 / 200 | 105 / 106 | 148 / 195 |
| pick up | 27 / 27 | 62 / 62 | 89 / 89 | 128 / 128 |

The 267 in a hug is one pair (heavy/mira), and the base has it too.

## Left over, none of it blocks

1. **Told to lie down in the very frame a pick-up is dropped, a foot goes 473 mm** (base 99). The mend at `Puppet.cs` covers sitting only. A cuddle ended with an order to lie down: a hand up to 447 mm in a frame at 30 fps (base 143). Probe only. I infer that it hardly happens: to bed one walks and sits first.
2. **A pick-up called off just as the lifting starts** (`Touch.cs:432`): for 0.1 to 0.4 s the hands are not quite at the child yet. The child's feet hardly leave the ground. Probe only.
3. **A mouth wide open** has its upper lip arched more than before and looks a little strained. Seen; a matter of taste.
4. **Read, not run:** someone hidden in the middle of a touch (a cab) and shown again within 0.75 m of the same place would ease out of the old pose for about half a second. Away from there it is forgotten.

Leads that came to nothing: teeth through the lip in a laugh (none to be seen, eight faces); a leap when a touch is cut short and the next follows at once (73 mm at most); a loose limit in the test with one long frame (a fault put there is caught all the same).

## New since the last time, and looked at in the game

A cuddle and getting up from it, an order to walk in a long hug and in the step towards a kiss, a hug at 3x speed and while paused, other clothes in the middle of a hug, people of other heights in a hug, two skirts, a child hugged and dropped early and late ([some of them](pictures/10-new-films.jpg)). All fine.

## Tests

On the merge: 752 of 752 people, anim, view, stair and creator tests. I did not run the whole suite. Each mend taken out by itself (118 tests each time), and every one is noticed:

| Taken out | Fail |
|---|---|
| the easing | 9 or more |
| the slower goal of a step | 3 |
| forgetting at a load | 4 |
| feet held while sitting | 1 |
| hands by the clock | 9 or more |
| closed corners of the mouth | 4 |
| paint of the mouth | 4 |
| hair | 1 |
| evened light | 1 |
| skirt round the other's legs | 4 |
| a quick hand choosing afresh after a long frame | 1 |

The tests for hair and light look at the words of the shader, not at a picture.

## Speed

1600x900, four pairs each in changing order, 700 frames a stop, a quiet machine this time. Change of the median frame time:

| | two pairs hugging in skirts | street | nine people, three near | nine people, rain |
|---|---|---|---|---|
| Medium | +0.4 % | +0.1 % | -0.1 % | +0.9 % |
| High | -1.8 % | -7.3 % | -0.6 % | -0.8 % |
| Low, one pair | +0.6 % | +0.5 % | 0.0 % | -0.5 % |

- No slowdown found. Medium and Low sit at 8.3 ms, the limit of the 120 Hz screen, so a small cost could hide there. High is above it. The -7.3 % is noise (single pairs from -15 to +8).
- Script time of the hugging pairs on Medium: +3.9 %, a tenth of a millisecond. Processor only, without the engine: 5 to 26 microseconds more a frame for a hugging pair.
- Frames over 30 ms: one on the merge, 85 on the base, all of those in one run. Nothing new.
- Allocation in the game as before.

Debug, `--no-incremental`, sha256:

| | Hearth.dll | Hearth.Core.dll |
|---|---|---|
| base 47e10992 | 0ff366d0bbaa4109771963dab58d81d8773fe7fe371c5eaa125e7b133079c333 | f98819fe9a32e2b630fc6a986b721fac7a2764d741e927c7c31c0543dbcea9b0 |
| merge | d591abcaf5406b8c9b790fba8fc3f00fc9c790e104f08b834987220a25fff663 | c90203be5549607ba619da279510c679928fa40a04a52265d069f6c03fbed283 |
| base, timed | 3dd1a405c3500f61dbc4d32a6dbb8591cc6a9e62d0bbdd4cb23c759882c6614b | 6f0d0949aafc4cf7b41b838f4e2d63a1767ab3800182cfa08c7c5d2f732fa125 |
| merge, timed | 99437604eae5ce8dbf4c5de3ea4b36c742b2147e0063e3695d5da8e780a3ead0 | 0a51f23bddfe5a91ebcff7fda666a632ff609eb210bb1f54a636a623e2d325fb |

The timed builds have one more stop in the bench, the same on both sides.

## Not checked

- In the game: a pick-up ended by an order (the grown-up had walked off in both tries; probe only), getting into a cab in the middle of a touch, stairs right after a touch (probe only), touches of the elderly.
- Memory over a long game with deaths and people moving away.
- Faces by lamp and moonlight again: the code for them has not changed since I looked, but the lamps of 47e10992 are new.
