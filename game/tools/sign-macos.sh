#!/usr/bin/env bash
# Sign an exported app ad hoc with Apple's own codesign: game/tools/sign-macos.sh Hearth.app (on a Mac).
# The signature Godot writes from Linux passes `codesign --verify`, yet macOS 26 refuses to run it ("failed parsing DER
# entitlements"). With the hardened runtime .NET needs two entitlements and no more: allow-jit for its compiler, and
# disable-library-validation for its libraries, since an ad hoc signature names no team they could share.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
app="${1:?which app}"
# (macOS goes by this key when it refuses an app that needs a newer one, with words of its own. Godot writes only the kind for each processor, which
# macOS 26 does not heed: such an app was started, and on a Mac too old for its shaders it would end there without a word.)
plutil -extract LSMinimumSystemVersion raw "$app/Contents/Info.plist" > /dev/null 2>&1 || { echo "The app does not say which macOS it needs: LSMinimumSystemVersion in export_presets.cfg"; exit 1; }
# What lies inside first: the app's own signature seals it.
count=0
while IFS= read -r -d '' file; do
  case "$file" in "$app"/Contents/MacOS/*) continue ;; esac
  if file -b "$file" | grep -q '^Mach-O'; then
    codesign --force --options runtime --sign - --timestamp=none "$file"
    count=$((count + 1))
  fi
done < <(find "$app/Contents" -type f \( -name '*.dylib' -o -perm -u+x \) -print0)
echo "Signed $count libraries"
codesign --force --options runtime --sign - --timestamp=none --entitlements "$here/macos.entitlements" "$app"
codesign --verify --deep --strict --verbose=2 "$app"
codesign --display --entitlements - --xml "$app"
echo
