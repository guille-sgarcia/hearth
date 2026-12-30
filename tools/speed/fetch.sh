#!/bin/bash
set -euo pipefail
D=$(cd "$(dirname "$0")" && pwd)
out=$1
run=$2
mkdir -p "$out/tmp"
export TMPDIR="$out/tmp"
gh run watch "$run" --exit-status --interval 25 > "$out/export.log"
bash "$D/locked.sh" gh run download "$run" -n linux-speed -D "$out"
chmod +x "$out/Hearth.x86_64"
