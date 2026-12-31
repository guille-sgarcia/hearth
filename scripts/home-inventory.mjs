// Run from the repository root. Count placed meshes, not unused glTF definitions.
import { readFileSync } from 'node:fs';
const read = path => readFileSync(path, 'utf8');
function glb(path) {
  const b = readFileSync(path + '.glb');
  return JSON.parse(b.subarray(20, 20 + b.readUInt32LE(12)));
}
function measure(g, nodes) {
  const materials = new Set();
  let triangles = 0;
  for (const n of nodes) {
    for (const p of g.meshes[n.mesh]?.primitives ?? []) {
      materials.add(p.material);
      triangles += g.accessors[p.indices ?? p.attributes.POSITION].count / 3;
    }
  }
  return [triangles, materials.size];
}
const rows = new Map();
function add(source, house, stats) {
  const key = [source, ...stats].join(' | ');
  if (!rows.has(key)) rows.set(key, []);
  rows.get(key).push(house);
}
const lane = glb('public/models/cinder-lane');
const houses = /^(ash|birch|cedar|maple|willow|moss|orchard)[-_]/;
const children = new Set(lane.nodes.filter(n=>houses.test(n.name) && !n.name.endsWith('-house_seat')).flatMap(n => n.children ?? []));
function parts(n) {
  return [n, ...(n.children ?? []).flatMap(i => parts(lane.nodes[i]))];
}
for (const [i,n] of lane.nodes.entries()) {
  const house = n.name.match(houses)?.[1];
  if (!house || n.name.startsWith("orchard-rows") || children.has(i) || /^ash_(plant|table)/.test(n.name)) continue;
  if (n.name === 'ash-fridge') {
    model('fridge',house);
    continue;
  }
  const name = n.name.replace(houses,'').replace(/^house_/,'')
    .replace(/\.\d{3}$/,'').replace(/_\d+(?=_|$)/g,'');
  // Birch and Cedar wrap the walls in an empty positioning node called seat.
  const nodes = n.name.endsWith('-house_seat') ? [n] : parts(n);
  if (n.name === 'ash-desk') add('lane/desk chair', house, measure(lane,nodes.filter(p=>p.name.startsWith('chair_'))));
  const stats = measure(lane,nodes.filter(p=>!p.name.startsWith('chair_')));
  if (name === 'door') add('runtime door panel mouldings and hinges',house,[504,3]);
  if (/^wall_._glass$/.test(name))
    for (let j=0;j<stats[0]/12;j++) add('runtime sash, catches and sill',house,[288,3]);
  if (stats[0]) add('lane/'+name,house,stats);
}
function model(stem,house) {
  const kit = stem.startsWith('../building/') || !stem.includes('/');
  stem = stem.replace('../building/','');
  const g = glb((kit ? 'src/building/assets/' : 'public/models/props/') + stem);
  add((kit?'kit/':'props/')+stem, house, measure(g,g.nodes));
}
for (const [,stem] of read('game/core/Sim/Town/Builtins.cs').matchAll(/\["ash-.*?\] = \(.*?new\("([^"]+)"/g)) model(stem,'ash');
model('living/plant','ash');
for (const house of ['maple','birch']) model('bathroom/basin-vanity',house);
for (const [,house,stem] of read('game/core/Sim/Town/Furnish.cs').split('public static readonly IReadOnlyList<Piece> SPARES')[0].matchAll(/new\("(\w+)-.*?"([^"]+)\.glb"/g)) model(stem,house);
for (const house of ['birch','willow','moss','orchard']) model('bedroom/desk-chair',house);
model('door','ash');
add('runtime kit door detail','ash',[216,2]);
// Ash's landing has one long side clear of the wall and a short return.
for (let i=0;i<3;i++) model('home/stair-post','ash');
for (let i=0;i<4;i++) model('home/stair-rail','ash');
for (const stem of ['bedroom/double-bed','bedroom/bookcase','study/bookshelf','home/bed-good','home/sofa-good','home/fridge-good','home/desk-good','home/bath-good','kitchen/dishwasher','bathroom/shower-stall','bathroom/soaking-tub','bedroom/cot']) model(stem,'catalog only');
console.log('# Seven lane homes\n\nFresh layout including comforts and loft. One optional bath door is included. Each of seven households can add a cot and the spare beds use bedroom/single-bed (up to two at Ash and three per neighbour). Counts are instances, not time on screen. Lane rows count named assemblies or loose parts of cinder-lane.glb, grouped by cost. For example each wall glass is one window pane. Kit comes from src/building/assets, props from public/models/props. Costs precede batching and LOD. Catalog alternatives are candidates for inspection, with no placement implied.\n\n**Urgent repair completed** — kit/tub had visible gaps around its inner basin. Of 81 vertical probe rays on a 9 × 9 grid inside the central 80% of the envelope, 28 went through, including two complete rows. The repaired basin misses zero. The original shower missed 49 and the new tray misses zero. The sink and toilet miss only at rounded corners. Table, counter, desk, yard bench, grill, washer, dryer, bookcase, fridge and sofa have continuous overhead coverage on this test. This check cannot establish attachment or see every missing side. The original loose dining chair without legs and submerged plant are already replaced in LaneFurniture.Sort.\n\nThe six beds in the lane and its six cupboards deserve attention first by frequency. The graded home furniture is available separately. Inspect bed-good, sofa-good and fridge-good before remodelling, keeping their different sizes and use points in mind. The living bookshelf is already used in three houses. The study bookshelf now uses one mesh, three materials and a shared atlas. No separate laundry washer was found.\n\nSource | Triangles | Materials | Count | Locations\n---|---:|---:|---:|---');
for (const [key,places] of [...rows].sort((a,b)=>b[1].length-a[1].length || a[0].localeCompare(b[0]))) {
  const counts = [...new Set(places)].map(h=>[h,places.filter(x=>x===h).length]);
  console.log(key+' | '+(places[0].includes('(') || places[0]==='catalog only' ? '—' : places.length)+' | '+counts.map(([h,n])=>h+(n>1?' × '+n:'')).join(', '));
}
console.log('runtime straight stair (HouseholdView.StairMesh, 14 treads and risers) | 980 | 4 | 1 | ash');
