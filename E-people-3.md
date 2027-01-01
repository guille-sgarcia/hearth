# swarm/people-3 (34790412), from swarm/next 93a1358f

Tool, in `game/`: `dotnet run --project tools/motion -c Release -- CASE` (options without dashes: `key=value`; `pairs` takes both). Tests: `dotnet test tests/Hearth.Core.Tests.csproj --filter "FullyQualifiedName~NAME"`.

| | What changed | Before, after | Again |
|---|---|---|---|
| 1 kiss | Only the test: it runs alone ("Timing") after a full collection; limit still 0. `NothingAllocatedTests.cs` | no picture | test `NothingAllocated` |
| 2 lie-down foot | Feet are held while the hips ease, on the way to a seat or a bed too. `Puppet.cs` | no picture; 473 mm a frame, now 99 | `sat "kinds=pick up"`; test `ToldToSitOrLie` |
| 3 pick-up | The child stands before the hands go; called off before the lifting nobody is lifted. `Touch.cs`, `PairActs.cs` | `E3-child-set-down-before-after.jpg` | `lift`; `pairs --kinds="pick up" --pairs=soren/pia --end=3 --at=2.9,3.3,3.5,3.7,3.8,3.9,4.1 --out=x.png`; test `AChildIsHeldTillTheyStand` |
| 4 hidden in a touch | Out of sight and shown again one is new there (`rig.Away`). `PeopleView.cs` | none: read, never seen in the game, no test | a cab in the middle of a touch |
| 5 open mouth | Upper lip a bow, cheek shares in it, shading ends softly at the corners, tongue muted red. `BodyMesh.cs`, `Figure.cs` | `E5-open-mouth-before-after.jpg` | bench stops `faces-open-light-man,faces-open-brown-man,faces-open-fair-woman,faces-open-old-woman`, medium; tests `TheUpperLipIsABow`, `LipsStayTogether` |
| 6 hug | Heads bow and lean once past each other; faces `held` and `holding` with the eyes shut. `PairActs.cs`, `ActFaces.cs`, `Touch.cs` | `E6-hug-before-after-1.jpg`, `-2.jpg` | `--script=E6-hugs.txt --new --day=7 --hour=11 --picture=medium --max-people=9 --passers=off --hud=off --weather=clear --faces=soren,mira,jonah,adele`; tests `InAHugTheHeadsLean`, `TwoBodiesInAnEmbrace` |

Worth a look: the corners' shading also changes shut mouths and smiles a little; `breaks` and `rates` for leaps and frame rates (rates were not listed again after 3 and 6, their tests pass).
