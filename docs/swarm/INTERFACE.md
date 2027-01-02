# The interface: title, pause, saves, settings

## What is there

- **Title screen.** Hearth opens on it, over the living lane: Continue (the newest save that reads), New game, Load game,
  Settings, Quit. New game begins three ways: somebody of Cinder Lane as it always was, of a lane of other people (by its number),
  or a household of the player's own. Pick or make them and Begin, or "Make them my own" ("Dress them first"), which opens the creator on that household first.
- **Pause menu.** Escape (once no pop-up is open), Menu on the HUD's shelf, or Start on a gamepad. The day is held.
- **Saves.** Any number of named ones, and for each game its own quick save (F5, F9) and last three autosaves. Each shows its picture, name,
  person, household, day and hour, and when it was made. Rename, remove, save over.
- **Autosave.** Every ten minutes of play (Off, 5, 10, 20), on the way to the title, on quitting and when the window is shut. The
  HUD says "Autosaved".
- **Leaving.** The window's button does what Quit does, wherever the player is: "Saving the day…", then the game closes. A save that is
  late or fails is a choice: wait or try again, go without it, or stay.
- **Version.** The title says which one it is.
- **When something breaks** a report is written in `problems/` beside the saves (the last ten are kept; nothing is sent), and the
  HUD says so once. A run that never closed leaves one on the next start, and the title screen says so.
- **Settings.** Picture (with "Test my graphics again"), Sound, Interface (size, text, lines over people, motion), Controls (window edge, camera speed, every
  key), Saving. Each is kept as it is changed.
- **Hints** at the interface's own size, for the pointer and for keyboard focus.
- **Camera keys**: W A S D or (when switched on) the window's edge move it, Q and R turn it, G follows again. E uses what is at hand; T (RB on a pad) opens its ring, or that of the nearest person, and again the next one's.

Keys: arrows or Tab, Enter, Escape. Gamepad: stick or pad, A, B, the shoulder buttons between the settings' pages.
In play an arrow key takes the keyboard to the HUD's shelf and Escape lets go of it.

## How it is made

| Where | What |
|---|---|
| `core/Menu/SaveSlots.cs` | The slots: `saves/ID.json`, with `ID.previous.json`, a card (`ID.card.json`) and a picture (`ID.png`); the old `save.json` still opens. How they are kept safe: `docs/soak-and-saves.md`. |
| `core/Menu/SaveDesk.cs`, `src/Menu/MenuLayer.Leaving.cs` | One save after another, and the way out past them. |
| `core/Menu/ProblemReports.cs`, `src/Faults.cs` | The report files, and what hears the faults. |
| `core/Menu/NewGames.cs` | The households to choose from, and the first morning. |
| `core/Menu/GameSettings.cs`, `KeyBinds.cs` | `settings.json`; the older `hud.json` is read once. A key that is taken trades places. |
| `src/Menu/MenuLayer*.cs` | The screens, built of `HudParts` and `HudTheme`'s kinds only. |
| `src/Menu/IMenuHost.cs` | What the screens ask of the game: `GameMenus` for real, `FakeMenuHost` in the preview. |
| `src/Menu/GameMenus.cs` | The title, the pause, the autosave, on `Main` and `PlaySession`. |
| `src/Menu/Prefs.cs` | The settings and keys, live. Code that wants a key asks `Prefs.Is(event, "journal")`. |

A new key: a line in `KeyBinds.ACTIONS`, and `Prefs.Is` where it is obeyed.

## Flags

The title is skipped as soon as a flag says what to play (`--new`, `--saved`, `--load`, `--shot`, `--script`, `--bench`, `--play`…);
`Main.BESIDE_THE_TITLE` lists those that do not count.

- `--load[=SLOT]` opens a saved game (the newest, or `quick`, `save-1`…).
- `--title` the title screen even so. `--autosave=SECONDS` autosaves in a scripted run, where it is otherwise off.
- Stills, scripts and the bench use the default settings, never the player's.
- `HudPreview --menu=title|pause|new|load|save|settings:PAGE[+title]`, `--ask`, `--no-saves`, `--text=1.3`. `tools/hud-tour.txt` has
  them at every size, and `--fit` checks them.
- `scripts/menus.txt` walks through all of it on the real game: `--title --autosave=3 --script=scripts/menus.txt`.

## Known faults

- "Make them my own" starts an existing household and opens the creator on it. There is no empty house to move a new person into.
- Each new game is the same lane and people; only the day's luck differs.
- The quick save and autosaves from before each game had its own (`save.json`, `auto-1` to `auto-3`) stay in the list until they are
  removed. F9 asks before it opens another game's.
- Shutting down or logging off the computer with the game open is not waited for: only the window's button and the system's Quit are.
- The lane is built before the title is drawn, with no loading card.
- The name fields and the slider handle still have the engine's own look, and cards inside a sheet have their shadow cut by the scroller:
  `HudTheme` has no style for these yet.
- Menus are written to work with a gamepad, but none has been tried.
- The Picture panel on the shelf repeats part of Settings.

`HudPreview --needs` shows a person with all seven needs. `scripts/quit.txt` then `scripts/quit-after.txt` try quitting and coming back.
