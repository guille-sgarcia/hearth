"""Geometry checks on the exported GLBs. Run with python3 -B art/fittings/check.py."""
import json
import struct
from kit import ROOT


def geometry(path, material=None):
    data = (ROOT / path).read_bytes()
    size = struct.unpack_from('<I', data, 12)[0]
    doc = json.loads(data[20:20+size])

    def values(index):
        acc = doc['accessors'][index]
        view = doc['bufferViews'][acc['bufferView']]
        fmt = '<' + {'VEC3': '3', 'SCALAR': ''}[acc['type']] + {
            5126: 'f', 5125: 'I', 5123: 'H', 5121: 'B'}[acc['componentType']]
        start = 28 + size + view.get('byteOffset', 0) + acc.get('byteOffset', 0)
        stride = view.get('byteStride', struct.calcsize(fmt))
        return [struct.unpack_from(fmt, data, start+i*stride) for i in range(acc['count'])]

    triangles = []
    for node in doc['nodes']:
        if 'mesh' not in node:
            continue
        assert not any(k in node for k in ('scale', 'rotation', 'matrix', 'children'))
        origin = node.get('translation', [0]*3)
        for prim in doc['meshes'][node['mesh']]['primitives']:
            if material and doc['materials'][prim['material']]['name'] != material:
                continue
            if doc['materials'][prim['material']].get('alphaMode') == 'BLEND':
                continue
            points = [tuple(u+v for u,v in zip(p, origin)) for p in values(prim['attributes']['POSITION'])]
            ids = [a[0] for a in values(prim['indices'])] if 'indices' in prim else list(range(len(points)))
            assert len(ids)%3 == 0
            triangles.extend(tuple(points[k] for k in ids[i:i+3]) for i in range(0,len(ids),3))
    return triangles


def hits(triangles, x, z):
    for a,b,c in triangles:
        u,v = b[0]-a[0], b[2]-a[2]
        r,s = c[0]-a[0], c[2]-a[2]
        det = u*s-v*r
        if abs(det)<1e-10:
            continue
        dx,dz = x-a[0],z-a[2]
        p,q = (dx*s-dz*r)/det,(dz*u-dx*v)/det
        if p>=-1e-7 and q>=-1e-7 and p+q<=1.0000001:
            yield a[1]+p*(b[1]-a[1])+q*(c[1]-a[1])


def check(path,width,depth):
    tris = geometry(path)
    low = list(map(min, zip(*(v for t in tris for v in t))))
    high = list(map(max, zip(*(v for t in tris for v in t))))
    assert abs(low[1])<1e-5 and high[0]-low[0]<=width+.001 and high[2]-low[2]<=depth+.001
    for i in range(-4,5):
        for j in range(-4,5):
            x,z = i*width/10,j*depth/10
            column = list(hits(tris,x,z))
            assert column, (path,x,z)
            if 'shower' in path:
                assert any(.06<=y<=.103 for y in column), (x,z,column)
                if abs(x)<=.3 and abs(z)<=.18:
                    assert not any(.11<y<1.98 for y in column), (x,z,column)
    if 'double-bed' in path:
        assert any(.67<y<.69 for y in hits(tris,0,0))
    print(path, 'OK')


if __name__ == '__main__':
    import argparse
    parser = argparse.ArgumentParser()
    parser.add_argument("--all", action="store_true")
    parser.add_argument("--base")
    parser.add_argument("--runtime", action="store_true", help="also compare near and far meshes in Godot")
    args = parser.parse_args()
    errors = []
    if args.all:
        from standard import check_all
        errors.extend(check_all(args.base))
    for path,w,d in [('src/building/assets/tub.glb',1.7,.82),
                     ('src/building/assets/shower.glb',1,.92),
                     ('src/building/assets/washer.glb',.68,.64),
                     ('src/building/assets/bookcase.glb',.36,.92),
                     ('public/models/props/bedroom/double-bed.glb',1.74,2.17)]:
        try:
            check(path,w,d)
        except (AssertionError,OSError,ValueError,IndexError,KeyError,TypeError,struct.error) as exc:
            errors.append(f'{path}: geometry check failed {exc}')
    if args.runtime:
        from audit import audit
        audit()
    if errors:
        raise SystemExit('\n'.join(errors))
