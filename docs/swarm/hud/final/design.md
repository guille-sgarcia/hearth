# The Thread: play HUD specification

Everything on screen is sewn to somebody. Each person has a wool colour. A label hangs by yarn from the person or thing it concerns. Red yarn means one thing only: why.

Pictures: `pictures/s1.jpg` to `s7.jpg` and `s2-edge.jpg`. Parts and states: `pictures/components.jpg`. Texture list: [assets/ASSETS.md](assets/ASSETS.md). Variants for tight spaces and special cases: `pictures/cases/`.

## 1. Units and scale

- **1 u** is one HUD unit. All sizes below are in u.
- HUD layer scale: `S = max(windowHeight / 1080, 0.84)`. This replaces today's `height / 900`.
- At 1920x1080, S is 1 and the HUD is 1920 x 1080 u. At 1280x720, S is 0.84 and the HUD is **1524 x 857 u**. Every layout must work there.
- Smallest font: **18 u**, so 15.12 px at 1280x720. Smallest button: **44 u**, so 37 px. Results are in `measured.md`.
- Below 1280x720 keep S at 0.84 and use the narrow rules in section 11.
- World positions become HUD positions as `screenPixel / S`.
- Outer margin: 34 left and right, 24 top and bottom.

## 2. Colour

### Fixed meanings

| Token | Hex | Used for | Text on it |
|---|---|---|---|
| why | `#c02e1f` (cloth), `#d2392c` (yarn) | The way back to a cause. Nothing else, ever | cream |
| low | `#f0822a` | Low needs. Also "won't fit" in build mode. Always with the `warning` icon and words | ink |
| butter | `#f7cf6b` | The one main action, "on", chosen, keyboard focus | ink |
| town | `#2b2f4d` | Time, weather, town events, rent, view settings | cream |
| undyed | `#ecd9b4` | Things: objects, needs, menus. They belong to nobody | ink |
| linen | `#f2e4ca` | Sheets | ink |
| board | `#dcc8a2` | People board | ink |
| shelf paper | `#e9d2a6` | Build shelf | ink |
| night | `#2a1820` at 94 % | Captions over the world, "Not now" | cream |
| plum | `#4a2438` | Selected tab, journal cover, Cancel | cream |
| ink | `#2e1b24` | Text, icons | |
| cream | `#fff4e0` | Text on dark cloth | |
| kicker | `#ffdca6` | Small line above a caption title, on night | |
| soft | `#6f4636` | Secondary text on light cloth | |
| low ink | `#8f430a` | "24 short" on paper | |
| seam | `#b98f62` | Stitching on linen, dividers | |
| plus / minus | `#2f6a45` / `#4b3a5c` | Good and bad memories. Always with the sign | cream |
| disabled | `#b9ab90`, text `#5c5047` | | |

### Wool

Twelve colours. Hues from 345 to 52 degrees are missing on purpose: they are why-red, low-orange and butter.

| Wool | Hex | Text | Contrast | Default |
|---|---|---|---|---|
| berry | `#9b3570` | cream | 6.1 | Mira |
| heather | `#7a559b` | cream | 5.4 | Maren |
| iris | `#5a55a8` | cream | 5.8 | |
| ink blue | `#35437e` | cream | 8.5 | Adele |
| slate | `#4a5a7c` | cream | 6.3 | Hugo |
| lake | `#22647f` | cream | 6.0 | Jonah |
| teal | `#2b6d67` | cream | 5.5 | Tess |
| fern | `#4a7350` | cream | 5.0 | Nia |
| moss | `#5c7030` | cream | 5.1 | Soren |
| citron | `#c6c04a` | ink | 8.5 | Ren |
| orchid | `#dc9ac8` | ink | 7.3 | |
| mist | `#9cc3d6` | ink | 8.6 | |

- **Anyone else, including player-made people:** take the wool nearest in hue to their top. If someone in the same household has it, take the next nearest free one. Save it with the person. After twelve, colours repeat; the name is always written too.
- **Yarn over the world:** wool mixed 22 % toward `#cfe0ff`. Citron, orchid and mist stay as they are.
- **Queued actions:** wool mixed 42 % toward `#1c0c14`, cream text. Citron, orchid and mist mix 60 %.

