#!/usr/bin/env bash
# Make downloadable builds of the game: game/tools/export.sh OUT windows|macos|linux...
# Needs the .NET 8 SDK, a Godot 4.7.2 .NET editor ($GODOT, else `godot`) and its export templates.
# HEARTH_BUILD names the build (a commit); it shows beside the version (Hearth.AppVersion).
# The lane's first residents and the cabs' drivers are cut once here and shipped in game/figures, so a new player need not wait for them.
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
"$godot" --headless --path "$here" res://scenes/BakeFigures.tscn -- --to="$here/figures" --notices="$out/godot.txt"

# What whoever downloads the game must be told of what is in it: the licences travel with each build, the changed binding's among them.
packages="$(dotnet nuget locals global-packages --list | sed 's/^[^:]*: *//')"
notices="$out/LICENSES.txt"
part() { printf '\n\n======== %s\n\n' "$1"; tr -d '\r' < "$2"; }
write_notices() {
  net="$(ls -d "${packages%/}"/microsoft.netcore.app.runtime.*/*/ 2> /dev/null | head -1)"
  [ -s "$out/godot.txt" ] && [ -s "$net/LICENSE.TXT" ] && [ -s "$net/THIRD-PARTY-NOTICES.TXT" ] || { echo "The licences of Godot and .NET were not found"; exit 1; }
  { echo "Hearth and what it is made with. Each part keeps the licence it came with."
    part "Hearth" "$here/../LICENSE"
    part "Godot Engine, and its C# binding GodotSharp.dll (MIT)
The GodotSharp.dll in this game is Godot 4.7.2's, changed for Hearth by game/tools/keep-alive: what is handed to the engine is
kept until the call is over. The notice below is the original's and goes with the changed file too." "$out/godot.txt"
    part ".NET runtime (MIT)" "$net/LICENSE.TXT"
    part "What .NET is made with" "$net/THIRD-PARTY-NOTICES.TXT"
    part "Bricolage Grotesque (SIL Open Font License)" "$here/ui/fonts/Bricolage-OFL.txt"
    part "Outfit (SIL Open Font License)" "$here/ui/fonts/Outfit-OFL.txt"
    part "Phosphor icons (MIT)" "$here/ui/icons/LICENSE-phosphor.txt"
    printf '\n\n======== The human body\n\nMade from MakeHuman data released as CC0.\n'
  } > "$notices"
}

# Godot says what went wrong on the way out but does not always fail: what it made is looked at too.
make() { # preset, file
  rm -rf "$(dirname "$2")"
  mkdir -p "$(dirname "$2")"
  "$godot" --headless --path "$here" --export-release "$1" "$2"
  [ -s "$2" ] || { echo "Nothing was made for $1"; exit 1; }
}
# (tools/keep-alive has been at the binding: without that the game crashes now and then. Each processor has a copy of its own.)
made="$(sed -n 's/^const string Made = "\([0-9a-f]\{64\}\)";.*/\1/p' "$here/tools/keep-alive/Program.cs")"
[ -n "$made" ] || { echo "tools/keep-alive/Program.cs does not say what it makes"; exit 1; }
kept() { # the copies in the game: each must be, byte for byte, the one tools/keep-alive makes
  local one sum
  [ $# -gt 0 ] || { echo "No GodotSharp.dll in the game"; exit 1; }
  for one in "$@"; do
    sum="$( (sha256sum "$one" 2> /dev/null || shasum -a 256 "$one") | tr -d '\\' | cut -c1-64)"
    [ "$sum" = "$made" ] || { echo "$one is not the one tools/keep-alive makes (SHA-256 $sum, not $made)"; exit 1; }
  done
}
for target in "$@"; do
  case "$target" in
    windows) make Windows "$out/windows/Hearth.exe"; [ -s "$out/windows/Hearth.pck" ] && [ -s "$out/windows/data_Hearth_windows_x86_64/Hearth.dll" ]
      kept "$out/windows/data_Hearth_windows_x86_64/GodotSharp.dll"
      write_notices; cp "$notices" "$out/windows/LICENSES.txt" ;;
    linux) make Linux "$out/linux/Hearth.x86_64"; [ -s "$out/linux/Hearth.pck" ]; kept "$out/linux/data_Hearth_linuxbsd_x86_64/GodotSharp.dll"
      write_notices; cp "$notices" "$out/linux/LICENSES.txt" ;;
    macos) make macOS "$out/macos/Hearth.zip"; [ "$(unzip -l "$out/macos/Hearth.zip" | grep -c '/Hearth\.dll$')" -ge 1 ]
      inside="$(mktemp -d)"; unzip -q "$out/macos/Hearth.zip" '*/GodotSharp.dll' -d "$inside"
      find "$inside" -name GodotSharp.dll > "$inside/list"; copies=(); while IFS= read -r one; do copies+=("$one"); done < "$inside/list"
      kept ${copies[@]+"${copies[@]}"}; rm -r "$inside"
      # (Before it is signed: sign-macos.sh seals it with the rest.)
      write_notices; inside="$(mktemp -d)"; mkdir -p "$inside/Hearth.app/Contents/Resources"; cp "$notices" "$inside/Hearth.app/Contents/Resources/"
      (cd "$inside" && zip -q "$out/macos/Hearth.zip" Hearth.app/Contents/Resources/LICENSES.txt); rm -r "$inside" ;;
    *) echo "Not a target: $target"; exit 2 ;;
  esac
  echo "Made $target: $(du -sh "$out/$target" | cut -f1)"
done
