# Room model costs

The [full table](model-costs.csv) counts all 389 grandfathered GLBs at 45e5fdeb. Mesh nodes count placements, including reused geometry. Definitions count unique glTF meshes. Surfaces count primitives across placements before engine batching, culling and shadow passes. The last four columns show the result of the study shelf rebuild and static sibling merge.

## Twenty largest by original mesh placements

Model | Mesh nodes | Materials | Nodes now | Fresh lane / shop entries
---|---:|---:|---:|---
cinder-lane | 1268 | 333 | 1268 | 1 scene / 0
props/study/bookshelf | 627 | 21 | 1 | 0 / 1
ellison-house | 101 | 37 | 101 | 0 / 0
props/study/abacus | 79 | 5 | 1 | 0 / 1
person | 71 | 13 | 71 | per resident / 0
props/study/typewriter | 65 | 5 | 1 | 0 / 1
props/decor/window-box | 62 | 6 | 1 | 0 / 1
props/study/keyboard | 61 | 4 | 2 | 0 / 1
props/dining/hutch | 60 | 9 | 6 | 0 / 1
props/dining/sideboard | 57 | 3 | 6 | 0 / 1
props/dining/centerpiece | 55 | 8 | 1 | 0 / 1
props/study/guitar | 55 | 6 | 3 | 0 / 1
props/study/bookends | 40 | 8 | 7 | 0 / 1
props/study/laptop | 38 | 4 | 3 | 0 / 1
props/study/writing-desk | 38 | 9 | 9 | 0 / 1
shells/reading-room | 36 | 36 | 36 | 1 workplace / 0
parts/boots | 34 | 5 | 34 | per outfit / 0
bicycle | 34 | 5 | 34 | 0 / 0
shells/clinic | 33 | 33 | 33 | 1 workplace / 0
masonry-house | 33 | 23 | 33 | 0 / 0

Counts refer to the initial seven homes on this branch, before purchases. Whole-house sample files are separate from the lane scene. The three furnished living bookshelves use living/bookshelf. Study/bookshelf is a separate shop item.

## Legacy exceptions

Original mesh placements above material count are marked below. Named pivots, wheels, doors, drawers, lids and the held plate retain separate geometry. The city, building kit, person and wardrobe have separate owners and retain their hierarchy. A static merge does not certify a legacy model for the design standard.

