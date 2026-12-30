# swarm/cause: the rules under the new HUD

Read docs/swarm/BRIEF.md first (rules, locks, tools), then /srv/bulk/artifacts/hearth-swarm/briefs/hud-changes.md. Branch: swarm/cause from origin/swarm/base. Work in game/core with tests, plus the capture/command seams in game/src/Hud (HudState.cs, IHudSession.cs, JournalCapture.cs). No visuals: another agent draws the HUD.

1. Record why. Today LookAway (game/core/Sim/Live/Reactions.cs:182) stores a "snubbed" memory with no cause, and Journal.Because (Sim/Life/JournalWords.cs:74) later guesses a likely grievance. When someone acts on a memory or on accumulated feeling (look away, refusal, turned away at the door, argument, comfort, warm greeting, and other reactions you find), save the memories that contributed at that moment, strongest first. If nothing specific explains it, save that honestly.
2. One read-only query for the HUD: given a reaction, return the chain: actor, act, when, where; contributing memories; for hearsay the teller (Memory.Heard) and source memory (Memory.From); the matching JournalEntry (JournalEntry.Source), today's included. Say when a link is missing. Make Journal.Because use the recorded cause first.
3. A read-only refusal preview for offers to a person: would they refuse now, and in what words, using the same rule as the live answer. It must not change the world or draw from the simulation's random stream. The live answer stays authoritative. If the rule is partly random, say "might refuse" rather than claiming certainty.
4. Expose to the HUD: today's journal lines; switching the played household member (PlaySession.Control exists); a recent-reactions list the HUD can hang a thread on; the strongest good and bad remembered lines per neighbour.

Limits: swarm/life is editing SocialOffers.cs and Reactions.cs at the same time, so put logic in new files and keep edits there to a few lines. swarm/homes alone bumps the save schema: new saved fields must be optional and old saves must load. Keep determinism: same seed, same result; if goldens must change, say exactly why.

Tests: recorded cause is the true one (including when a stronger unrelated grievance exists), hearsay chain, missing links, preview agrees with the live answer and changes nothing, old save loads, save round trip. Run your focused tests while working and the full suite once at the end if tower-load says OK, under the lock.

Commit and push swarm/cause. No subagents. Report: the API with exact names and an example of each call, what is not covered, tests run with counts.
