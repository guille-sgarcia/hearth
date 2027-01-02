# "May anybody else know this?"

Asked in one place, `Secrets` (core/Sim/Crime/Secrets.cs). Private are the memories of what one did (`dark_did`, `dark_heart`, `petty_did`, `petty_caught`), what one was paid or trusted to keep (`dark_hush`, `dark_told`, `dark_slip`), and the moods that come of them or of a plan (`dark:thoughts`, `dark:guilt`, `dark:hush`, `dark:told`, `dark:relief`, `dark:friend`, `dark:word`). They weigh on the person as before; only the words stay with them. Whoever plays that person can read them.

Not private: that somebody cannot stop thinking of a wrong done to them, sworn enemies, a grown-up's guess, having seen somebody hanging about. That is how a feud shows.

## Everything that reads somebody's memories, moods or journal
| Reader | What it does with them |
|---|---|
| `Lines.Context` (small talk, "complain") | asks |
| `Topics.GossipMemory`, `Life.Gossip`, the phone, `StoryWords` | ask, through `Mourning.Private` / `PrivateMemory` |
| `Topics.SharedMemory` (old times) | asks |
| `RefusalEvidence.Causes` ("Why X said no") | asks |
| `ReactionHistory.Record` (mood labels), `Explain` (every "because" on screen: the action card, the relationship and life panels, the journal's threads) | ask |
| `JournalWords.Sorrow` (" after ...") | asks |
| `Feedback.ReadMoods` (pop-ups over a housemate) | asks, except for the played person |
| `SimThread` `MoodCause` | asks |
| `Autonomy.Explain` ("why" of what they do) | asks |
| `HudCapture` life panel, notable memories | the played person's own |
| `Repute`, `Partnership`, `SocialStories`, `BondLedger`, `Disposition`, `PairHistory`, `Upbringing` | go by kinds of their own or by numbers, and say none of these; what `BondLedger` keeps as a reason is read through `Explain` |
| `Life.Tell`, `Crime.Say` (journal, notices) | written by the crime side; nothing of the kind is told to anybody but the played person |
| Marks left by somebody nobody has found | wait until they are found (`Body.Heir`) |

## And what only the innocent say
It tells as much when one person alone does *not* say something. So whoever did it is afraid with the others, has a guess, misses who is gone, was at home that evening, or could not tell where they were (a resident; the played person knows better and sees none of that on their own card). `TellsTests` counts both ways.
