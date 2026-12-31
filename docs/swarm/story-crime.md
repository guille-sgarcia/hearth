# Stories and crime on one lane

What came out of trying them together (`swarm/story-crime-try`: stories 0152e25b, crime b06dfc99). A trial: not for merging as it stands, but each point is needed by whoever does merge the two. The tests are `CrimeAndStoriesTests`; on the plain merge, conflicts solved and nothing more, every one of its first 126 failed.

## What a plain merge gets wrong
| Fault | What a player would see | Mended by |
|---|---|---|
| Somebody killed and not found yet is off the lane, and the family tree does not say so. The stories took that for having moved away | "Adele has left the lane, and what Adele and Mira had begun has gone no further", within the minute | `Director.Unfound`: nothing is said until they are found. Not even that they cannot be had: said at the minute, that is the hour of it |
| "A neighbour having a hard time" quotes the heaviest mood in its own words | "Something is weighing on Maren: What I did will not leave me" | `Secrets.Is` before a mood or a memory goes on a card |
| Anybody could be in a situation | Supper with somebody in a cell; a walk with somebody on the way to a deed | `Director.Free`: not `Law.Kept`, not `Plots.Holds` |
| Somebody locked in was still waited for | A card open with nobody to answer to; bought flowers never paid back | What is open ends with a line, and what was bought goes back. What is to come of something already done waits until they are out |
| An errand and a plan both sent the same person | They turned round and round | `Plots.Holds` comes before `Errands.Holds`, and an errand never moves whoever a plan, a cell or a hearing has |

## The order of a minute
Crime first, then the stories (`Life.Tick`): whoever was killed or taken in this minute is in no story from the same minute on. When cleaning a save: crime first as well.

## What agrees with the contract
- Until they are found: silence from the stories, "Not seen since 20:30" in the People list. Then: "Hugo was killed with something still open between them and Mira. It stays as it was."
- What is private is asked of `Secrets`, and nowhere else.
- Clearing a quarrel in a story clears the feud; a sworn enmity ends with it, unless the wound is still deep. That is crime's own rule and needed nothing.

## Do the stories get in the way of a plan?
No. Forty lanes, the played person with a plan, eight evenings: 17 came to the deed with stories, 14 without. What stops most of them is the same either way: "Hugo had gone to bed" (72 and 77 evenings), "was not at home" (34 and 46). That more than half of a player's plans come to nothing in eight evenings is for the crime side to judge.

## Long lives
Three lanes of 32 days with a real enmity, looked at each minute: nobody in a story who is not there for it, nobody said to be gone or dead before they are found. Saved and loaded they are the same, and still the same after another day.

## Tests of crime's that were touched
- `CrimeAfterTests.WhoeverIsAcquitted...`: back at their work, or at a better post. (A story can bring a promotion within the week.)
- `CrimePlayTests.ThePlayerPlansIt...`: without stories of its own, and from luck 18: the whole way from the plan to coming home is rare, and other dice fall with the stories in.

## Not looked at
How it reads on screen (the crime cards are not drawn yet), new lanes, and lanes of several months.
