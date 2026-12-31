# Sourced by the checks: a data folder of the game's own, empty, so that nothing an earlier run left can pass for this one's work.
own() { if command -v cygpath > /dev/null; then cygpath -m "$1"; else printf '%s' "$1"; fi; }
apart() { # folder: the game keeps everything there from now on
  rm -rf "$1"; mkdir -p "$1"
  case "$(uname)" in
    Darwin) export HOME="$1" ;;
    Linux) export XDG_DATA_HOME="$1" ;;
    *) APPDATA="$(cygpath -w "$1")"; export APPDATA ;;
  esac
}
# What a game says of an exception nobody caught (C#'s own words, or the engine passing them on), and of an array that was freed while the engine read it.
FAULTS='(^|[ :])(System|Godot|Hearth)[A-Za-z.]*Exception( \(0x[0-9A-Fa-f]+\))?:|^Unhandled exception|Condition "!success" is true'
