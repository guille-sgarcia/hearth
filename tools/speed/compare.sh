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
  bash "$D/locked.sh" bash "$D/build.sh" "$job/$side" "$sha" > "$job/$side.log" 2>&1
done
for q in low medium high; do
  for n in 1 2 3; do
    order=(A B)
    if [[ $n == 2 ]]; then order=(B A); fi
    bash "$D/locked.sh" bash "$D/measure.sh" "$(basename "$job")/${order[0]}:$q:$n" "$(basename "$job")/${order[1]}:$q:$n"
  done
done
for side in A B; do
  bash "$D/locked.sh" bash "$D/measure.sh" "$(basename "$job")/$side:medium:play"
done
python3 "$D/report.py" "$job"
