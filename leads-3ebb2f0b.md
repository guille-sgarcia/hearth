# Leads on swarm/story-next 3ebb2f0b (no verdict yet)

Each fails in a test I ran (`ReviewSecondTests`, pushed with the report).

Orders
1. **Stop on a housemate's card does not stop them.** Told two things, Tab to another, Stop on the first: `Consent.SetAside` keeps both for after, and they start again within minutes. `HudSimCommands.cs:45` calls plain `StopAction`, which cannot tell the player's own stop from a disturbance.
2. **A kind word from the played person to a housemate walking on orders doubles the list.** `StartSocial` (`Actions.Progress.cs:743`) calls `SetAside` and leaves `agent.Queue`; one order stands twice.

Little ones
3. **A child is fetched with no card ever shown.** At a house nobody plays, `Care.Left` sets the day silently; if the player comes to that house before then, `Given` (`Care.Days.cs:300`) takes the child. I set that day by hand, then changed household: gone two hours later, nothing neglected.
4. **"If it goes on, X comes to me"**: the card not answered but the neglect stopped, and the child is still fetched (same line, `Word` is null).
5. **A child who arrives in working hours** was alone 196 minutes on end that day. `Expect.cs:314` gives tomorrow off, and nobody is called from work.
6. **Changing the childcare answer morning and evening pays:** 336 marks after five days against 249 with a childminder throughout.

Notices
7. **The death of a neighbour the household knows well can give no notice.** `Passing` removes the feelings before `Life.Concerns` asks for them.

Two leads from reading did not show in my runs: the childminder's marks spent before work, and "A place of one's own" coming back every few days (one lane: days 2 and 31).