### Other contrast figures

| Pair | Ratio |
|---|---|
| Ink on linen / undyed / board / shelf paper | 12.9 / 11.7 / 9.9 / 11.0 |
| Ink on butter / low | 10.9 / 6.1 |
| Soft on linen / board / shelf paper | 6.4 / 4.9 / 5.5 |
| Low ink on shelf paper | 4.8 |
| Cream on why / town / plum / night | 5.3 / 11.9 / 12.0 / 15.4 |
| Refusal `#ffd9a0`, fits `#a9dcae`, won't fit `#ffb36b` on night | 12.5, 10.8, 9.5 |
| Disabled text | 3.4 (intended) |

**Never colour alone.** Red always has the back-arrow icon and a word. Low has the triangle, a striped hem and a number. Memories have + or −. Bonds have a shape and a word. This matters: with red-green colour blindness, moss and fern come close to why-red.

## 3. Type

Bricolage Grotesque only (`ui/fonts/Bricolage.woff2`), width 100 %. Set weights as `FontVariation` on `wght`.

| Style | Size | Weight | Line | Use |
|---|---|---|---|---|
| Display | 42 | 780 | 1.04 | Journal day |
| Title | 38 | 780 | 1.04 | What someone did (s4) |
| Heading | 27 to 34 | 760 | 1.10 | Caption titles, mood, house name |
| Clock | 28 | 760 | 1.15 | |
| Person name | 24 to 26 | 740 to 760 | 1.15 | |
| Section | 21 to 24 | 720 | 1.15 | |
| Label | 20 | 640 | 1.15 | Offers, buttons with words |
| Body | 19 | 560 | 1.22 | |
| Small | 18 | 540 to 660 | 1.15 | Places, prices, button captions, key caps |

Titles of 29 and up use letter spacing −0.2, or −0.6 from 38. Numbers in the clock and purse use tabular figures (`tnum`).

## 4. Parts

### Woven label
- Height 44 (rows, offers), 46 (toolbars), 52 to 54 (name, main action, low need). Side padding 20 to 24. Icon 24, gap 10. Second text 18 at weight 540.
- Drawn in this order: `shadow_label`, a flat ink copy 2 down, `label_weave` tinted, `label_hem`. Low needs use `label_warn_hem`.
- Make it one `WovenLabel : BaseButton` that draws all four in `_Draw`.

### Button (round)
- 50 for the menu, 46 for pace, 52 beside a main action. Icon is 48 % of the size.
- `button_shadow`, then `button` tinted `#e6d2ab`, or butter when on.

### Button inside a label
- Icon 22 in a 44 x 44 hit area with no ground. On hover, a 36 circle of cream at 18 % appears behind it.

### Linen sheet
- `shadow_sheet`, `linen` tinted, `linen_seam` tinted. Padding 24 to 28. The outer 6 is pinked edge and the stitching runs at 12, so nothing goes inside 20.

### Caption over the world
- Flat night, then `cut_edge` in `#cbb39b` at 40 %. Padding 16 x 22. **All text over the world is in a caption or on a label.** `pictures/cases/bright-street.jpg` shows both over a sunny street and over white.

### Hoop
- Sizes: 124 (player), 128 (board), 86 (bond), 44 (list), 47 (journal pair, overlapping by 14), 318 (why; 240 when narrow). The screw shows from 100 up.
- Order: `hoop_shadow`, `hoop_ground` tinted `#ead9bd`, the bust through `hoop_mask`, `hoop`. A chosen person gets `hoop_ring_on` in butter.
- **Bust:** a render of the real person. See section 8.
- **Not rendered yet:** the first letter of the name in their wool, running-stitch outline from 60 up, solid below. Fade to the bust in 160 ms.

### Yarn
- `Line2D`, texture mode Tile, round joints and caps, texture repeat on. Widths: 4 to 4.5 (strands), 6 (queue, low needs), 8 (why).
- A second `Line2D` with `yarn_shadow` goes under it, 2 right and 5 down.
- Sample curves at 24 points or more. Strands leave a label horizontally.

## 5. States of every control

