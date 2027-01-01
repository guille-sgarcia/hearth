#!/bin/bash
# variants.sh NAME : in this checkout, one part of the change taken out (or the car made larger)
set -e; cd "$(dirname "$0")/road/game/core/Sim"; A=Road/Actions.Rides.cs; n=$1
m(){ f=$1; shift; b=$(sha1sum < $f); sed -i "$@" $f; [ "$b" != "$(sha1sum < $f)" ] || { echo "VARIANT $n CHANGED NOTHING"; exit 9; }; }
cut(){ m $A "/static .* $1(World\|static .* $1(Agent\|static .* $1(Action/,/^    {/ s/^    {/    { if (DRIVE_STEP > 0) $2/"; }
case $n in
 as-it-is) ;;
 m01-no-claims) cut RoadTaken 'return null;';;
 m02-no-stop-for-people) cut BodyInTheWay 'return null;';;
 m03-no-stepping-out) cut StepOut 'return;';;
 m04-old-saves-not-joined) m Save.cs '/Actions.JoinRoads(world);/d';;
 m05-no-other-place) cut OtherPlace 'return false;';;
 m06-walkers-ignore-cars) cut AvoidCars 'return;';;
 m07-bodies-ignore-cars) m Bodies.cs 's/ || apart < 16 && Actions.InsideCar(agent, other, x, z)//';;
 m08-never-walk-on) m $A 's/WALK_ON = 20/WALK_ON = 1e9/';;
 m09-kerb-unchecked) cut StandClear 'return true;';;
 m10-stop-any-time) m Work/Workday.cs 's/(left - 6)/(left + 30)/';;
 m13-leftover-speed) m $A 's/speed - by > 1e-6 ? speed - by : 0/speed - by > 0 ? speed - by : 0/';;
 m14-way-through-cars) cut CarBetween 'return false;';;
 m15-nobody-to-the-kerb) cut ToTheKerb 'return;';;
 m16-opposite-places) cut Shut 'return false;';;
 m17-no-other-car-after-a-talk) m Actions.cs 's/if (lived \&\& channels.Posture is { Type: "ride", Along: null/if (!lived \&\& channels.Posture is { Type: "ride", Along: null/';;
 m18-any-number-in-a-save) cut OnItsWay 'return true;';;
 m19-walk-inside-forgotten) m Work/Workday.cs 's/(seconds + inside /(seconds + 0 * inside /';;
 big-car) m Road/Road.cs 's/HALF_WIDTH = 0.58, HALF_LENGTH = 1.3;/HALF_WIDTH = 0.62, HALF_LENGTH = 1.42;/';;
 mirror-car) m Road/Road.cs 's/HALF_WIDTH = 0.58, HALF_LENGTH = 1.3;/HALF_WIDTH = 0.752, HALF_LENGTH = 1.42;/';;
 *) echo "no such variant"; exit 8;;
esac
git --no-pager diff --stat -- . ; git --no-pager diff -U0 -- . | grep '^[-+]' | grep -v '^+++\|^---'
