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
  url=$(gh workflow run godot.yml --ref swarm/speed-export -f revision="$sha")
  echo "$url" | tee "$job/$side.url"
done
for side in A B; do
  url=$(cat "$job/$side.url")
  bash "$D/fetch.sh" "$job/$side" "${url##*/}"
done
if [[ ${2:-} == looks ]]; then
  for n in 1 2 3; do
    order=(A B)
    if [[ $n == 2 ]]; then order=(B A); fi
    for stop in twelve ash; do
      bash "$D/locked.sh" bash "$D/measure.sh" "$(basename "$job")/${order[0]}:low:$stop-$n" "$(basename "$job")/${order[1]}:low:$stop-$n"
    done
    python3 "$D/looks.py" "$job" "$n"
  done
  exit 0
fi
for q in low medium high; do
  for n in 1 2 3; do
    order=(A B)
    if [[ $n == 2 ]]; then order=(B A); fi
    for side in "${order[@]}"; do
      bash "$D/locked.sh" bash "$D/measure.sh" "$(basename "$job")/$side:$q:$n"
    done
  done
done
for n in 1 2 3; do
  for side in A B; do
    bash "$D/locked.sh" bash "$D/measure.sh" "$(basename "$job")/$side:medium:play-$n"
  done
done
python3 "$D/report.py" "$job"
