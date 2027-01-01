#!/bin/bash
set -euo pipefail
out=$1
mkdir -p "$out"
bash game/tools/sync-models.sh
cd game
if [[ ${STAGES:-} == 1 ]]; then cp "$(dirname "$0")/StageTrace.cs" src/; fi
if [[ ${STAGES:-} == 1 ]]; then
  sed -i "s/GetTree().Root.Size.Y/(int)GetViewport().GetVisibleRect().Size.Y/" src/Play/PeopleView.cs
  cp "$(dirname "$0")/SpeedRoot.cs" src/
  cp "$(dirname "$0")/SpeedRoot.tscn" scenes/
  sed -i "s@res://scenes/Main.tscn@res://scenes/SpeedRoot.tscn@" project.godot
fi
cp "$(dirname "$0")/Bench.Cuts.cs" src/Play/
python3 "$(dirname "$0")/instrument.py"
sed -i 's/EffectCosts && _stops\[_at\].Name == "people"/EffectCosts \&\& (_stops.Length == 1 || _stops[_at].Name == "people")/' src/Play/Bench.cs
cp "$(dirname "$0")/PlayTrace.cs" src/Play/
sed -i '/AddChild(player);/a\            if (System.Environment.GetEnvironmentVariable("HEARTH_TRACE") != null) AddChild(new PlayTrace());' src/Main.cs
cp "$(dirname "$0")/SkyFilm.cs" src/
sed -i '0,/^ .*FrameTalk();/s/^.*FrameTalk();.*$/        FilmTick(delta);\n&/' src/Main.cs
[[ $(grep -c '^        FilmTick(delta);$' src/Main.cs) == 1 ]]
dotnet build Hearth.csproj -m:2
"$GODOT" --headless --import
"$GODOT" --headless --export-release Linux "$out/Hearth.x86_64"
