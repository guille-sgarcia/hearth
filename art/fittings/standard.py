"""Repository-wide model checks. No editor or third-party Python packages needed."""
import json
import math
import os
import struct
import subprocess
from pathlib import Path

from kit import ROOT, cross

HERE = Path(__file__).resolve().parent
LEGACY = 'art/fittings/legacy.json'
# Near triangles, materials, minimum fraction of corners with blended normals.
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


def legacy_names(base=None):
    names = json.loads((ROOT/LEGACY).read_text())
    require(names == sorted(set(names)), 'legacy.json must be sorted and unique')
    if base and base.strip('0'):
        try:
            prior = set(json.loads(git('show',base+':'+LEGACY)))
        except subprocess.CalledProcessError:
            # First adoption on a branch which did not yet have the standard.
            prior = set(git('ls-tree','-r','--name-only',base).splitlines())
        require(not set(names)-prior, f'legacy list grew: {sorted(set(names)-prior)}')
    return set(names)


def section(data,doc,offset,index):
    a = doc['accessors'][index]
    v = doc['bufferViews'][a['bufferView']]
    fmt = '<'+{'VEC3':'3','VEC4':'4','SCALAR':'1'}[a['type']]+{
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


def inspect(path, contract):
    data = Path(path).read_bytes()
    magic,version,total,n,kind = struct.unpack_from('<4s4I', data)
    require((magic,version,total,kind)==(b'glTF',2,len(data),0x4e4f534a),'invalid GLB header')
    doc = json.loads(data[20:20+n])
    size = contract['class']
    low,high,cap,bevel = LIMITS[size]
    mats = doc['materials']
    require(1<=len(mats)<=cap, f'{len(mats)} materials, limit {cap}')
    require(all(m.get('name','').strip() for m in mats),'name every material')
    require(all(not img.get('uri') and 'bufferView' in img for img in doc.get('images',[])), 'embed images')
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
        require(node.get('name','').strip(),'name every node')
        require(not any(k in node for k in ('matrix','rotation','scale')), 'apply rotation and scale before export')
        origin = tuple(a+b for a,b in zip(parent,node.get('translation',[0,0,0])))
        for child in node.get('children',[]): visit(child,origin)
        if 'mesh' not in node: return
        meshes.add(node['mesh'])
        for prim in doc['meshes'][node['mesh']]['primitives']:
            require(prim.get('mode',4)==4,'triangulate before export')
            used.add(prim['material'])
            attr = prim['attributes']
            pos = [tuple(a+b for a,b in zip(v,origin)) for v in read(attr['POSITION'])]
            require(all(math.isfinite(x) for v in pos for x in v),'non-finite position')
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
            for k in range(0,len(ids),3):
                tri=ids[k:k+3]
                a,b,c=(pos[i] for i in tri)
                normal=cross(sub(b,a),sub(c,a))
                area=length(normal)
                if area<1e-11: continue
                count+=1
                for i in tri:
                    dot=sum(x*y for x,y in zip(normal,normals[i]))/area
                    corners+=1
                    softened+=.1<dot<.999
                if mat.get('alphaMode','OPAQUE')=='OPAQUE' and abs(normal[1])>1e-9:
                    faces.append((a,b,c,normal[1]))
    for i in doc['scenes'][doc.get('scene',0)]['nodes']: visit(i,(0,0,0))
    require(low<=count<=high, f'{count} non-degenerate triangles, expected {low}–{high}')
    require(corners and softened/corners>=bevel, 'too few softened corners, check bevels and normals')
    require(len(colors)>1 or doc.get('textures'),'single flat colour')
    require(used==set(range(len(mats))) and len(meshes)==len(doc['meshes']) and len(nodes)==len(doc['nodes']),
            'unused materials, meshes or nodes')
    require(unused<=len(points)*.02, 'more than 2% unused vertices')
    require(len(data)<high*275+2_000_000,'excessive file weight')
    lo,hi = list(map(min,zip(*points))),list(map(max,zip(*points)))
    require(contract.get('contacts'),'supply contact points')
    for name,p in contract['contacts'].items():
        require(name.strip() and len(p)==3 and all(lo[i]-.025<=c<=hi[i]+.025 for i,c in enumerate(p)),
                f'{name} contact outside bounds')
    if 'floor' in contract['contacts']:
        require(abs(lo[1])<.006 and abs(contract['contacts']['floor'][1])<.006,'foot is off the floor')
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
    require(solid and broken<=max(1,solid*.1),f'open top or bottom in {broken} sampled columns')
    far=contract.get('far')
    if far=='HomeCopies':
        stem=contract.get('stem','')
        require(stem and (stem.startswith('home/') or '"'+stem+'"' in (ROOT/'game/src/Build/HomeCopies.cs').read_text()),'register the stem in HomeCopies.Has')
        require(str(path).endswith('/'+stem+'.glb'),'stem does not match model')
    else:
        require(far and (ROOT/far).is_file() and str(far).endswith('.cs') and
                any(k in (ROOT/far).read_text() for k in ('VisibilityRangeEnd','GenerateLods','LodBias','HomeCopies.Add')),
                'point far at the runtime LOD implementation')
    return f'{count} triangles, {len(mats)} materials, {softened/corners:.1%} softened corners'


def check_all(base=None):
    paths=models()
    legacy=legacy_names(base)
    require(not legacy-paths,f'delete retired names from legacy.json: {sorted(legacy-paths)}')
    errors=[]
    for name in sorted(paths-legacy):
        try:
            contract=json.loads((ROOT/name).with_suffix('.model.json').read_text())
            require((ROOT/contract['source']).is_file(),'source missing')
            print(name,inspect(ROOT/name,contract))
        except (OSError, ValueError, IndexError, KeyError, TypeError, struct.error) as exc:
            errors.append(f'{name}: {exc}')
    require(not errors,'\n'.join(errors))
    print(f'{len(paths)-len(legacy)} reviewed, {len(legacy)} legacy')
