# The glass kit

The shared parts of the interface, for whoever builds a panel. Code: `game/src/Hud/Glass/`, namespace `Hearth.Hud.Glass`. The measures are the target picture's: one unit is a pixel at 1920x1080.

**See them all:** `godot --path game scenes/KitGallery.tscn`. 1 and 2 turn the page; hover, press and Tab work. For stills add `-- --shot=/path/name --faces --frames=200`; `--behind=still.png` puts a real picture under them, `--see=full|less|off` sets the glass, `--cost` prints what the graphics card spends.

## Start

```csharp
using Hearth.Hud.Glass;
using Control = Godot.Control;

var panel = new GlassPanel("People") { Name = "People" };
panel.Body.AddChild(new GlassCard(row, () => Open(id)));
panel.Closed += () => Toggle(false);
frame.AddChild(panel);
panel.Fit(corner, most);      // its lower right corner, and the most height it may take
```

Put it in `GameHud`'s `frame`, which has the theme and the scale. `hud.FrameSize` is the size in units; `hud.AppliedScale` turns a screen point into units (divide by it).

## Parts

| Part | Use |
|---|---|
| `GlassPanel(title)` | A panel that opens: green heading, close button, own scroll, 492 wide. `Body` scrolls; `Top` (search, tabs) and `Foot` (the main answer) stay. `Deep = true` shows the way back (`WentBack`). `OnHeading(part)` puts a part on the heading, `Rewind()` goes to the top, `Inner` is the room for a row, `Title` |
| `GlassSheet(padding)` | A plain ground for one child: a notice, a small list. `GlassSheet.Divider()` is a line |
| `Caption.Of(kicker, title, line)` | Words to read, never pressed |
| `Pill(text, ground)` | `new Pill("Talk") { Icon = "chats", Note = "Jonah" }`, then `.Pressed +=`. Ground `Kit.Green` for the one main answer, `Kit.Low` for low or wrong (with the `warning` icon), `Kit.Off` for not now. `High` 44 on rows, 56 in the ring. `Most` cuts the words and the tooltip has the whole. `.Add("x", "Drop it", action)` puts a small button at its end. `.Plain()` is only read. `Bare` has no glass, for use on a panel |
| `RoundButton(icon, 58, tip, action)` | `On` is green, `Marked` the dot for something new, `Number` a count |
| `Tray` | The long bar: `tray.Add(icon, name, tip, action)`, `tray.Part()` for a line between |
| `GlassCard(inside, action)` | A row or a card that is pressed, holding anything: people, offers, saves, cases. `On` is chosen |
| `Bar`, `NeedBar` | `Share` 0 to 1; `Plain()` is blue, for what is neither good nor bad (skill, progress); `Need(middling, low)` colours it |
| `HeadRound(size)` | `new HeadRound(64).Of(id)`. 64 by the name, 72 on a card, 46 in lists. `Badge(icon, warned)`, `Feeling`, `On`, `.Plain()`, `Twice` |
| `Likeness(Cut.Bust)` | The cut-out person with nothing behind |
| `ChoiceRing.Place(...)` | Where the pills round a thing go; null when there is no room (then show a list) |
| `TextField`, `CheckRow`, `Segments`, `HSlider` | Input. `Segments` is also the tabs of a panel |
| `Fields.Scroll(inside, high)` | A scroll with the kit's bar |
| `PurseTag`, `KeyCap`, `MiniButton`, `Dimmer` | Marks; a key; an icon in 44 by 44; the soft dark over the picture |
| `Kit.Words(text, size, weight, colour)` | Every text. `most` cuts to one line, `wrap: true` breaks lines. Only sizes and weights of `Kit.Styles`: add yours there, or its first use costs a hitch (a debug build says so) |
| `Kit.Over(text)` | White words on the bare picture. Only a name over a ring |
| `GlassPart(glaze)` | Bare glass of any size, for a part none of these fits. Looks are in `Glaze` |

Larger things are these put together. A list is `GlassCard`s in a `Body`. A board is a wide `GlassPanel` (`new GlassPanel(title, wide)`) with a `GridContainer` of cards. A plan is a card with `CheckRow`s and a `Foot`. A rank is a `Bar` with `Plain()` and words over it.

## What a part does by itself

- **States:** hover, press, focus. `part.Refuse("Mira is too tired")` greys it out and gives that as the reason; `Refuse(null)` lifts it. `part.On = true` is green.
- **Hints:** `Tip` (or any `TooltipText`). Short: what it is, then what a press does.
- **Portraits:** a head asks for its picture and changes it when it is ready. Never draw a face another way.
- **The glass:** `Pane` draws all of it with one material and one blurred copy of the picture a frame. The player's `See-through panels` and the low setting (solid, no copy) are handled there.

**Motion.** `Kit.Show(part, on, from, time, delay)` fades and slides a part in or out and hides it after. It never touches `Position`. Ask `Kit.Shown(part)`, not `Visible`: a part on its way out is still visible. For motion of your own check `Kit.Still`.

**First use.** `Warm` loads every icon and cuts the letters of every style from the start of the game, so a panel opens without a hitch as long as it uses `Kit.Words` and `Kit.Icon`. Do not set `Theme = Kit.Theme()` on parts inside the frame.

**Icons of actions.** `HudIcons.Action(id, label)`. A new offer goes into the lists in `ActionIcons`; a test fails when a thing's offer has no picture.

**Scripts.** `click hud NAME` looks at node names first, so name what is pressed. `first STEP` prints the slowest frame of the next 40; `twice hud NAME` is a double click.

## Placement

- Edges: 22 at the sides, 20 above and below.
- One panel at a time: `popups.Register(root, toggle)` in `GameHud._Ready`, and `ClosePopups(except)` when yours opens. Esc, a gamepad's B and stepping aside then work by themselves.
- Lay out in `LayoutFixed`. It runs when the size of a part in `standing`, what is open or the window changes, not at every capture.
- What hangs on something in the world moves each frame: give it a `Place()` that does nothing while hidden and writes a position only when it moved.
- Labels are laid out from `GetCombinedMinimumSize()` after their text is set.

## Focus

- `Nav.On` is true while the player goes by keys or a gamepad. Rings show only then.
- When you open something call `Nav.Into(first, second)`; when you close it, give the focus back the same way. `Nav.Order(parts)` sets the order of Tab.

## Do not

- Write a colour, a font or a size by hand. If one is missing, add it to `Kit`.
- Give a view more than one green pill, or use red for anything but danger and anger.
- Tell anything by colour alone: low has a triangle and a word.
- Go under 18 units of type, or shrink words to fit. Cut them with `most`, or change the layout.
- Show a button that does nothing.
- Do work in `_Process` when nothing changed, or build parts again when their text would do.
- Use the old `HudParts`, `HudTheme` or `HearthButton` in a new panel.
- Scale or move a part's `Face`: the states move it.
