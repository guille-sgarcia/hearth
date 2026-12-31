# Timing a day on Cinder Lane

From this directory, with .NET 8 and Python 3.10 or later, choose an empty output directory outside the checkout.

```sh
dotnet build -c Release
dotnet bin/Release/net8.0/punctual.dll "$DATA_DIR" 1-adele-lane 4-ren-hut 3-mira-week
python3 report.py "$DATA_DIR"
```

Each key specifies the world seed, played person and home. A normal run switches households, advances 40 steps, optionally moves the household to Alder, then watches 14 days at the fastest pace. The hut has one room, a bed, a fridge and a toilet before move-in. The cottage uses the starter home. The special keys `3-mira-week` and `19-mira-week` watch the first five days of an untouched lane and only contribute to the individual logs.

For the original 270 runs, use seeds 1 through 10 with all combinations of `lane`, `cottage` and `hut` and these nine people.

```bash
printf '%s\n' {1..10}-{mira,jonah,adele,ren,nia,soren,maren,tess,hugo}-{lane,cottage,hut} |
  xargs -n 3 dotnet bin/Release/net8.0/punctual.dll "$DATA_DIR"
```

The additional sets each cover the same nine people in their lane homes. Run seeds 101 through 110 and 301 through 310 in separate directories. The reporter pools all seeds above 100 in a directory.

## Reading the output

- `.check` contains the played person's lowest hunger, energy and hygiene, days worked and wages, plus counts for the whole town of abandoned walks, conversations, visits, dates kept and outdoor conversations. Outdoor means a group first formed in an unsheltered spot outside an active event. This includes planned greetings. Morning is 04:00 through 10:59. A meal is a sustained rise of at least five hunger points. A packed lunch is a jump of at least 30 during a shift.
- `.hours` records scheduled work each day. The report measures the first shift at that job on days 2 through 14. Day 1 begins after some jobs have opened. Waking is the end of the last sleep of at least 90 minutes in the nine hours preceding opening or that morning before departure. A wait at the workplace counts as arrival. The last activity before a late commute gives context and may be unrelated.
- `.tsv` records consecutive actions for everyone. Walking time is time in a walking action including pauses. Riding is separate. A long immediate return means two consecutive walks of at least 15 metres each, separated by at most 60 minutes, ending within five metres of the first origin. Only the return leg counts. A short finish can reflect a moving conversation partner or a change of mind. A nearer fixture is a straight-line candidate with the same use, subject to access and reservation checks. Its route may still be longer.
- `.stalls` gives positions and neighbours during a stalled walk, low hunger readings and the walks the simulation finally gave up on. The observer never reruns the planner to guess why a choice was made.
