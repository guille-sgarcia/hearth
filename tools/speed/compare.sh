#!/bin/bash
set -euo pipefail
D=$(cd "$(dirname "$0")" && pwd)
cd "$(cat "$D/repo")"
branch=${1:?usage: compare.sh BRANCH}
git check-ref-format --branch "$branch" >/dev/null
git -c http.version=HTTP/1.1 fetch origin swarm/next "$branch"
base=$(git rev-parse origin/swarm/next)
candidate=$(git rev-parse "origin/$branch")
job=$(mktemp -d "$D/pair-XXXXXXXX")
echo "$base $candidate" | tee "$job/commits"
echo "$job"
trap 'echo "FAIL or incomplete: inspect $job" >&2' ERR
for side in A B; do
  sha=$base
  if [[ $side == B ]]; then sha=$candidate; fi
  url=$(gh workflow run godot.yml --ref swarm/speed-export -f revision="$sha" -f stages=true)
  echo "$url" | tee "$job/$side.url"
done
for side in A B; do
  url=$(cat "$job/$side.url")
  bash "$D/fetch.sh" "$job/$side" "${url##*/}"
done
# Keep all four launches together. Newer presets need shorter stop lists.
pair() {
  local first=$1 q=$2 label=$3 name
  name=$(basename "$job")
  bash "$D/locked.sh" bash "$D/measure.sh" \
    "$name/A:$q:$label-$first" "$name/B:$q:$label-$first" \
    "$name/B:$q:$label-$((first+1))" "$name/A:$q:$label-$((first+1))"
}

if [[ ${2:-} == looks ]]; then
  for stop in twelve ash; do
    pair 1 low "$stop"
    for n in 1 2; do python3 "$D/looks.py" "$job" "$n" "$stop"; done
  done
  exit 0
fi
# Prime both figure caches before applying the timed limits.
bash "$D/locked.sh" bash "$D/measure.sh" "$(basename "$job")/A:low:warm" "$(basename "$job")/B:low:warm"
for first in 1 3; do
  pair "$first" low street,ash,people,rain,night
  pair "$first" medium street,ash,people
  pair "$first" medium rain,night
  pair "$first" high street,ash
  pair "$first" high people,rain
  pair "$first" high night
done
for first in 1 3 5 7 9 11; do pair "$first" medium play; done
python3 "$D/report.py" "$job"
