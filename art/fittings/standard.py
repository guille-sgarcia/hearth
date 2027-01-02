"""Repository-wide model checks. No editor or third-party Python packages needed."""
import json
import math
import re
import struct
import subprocess
from pathlib import Path

from kit import ROOT, cross
from paint import UNPAINTED, WORDS

HERE = Path(__file__).resolve().parent
LEGACY = 'art/fittings/legacy.json'
LOST = 'art/fittings/colours-lost.json'
# Near triangles, materials, minimum fraction of corners along curved or bevelled edges.
LIMITS = {'accessory': (120, 3000, 3, .025), 'held': (300, 4500, 4, .025),
          'garden': (240, 6500, 5, .015), 'street': (500, 9000, 5, .025),
          'furniture': (3000, 12000, 6, .025), 'vehicle': (4000, 24000, 8, .02),
          'building': (3000, 60000, 12, .01)}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def git(*args):
    return subprocess.check_output(['git',*args], cwd=ROOT, text=True)


def models():
    return set(git('ls-files','-z','--cached','--others','--exclude-standard','*.glb').split('\0'))-{''}


def legacy_names(base=None, file=LEGACY):
    names = json.loads((ROOT/file).read_text())
    require(names == sorted(set(names)), f'{Path(file).name} must be sorted and unique')
    if base and base.strip('0'):
        try:
            prior = set(json.loads(git('show',base+':'+file)))
        except subprocess.CalledProcessError:
            # First adoption on a branch which did not yet have the standard.
            prior = set(git('ls-tree','-r','--name-only',base).splitlines())
        require(not set(names)-prior, f'{"legacy" if file == LEGACY else "lost colours"} list grew: {sorted(set(names)-prior)}')
    return set(names)


def section(data,doc,offset,index):
    a = doc['accessors'][index]
    v = doc['bufferViews'][a['bufferView']]
    fmt = '<'+{'VEC2':'2','VEC3':'3','VEC4':'4','SCALAR':'1'}[a['type']]+{
        5126:'f',5125:'I',5123:'H',5121:'B',5120:'b',5122:'h'}[a['componentType']]
    at = offset+v.get('byteOffset',0)+a.get('byteOffset',0)
    step = v.get('byteStride',struct.calcsize(fmt))
    scale = {'b':127,'B':255,'h':32767,'H':65535}.get(fmt[-1],1) if a.get('normalized') else 1
    items = [struct.unpack_from(fmt,data,at+i*step) for i in range(a['count'])]
    return items if scale==1 else [tuple(x/scale for x in row) for row in items]


def sub(a,b):
    return tuple(x-y for x,y in zip(a,b))


def length(v):
    return math.sqrt(sum(x*x for x in v))


def lost_colours(path):
    """The surfaces whose corner colours never reach the game: 'mesh/material' of each.

    Godot 4.7's importer lets a material use corner colours only when an earlier surface of the same mesh had some
    (gltf_document.cpp, _parse_meshes: the flag is asked for before the surface's own colours are read). So the first
    surface with colours shows its base colour alone, unless another mesh uses the same material further on.
    """
    data = Path(path).read_bytes()
    n = struct.unpack_from('<I', data, 12)[0]
    doc = json.loads(data[20:20+n])
    kept, firsts = set(), []
    for mesh in doc.get('meshes', []):
        begun = False
        for prim in mesh['primitives']:
            if begun:
                kept.add(prim.get('material'))
            elif 'COLOR_0' in prim['attributes']:
                begun = True
                firsts.append((mesh, prim))
    # (White corners have nothing to lose.)
    return [f"{mesh.get('name') or 'mesh'}/{doc['materials'][prim['material']].get('name') if 'material' in prim else 'no material'}"
            for mesh, prim in firsts if prim.get('material') not in kept
            and min(min(c[:3]) for c in section(data, doc, 28+n, prim['attributes']['COLOR_0'])) < .98]


def check_colours(paths, base=None):
    errors = []
    try:
        listed = legacy_names(base, LOST)
    except (OSError, ValueError, subprocess.CalledProcessError) as exc:
        errors.append(f'{LOST}: {exc}')
        listed = set(json.loads((ROOT/LOST).read_text()))
    errors.extend(f'{LOST}: retire deleted {name}' for name in sorted(listed-paths))
    for name in sorted(paths):
        try:
            lost = lost_colours(ROOT/name)
        except (OSError, ValueError, IndexError, KeyError, TypeError, struct.error) as exc:
            errors.append(f'{name}: corner colours unreadable: {exc}')
            continue
        if lost and name not in listed:
            errors.append(f'{name}: the game will not show the corner colours of {", ".join(lost)}. Godot\'s importer drops '
                          'them on the first coloured surface of a mesh, which then shows its plain base colour (often white). '
                          'Put a surface of one tone first, that tone as its base colour and its corners white: Piece.first in kit.py')
        elif name in listed and not lost:
            errors.append(f'{LOST}: {name} keeps its colours now, take it off the list')
    return errors


