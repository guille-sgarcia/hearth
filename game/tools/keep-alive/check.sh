#!/usr/bin/env bash
# Does tools/keep-alive take only what it knows? game/tools/keep-alive/check.sh GODOTSHARP.DLL (as it comes with Godot, from the NuGet cache)
# It must change that one, know its own work again, and refuse both that with one byte changed and any other file.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; from="${1:?which GodotSharp.dll}"
work="$(mktemp -d)"; trap 'rm -r "$work"' EXIT
dotnet build "$here/KeepAlive.csproj" -c Release --nologo -v quiet -clp:ErrorsOnly
tool() { dotnet run --no-build --project "$here/KeepAlive.csproj" -c Release -- "$1" > "$work/said" 2>&1; }
other() { python3 -I -c 'import sys; f = open(sys.argv[1], "r+b"); f.seek(-1, 2); f.seek(f.tell() // 2); b = f.read(1); f.seek(-1, 1); f.write(bytes([b[0] ^ 1]))' "$1"; }
cp "$from" "$work/a.dll"; chmod u+w "$work/a.dll"
tool "$work/a.dll" || { cat "$work/said"; echo "It does not change the one it is for"; exit 1; }
cp "$work/a.dll" "$work/b.dll"; tool "$work/a.dll" && cmp "$work/a.dll" "$work/b.dll" || { echo "It does not know its own work"; exit 1; }
other "$work/b.dll"; ! tool "$work/b.dll" || { echo "It takes its own work with a byte changed for its own work"; exit 1; }
cp "$from" "$work/c.dll"; chmod u+w "$work/c.dll"; other "$work/c.dll"; ! tool "$work/c.dll" || { echo "It changes a file it was not written for"; exit 1; }
echo "The binding is changed, known again, and nothing else is taken for it"
