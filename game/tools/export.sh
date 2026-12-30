#!/usr/bin/env bash
# Make downloadable builds of the game: game/tools/export.sh OUT windows|macos|linux...
# Needs the .NET 8 SDK, a Godot 4.7.2 .NET editor ($GODOT, else `godot`) and its export templates.
# HEARTH_BUILD names the build (a commit); it shows beside the version (Hearth.AppVersion).
# The lane's first residents are cut once here and shipped in game/figures, so a new player need not wait for them.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
godot="${GODOT:-godot}"
out="$(mkdir -p "${1:?where to}" && cd "$1" && pwd)"
shift
[ $# -gt 0 ] || { echo "Say what to build: windows, macos, linux"; exit 2; }

"$here/tools/sync-models.sh"
build="${HEARTH_BUILD:-$(git -C "$here" rev-parse --short=8 HEAD 2>/dev/null || echo local)}"
printf '%s\n' "$build" > "$here/build.txt"
dotnet build "$here/Hearth.csproj" --nologo -v quiet -clp:ErrorsOnly
"$godot" --headless --path "$here" --import
rm -rf "$here/figures"
"$godot" --headless --path "$here" res://scenes/BakeFigures.tscn -- --to="$here/figures"

# Godot says what went wrong on the way out but does not always fail: what it made is looked at too.
make() { # preset, file
  rm -rf "$(dirname "$2")"
  mkdir -p "$(dirname "$2")"
  "$godot" --headless --path "$here" --export-release "$1" "$2"
  [ -s "$2" ] || { echo "Nothing was made for $1"; exit 1; }
}
# (tools/keep-alive has been at the binding: without that the game crashes now and then. Each processor has a copy of its own.)
kept() { # copies there should be, then the command that prints them all
  local want="$1"; shift
  [ "$("$@" | grep -a -o HearthKeptAlive | wc -l)" -ge "$want" ] || { echo "GodotSharp.dll went out as it comes: tools/keep-alive did not run"; exit 1; }
}
for target in "$@"; do
  case "$target" in
    windows) make Windows "$out/windows/Hearth.exe"; [ -s "$out/windows/Hearth.pck" ] && [ -s "$out/windows/data_Hearth_windows_x86_64/Hearth.dll" ]
      kept 1 cat "$out/windows/data_Hearth_windows_x86_64/GodotSharp.dll" ;;
    linux) make Linux "$out/linux/Hearth.x86_64"; [ -s "$out/linux/Hearth.pck" ]; kept 1 cat "$out/linux/data_Hearth_linuxbsd_x86_64/GodotSharp.dll" ;;
    macos) make macOS "$out/macos/Hearth.zip"; [ "$(unzip -l "$out/macos/Hearth.zip" | grep -c '/Hearth\.dll$')" -ge 1 ]
      kept "$(unzip -l "$out/macos/Hearth.zip" | grep -c '/GodotSharp\.dll$')" unzip -p "$out/macos/Hearth.zip" '*/GodotSharp.dll' ;;
    *) echo "Not a target: $target"; exit 2 ;;
  esac
  echo "Made $target: $(du -sh "$out/$target" | cut -f1)"
done
