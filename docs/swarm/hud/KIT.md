# The kit of The Thread

The shared parts of the new HUD, for whoever builds a panel. The look is `final/design.md`; this is how to use it. Code: `game/src/Hud/Kit/`, namespace `Hearth.Hud.Cloth`. The resting HUD (`game/src/Hud/Rest/`) is the worked example.

**See them all:** `godot --path game scenes/KitGallery.tscn`. 1, 2 and 3 turn the page; hover, press and Tab work. For stills, add `-- --shot=/path/name --faces --frames=200`.

## Start

```csharp
using Hearth.Hud.Cloth;
using Caption = Hearth.Hud.Cloth.Caption;   // the old HUD and Godot have names like these
using Control = Godot.Control;
```

Put your panel in `GameHud`'s `frame`. It has the theme and the scale. One unit is a pixel at 1080 high; a window of 1280x720 is about 1524 x 857 units. `hud.FrameSize` is the size in units, `Kit.Narrow(size)` says when the narrow rules hold, and `hud.AppliedScale` turns a screen point into units (divide by it).

`old` and `panels` inside the frame hold the panels not replaced yet, in their old measure. Nothing new goes in there. When you replace one, delete it and its `popups.Register`, and register yours.

## Parts

| Part | Use |
|---|---|
| `WovenLabel` | `new WovenLabel("Talk", Kit.Wool("lake")) { Icon = "chats", Note = "Jonah" }`, then `.Pressed +=`. `High` 44, 46, 52. `Most` cuts the words, the tooltip has the whole. `.Add("x", "Drop it", action)` puts a small button at the end; `.Add(control)` anything else. `.Plain()` is only read |
| Low need | the same with `Kit.Low`, `Warn = true`, the `warning` icon and words |
| Not now | the same with `Kit.Night`: it becomes a night cloth with a cut edge |
| Why | the same with `Kit.Why` and the `arrow-u-up-left` icon, `Pad = 12` |
| `ClothButton` | `new ClothButton("hammer", 50, "Build (B)", action, "Build")`; without the last, no name under it |
| `ButtonTape` | `tape.Add(icon, caption, tip, action)`: named buttons sewn on a tape |
| `MiniButton` | an icon in 44 x 44, on a sheet |
| `LinenSheet` | a ground with one child. `Tint = Kit.Board` for the board. `LinenSheet.Divider()` |
| `Caption` | night ground for words over the world. `Caption.Of(kicker, title, line)` |
| `Hoop` | `new Hoop(86).Of(id, name, wool)`. The wood is bound in their wool. It asks for the portrait itself and shows the letter until it is there. `On` is the butter ring; `.Plain()` is only seen; `.Badge(icon, warned)` puts a small patch at its lower right; `Twice` is a double click (`Pressed` comes both times too) |
| `Yarn` | `new Yarn(Kit.WoolYarn(wool))`, then `Hang(from, to)`, `Drop(from, to)` or `Points`, then `DrawOn()`. `Strand`: Yarn, Stitch, Basting, Dots, Twist (give the second colour). `Knot`, `Fray`, `Along(share)` |
| `NeedMark`, `NeedsTape`, `PurseTag` | needs and marks; `tape.Pressed` gives the need that was pressed. Brown is well, ochre and hatched is under 40, the orange block with its number is under 25 |
| `TextField`, `CheckRow`, `Segments`, `Fields.Scroll(inside, high)` | input. `Fields.Scroll` keeps the bar's 12 units and shows it whenever there is more |
| `ClothCard` | pressable multi-line card on a linen sheet (offers, work choices, menu choices, save slots), using `KitButton` states |
| `HSlider` (via `Kit.Theme()`) | horizontal slider styled in `Fields.Dress` with `BarPaper` rail, `BarLine` fill and round button grabber |
| `Dimmer` | `Dim(0.53f, holes)`; one is already under everything in `GameHud` (`shade`) |
| `Kit.Words(text, size, weight, colour)` | every text. `most` cuts to one line, `wrap: true` breaks lines. Only sizes and weights in `Kit.Styles`: add yours to that list. One that is not there still works, but its first use has the whole HUD measured again, and a debug build prints a line about it |
| `Kit.Icon`, `Kit.Draw`, `Kit.Picture` | icons and the textures of `game/ui/kit` |

