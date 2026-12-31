# Sourced by every script that starts the game: a data folder of its own, empty, so that nothing an earlier run left can pass for this one's work,
# and so that nothing is ever written where somebody plays. `apart FOLDER` first, `alone` before each start.
own() { if command -v cygpath > /dev/null; then cygpath -m "$1"; else printf '%s' "$1"; fi; }
apart() { # folder: the game keeps everything there from now on
  rm -rf "$1"; mkdir -p "$1"
  case "$(uname)" in
    Darwin) export HOME="$1" ;;
    Linux) export XDG_DATA_HOME="$1" ;;
    *) APPDATA="$(cygpath -w "$1")"; export APPDATA ;;
  esac
  APART="$1"
}
alone() { # stop here, unless the game about to start keeps everything in the folder set apart for it
  local at
  case "$(uname)" in Darwin) at="${HOME:-}" ;; Linux) at="${XDG_DATA_HOME:-}" ;; *) at="$(cygpath -u "${APPDATA:-/}")" ;; esac
  [ -n "${APART:-}" ] && [ -d "$APART" ] && [ "$(cd "$at" 2> /dev/null && pwd -P)" = "$(cd "$APART" && pwd -P)" ] && return
  echo "Not started: the game would write into the folder where somebody plays (${at:-the usual one}), not into one of its own" >&2; exit 2
}
# What a game says of an exception nobody caught (C#'s own words, or the engine passing them on), and of an array that was freed while the engine read it.
FAULTS='(^|[ :])(System|Godot|Hearth)[A-Za-z.]*Exception( \(0x[0-9A-Fa-f]+\))?:|^Unhandled exception|Condition "!success" is true'
