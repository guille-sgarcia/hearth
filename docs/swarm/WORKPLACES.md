# The ten workplaces

Ten sites stand on Cinder Lane (`Workplaces.WORK_SITES`). The bakery and the clinic were rebuilt first and set the level. This is the plan for the
other eight, two at a time. Each is one function in `art/fittings/shops.py`, made from the kit (`shopkit.py`) and the one sheet of pictures (`shop_atlas.py`).

| Pair | Sites | State |
| --- | --- | --- |
| 1 | reading-room, ellison-stall | built, as below |
| 2 | harbor, ferry | plan: they stand at one end of the lane and share the water |
| 3 | dye-works, press | plan: the two with the most machinery |
| 4 | orchard-rows, kiln-market | plan |

The first pair was chosen for use: the reading room is workplace, school and training room, and the stall is where the lane buys its broth.

## What all ten share

- **Measure.** Plan 6.4 by 5.4 m, door 2.1 m wide in the middle of the street side, floor at .06, walls 2.72, ceiling 2.56. All numbers below are metres
  from the middle of the plan: x to the right as the sim has it, z away from the street (the street wall is at -2.7, the back wall at 2.7). In the world the middle is at z 5.85.
- **Stations stay.** The sim sends whoever works there to (0, .3). Their piece is built so that its edge is .2 to .5 m before where they are drawn, which is within .55 m of there
  (`WorkSpots`). The second at work has a stand of their own. Both are clear of everything by .42 m.
- **Ways.** From the door to both stations and to whatever a customer comes for, nothing nearer than .30 m to the line walked, and no pocket anybody can be put in and not walk out of.
  `WorkplaceRoomTests` walks out from every free spot of every site.
- **Solid pieces** are the `WorkTool`s of the site, in `Workplaces.cs`, `src/sim/workplaces.ts` and the rows of `LayoutData.g.cs`, all three alike. What stands before a house (bench, barrow, tub, rail, post) is one too.
- **Parts by name.** `w_s_*` is the street wall and goes down with it; `front_sign`, window boxes and shutters hang on it and go too; `roof_*` and `ceiling_*` go when one looks in, so whatever is tall
  and stands in the room has its upper part called `roof_`; `goods_*` is small and has no collision; `yard_*` and `path_*` stay.
- **Names** are letters .3 m high on a board at the eave (`eave_board`), in the glowing material, so that they are read from the pavement by day and by night.
- **Cost.** At most 60,000 triangles and 12 materials, the far copies from `HomeCopies`, one sheet for all. Three cells of the sheet are free; the six to come must do with them.
- **Reflections.** 18 of the 20 probes are in use: seven houses, ten workplaces, the club. All ten workplaces have theirs already, so none of this adds one.

## First pair, built

### Reading room (`reading-room`)

**Trade.** Books are lent, a class is taught, grown-ups train for a better post. One teaches, one has the cards.

**Front.** Cream boards between white corner stones, a slate hip roof with a small bell turret, a porch on two posts with an open book in its gable, blue double doors, tall windows. Before it a bench, a box of books to take, and hopscotch chalked on the flags.

**Colours.** Cream `efe4cf`, slate `3e4c66`, navy `2a3348`; oak and red chairs inside, pale blue-green over a panelled skirting.

**Stations.** The teacher at the lectern, (0, .3) facing the class, the board behind them. The second at the card drawers, (-1.5, 1.5). Four pupils have seats (`WorkSpots.Seats`): the sim stands them behind the bench at x 2.55, z -1.09, -.37, .92 and 1.64, and they are drawn sitting at the desk. Whoever sits does not step aside, so there is a way out past both ends of both benches.

**Ways.** Door to lectern and on to the cards between board and stove; past the lectern to both desks and round behind the benches; door to the reading corner and along the shelves west of the board.

**There already.** Shelf, plant, stool, doors, sashes, pendant, rug, spines. **New.** Books standing in rows (`books`), lectern, rolling board with the tide table, desk with bench, card drawers, stove, ladder, reading chairs, cubbies, lane map, turret.

