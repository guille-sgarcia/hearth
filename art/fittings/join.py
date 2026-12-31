"""One-time static sibling merge for the Blender room sets at 36eec74f."""
import json
import re
import struct
from collections import defaultdict

from standard import ROOT, legacy_names, require, section

# Pivots stay in place. Also keep the mesh selected by HeldProps and loose moving leaves.
SEPARATE = re.compile(r'(^|[._-])(lid|wheel|blade|drum|pendulum|hinge|drawer|door|rotor)([._-]|$)|^place-setting\.plate$')


def cabinet_part(name):
    # The Marlow cabinets export each panel, rail and handle in cabinet space.
    match = re.match(r'((?:sideboard|hutch)\.(?:base-|glass-)?(?:door-[lr01]|drawer(?:-\d)?))-', name)
    if match:
        return match[1]
    glass = re.fullmatch(r'hutch\.(?:pane|muntin-h|muntin-v)-([01])', name)
    if glass:
        return 'hutch.glass-door-'+glass[1]


def rotate(v, quaternion):
    x,y,z,w = quaternion
    a,b,c = v
    u,v,t = 2*(y*c-z*b), 2*(z*a-x*c), 2*(x*b-y*a)
    return a+w*u+y*t-z*v, b+w*v+z*u-x*t, c+w*t+x*v-y*u


def finish_hutch(batches, materials):
    # The back faces the bedroom when the partition drops. Reuse the two
    # existing wood surfaces, leaving the painted china recess intact.
    from kit import Piece
    back = Piece('HutchBack')
    oak = back.material('Oak', .5)
    walnut = back.material('Walnut', .48)
    back.box(walnut, 'ffffff', 0, 1.37, -.203, 1.04, 1.1, .018, .003)
    for y, height, width in ((.44,.64,1.13), (1.074,.46,.99), (1.61,.52,.99)):
        for sign in (-1,1):
            cx = sign * width / 4
            for edge in (-1,1):
                back.box(oak, 'ffffff', cx + edge*(width/4-.025), y, -.215, .038, height, .018, .003)
                back.box(oak, 'ffffff', cx, y+edge*(height/2-.019), -.215, width/2-.088, .038, .018, .003)
    for material, (vertices, indices) in back.group.items():
        index = next(i for i,m in enumerate(materials) if m['name']==material)
        batch = batches[index, ('NORMAL','POSITION','TEXCOORD_0')]
        offset = len(batch['POSITION'])
        for xyz, normal, uv, _ in vertices:
            batch['POSITION'].append(xyz)
            batch['NORMAL'].append(normal)
            batch['TEXCOORD_0'].append(uv)
        batch['indices'].extend((i+offset,) for i in indices)