def mesh_budget(doc, contract, materials):
    """Count placements, including instances sharing the same glTF mesh."""
    nodes = doc['nodes']
    moving = contract.get('moving_parts', [])
    require(isinstance(moving, list) and all(isinstance(n, str) and n.strip() for n in moving),
            'moving_parts must list named pivots')
    require(len(moving) == len(set(moving)), 'duplicate moving part')
    def has_mesh(i):
        return 'mesh' in nodes[i] or any(has_mesh(c) for c in nodes[i].get('children', []))
    pivots = {c['target']['node'] for a in doc.get('animations', []) for c in a['channels']
              if 'node' in c['target'] and has_mesh(c['target']['node'])}
    for name in moving:
        ids = [i for i,n in enumerate(nodes) if n.get('name') == name]
        require(len(ids) == 1 and has_mesh(ids[0]), f'unknown or ambiguous moving part {name}')
        pivots.add(ids[0])
    instances = sum('mesh' in n for n in nodes)
    require(instances <= materials + len(pivots),
            f'{instances} mesh nodes exceed {materials} materials + {len(pivots)} moving parts')


def inspect(path, contract):
    faults = []
    def review(ok, message):
        if not ok and message not in faults:
            faults.append(message)

    data = Path(path).read_bytes()
    magic,version,total,n,kind = struct.unpack_from('<4s4I', data)
    require((magic,version,total,kind)==(b'glTF',2,len(data),0x4e4f534a),'invalid GLB header')
    doc = json.loads(data[20:20+n])
    size = contract.get('class')
    review(size in LIMITS, f'unknown size class {size!r}')
    if size not in LIMITS: size = 'furniture'
    low,high,cap,bevel = LIMITS[size]
    mats = doc['materials']
    review(1<=len(mats)<=cap, f'{len(mats)} materials, limit {cap}')
    review(all(m.get('name','').strip() for m in mats),'name every material')
    if size not in UNPAINTED:
        for m in mats:
            part = m.get('extras',{}).get('hearth_paint')
            review(part in WORDS, f'{m.get("name")}: say what a swatch does with it: Piece.part in kit.py')
            review(part in (None,'none') or m.get('pbrMetallicRoughness',{}).get('metallicFactor',1) < .3,
                   f'{m.get("name")} is metal: a swatch must leave it alone')
    review(all(not img.get('uri') and 'bufferView' in img for img in doc.get('images',[])), 'embed images')
    used,meshes,nodes,colors = set(),set(),set(),set()
    points,faces = [],[]
    count = softened = corners = unused = 0
    def read(i):
        return section(data,doc,28+n,i)

    def visit(index,parent):
        nonlocal count,softened,corners,unused
        require(index not in nodes,'duplicate or cyclic node')
        nodes.add(index)
        node = doc['nodes'][index]
        review(node.get('name','').strip(),'name every node')
        review(not any(k in node for k in ('matrix','rotation','scale')), 'apply rotation and scale before export')
        origin = tuple(a+b for a,b in zip(parent,node.get('translation',[0,0,0])))
        for child in node.get('children',[]): visit(child,origin)
        if 'mesh' not in node: return
        meshes.add(node['mesh'])
        for prim in doc['meshes'][node['mesh']]['primitives']:
            require(prim.get('mode',4)==4,'triangulate before export')
            used.add(prim['material'])
            attr = prim['attributes']
            pos = [tuple(a+b for a,b in zip(v,origin)) for v in read(attr['POSITION'])]
            review(all(math.isfinite(x) for v in pos for x in v),'non-finite position')
            points.extend(pos)
            normals = read(attr['NORMAL'])
            require(len(normals)==len(pos) and all(.97<length(v)<1.03 for v in normals),'missing or invalid normals')
            ids = [i[0] for i in read(prim['indices'])] if 'indices' in prim else list(range(len(pos)))
            require(len(ids)%3==0 and ids and min(ids)>=0 and max(ids)<len(pos),'invalid indices')
            unused += len(pos)-len(set(ids))
            if 'COLOR_0' in attr:
                colors.update(tuple(round(c*30) for c in v[:3]) for v in read(attr['COLOR_0']))
            mat = mats[prim['material']]
            pbr = mat.get('pbrMetallicRoughness',{})
            colors.add(tuple(round(c*30) for c in pbr.get('baseColorFactor',[1]*4)[:3]))
            # Match split UV/normal seams by position. A softened edge has two
            # different planes at least 5 degrees apart. Ignore shallow surface ripples.
            edges = {}
            curved = set()
            for k in range(0,len(ids),3):
                tri=ids[k:k+3]
                a,b,c=(pos[i] for i in tri)
                normal=cross(sub(b,a),sub(c,a))
                area=length(normal)
                if area<1e-11: continue
                count+=1
                direction=tuple(v/area for v in normal)
                corners+=3
                for j in range(3):
                    edge=tuple(sorted((pos[tri[j]],pos[tri[(j+1)%3]])))
                    other=edges.setdefault(edge,(direction,k,j))
                    if .1 < sum(x*y for x,y in zip(direction,other[0])) < .996:
                        for offset,start in ((k,j),other[1:]):
                            curved.update((offset+start,offset+(start+1)%3))
                if mat.get('alphaMode','OPAQUE')=='OPAQUE' and abs(normal[1])>1e-9:
                    faces.append((a,b,c,normal[1]))
            softened+=len(curved)
    for i in doc['scenes'][doc.get('scene',0)]['nodes']: visit(i,(0,0,0))
    mesh_budget(doc, contract, len(used))
    review(low<=count<=high, f'{count} non-degenerate triangles, expected {low}–{high}')
    review(corners and softened/corners>=bevel, 'too few softened corners, check bevels and normals')
    review(len(colors)>1 or doc.get('textures'),'single flat colour')
    review(used==set(range(len(mats))) and len(meshes)==len(doc['meshes']) and len(nodes)==len(doc['nodes']),
            'unused materials, meshes or nodes')
    review(unused<=len(points)*.02, 'more than 2% unused vertices')
    review(len(data)<high*275+2_000_000,'excessive file weight')
    lo,hi = list(map(min,zip(*points))),list(map(max,zip(*points)))
    review(contract.get('contacts'),'supply contact points')
    contacts = contract.get('contacts') or {}
    for name,p in contacts.items():
        review(name.strip() and len(p)==3 and all(lo[i]-.025<=c<=hi[i]+.025 for i,c in enumerate(p)),
                f'{name} contact outside bounds')
    if 'floor' in contacts and len(contacts['floor'])==3:
        review(abs(lo[1])<.006 and abs(contract['contacts']['floor'][1])<.006,'foot is off the floor')
    # Require outward faces in both directions on occupied columns. Gaps between legs are allowed.
    solid=broken=0
    for ix in range(7):
        x=lo[0]+(ix+.5)*(hi[0]-lo[0])/7
        for iz in range(7):
            z=lo[2]+(iz+.5)*(hi[2]-lo[2])/7
            signs=set()
            for a,b,c,ny in faces:
                if not min(a[0],b[0],c[0])<=x<=max(a[0],b[0],c[0]): continue
                if not min(a[2],b[2],c[2])<=z<=max(a[2],b[2],c[2]): continue
                u=((x-a[0])*(c[2]-a[2])-(z-a[2])*(c[0]-a[0]))/-ny
                v=((z-a[2])*(b[0]-a[0])-(x-a[0])*(b[2]-a[2]))/-ny
                if u>=-1e-6 and v>=-1e-6 and u+v<=1.000001: signs.add(ny>0)
                if len(signs)==2: break
            solid+=len(signs)==2
            broken+=len(signs)==1
    review(solid and broken<=max(1,solid*.1),f'open top or bottom in {broken} sampled columns')
    far=contract.get('far')
    if far=='levels' and contract.get('class')=='building':
        review(0 < contract.get('maxFarShare',0) <= .5,'declare a coarse triangle share of at most half')
    elif far=='HomeCopies':
        stem=contract.get('stem','')
        source=(ROOT/'game/src/Build/HomeCopies.cs').read_text()
        registry=source.split('public static bool Has(string stem) =>',1)[1].split(';',1)[0]
        review(stem and (stem.startswith('home/') or stem in re.findall(r'"([^"]+)"',registry)),
               'register the stem in HomeCopies.Has')
        review(Path(path).as_posix().endswith('/'+stem+'.glb'),'stem does not match model')
    else:
        review(False,'register a verified distant mesh in HomeCopies')
    require(not faults,'\n'.join(faults))
    return f'{count} triangles, {len(mats)} materials, {softened/corners:.1%} softened corners'


def check_all(base=None):
    paths=models()
    errors=[]
    try:
        legacy=legacy_names(base)
    except (OSError,ValueError,subprocess.CalledProcessError) as exc:
        errors.append(f'{LEGACY}: {exc}')
        legacy=set(json.loads((ROOT/LEGACY).read_text()))
    errors.extend(f'{LEGACY}: retire deleted {name}' for name in sorted(legacy-paths))
    errors.extend(check_colours(paths,base))
    for name in sorted(paths-legacy):
        sidecar=(ROOT/name).with_suffix('.model.json')
        try:
            contract=json.loads(sidecar.read_text()) if sidecar.exists() else {}
            if not sidecar.exists():
                errors.append(f'{name}: missing {sidecar.name}')
            if not (ROOT/contract.get('source','')).is_file():
                errors.append(f'{name}: source missing')
            print(name,inspect(ROOT/name,contract))
        except (OSError,ValueError,IndexError,KeyError,TypeError,AttributeError,struct.error) as exc:
            errors.extend(f'{name}: {line}' for line in str(exc).splitlines())
    if not errors:
        print(f'{len(paths)-len(legacy)} reviewed, {len(legacy)} legacy')
    return errors