| State | Look | Change |
|---|---|---|
| Rest | as drawn | |
| Hover | 2 up, brightness 1.10 | 90 ms, ease out |
| Pressed | 2 down, brightness 0.88, shadow gone | at once |
| Released | back to rest | 120 ms |
| Focused | `focus` 6 outside, butter, with an ink copy 1.5 lower. `focus_round` on buttons | at once |
| Disabled | `#b9ab90` cloth, `#5c5047` text, no shadow. A tooltip gives the reason | |
| On | butter ground | 120 ms |

- Focus shows only after Tab, arrows or a gamepad, and hides on mouse movement. Hover and focus can show together.
- **Tab order:** opened thing, queue, name block, guide line, menu, pace. Arrows move inside a group. In the fan, up and down follow the arc. Esc closes the last thing opened.
- **Tooltip:** night caption, 18, 400 ms delay, 360 wide at most. It repeats or extends. It never holds the only copy of something needed.
- **Text field:** 46 high, `#fbf0d8`, 3 line below in `#8a5a3a`. Focused: the line turns ink and the caret is ink. With text, an x of 44 appears at the right.
- **Checkbox:** 20 box, 2.5 border, tick from `check-circle`. The whole row is 46 high.
- **Segments (Full, Low, Off):** 44 high, ink ground when chosen.
- **Scrollbar:** 6 wide, soft at 55 %, 12 on hover, always visible when there is more.

## 6. Rest (s1, s7)

**Bottom left: who.** Origin 34 left, 24 bottom.

| Part | Place | Content |
|---|---|---|
| Hoop | 124 | Press: mood sheet |
| Name | right of it, gap 12 | First name on their wool, 24 |
| Mood | touching the name | Emotion icon and one word, undyed |
| Marks | 8 further | `purse`, 21. Press: purse |
| Needs tape | under, gap 8, 40 high | Four marks |
| Guide line | above the hoop, gap 14 | See below |

- **Need mark:** icon 22, then a 46 x 14 bar: `#fff6e0`, 1.8 border `#5a3e30`, fill 39 x 7 in `#5a3e30`. Order: Hunger, Energy, Fun, Hygiene. Gap 12.
- **Low need (under 25):** the mark becomes an orange block with the triangle, the icon and the number at 21. It keeps its place in the row. It returns to a bar at 30, so it does not flicker.
- **Full need set:** the four lowest show here. All of them are in the mood sheet.
- **Guide line:** one undyed label, 46 high: sun icon, step title, how, "1 of 7", caret. Collapsed: icon, count, caret. The choice is remembered. Pressing the title opens the list of steps with Skip.
- **After the guide** it holds the pinned want (star icon). With neither, it is not there.
- How-texts must be 34 characters or fewer, and today's texts name places that move. New ones:

| Step | How |
|---|---|
| Look around | Hold the right button and drag |
| Use something | Click a chair or a bed |
| Talk to someone | Click a person, then choose |
| Change the pace | Use the buttons by the clock |
| See how they feel | Click the portrait |
| Pick a goal | Click the portrait, then Goal |
| Try build mode | Press B, or Build |

**Bottom right: town.** Origin 34 right, 26 bottom. Two rows, gap 14.
- Upper: Journal, People, Build, View, More. Buttons 50 in columns of 74, sewn onto a tape with their names at 18.
- Lower: clock label (weather icon 24, time 28, weekday 18), then pause, play, fast and skip, each 46. The running one is butter. Pressing the clock opens the week.
- **View** opens a label column above it: Follow, Upper or Ground, Walls. **More** opens Work, Family, Homes, Track money, Make over, Picture, Menu. Rows 46, gap 8.

**On the thing in reach:** an undyed label with the key cap, the action and the object name, on 46 of undyed yarn.

**Over the world:** a light edge shade only, `#12060c` at 31 % in the corners.

## 7. Person pressed (s2, s2-edge)

**Where things go**
1. Freeze every position when it opens. If someone walks off by more than 160, the strand stretches; the labels stay. At 480 it closes.
2. Pause changes nothing here. The game keeps its pace.
3. Dimmer: `#12060c`, clear in a 30 % ellipse round the pair, 34 % at the edges.
4. Keep-out areas for `CardPlace.Nearest`: both heads (projected head box grown by 24), the name strip, the two bottom blocks, the queue.
5. **Free side:** the side of the person with more room, away from the player's person.
6. **Try the fan.** Measure every label. It fits if all of them, spaced 60, are inside the margins and touch no keep-out area.
7. **Otherwise the sheet.** Also when there are more than 9 offers.