A tooltip is the `Tip` of a part (or `TooltipText` of any control). `Menu/Hints.cs` draws it. In a part that stands with others in a corner, `Kit.Block(part, "left")` puts its hints above the whole block, on a thread to their owner; the hints of a `LabelColumn` come beside it. Keep them short: what it is, then what a press does ("Walls: cut · press to hide").

**States** come by themselves. `part.Refuse("Mira is too tired")` greys it out and makes that the tooltip; `Refuse(null)` lifts it. `part.On = true` is butter.

**People.** Their wool is `state.People[id].Wool`, a name such as "berry". `Kit.Wool` is their cloth, `Kit.WoolYarn` their thread over the world, `Kit.WoolQueued` something of theirs that waits. In the sim: `Wools.For(world, agent)`.

**Motion.** `Kit.Show(part, on, from, time, delay)` fades and slides a part in or out and hides it after. It never touches `Position`, so you can lay out meanwhile. Ask `Kit.Shown(part)`, not `Visible`: a part on its way out is still visible, and a key pressed then would shut it again. It knows the old panels too. Reduced motion is handled there and in the parts; for motion of your own, check `Kit.Still`.

**Portraits.** `FaceStudio` (in `Play/`) makes them, one at a time, about a second each, and keeps 32. They are read back from the card in one go, which can cost one frame of 30 to 60 ms: do not ask for faces nobody sees. `expect picture ID` in a script waits for one. A baby under five is no `Agent` yet and shows its letter.

**First use.** `Warm` (in the frame) loads every icon and kit picture on another thread and cuts the letters of every style in `Kit.Styles`, one millisecond a frame, from the start of the game. So a panel opens without a hitch as long as it uses `Kit.Words`, `Kit.Icon` and `Kit.Picture`. The theme hangs on the frame: do not set `Theme = Kit.Theme()` on parts inside it.

**Icons of actions.** `HudIcons.Action(id, label)` goes by the id, then by the words. A new offer in the game goes into the lists in `ActionIcons`; a test fails when a thing's offer has no picture.

**Scripts.** `click hud NAME` looks at node names first. The menu's buttons are `JournalButton`, `PeopleButton` and so on, so `Journal` stays free for your panel. `first STEP` does a step and prints the slowest frame of the next 40; `twice hud NAME` is a double click.

## Placement

- Edges: 34 left and right, 24 bottom left, 26 bottom right. Up to eight units closer is the shadow's, not yours.
- One opened thing at a time: `popups.Register(root, toggle)` in `GameHud._Ready`, and `ClosePopups(except)` when yours opens. Esc, a gamepad's B and stepping aside then work by themselves.
- Lay out in `LayoutFixed`. It runs when `Shape()` changes: the size of a part in `standing`, what is open, the window. It does not run at every capture. A part that others make room for goes into `standing`.
- The housemates and the guide line share the band over the portrait. The floor and wall buttons stand left of the menu while a house is in view, and their 60 units are always kept.
- What hangs on something in the world moves each frame: give it a `Place()` that does nothing while hidden and writes a position only when it moved by half a unit or more (see `ReachLabel`). `hud.Covered(rect)` says whether the HUD stands there.
- Labels are laid out from `GetCombinedMinimumSize()` after their text is set.

## Focus

- `Nav.On` is true while the player goes by keys or a gamepad. Rings show only then.
- The keyboard comes into the HUD with an arrow, F6 or the pad's cross, and leaves with Esc. Tab moves on once it is in; at rest it is the player's key for the next person.
- When you open something, call `Nav.Into(first, second)`: the first that can take it does, and nothing happens with the mouse. When you close it, give the focus back to what opened it the same way.
- `Nav.Order(parts)` sets the order Tab goes. The screen's: opened thing, queue, housemates, guide line, name block with its needs, floor and walls, menu, pace.

## Do not

- Write a colour, a font or a size by hand. If one is missing, add it to `Kit`.
- Use red, or the red yarn, for anything but the way back to a cause.
- Tell anything by colour alone: low has a triangle and a word.
- Put words straight on the world. They go on a label or a caption.
- Go under 18 units of type, or shrink words to fit. Cut them with `most`, or change the layout.
- Put anything nearer than 20 to the edge of a sheet.
- Do work in `_Process` when nothing changed, or build parts again when their text would do.
- Use the old `HudParts`, `HudTheme` or `HearthButton` in a new panel.
- Scale or move a part's `Face`: the states move it.
