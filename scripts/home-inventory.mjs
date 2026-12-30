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
const children = new Set(lane.nodes.filter(n=>houses.test(n.name)).flatMap(n => n.children ?? []));
function parts(n) {
  return [n, ...(n.children ?? []).flatMap(i => parts(lane.nodes[i]))];
}
for (const [i,n] of lane.nodes.entries()) {
  const house = n.name.match(houses)?.[1];
  if (!house || n.name.startsWith("orchard-rows") || children.has(i) || /^ash_(plant|table)/.test(n.name)) continue;
  const name = n.name.replace(houses,'').replace(/^house_/,'')
    .replace(/\.\d{3}$/,'').replace(/_\d+(?=_|$)/g,'');
  const nodes = parts(n);
  if (n.name === 'ash-desk') add('lane/desk chair', house, measure(lane,nodes.filter(p=>p.name.startsWith('chair_'))));
  const stats = measure(lane,nodes.filter(p=>!p.name.startsWith('chair_')));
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
model('door','ash (bath)');
for (const stem of ['home/stair-post','home/stair-rail']) model(stem,'ash (per module)');
for (const stem of ['bedroom/double-bed','bedroom/bookcase','study/bookshelf','home/bed-good','home/sofa-good','home/fridge-good','home/desk-good','home/bath-good','kitchen/dishwasher']) model(stem,'catalog only');
console.log('# Seven lane homes\n\nFresh layout including comforts and loft. Counts are instances, not time on screen. Lane rows count named assemblies or loose parts of cinder-lane.glb, grouped by cost. For example each wall glass is one window pane. Kit comes from src/building/assets, props from public/models/props. Costs precede batching and LOD. Catalog alternatives are candidates for inspection, with no placement implied.\n\nSource | Triangles | Materials | Count | Locations\n---|---:|---:|---:|---');
for (const [key,places] of [...rows].sort((a,b)=>b[1].length-a[1].length || a[0].localeCompare(b[0]))) {
  const counts = [...new Set(places)].map(h=>[h,places.filter(x=>x===h).length]);
  console.log(key+' | '+(places[0].includes('(') || places[0]==='catalog only' ? '—' : places.length)+' | '+counts.map(([h,n])=>h+(n>1?' × '+n:'')).join(', '));
}
console.log('runtime straight stair (HouseholdView.StairMesh, 14 treads and risers) | 336 | 2 | 1 | ash');
