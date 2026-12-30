#!/bin/bash
set -eu
source /srv/bulk/artifacts/hearth-tools/env.sh
while true; do
  until tower-load; do sleep 30; done
  rc=0
  flock -o /srv/bulk/artifacts/hearth-tools/heavy.lock timeout -k 4 294 bash -c 'tower-load || exit 75; exec "$@"' _ "$@" || rc=$?
  if [[ $rc != 75 ]]; then exit "$rc"; fi
done