**Name strip.** Centred over the pair's heads, 16 clear, kept on screen. Name on wool (52 high, 260 wide at most, 230 when narrow). Then undyed: what they are doing, the place, a dashed divider, a stop square and "Stop". Stop appears only when the game allows it (`HudCard.Doing`). Otherwise the strip shows the note: "Known · Hungry · Free".

**Fan.** Labels 44 high, pitch 60, on an arc: `x = x0 − 130 t²`, with t from −1 to 1 down the list. All strands start at the near shoulder. "Not now" is last, 8 further down, on `basting`.

**Sheet.** 694 wide. Two equal columns, gap 12 x 8, rows 44. Header 34: relation and bond word, then "What Mira remembers" as a fold. "Not now" fills the bottom row. One strand goes from the sheet's edge to above the person's head, never lower than any face. Beyond 9 rows the grid scrolls.

**Order of offers:** as the game gives them, Talk first. Prices as "3 marks" in the fan, as a coin and number in the sheet.

**Talk** replaces the offers with topics in the same place, under "‹ Talk about" (`pictures/cases/s2-talk.jpg`). Back or Esc returns. The swap takes 140 ms.

**Not now** shows the count. Open, it lists each refused offer with the reason in `#ffd9a0`, rows 36 (`pictures/cases/s2-notnow.jpg`). It opens downward, or upward when there is no room. Pressing a refused offer still asks, as today: 44 high rows then, on gamepad and touch.

**About sheet.** 372 wide, on the player's side of the pair. Relation and bond word, up to three memories with signs, then "Acts on their own" with Full, Low, Off for housemates. When narrow it folds into the sheet's header.

**Queue.** Starts 14 right of the name block, bottom 28.
- Running: 68 high, player's wool, with a progress thread in butter. Waiting: 58 high, darker wool. Gap 9.
- Each has icon 24, action 20, place 18, and 44 x 44 buttons: raise (caret) and drop (x).
- Text is 204 wide at most, then trimmed.
- When the row would reach the clock, the rest become "+2". Pressing it opens them as a column upward.

## 8. Portraits

- One shared `SubViewport`, 384 x 384, `TransparentBg = true`, existing `PortraitView` camera and fill light. Render one person per frame at most.
- Frame so the top of the hair is at 14 % and the chin at 74 %. Fit by the head's bounds, so tall hair and hats stay inside.
- Cache one `ImageTexture` per person. Key: the appearance key in `Portrait.cs`, plus outfit and emotion. Re-render when it changes. Keep 32, drop the oldest.
- The player's hoop may refresh a few times a second while visible, as today.
- Children, hats and beards need no special case. If the head is missing from the render, keep the letter.

## 9. Trouble (s3)

- **Low need label:** orange, 54 high, action 25 at 760, triangle, need and number at 19. Yarn from the player's near arm. Two at most, lowest first.
- It hangs over the nearest usable object, 24 above its top. Pressing it queues the action.
- **Object off screen, upstairs or behind a cut wall:** the label sits flush at the edge where a line from screen centre to the object leaves the screen. It names the place, not the action, and adds a camera icon and a caret pointing that way. Upstairs or down, the caret becomes `upstairs` (flipped for down). Pressing moves the camera, and floor, there. Then it becomes the normal label.
- Edge labels slide along the edge to miss the bottom blocks, the letter and each other, 12 apart.
- No such object at all: the label sits at the hoop and reads "No bed here", and opens build mode.
- **Tangle** over the head when the mood is under −25. It turns 6 degrees each way in 2.4 s.
- **Mood sheet:** 634 wide, above the hoop, gap 12 from it. Emotion 34, "mood −31" 20. Rows 35 (46 with Why): sign 24, number, a yarn as long as the weight (5.6 per point, 92 at most), the cause. Up to six, largest first, then "3 more". Below a divider: Goal, Wants, Fears, Work, Purse, each opening in this sheet with a back caret.
- **Why** appears on a cause only when a memory stands behind it.
- **Event:** town label at the top centre, 66 down, on bunting. Title 26, when 18, Go in butter, x. From 30 minutes before until it starts. No bunting while build mode is open.
- **Bill or letter:** envelope 372 x 226, turned −1.5 degrees, above the bottom right block. Seal in town for rent, in the sender's wool for letters. One at a time, with "2 more" under it.
- **Other alerts** go to the person if they are on screen. Otherwise an edge label in that person's wool.

