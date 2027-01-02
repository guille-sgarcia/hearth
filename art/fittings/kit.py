"""Small deterministic glTF writer for Hearth fittings. Metres, +Y up, +Z front."""
import json
import struct
import zlib
from math import cos, sin, tau, sqrt
from pathlib import Path
from paint import extras as swatch_word

ROOT = Path(__file__).resolve().parents[2]


def unit(p):
    length = sqrt(sum(a*a for a in p))
    return tuple(a / length for a in p)


def cross(a, b):
    return tuple(a[i-2]*b[i-1] - a[i-1]*b[i-2] for i in range(3))


def tile(kind):
    """Seamless relief. Grain runs along U. A tile spans half a metre."""
    def chunk(name, data):
        return struct.pack('>I', len(data)) + name + data + struct.pack('>I', zlib.crc32(name+data))

    def pixel(x, y):
        if callable(kind): return kind(x,y)
        u, v = tau*x/128, tau*y/128
        if kind == 'heartwood':
            grain = 32*v+1.8*sin(u+2*sin(v))+.7*cos(3*u+7*v)
            light = int(8*cos(grain)+6*sin(8*v+sin(u))+3*sin(51*v))
            return bytes((163+light,102+light,65+light))
        if kind == 'quilt':
            # The same UVs travel over the sleeper in DuvetView.
            col = 'ba5e46'
            if 81<=y<=111:
                col = '62908a' if 88<=y<=106 else 'ebc388'
                if y in (84,86,107,109):
                    col = '763d34'
                if 90<=y<=104 and abs((x%32)-16)+abs(y-97)*2 in (12,13,14):
                    col = 'f5d79d'
            return bytes.fromhex(col)
        if kind == 'linen':
            return bytes((128+int(20*sin(53*u)), 128+int(20*cos(53*v)), 253))
        grain = 32*v+1.8*sin(u+2*sin(v))+.7*cos(3*u+7*v)
        return bytes((128+int(3*cos(u)), 128+int(16*cos(grain)+8*sin(51*v)), 254))
    raw = b''.join(b'\0'+b''.join(pixel(x,y) for x in range(128)) for y in range(128))
    return (b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('>IIBBBBB',128,128,8,2,0,0,0))
            + chunk(b'IDAT',zlib.compress(raw,9))+chunk(b'IEND',b''))