Path | Before | Now | Materials now
---|---:|---:|---:
public/models/cinder-lane.glb | 1268 | 1268 | 333
public/models/props/study/bookshelf.glb | 627 | 1 | 3
src/building/assets/ellison-house.glb | 101 | 101 | 37
public/models/props/study/abacus.glb | 79 | 1 | 5
public/models/person.glb | 71 | 71 | 13
public/models/props/study/typewriter.glb | 65 | 1 | 5
public/models/props/decor/window-box.glb | 62 | 1 | 6
public/models/props/study/keyboard.glb | 61 | 2 | 4
public/models/props/dining/hutch.glb | 60 | 6 | 9
public/models/props/dining/sideboard.glb | 57 | 6 | 3
public/models/props/dining/centerpiece.glb | 55 | 1 | 8
public/models/props/study/guitar.glb | 55 | 3 | 6
public/models/props/study/bookends.glb | 40 | 7 | 8
public/models/props/study/laptop.glb | 38 | 3 | 4
public/models/props/study/writing-desk.glb | 38 | 9 | 9
public/models/parts/boots.glb | 34 | 34 | 5
src/building/assets/bicycle.glb | 34 | 34 | 5
src/building/assets/masonry-house.glb | 33 | 33 | 23
src/building/assets/brick-row.glb | 31 | 31 | 23
src/building/assets/timber-house.glb | 30 | 30 | 23
public/models/parts/cargo-shorts.glb | 27 | 27 | 3
public/models/props/study/office-chair.glb | 27 | 6 | 5
public/models/props/dining/bar-cart.glb | 26 | 5 | 10
public/models/props/study/book-stack.glb | 26 | 4 | 7
public/models/props/study/desk-fan.glb | 25 | 5 | 2
src/building/assets/front-door.glb | 23 | 23 | 5
public/models/props/decor/books-stack.glb | 22 | 1 | 9
public/models/props/decor/shoe-rack.glb | 22 | 1 | 6
src/building/assets/window-box.glb | 21 | 21 | 5
public/models/props/study/desk-clock.glb | 20 | 1 | 4
public/models/props/study/filing-cabinet.glb | 20 | 4 | 5
public/models/props/dining/large-table.glb | 19 | 1 | 4
public/models/props/study/computer.glb | 19 | 1 | 6
public/models/props/study/easel.glb | 19 | 1 | 10
public/models/parts/sneakers.glb | 18 | 18 | 9
public/models/props/decor/laundry-basket.glb | 17 | 1 | 5
public/models/props/dining/high-chair.glb | 17 | 1 | 4
public/models/props/decor/coat-rack.glb | 16 | 1 | 4
public/models/props/decor/table-plant.glb | 16 | 1 | 5
public/models/props/dining/dining-chair.glb | 16 | 1 | 2
public/models/props/decor/floor-plant.glb | 15 | 1 | 6
public/models/props/decor/pet-bowl.glb | 15 | 1 | 5
public/models/props/dining/bench.glb | 15 | 1 | 4
public/models/props/dining/chandelier.glb | 15 | 1 | 3
public/models/props/study/dictionary-stand.glb | 15 | 4 | 5
public/models/props/study/music-stand.glb | 15 | 2 | 4
public/models/props/decor/toy-chest.glb | 14 | 2 | 7
public/models/props/dining/host-chair.glb | 14 | 1 | 3
public/models/props/study/globe.glb | 14 | 1 | 3
public/models/props/study/pen-cup.glb | 14 | 7 | 9
public/models/parts/standing-pose.glb | 13 | 13 | 10
public/models/props/decor/ceiling-light.glb | 13 | 1 | 3
public/models/props/dining/counter-stool.glb | 13 | 1 | 4
public/models/props/study/microscope.glb | 13 | 1 | 3
public/models/props/study/pinboard.glb | 13 | 2 | 11
src/building/assets/person.glb | 13 | 13 | 5
public/models/parts/hoodie.glb | 12 | 12 | 6
public/models/props/dining/small-table.glb | 12 | 1 | 3
public/models/props/study/desk-lamp.glb | 12 | 2 | 5
public/models/props/study/telescope.glb | 12 | 2 | 5
public/models/props/decor/hanging-planter.glb | 11 | 1 | 5
public/models/props/study/desk-radio.glb | 11 | 1 | 6
public/models/parts/heels.glb | 10 | 10 | 5
public/models/props/decor/fruit-bowl.glb | 10 | 1 | 6
public/models/props/decor/mantel-clock.glb | 10 | 2 | 4
public/models/props/study/document-tray.glb | 10 | 1 | 6
public/models/props/study/hourglass.glb | 10 | 1 | 3
public/models/props/study/open-book.glb | 10 | 3 | 3
public/models/props/study/speakers.glb | 10 | 2 | 4
public/models/props/decor/sculpture.glb | 9 | 1 | 5
public/models/props/dining/pitcher-set.glb | 9 | 1 | 5
public/models/props/study/monitor.glb | 9 | 1 | 3
public/models/props/study/printer.glb | 9 | 2 | 7
public/models/props/study/trash-bin.glb | 9 | 2 | 3
public/models/props/decor/key-rack.glb | 8 | 1 | 2
public/models/props/dining/tureen.glb | 8 | 2 | 3
public/models/props/study/headphones.glb | 8 | 1 | 4
public/models/parts/skin.glb | 7 | 7 | 4
public/models/props/decor/candle.glb | 7 | 1 | 4
public/models/props/decor/floor-lamp.glb | 7 | 2 | 4
public/models/props/dining/bread-board.glb | 7 | 2 | 5
public/models/props/dining/tapers.glb | 7 | 1 | 4
public/models/parts/blazer.glb | 6 | 6 | 2
public/models/props/decor/wall-sconce.glb | 6 | 1 | 3
public/models/props/decor/watering-can.glb | 6 | 2 | 2
public/models/props/dining/pendant.glb | 6 | 1 | 4
public/models/props/dining/place-setting.glb | 6 | 2 | 5
src/building/assets/porch-light.glb | 6 | 6 | 2
public/models/props/decor/table-lamp.glb | 5 | 1 | 4
public/models/parts/chest.glb | 4 | 4 | 1
public/models/parts/irises.glb | 4 | 4 | 2
public/models/parts/upper-arms.glb | 4 | 4 | 1
public/models/props/decor/hall-mirror.glb | 4 | 1 | 3
public/models/props/decor/photo-frame.glb | 4 | 1 | 3
public/models/parts/cloth-folds.glb | 3 | 3 | 2
public/models/parts/eye-sockets.glb | 3 | 3 | 2
public/models/props/decor/vase.glb | 3 | 1 | 2
public/models/parts/ankles.glb | 2 | 2 | 1
public/models/parts/calves.glb | 2 | 2 | 1
public/models/parts/ears.glb | 2 | 2 | 1
public/models/parts/eyelids.glb | 2 | 2 | 1
public/models/parts/forearms.glb | 2 | 2 | 1
public/models/parts/knees.glb | 2 | 2 | 1
public/models/parts/palms.glb | 2 | 2 | 1
public/models/parts/wrists.glb | 2 | 2 | 1