## 10. Why (s4)

**Start.** When someone reacts to a memory, a loose red thread hangs from them for 12 s, with a label: what they did, on their wool, and a red "Why". It also stays on the matching mood cause. Red appears nowhere else.

**Opening.** The camera eases so that the actor and the player's person are both visible. Dimmer `#1a0c16` at 78 %, with soft holes round the two. If the actor has gone, a 240 hoop with their bust stands at the top instead.

**Path.** Actor, hoop 1, hoop 2, then below the feet of the player's person and up into the journal line. It never crosses a person: route it round their screen box grown by 30.

**What each step says.** Only fields the game has.

| Step | Kicker | Title | Line |
|---|---|---|---|
| Act | Just now, or day and time | "Ren looked away from Mira" | |
| Memory acted on | "Ren remembers · Monday 20:40" | `Memory.Text` in quotes | `Place`. If `Heard` is set: "Heard from Adele, so it counts half." |
| Source (`From`) | "Adele remembers · Monday 18:10" | `Memory.Text` in quotes | `Place` |
| Journal line | time | `JournalEntry.Text` | |

- The quotes mark the memory as the game wrote it. Nobody's speech is made up.
- **"Partly because"** sits on the first stretch when the reaction had more than one cause. With one: "Because". Pressing it lists the other causes.
- **More than three memories:** show the first two and the oldest, with "2 more" between them.
- **Source gone:** the thread ends in a fray. Caption: "Before that / Nobody remembers / Adele no longer remembers what happened." No journal unless an entry exists (`pictures/cases/s4-end.jpg`).
- **No journal page yet** (today's events): end at the last hoop with "It will be in tonight's journal."

**Hoops.** 318, two busts at 80 % over one of six grounds: `door`, `home`, `street`, `work`, `pavilion`, `garden`. Teller left, listener right. For a memory between two, its holder is left. Choose the ground by place: a "turned away" memory at a house is `door`; other houses `home`; workplaces `work`; the pavilion and square `pavilion`; lots `garden`; all else `street`.

**Journal.** 604 x 866, 34 from the right (566 x 760 when narrow). Tabs for Everyone and the people named, 8 apart. Row 82: time 18, two hoops 47, text 20, camera button 44. The line in question: text 21 at 740, boxed in red `stitch`, needle at its end. The page scrolls to put it on screen. The camera button sends `Focus` for the first person named; disabled if they are away.

**Main action.** "Say sorry to Adele", 54 high, with "Mira walks to Birch House" under it. It queues the walk, then the apology. Show it only if the apology offer is open; otherwise "Talk to Adele".

**Esc** or "Let go of the thread" closes everything.

## 11. Less room

Narrow means under 1700 u wide or under 1000 u high. 1280x720 is both.

| Screen | Change |
|---|---|
| Rest | None. If the two blocks come closer than 40, the guide line collapses |
| Person | Sheet instead of fan if any label fails. About folds into the sheet. Queue: running plus "+n" |
| Trouble | Same sizes. World labels move off the sheet and the letter, 12 clear |
| Why | Hoops 240, act title 30, caption titles 27, journal 566 x 760 (`pictures/cases/s4-720.jpg`) |
| People | Board fills the screen less 24, and hides both bottom blocks. The chosen person replaces the list, with a back caret |
| Build | Five pieces. Category names under their icons. Search becomes its icon until pressed. Walls and Plan show icons with tooltips |

**Long text.** One line, ellipsis at the end, tooltip with the whole text. Names 260 (strip), 300 (board), the free width in lists. First name only in labels, the queue and wool labels. Captions wrap to three lines. Never shrink the font.

**Long words in other languages:** labels grow, then the fan gives way to the sheet, then trim.

## 12. People (s5) and Build (s6)

### People
Board 1360 x 862 at 34, 30. `linen` in the board tint, over a 53 % dimmer.
- **Header:** house name 30, then household labels, 44 high: "Playing Mira", "Play Jonah" for each housemate, "Other homes". Close button 48.
- **Player's hoop** 128 at the left edge, centred on the eight rows.
- **Eight people at most.** Housemates first, then the strongest feelings of either sign. Row height is (board height − 122) / 8. Rows sit on a shallow arc, 54 deep, starting 430 from the left.
- **Row:** hoop 86 or less, name label 21, bond word 20, kin word in soft. Under it the memory that weighs most, with its sign, 300 wide at most.
- **Everyone else:** 404 wide column, searchable by name and house. Rows 52: hoop 44, name, bond word. Strongest first. It scrolls and the count is shown. The picture holds 20 people.
- **Chosen person:** panel on top of the column: full name, bond word, what they are doing and where, two memories with signs and Why, what people say, "Go to Adele", "Say sorry". Pressing someone in the list opens the same panel; their thread takes the eighth row while it is open.

| Bond word | Thread |
|---|---|
| Dear, Fond | Twist, 22 wide |
| Warm | Twist, 16 wide |
| Known | Single yarn 4.5 |
| Distant | Single yarn 3, 35 % toward the board |
| New | Dots |
| Sore | Twist with a knot at 68 % |
| Guarded | Twist, frayed apart from 56 % to 75 % |

### Build
- **Top left:** tools on a tape: Move, Turn, Finish, Sample, Clear, then Undo, Redo. **Top right:** floor, walls, plan, then purse with spent, Cancel, Done.
- **Shelf:** full width, 322 high, `paper/shelf`.
- **The house,** 578 wide, two rows of five: Room 8, Wall 2 a metre, Door 8, Window 6, Stair 14, Roof 3 a metre, Foundation 10, Path 3, Fence from 4, Paint free. Fence opens Rail 4, Hedge 4, Wood 5, Picket 6.
- **Furniture:** categories 46 high, then search and "I can pay". Tiles 152 x 206, gap 16.
- **Contrast for pale pieces:** every thumbnail stands on `furniture_ground`, a dark plum, with a 1 cream rim and a shadow. Not on paper.
- **Too dear:** picture at 62 %, "× 24 short" in low ink. It can still be tried in the room.
- **Slip beside the piece,** 436 wide, before anything is paid: name; "Fits here" or "Won't fit"; Costs, You have, Left after; then one line. The button reads "Place for 12" and is disabled when it will not fit or cannot be paid.
- **Won't fit:** outline in low, `marks/hatch` on the floor, ghost at 78 % with less colour. The line says what is wrong and what to do (`pictures/cases/s6-blocked.jpg`). The validator's messages carry internal ids, so map its codes:

| Code | Line |
|---|---|
| furniture-overlap | The {piece} is in the way. Move it, or try another spot. |
| furniture-outside | It has to stand inside one room. |
| furniture-blocks-door | It would block the door. Leave the way clear. |
| wall-crosses, wall-overlaps | A wall already runs here. |
| wall-blocked | The {piece} is in the way of this wall. |
| wall-too-short, wall-too-long | Walls can be {min} to {max} m long. |
| opening-fit, opening-overlap | There is no room for it on this wall. |
| floor-support, stair-floor | It needs a floor under it. |
| anything else | It can't go here. |

- The slip goes beside the piece by `CardPlace.Nearest`, off the shelf and the player's person. The camera keeps the piece above the shelf.

## 13. Icons

- **From `game/ui/icons`:** armchair, arrow-clockwise, arrow-u-up-left, arrow-u-up-right, arrows-out-cardinal, bathtub, bed, blueprint, book-open-text, briefcase, calendar-dots, caret-down, caret-left, caret-right, caret-up, chat-circle-dots, chats, check-circle, cloud, cloud-rain and the other weather icons, coins, cooking-pot, couch, door, dots-three-outline, drop, eraser, eyedropper, fast-forward, fork-knife, game-controller, ghost, gift, hammer, hand-heart, hand-palm, handshake, heart, house-line, lamp, lightning, magnifying-glass, mask-happy, megaphone, minus, music-notes, paint-brush-broad, paint-roller, palette, pause, person-simple-walk, plant, play, plus, rectangle-dashed, sign-out, skip-forward, smiley, smiley-angry, smiley-sad, smiley-wink, stairs, star, sun, target, tree, users, video-camera, wall, warning, x.
- **New, in `assets/icons`:** window, roof, foundation, garden-path, fence, upstairs, stop, needle.
- Sizes: 18 (inline), 22 (in buttons and rows), 24 (labels), 26 (low need), 30 (house parts), 34 (event).

## 14. Motion

| What | Time | How |
|---|---|---|
| Yarn drawn on | 180 ms | Along its length, ease out |
| Labels in | 120 ms each, 24 ms apart, 300 in all | Fade, and 8 toward their place |
| Labels out | 100 ms together | Fade |
| Sheet or board in / out | 160 / 120 ms | Fade, rise 12 |
| Offers to topics | 140 ms | Cross-fade, strands stay |
| Dimmer | 200 ms | |
| Need turns low | 400 ms, once | Block swells to 1.12 and back |
| Edge label | 240 ms | Slides in from the edge |
| Why thread | 900 ms | Runs to hoop 1, rests 180, hoop 2, rests 180, journal; then the stitches, 300 ms. Any key or click finishes it |
| Bunting | 500 ms | Drops in, sways 2 degrees for 1.2 s |
| Build shelf | 220 ms | Rises |

- Input works from the first frame. Nothing waits for motion.
- HUD motion runs on real time, not game pace.
- **Reduced motion:** 100 ms fades only. No tangle, sway, swell or travelling thread.

## 15. Where each function goes

| Today | Now |
|---|---|
| Needs, mood, marks | Beside the hoop |
| Causes, goal, wants, fears, age, birthday, standing | Mood sheet |
| Purse, rent, buy, better pieces | Marks tag; Purse in the mood sheet; the letter on rent day |
| Pace, clock, weather | Bottom right |
| Date, season, next event, lane news | Press the clock |
| Alerts | On the person, or at the edge; bills as a letter |
| Action card | Fan or sheet. For objects: the same, undyed, from the object |
| Topics | Under Talk |
| Queue: stop, drop, raise | Beside the needs |
| Autonomy, memories, housemate's Stop | Person pressed |
| Bonds, play another home, dress, make over | People |
| Follow, floor, walls | View |
| Work, family, homes, track money, picture, menu | More |
| Save, load, sound | Menu |
| Duty board | Label on the workplace; whole board under Work |
| Recap | The journal, opened at bedtime |
| Talk bubbles, pop lines | Small labels in the speaker's wool, 18, over the head |

Keys stay: Space, 1 to 3, J, B, F, K, E, Tab, Esc. New: P for People, T for the nearest loose thread. P is free. T is used only inside build mode, where no loose thread shows.

## 16. What the game must add

| Need | For |
|---|---|
| Chain of a reaction: act, causes with weights, memory, `Heard`, `From`, journal entry | s4 |
| Refusals known in advance: `SocialOffers.AnswerOffer` as a dry run, no side effects | Not now |
| Play a housemate: today only `SwitchHome` exists | People |
| Go to an event; walk to a person, then apologize | s3, s4 |
| Nearest usable object for a need, on any floor, with a camera move | s3 |
| Cost and validity of the piece in hand, every time it moves | s6 |
| Search and price filter for furniture | s6 |
| Saved wool per person | everywhere |
| Transparent, cached portraits | hoops |

## 17. Godot notes

- One `CanvasLayer`, scaled by S. Suggested nodes: `WovenLabel`, `ClothButton`, `LinenSheet`, `Caption`, `Hoop`, `Yarn`, `NeedsTape`, `Fan`, `OfferSheet`, `EdgeLabel`.
- Nine-patches are 2x textures. ASSETS.md has the margins and how to draw them at half scale.
- Dimmer with holes: one full-screen `ColorRect` shader with up to two ellipses. No blur anywhere.
- Hide a control's shadow rather than redraw it when pressed.
- Yarn redraws only when an end moves by 1 or more.
- Run `HudFit.Check` on every state at 1920x1080 and 1280x720. Intended trims are names and "Mention {place}".
