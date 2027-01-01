#!/bin/bash
# run.sh JOB, in an empty folder: the merged tree (road) and the same without the road (next), the probe built for both, logs in log/
q=0; set -u; repo=$1; job=$2; (cd "$repo" && git fetch -q --depth 1 origin 47e109922d33d18948503eadf72d2ee8c92ffba4 && git fetch -q --depth 1 origin afe8d9cb6a3960d2fdcfe45162c020c8e803de57)
git -C "$repo" worktree add -q --detach "$PWD/next" 47e109922d33d18948503eadf72d2ee8c92ffba4; git -C "$repo" worktree add -q --detach "$PWD/road" afe8d9cb6a3960d2fdcfe45162c020c8e803de57; cp -r "$repo/review/probe" probe; mkdir -p log out; L=$PWD/jobs.lst; : > $L
if [[ $job == variants* ]]; then
  cp "$repo/review/variants.sh" .; all=(as-it-is m01-no-claims m02-no-stop-for-people m03-no-stepping-out m04-old-saves-not-joined m05-no-other-place m06-walkers-ignore-cars m07-bodies-ignore-cars m08-never-walk-on m09-kerb-unchecked m10-stop-any-time m13-leftover-speed m14-way-through-cars m15-nobody-to-the-kerb m16-opposite-places m17-no-other-car-after-a-talk m18-any-number-in-a-save m19-walk-inside-forgotten big-car mirror-car)
  F='FullyQualifiedName~Sim&(FullyQualifiedName~Ride|FullyQualifiedName~Car|FullyQualifiedName~Road|FullyQualifiedName~Commute|FullyQualifiedName~Bodies|FullyQualifiedName~Walk|FullyQualifiedName~Workday)'
  for i in "${!all[@]}"; do [ $((i % 4)) = ${job#variants} ] || continue; v=${all[$i]}; git -C road checkout -q -- game
    bash variants.sh $v > log/$v.diff 2>&1 || { echo "$v BROKEN $(tail -1 log/$v.diff)" >> log/variants.txt; continue; }
    s=$SECONDS; timeout 1500 dotnet test road/game/tests -c Release --filter "$F" > log/$v.txt 2>&1; c=$?
    echo "$v exit $c $((SECONDS-s)) s | $(grep -E '^(Passed|Failed)!' log/$v.txt | cut -c1-90) | $(grep -E '^ +Failed ' log/$v.txt | sed 's/Hearth.Core.Tests.Sim.//; s/\[[0-9< ].*//' | sort -u | tr -s ' \n' ' ')" >> log/variants.txt
  done; cat log/variants.txt; exit 0
fi
side(){ (cd probe && dotnet build probe.csproj -c Release -v q -p:Side=$1 -o "$OLDPWD/out/$1" 2>&1 | grep -E ' error |rror\(s\)|Elapsed' | sort -u | head -20); [ -f out/$1/Hearth.Core.Tests.dll ] || { echo "$1 NOT BUILT"; exit 1; }; }
side road; side next
j(){ local n=$1 v=$2; shift 2; echo "$n $v $*" >> $L; }   # NAME SIDE [VAR=x...] MODE ARGS
case $job in
 days1|days3) p=${job#days}; for s in $(seq 201 224); do for v in road next; do j days-$v-$s-p$p $v days $s 14 $p lane all; done; done;;
 winter) j size road size; for p in 1 3; do for s in $(seq 301 312); do for v in road next; do j winter-$v-$s-p$p $v WINTER=1 days $s 7 $p lane all; done; done; done;;
 storm) for p in 1 3; do for s in $(seq 201 216); do j storm-road-$s-p$p road storm $s $p 15; j odd-road-$s-p$p road odd $s $p 120; done; done; for s in $(seq 201 208); do j storm-next-$s-p3 next storm $s 3 15; j odd-next-$s-p3 next odd $s 3 120; done;;
 talk) for s in 42 $(seq 401 440); do for v in road next; do j talk-$v-$s-p0 $v talk $s 14 0 lane; done; done; for s in $(seq 401 412); do for v in road next; do j talk-$v-$s-p3 $v talk $s 14 3 lane; done; done;;
 saves) mkdir -p mid; for s in $(seq 201 208); do j saves-road-$s road saves $s 3 3; j savesn-road-$s road saves $s 2 1; j midsave-next-$s next midsave $s 3 mid; j hash1-road-$s road hash $s 4 3; j hash2-road-$s road hash $s 4 3; j day-road-$s road day $s 2 3 0; j dayagain-road-$s road day $s 2 3 1; done; j cases-road road cases;;
 trace) j trace-ren road trace 219 3 lane all 10 19 20.6; j trace-jonah road trace 222 3 lane all 1 10 11;;
 speed) for k in 1 2 3 4; do for v in next road road next; do j speed-$v-$k-$((++q)) $v speed 7 3; done; done; export ONE=1;;
 size) for s in $(seq 201 212); do for p in 1 3; do j wide-road-$s-p$p road CAR_W=.752 CAR_L=1.416 days $s 14 $p lane all; j body-road-$s-p$p road CAR_W=.62 CAR_L=1.416 days $s 14 $p lane all; done; done;;
esac
one(){ n=$1; s=$2; shift 2; e=(); while [[ ${1:-} == *=* ]]; do e+=("$1"); shift; done; t=$SECONDS; env "${e[@]}" timeout 1500 dotnet out/$s/Hearth.Core.Tests.dll "$@" > log/$n.txt 2> log/$n.err; c=$?; [ -s log/$n.err ] || rm log/$n.err; echo "$n exit $c $((SECONDS-t)) s"; }
export -f one; tr '\n' '\0' < $L | xargs -0 -P "${ONE:-$(nproc)}" -I{} bash -c 'one {}' > log/exits.txt 2>&1
if [ $job = saves ]; then for s in $(seq 201 208); do one open-road-$s road open mid/ride-$s-*.json; done >> log/exits.txt 2>&1; for s in $(seq 201 208); do cmp log/hash1-road-$s.txt log/hash2-road-$s.txt && echo "hash $s the same twice"; cmp log/day-road-$s.txt log/dayagain-road-$s.txt && echo "day $s the same"; done > log/same.txt 2>&1; fi
echo "runs $(wc -l < log/exits.txt), not 0: $(grep -v 'exit 0 ' log/exits.txt | tr '\n' ';')"
