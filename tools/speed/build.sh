#!/bin/bash
set -euo pipefail
T=/srv/bulk/artifacts/hearth-tools
source "$T/env.sh"
out=$1
mkdir -p "$out/src" "$out/tmp"
export TMPDIR="$out/tmp" XDG_DATA_HOME="$T/userdata" DOTNET_PROCESSOR_COUNT=4
git archive "$2" game public/models src/building/assets | tar -xC "$out/src"
cd "$out/src"
bash game/tools/sync-models.sh
cd game
sed -i 's/EffectCosts && _stops\[_at\].Name == "people"/EffectCosts \&\& (_stops.Length == 1 || _stops[_at].Name == "people")/' src/Play/Bench.cs
cp "$(dirname "$0")/PlayTrace.cs" src/Play/
sed -i '/AddChild(player);/a\            if (System.Environment.GetEnvironmentVariable("HEARTH_TRACE") != null) AddChild(new PlayTrace());' src/Main.cs
dotnet build Hearth.csproj -m:2
"$GODOT" --headless --import
"$GODOT" --headless --export-release Linux "$out/Hearth.x86_64"
