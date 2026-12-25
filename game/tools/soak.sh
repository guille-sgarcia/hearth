#!/bin/bash
# The long soak (game/tests/Sim/Soak.cs): a player who does anything, for DAYS days on each seed, asking every sim hour
# whether what must always hold still does. game/tools/soak.sh [DAYS=28] [SEEDS=1-20]; exit 1 when something did not hold.
cd "$(dirname "$0")/.." || exit 1
HEARTH_SOAK="${1:-28}:${2:-1-20}" exec ${QUEUE:-} dotnet test tests -c Release ${SOAK_BUILT:+--no-build} --filter "FullyQualifiedName~SoakTests.TheLongRun" --logger "console;verbosity=detailed"