def join(data):
    size, = struct.unpack_from('<I', data, 12)
    start = 28+size
    src = json.loads(data[20:20+size])
    require(not {'animations','skins','extensions'}.intersection(src) and len(src['scenes']) == 1,
            'expected static room prop')
    out = dict(src, nodes=[], meshes=[], bufferViews=[], accessors=[])
    binary = bytearray()

    def view(blob):
        binary.extend(bytes(-len(binary)%4))
        out['bufferViews'].append(dict(buffer=0, byteOffset=len(binary), byteLength=len(blob)))
        binary.extend(blob)
        return len(out['bufferViews'])-1

    for image in out.get('images', []):
        original = src['bufferViews'][image['bufferView']]
        at = start+original.get('byteOffset',0)
        image['bufferView'] = view(data[at:at+original['byteLength']])

    def accessor(key, rows):
        index = key == 'indices'
        code,kind = ('I',5125) if index and max(rows)[0]>65535 else (
            ('H',5123) if index else ('f',5126))
        width = len(rows[0])
        pack = struct.Struct('<'+str(width)+code).pack
        buf = view(b''.join(pack(*row) for row in rows))
        acc = dict(bufferView=buf, componentType=kind, count=len(rows),
                   type='SCALAR' if index else f'VEC{width}')
        if key == 'POSITION':
            acc.update(min=list(map(min,zip(*rows))), max=list(map(max,zip(*rows))))
        out['accessors'].append(acc)
        return len(out['accessors'])-1

    def mesh(leaves, bake, name=None):
        batches = defaultdict(lambda: defaultdict(list))
        for leaf in leaves:
            shift = leaf.get('translation', (0,0,0))
            rotation = leaf.get('rotation', (0,0,0,1))
            for prim in src['meshes'][leaf['mesh']]['primitives']:
                require(set(prim)=={'attributes','material','indices'}, 'unexpected primitive')
                attrs = prim['attributes']
                require(set(attrs) in ({'POSITION','NORMAL'},{'POSITION','NORMAL','TEXCOORD_0'}), 'attribute')
                batch = batches[prim['material'],tuple(sorted(attrs))]
                offset = len(batch['POSITION'])
                for key,i in attrs.items():
                    rows = section(data,src,start,i)
                    if bake and key != 'TEXCOORD_0':
                        rows = [rotate(row,rotation) for row in rows]
                        if key == 'POSITION':
                            rows = [tuple(x+y for x,y in zip(p,shift)) for p in rows]
                    batch[key].extend(rows)
                batch['indices'].extend((i+offset,) for i, in section(data,src,start,prim['indices']))
        if name == 'hutch-fixed':
            finish_hutch(batches, src['materials'])
        primitives = []
        for (mat,keys),batch in batches.items():
            primitives.append(dict(material=mat, attributes={k:accessor(k,batch[k]) for k in keys},
                                   indices=accessor('indices',batch['indices'])))
        out['meshes'].append(dict(primitives=primitives))
        return len(out['meshes'])-1

    def add(node):
        out['nodes'].append(node)
        return len(out['nodes'])-1

    def visit(i):
        node = src['nodes'][i].copy()
        if 'mesh' in node:
            node['mesh'] = mesh([node],False)
        if 'children' in node:
            keep, groups = [], defaultdict(list)
            for child in node['children']:
                n = src['nodes'][child]
                part = cabinet_part(n['name'])
                if 'mesh' not in n or (not part and SEPARATE.search(n['name'])):
                    keep.append(visit(child))
                else:
                    require(set(n)<=set('name translation rotation extras mesh'.split()),'unexpected transform')
                    groups[part or node['name']+'-fixed'].append(n)
            for name,leaves in groups.items():
                static = dict(name=name,mesh=mesh(leaves,True,name))
                if 'extras' in leaves[0]:
                    require(all(n.get('extras')==leaves[0]['extras'] for n in leaves),'different metadata')
                    static['extras'] = leaves[0]['extras']
                keep.append(add(static))
            node['children'] = keep
        return add(node)

    scene = out['scenes'][0]
    scene['nodes'] = [visit(i) for i in scene['nodes']]
    binary.extend(bytes(-len(binary)%4))
    out['buffers'] = [dict(byteLength=len(binary))]
    meta = json.dumps(out,separators=(',',':')).encode()
    meta += b' '*(-len(meta)%4)
    return (struct.pack('<4sIII4s',b'glTF',2,28+len(meta)+len(binary),len(meta),b'JSON')+
            meta+struct.pack('<I4s',len(binary),b'BIN\0')+binary)


if __name__ == '__main__':
    for name in sorted(legacy_names()):
        if not name.startswith(('public/models/props/study/', 'public/models/props/dining/', 'public/models/props/decor/')):
            continue
        path = ROOT/name
        data = path.read_bytes()
        size, = struct.unpack_from('<I',data,12)
        doc = json.loads(data[20:20+size])
        if sum('mesh' in n for n in doc['nodes']) > len(doc['materials']):
            result = join(data)
            path.write_bytes(result)
            print(name)