| Piece | x, z | size |
| --- | --- | --- |
| The lectern | 0.59, 0.3 | 0.28 by 0.44 |
| The board on its wheels | -1, 0.37 | 0.24 by 1.46 |
| A desk for two, and its bench | 1.76, -0.72 | 0.74 by 1.13 |
| Another | 1.76, 1.27 | 0.74 by 1.13 |
| The books | -2.9, 1.13 | 0.34 by 2.9 |
| The ladder to them | -2.65, 1.07 | 0.16 by 0.36 |
| The drawers of cards | -1.5, 2.35 | 1.86 by 0.46 |
| The stove | 0.3, 2.28 | 0.84 by 0.58 |
| Two chairs to read in | -2.23, -1.9 | 1.68 by 1.1 |
| Where bags are left | 2.21, -2.43 | 1.58 by 0.3 |

### Ellison stall (`ellison-stall`)

**Trade.** Broth by the bowl, and greens, jars and bread to take home. One keeps the counter, one the pots.

**Front.** Cream boards over a red foot, a red tiled hip roof with the two cowls of the range, a striped awning from end to end, green shutters, a ledge of goods under each window. Before it a barrow, a barrel and a crate. The name has a steaming bowl beside it.

**Colours.** Cream `f4ead4`, red `c4533a`, teal `3f7565`; white tiles and a green and white floor inside.

**Stations.** The keeper behind the counter, (0, .3), drawn at its end facing the door. The second at the range, (-1.4, 1.5), facing the pots.

**Ways.** Door to the counter's front; east of the counter to the keeper; round the stand of crates to the preserves; the table for three by the east window.

**There already.** Crate, basket, sack, jar, stool, shelf, loaf, pendant. **New.** Range with hood and flue, stock pots (`pot`), counter with a pot let in, heaped vegetables (`veg`, `greens`), stand of crates, strings of onions, menu board, barrow.

| Piece | x, z | size |
| --- | --- | --- |
| The counter | -1.53, -0.49 | 2.14 by 0.58 |
| The range | -1.4, 2.27 | 1.94 by 0.63 |
| The bench by it | -2.83, 0.96 | 0.5 by 1.52 |
| The stand of crates | 1.4, 0.6 | 0.86 by 0.98 |
| The preserves | 2.89, 0.5 | 0.36 by 2.44 |
| A sack, a crate, a barrel | 2.17, 2.32 | 1.38 by 0.5 |
| The table and its stools | 2.1, -1.62 | 1.5 by 1.18 |
| The board by the window | -2.13, -2.4 | 1.66 by 0.36 |
| The box of logs | -2.77, 2.22 | 0.62 by 0.72 |

## To come

The plans were laid out with the walk grid's own measures: both stands clear, every cell reached from the door, no pocket.

### Harbor (`harbor`)

**Trade.** The ledger of who lies at the quay and what is landed. One writes, one looks after the charts.

**Front.** Upright boards in sea grey, a blue hip roof with a short signal mast and flag, a round window in the door's head, white rope round the sign, a tide gauge beside the door, rings and bollards along the path.

**Colours.** Sea grey `d5e3e6`, deep blue `2c4f66`, signal red in small things, brass.

**Stations.** (0, .3) facing west over the ledger; the second (1.6, 1.35) at the chart chest, facing away from the street.

**Ways.** Door straight to the ledger; east past the bench to the charts; west of the desk to the rope.

**There already.** Crate, barrel, lathe rope, cabinet with drawers, shelf, bottle, jar, chair, notices, dial (clock and glass). **New.** Sloped ledger desk, chart chest, wireless, telescope on its stand, buoys, net, mast. **Sheet.** One cell: the chart, which the ferry has too.

| Piece | x, z | size |
| --- | --- | --- |
| The ledger desk | -1.05, 0.35 | 0.7 by 1.5 |
| The chart chest, a chart open on it | 1.6, 2.2 | 1.7 by 0.8 |
| The wireless, the glass and the tide tables | -1.9, 2.35 | 1.8 by 0.44 |
| Rope, crates and a net | -2.75, 0.6 | 0.6 by 2 |
| A bench to wait on | 2.85, -0.3 | 0.5 by 1.7 |
| Buoys and a lantern | 2.5, -2.25 | 0.9 by 0.6 |
| The window desk with the telescope | -2.2, -2.25 | 1.5 by 0.5 |

