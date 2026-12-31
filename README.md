# One ride door to door (swarm/road, part 1)
Seed 7, day 1, clear weather, Medium, real game on Windows, build of a25ceead (f488efa9 differs from it in one test only). About one picture a game minute; these are a choice of them.

- `ride-day.jpg`: Ren goes to work, from the walk to the kerb to the stage. Ren is the played person here.
- `ride-evening.jpg`: Ren goes home, 18:05 to 18:48, with a turn at either end. Somebody else is played: whoever is played walks home, before this change too.

**Note, 18:08.** For about half a second a new cab points across the kerb: the view turns it from nought to its heading. In the simulation it stands along the road. The old view did the same, and `swarm/objects-street` already mends it (`snap` in `StreetRides.Sync`), so it is not mended a second time here.

People still vanish into the cab and out of it, and nobody is seen inside: that is part 2.