class Piece:
    def __init__(self, name, sideways=False):
        self.name = name
        self.sideways = sideways
        self.groups = {name: {}}
        self.pivots = {name: (0,0,0)}
        self.materials = {}
        self.base_colors = {}
        self.atlases = {}
        self.diffuse = {}
        self.parts = {}
        self.group = self.groups[name]

    def material(self, name, roughness, metal=0, opacity=1, relief=None, base=None):
        if base: self.base_colors[name] = tuple((v/255)**2.2 for v in bytes.fromhex(base))
        self.materials[name] = (roughness,metal,opacity,relief)
        return name

    def part(self, m, word):
        """What a swatch does with m: wood, cloth, body or none (paint.py, where the usual materials are listed)."""
        self.parts[m] = word

    def first(self, m):
        """Make m its mesh's first surface, its corners white: Godot's importer drops the corner colours there, so
        this has to be a material whose base colour or tile says it all. Call it when all of m is built."""
        for name, group in self.groups.items():
            if m in group:
                vertices, indices = group.pop(m)
                self.groups[name] = {m: ([(*v[:3], (1, 1, 1)) for v in vertices], indices), **group}
                if self.group is group: self.group = self.groups[name]

    def base_of(self, m):
        """The base colour of m, linear."""
        return self.base_colors.get(m, (1, 1, 1))

    def set_base(self, m, rgb):
        self.base_colors[m] = rgb

    def settle(self, lead=None):
        """Begin every mesh with a surface that can do without corner colours, since the importer drops them there.

        Where the piece has not chosen one (Piece.first), take the surface whose shading strays least from its middle
        tone, counted over its share of the faces, and put that tone in its base colour: the rest keep their paint.
        (One of several colours, a stack of towels, is taken last, however small: 8 levels of 255 is the line.)
        lead names the surface instead, where the faintest paint is what shows: the pleats of a lampshade.
        """
        def strays(m):
            base, tones, total = self.base_of(m), [], 0
            for group in self.groups.values():
                vertices, indices = group.get(m, ((), ()))
                for at in zip(*[iter(indices)]*3):
                    a, b, c = (vertices[i][0] for i in at)
                    face = cross([q-p for p, q in zip(a, b)], [q-p for p, q in zip(a, c)])
                    area = sqrt(sum(f*f for f in face))/2
                    tones.append((area, [base[k]*sum(vertices[i][3][k] for i in at)/3 for k in range(3)]))
                    total += area
            middle = tuple(sum(area*tone[k] for area, tone in tones)/total for k in range(3))
            strayed = sum(area*(tone[k]**(1/2.2)-middle[k]**(1/2.2))**2 for area, tone in tones for k in range(3))/3
            return (strayed/total > (8/255)**2, strayed), middle

        for name in list(self.groups):
            painted = {m for group in self.groups.values() for m in list(group)[1:]}
            now = next(iter(self.groups[name]))
            if now in painted or all(min(v[3]) > .98 for v in self.groups[name][now][0]):
                continue
            ((many, _), middle), m = min(((strays(m), m) for m in ([lead] if lead in self.groups[name] else self.groups[name])), key=lambda found: found[0][0])
            if many and m != lead:
                raise ValueError(f'{self.name}: no surface of {name} is near one tone, give it one (Piece.first) or name the lead')
            self.set_base(m, middle)
            self.first(m)

    def hinge(self, name, pivot):
        self.group = self.groups[name] = {}
        self.pivots[name] = pivot

    def fixed(self):
        """Back to what does not move."""
        self.group = self.groups[self.name]

    def grid(self, mat, color, rows, reverse=False):
        vertices, indices = self.group.setdefault(mat, ([],[]))
        rgb = tuple((v/255)**2.2 for v in bytes.fromhex(color))
        if mat in self.base_colors:
            rgb = tuple(min(1,v/b) if b else 0 for v,b in zip(rgb,self.base_colors[mat]))
        # Put the mid-tone in the diffuse tile. Preserve the dark reveals in vertex paint.
        if self.materials[mat][-1] == 'oak':
            rgb = tuple(min(1.,(v/163)**2.2) for v in [bytes.fromhex(color)[0]]*3)
        start = len(vertices)
        for j,row in enumerate(rows):
            width = len(row)
            for i,(p,n,uv,shade) in enumerate(row):
                vertices.append((p,n,uv,tuple(min(1,c*shade) for c in rgb)))
                if i and j:
                    d = start+j*width+i
                    a,b,c = d-width-1,d-width,d-1
                    indices.extend((a,c,b,b,c,d) if reverse else (a,b,c,b,d,c))

    def box(self, m, color, x,y,z, w,h,d, r=0, angle=0, warp=None, upright=False):
        half = [w/2,h/2,d/2]
        r = min(r,min(half)*.98)
        def rotate(p):
            a,b,c = p
            return a*cos(angle)-b*sin(angle), b*cos(angle)+a*sin(angle), c
        for axis in range(3):
            u,v = (axis+1)%3,(axis+2)%3
            def cuts(k):
                t = half[k]
                return [-t,-t+r,t-r,t] if r else [-t,t]
            for sign in [-1,1]:
                def point(a,b):
                    p = [0]*3
                    p[axis],p[u],p[v] = sign*half[axis],a,b
                    n = [0]*3
                    n[axis] = sign
                    if r:
                        q = [max(-t+r,min(t-r,c)) for c,t in zip(p,half)]
                        n = unit([c-e for c,e in zip(p,q)])
                        p = [e+r*f for e,f in zip(q,n)]
                    uv = (a,b) if half[u]>=half[v] else (b,a)
                    if upright and axis == 2:
                        uv = (b,a)
                    shade = .88+.12*(p[1]/h+.5)
                    if warp:
                        p,shade = warp(*p)
                    a1,b1,c1 = rotate(p)
                    return ((x+a1,y+b1,z+c1),rotate(n),tuple(t*2 for t in uv),shade)
                self.grid(m,color,[[point(a,b) for a in cuts(u)] for b in cuts(v)],sign<0)

    def turn(self,m,color,x,y,z,profile,count=32,vertical=False):
        # Profile runs from rear to front on the outside, then back along the bore.
        for (a,b),(c,d) in zip(profile,profile[1:]):
            def ring(radius,depth):
                result = []
                for i in range(count+1):
                    t = i*tau/count
                    def orient(r,h):
                        return (r*cos(t),h,-r*sin(t)) if vertical else (r*cos(t),r*sin(t),h)
                    p = orient(radius,depth)
                    result.append(((x+p[0],y+p[1],z+p[2]),unit(orient(d-b,a-c)),(i/count,depth*2),1))
                return result
            self.grid(m,color,[ring(a,b),ring(c,d)])

    def disc(self,m,color,x,y,z,r,depth,count=16,vertical=False):
        self.turn(m,color,x,y,z,[(0,0),(r,0),(r,depth),(0,depth)],count,vertical)

    def tube(self,m,color,path,r=.009,count=8):
        rows = []
        axis = (0,0,1)
        for i,p in enumerate(path):
            t = unit([b-a for a,b in zip(path[max(0,i-1)],path[min(i+1,len(path)-1)])])
            if abs(sum(a*b for a,b in zip(t,axis)))>.999:
                axis = (1,0,0)
            u = unit(cross(axis,t))
            axis = cross(t,u)
            row = []
            for j in range(count+1):
                a = tau*j/count
                n = [b*cos(a)+c*sin(a) for b,c in zip(u,axis)]
                row.append(([v+r*f for v,f in zip(p,n)],n,(j/count,i),1))
            rows.append(row)
        self.grid(m,color,rows)

    def save(self, path, extras, model_class="furniture", lead=None):
        self.settle(lead)
        data = bytearray()
        g = dict(asset=dict(version='2.0',generator='Hearth fittings'),scene=0,
                 scenes=[dict(nodes=[])],nodes=[],meshes=[],materials=[],accessors=[],bufferViews=[])
        def view(raw):
            start = len(data)
            data.extend(raw)
            data.extend(bytes(-len(data)%4))
            g['bufferViews'].append(dict(buffer=0,byteOffset=start,byteLength=len(raw)))
            return len(g['bufferViews'])-1
        def accessor(values,size):
            fmt = 'H' if size==1 else 'f'
            raw = struct.pack('<'+str(len(values)*size)+fmt,*(c for row in values for c in row))
            desc = dict(bufferView=view(raw),componentType=5123 if size==1 else 5126,
                        count=len(values),type='SCALAR' if size==1 else 'VEC'+str(size))
            if size==3:
                desc.update(min=list(map(min,zip(*values))),max=list(map(max,zip(*values))))
            g['accessors'].append(desc)
            return len(g['accessors'])-1
        textures = {}
        for name,(rough,metal,alpha,kind) in self.materials.items():
            mat = dict(name=name,pbrMetallicRoughness=dict(baseColorFactor=[*self.base_colors.get(name,(1,1,1)),alpha],
                       metallicFactor=metal,roughnessFactor=rough),**swatch_word(name,self.parts,model_class))
            if alpha<1:
                mat.update(alphaMode='BLEND',doubleSided=True)
            if kind:
                if kind not in textures:
                    textures[kind] = len(textures)
                    g.setdefault('images',[]).append(dict(bufferView=view(tile(kind)),mimeType='image/png',name=kind))
                    g.setdefault('textures',[]).append(dict(source=textures[kind]))
                mat['normalTexture'] = dict(index=textures[kind])
            if name in self.diffuse:
                index = len(textures)
                textures[name] = index
                g.setdefault('images',[]).append(dict(bufferView=view(self.diffuse[name]),mimeType='image/png',name=name))
                g.setdefault('textures',[]).append(dict(source=index))
                mat['pbrMetallicRoughness']['baseColorTexture'] = dict(index=index)
            if name == 'clay' or kind == 'oak':
                paint = 'quilt' if name == 'clay' else 'heartwood'
                index = len(textures)
                textures[paint] = index
                g['images'].append(dict(bufferView=view(tile(paint)),mimeType='image/png',name=paint))
                g['textures'].append(dict(source=index))
                mat['pbrMetallicRoughness']['baseColorTexture'] = dict(index=index)
            if name in self.atlases:
                index = len(textures)
                textures[name] = index
                g.setdefault('images', []).append(dict(bufferView=view(self.atlases[name]),mimeType='image/png',name=name))
                g.setdefault('textures', []).append(dict(source=index))
                mat['pbrMetallicRoughness']['baseColorTexture'] = dict(index=index)
            g['materials'].append(mat)
        def orient(p):
            return (p[2],p[1],-p[0]) if self.sideways else p
        total = 0
        for name,group in self.groups.items():
            pivot = self.pivots[name]
            primitives = []
            for material,(vertices,indices) in group.items():
                pos,norm,uv,color = zip(*vertices)
                xyz = [orient(tuple(a-b for a,b in zip(p,pivot))) for p in pos]
                attributes = dict(POSITION=accessor(xyz,3),NORMAL=accessor(list(map(orient,norm)),3),
                                  TEXCOORD_0=accessor(uv,2),COLOR_0=accessor(color,3))
                primitives.append(dict(attributes=attributes,indices=accessor([(i,) for i in indices],1),
                                       material=list(self.materials).index(material)))
                total += len(indices)//3
            g['scenes'][0]['nodes'].append(len(g['nodes']))
            g['nodes'].append(dict(name=name,mesh=len(g['meshes']),translation=orient(pivot),extras=extras if name==self.name else {}))
            g['meshes'].append(dict(primitives=primitives))
        from standard import LIMITS
        minimum,maximum,cap,_ = LIMITS[model_class]
        if not minimum<=total<=maximum or len(self.materials)>cap:
            raise ValueError((path,total,len(self.materials)))
        g['buffers'] = [dict(byteLength=len(data))]
        meta = json.dumps(g,separators=(',',':')).encode()
        meta += b' '*(-len(meta)%4)
        (ROOT/path).write_bytes(struct.pack('<4s4I',b'glTF',2,28+len(meta)+len(data),len(meta),0x4e4f534a)
                                +meta+struct.pack('<I4s',len(data),b'BIN\0')+data)
        print(path,total,len(self.materials),len(textures))