### Ferry (`ferry`)

**Trade.** Tickets sold, the crossing steered: the helm is the training wheel and the bell of the house.

**Front.** Pale green lap boards, a saltbox roof in deep green with a glazed lantern on the ridge, a white rail either side of the door, a life ring on each pier, a gangway plank for a step, a bell on a bracket.

**Colours.** Mist `d7ebe8`, bottle green `1f6a64`, life-ring orange, brass.

**Stations.** (0, .3) at the helm, drawn at (0, .75) facing away from the street; the second (-1.7, .35) behind the ticket counter, facing the door.

**Ways.** Door to the counter's street side; east of the helm to the charts; the bench is beside the way, not in it.

**There already.** Counter, jars, bottles, bench slats as at the clinic, pendant, notices. **New.** Wheel, binnacle, lever, life jackets, lanterns, ticket rack, ridge lantern (the clinic's vent, glazed). **Sheet.** The harbour's chart again.

| Piece | x, z | size |
| --- | --- | --- |
| The helm: wheel, compass, lever | 0, 1.5 | 1.5 by 0.8 |
| The ticket counter | -1.75, -0.45 | 1.9 by 0.55 |
| The bench to wait on | 2.8, -0.7 | 0.5 by 2 |
| Life jackets on their rail | -2.85, 1.6 | 0.45 by 1.5 |
| The chart table | 2.1, 2.25 | 1.5 by 0.7 |
| The timetable and its leaflets | 2, -2.4 | 1.4 by 0.36 |
| A locker, lamps on it | -1.7, 2.4 | 1.1 by 0.4 |

### Dye works (`dye-works`)

**Trade.** Cloth dyed in three vats, rinsed, dried and sold by the length.

**Front.** Lilac upright boards, a plum gambrel roof, four long dyed cloths hung from a pole under the eave either side of the door, which move in no wind but hang in folds (`fold`), a drying line on the yard side.

**Colours.** Lilac `ead4ee`, plum `6a3868`; madder red, indigo and weld yellow only in cloth and vat.

**Stations.** (0, .3) at the first vat, drawn at (.15, .3) facing east; the second (-1.75, 1.5) at the indigo, facing the street. The vats move .2 to 1 m from where the plain ones stood; the stand does not.

**Ways.** Door to the counter on the left and the cloth on the right; between the vats to both stations and the trough.

**There already.** Folds of cloth, jars, shelf, sack, scales as at the clinic, steel, pipe. **New.** Vats with hoops and liquor, paddles, trough and tap, bolts of cloth, pulley line under the ceiling (`ceiling_`, so it goes when one looks in). **Sheet.** None.

| Piece | x, z | size |
| --- | --- | --- |
| The first vat, madder | 1, 0.35 | 0.95 by 0.95 |
| The second, indigo | -1.75, 0.5 | 1 by 1 |
| The third, weld | 1, 1.8 | 0.95 by 0.95 |
| The jars of colour | -2.9, -0.9 | 0.36 by 1.8 |
| The rinsing trough and its tap | -1.6, 2.38 | 2.2 by 0.42 |
| Bolts of dyed cloth | 2.8, -0.6 | 0.5 by 1.9 |
| The scales and the sample book | 2.2, -2.3 | 1.5 by 0.5 |
| The counter with folded cloths | -2.1, -2.25 | 1.5 by 0.6 |

### Print shop (`press`)

**Trade.** Notices, tickets and the lane's paper set, printed, dried and cut.

**Front.** Stone-grey boards, an ink-blue hip roof with a glazed clerestory, a big window with the press behind it, a case of today's page beside the door, a hand-cart of paper.

**Colours.** Stone `e4ddd2`, ink `2c3344`, one printer's red.

**Stations.** (0, .3) at the press, drawn at (0, .75) facing away from the street; the second (-1.85, .4) at the type cases, facing west.

**Ways.** Door to the counter; past its end to the press; west along the cases to the drying rack.

**There already.** Cabinet with drawers (the cases), shelf, crate, notices, pendant, keys. **New.** Iron hand press with bed, platen and bar, type case with its small boxes, drying rack, cutter, bundles tied with string, clerestory. **Sheet.** One cell: a printed page.

| Piece | x, z | size |
| --- | --- | --- |
| The press | 0, 1.55 | 1.65 by 0.85 |
| The type cases on their frame | -2.75, 0.4 | 0.65 by 1.7 |
| The counter with proofs | 1.9, -0.8 | 1.9 by 0.55 |
| Paper on its shelves | 2.85, 1.3 | 0.5 by 1.7 |
| The rack where sheets dry | -1.9, 2.35 | 1.5 by 0.5 |
| The cutter | 1.6, 2.35 | 0.9 by 0.5 |
| The window table, a poster on it | -2.1, -2.3 | 1.6 by 0.5 |
| Bundles tied to go | 2.5, -2.35 | 0.9 by 0.44 |

### Orchard (`orchard-rows`)

**Trade.** Fruit sorted, weighed, pressed and sold.

**Front.** Pale green lap boards, a green jerkin roof, a lean-to of glass under each window with seedlings in it, a ladder against the wall, apples in crates by the door.

**Colours.** Pale leaf `e7f0cc`, green `4e7a34`, oak; the fruit has the strong colour.

**Stations.** (0, .3) at the sorting table, drawn at (0, .75) facing away from the street; the second (-1.75, 1.4) at the scales.

**Ways.** Door to the counter; west between crates and table to the scales; east behind the counter to the press.

**There already.** Crates, baskets, `veg` and `greens` (apples, potatoes, leeks), plant, soil, leaf, bottles, jars. **New.** Sorting table with lanes, platform scales, cider press, glass lean-to, picking bags. **Sheet.** None.

| Piece | x, z | size |
| --- | --- | --- |
| The sorting table with its lanes | 0, 1.5 | 2 by 0.8 |
| The scales | -1.75, 2.3 | 1.2 by 0.6 |
| Full crates, stacked | -2.8, 0.3 | 0.6 by 2 |
| The cider press | 2.2, 1.9 | 1 by 0.9 |
| The counter: juice, jam, a bowl of pears | 1.8, -0.5 | 0.7 by 1.5 |
| Seedlings under the glass | -2.1, -2.25 | 1.6 by 0.6 |
| More of them, and cans | 2.1, -2.25 | 1.6 by 0.6 |
| Ladder, hooks and picking bags | 2.97, 0.3 | 0.25 by 1.2 |

### Kiln market (`kiln-market`)

**Trade.** Pots thrown, glazed, fired and sold.

**Front.** Clay-coloured plaster, a rust gable with the kiln's brick stack through it, a round-headed shop window, tiles of every glaze round the door, tall jars beside the path.

**Colours.** Clay `e7c3a4`, rust `8d4b2c`; glazes in sea green and cobalt.

**Stations.** (0, .3) at the kiln's mouth, drawn at (.35, .3) facing east; the second (-1.6, 1.75) at the wheel, facing the street.

**Ways.** Door to the market table on the right; between wheel and kiln to both stations; behind the kiln to clay and wood. The kiln's upper half and stack are `roof_`, as the bakery's oven breast is.

**There already.** The oven's brick, ember, fire light, gable, shelf, sack, pots on the lathe. **New.** Round kiln with its peephole and door, wheel, glaze tiles, drying boards. **Sheet.** One cell: glazed tile.

| Piece | x, z | size |
| --- | --- | --- |
| The kiln | 1.4, 0.6 | 1.4 by 1.5 |
| The potter's wheel | -1.6, 0.9 | 0.7 by 0.7 |
| Pots to dry and pots to sell | -2.9, 0.2 | 0.36 by 2.6 |
| Glazes and brushes | -1.5, 2.4 | 2.2 by 0.38 |
| Clay, wood for the fire | 1.76, 2.36 | 1.8 by 0.44 |
| The market table | 2.2, -2 | 1.5 by 0.8 |
| The window shelf | -2.1, -2.36 | 1.6 by 0.4 |
