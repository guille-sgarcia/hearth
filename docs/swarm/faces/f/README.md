# Faces, round F: on the merge with looks

`kiss.jpg` (five moments, both sides) · `hair.jpg` (locs, curls, long, waves: front, three quarters, behind) · `hair-street-room.jpg`
(Medium: street, a room, near, play) · `beards.jpg` (moustache, goatee, sideburns, short) · `made-up.jpg` · `residents.jpg` ·
`residents-near-talk-play.jpg`.
`sitting.jpg` (a top over a skirt on the sofa: above as it was, below as it is) · `leaps.jpg` (put elsewhere between two frames; left as it
was, right as it is: before, that frame, five frames on, a second and a half on. Rows: skirt from table to sofa, dress from standing to
sitting, mini half a turn, dress at the highest speed and down on a seat, long hair half a turn).
The hair, beard and resident sheets were made before tops over a skirt were shortened to the waist (Adele's).

    godot --path game -- --script=game/scripts/embrace.txt | hair.txt | faces.txt | seated.txt --new --hud=off --picture=medium
    dotnet run --project game/tools/motion -c Release -- build | hair | layers | leaps [--out=FILE.png]   # what a figure costs, clothes through clothes, jumps; no engine
