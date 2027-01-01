#!/bin/zsh
# From the root of the repository, at e4c9b680, with how/ of this branch copied to /tmp/how. GODOT: the .NET build of Godot 4.7.2.
# Uses a home of its own, so the game starts with no settings at all; nothing of yours is touched.
cp /tmp/how/TmpScenes.cs game/tests/Sim/TmpScenes.cs
dotnet test game/tests -c Release --filter 'FullyQualifiedName~TmpScenes'      # writes the staged lanes to /tmp/hh/saves0
dotnet build game/Hearth.csproj -c Debug
export HOME=/tmp/hh
U="$HOME/Library/Application Support/Godot/app_userdata/Hearth"                 # (macOS)
mkdir -p "$U/scripted" /tmp/shots; cp -R /tmp/hh/saves0/ "$U/"; cp -R /tmp/hh/saves0/ "$U/scripted/"
# The three of 4-desk.jpg, taken right before in the same home.
for n in 0 1 2; do
  "$GODOT" --path game --resolution 1600x900 -- --load=desk-$n --shot=/tmp/shots/desk-$n.png --picture=medium --hud=off --shot-pace=0 --passers=off \
    --distance=5 --frames=200 "--views=b@76.4,-16.3,0,3.14,0.7,4"
done
# 5-uniform.jpg: no --picture and no --shot here. The script changes to medium in the running game.
export HEARTH_SHOTS=/tmp/shots
"$GODOT" --path game --resolution 1600x900 -- --load=uniform --script=/tmp/how/uniform-script.txt --hud=off --passers=off
rm game/tests/Sim/TmpScenes.cs
