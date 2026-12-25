# Objects for homes

Sixty pieces for build mode, authored in Sculta. The graded ones lead the **Pieces** shelf, the rest lead **Furnish**.

- Sources: `art/sculta/home/*.sculta`. `_kit.sculta` holds the materials and small helpers and is put before each one.
- Models: `public/models/props/home/*.glb`, all made by `npm run model:home` (or `node scripts/build-home-objects.mjs bed-fine`
  for some of them; `--png=DIR` draws them too). Never edit a GLB: change the source and build again.
- Shelf: `game/core/Building/HomeShelf.cs`. The game's copies come from `game/tools/sync-models.sh`.

## Grades

Bed, sofa, chair, table, stove, fridge, sink, bath, desk, television and lamp each come plain, good and fine. Plain is pine and
one flat colour, good is oak with turned or shaped parts, fine is walnut, brass and marble in a shape of its own.

`ShelfEntry.Grade` is 0, 1 or 2, and `HomePurse.Grade` is the better of that and what the household has bettered from the
purse. So a fine bed off the shelf rests people as a bettered one does, costs the same daily care, and counts as a
"Good things" or "Fine things" reason in the room's score. Prices keep to what bettering costs.

## Where small things stand

A piece with `Mount = "top"` (jars, a pile of books, a jug of flowers) takes no floor. It stands on the table, desk or dresser
under its middle (`Catalog.TopUnder`, from `ShelfEntry.Top` and `HomeShelf.TOPS`), or on the floor. If the table is moved, it
drops to the floor where it was. `Hang` sets the height of a wall piece's middle (curtains, the clock).

## Things to do

| Piece | Fixture | Offers | Clip |
| --- | --- | --- | --- |
| Record player | radio | Listen, Dance | listen, dance |
| Wall shelf | bookcase | Read and the bookcase's others | read |
| Easel | easel | Paint a picture, Admire | craft: the painting craft, on their feet |
| Chess table | chess | Think over a chess game | admire |
| Telescope | telescope | Look through the telescope | admire |
| Guitar | guitar | Play guitar | strum |
| Exercise mat | mat | Exercise | exercise |

Painting and exercise are the crafts of the same name (`Crafts`), done here instead of at a desk or by a bed, and playing the
guitar practises music. Chess and the telescope only give fun, as a picture does.

A home chair whose front is against a table is got onto from the side. `SimObject.Front` then holds the way it faces, so the
sitter faces the table.

## Cost

Each model is 500 to 6,000 triangles in up to ten materials. `HomeCopies` makes one copy per model and finish with the colours in
its corners. Past 12 m only that copy is drawn (one draw, two for a lit lamp, with the bevels and round edges taken down to about half the triangles), and near by it is the copy that
throws the shadow.

## Naming

Swatches recolour by material name: `*_wood` for wood and paint, `*_cloth` and `*shade` for fabric. Use another name (`white_cotton`,
`sage_enamel`) for what must keep its colour.

## The landing rail

`HouseholdView.LandingRail` stands `stair-rail` bays and `stair-post` newels round the hole over Ash House's stair, leaving out
the side people step off at and any side along a wall. It is one mesh of two materials, drawn within 24 m.
