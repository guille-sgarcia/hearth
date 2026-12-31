#!/usr/bin/env bash
# Are ready-cut figures (scenes/BakeFigures.tscn) what cutting them again gives? game/tools/same-figures.sh FRESH KEPT
# A figure's file is named after the code and the look it was cut from (FigureCache). So two files of one name with
# different contents mean that something with a say in the cut is not in that name, and players would be shown stale people.
# Files only one folder has are of other code, and say nothing. Fails on the first kind; says how many it compared.
set -euo pipefail
fresh="${1:?the folder just cut}"; kept="${2:?the folder kept}"
same=0; other=()
for file in "$kept"/*; do
  [ -f "$file" ] && [ -f "$fresh/$(basename "$file")" ] || continue
  if cmp -s "$file" "$fresh/$(basename "$file")"; then same=$((same + 1)); else other+=("$(basename "$file")"); fi
done
echo "Figures: $same files the same, ${#other[@]} not"
if [ ${#other[@]} -gt 0 ]; then
  # (Where they part, for whoever has to find out why: a few bytes are a sum done in another order, a tail of them another person.)
  for one in "${other[@]}"; do
    echo "  $one: $(wc -c < "$fresh/$one") and $(wc -c < "$kept/$one") bytes, $( (cmp -l "$fresh/$one" "$kept/$one" 2> /dev/null || true) | wc -l) of them other, from $( (cmp "$fresh/$one" "$kept/$one" 2>&1 || true) | sed 's/.*differ: //')"
    [ -z "${UNLIKE:-}" ] || { mkdir -p "$UNLIKE"; cp "$fresh/$one" "$UNLIKE/$one.fresh"; cp "$kept/$one" "$UNLIKE/$one.kept"; }
  done
  echo "Same name, other contents: something that changes a cut is missing from FigureCode (game/Hearth.csproj) or from the key in FigureCache or SkinRelief."
  exit 1
fi
if [ "${3:-}" = --all ] && [ "$same" -lt "$(ls "$fresh" | wc -l)" ]; then echo "Not every figure was there to compare"; exit 1; fi
