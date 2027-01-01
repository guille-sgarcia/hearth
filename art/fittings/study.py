"""The study double-bay shelf. Shared heights, depth and centre line with the old case."""
from math import cos, sin
from random import Random
from kit import Piece, tile

# Eight cloth dyes and stamped gilt or vellum labels on a single 128 px atlas.
DYES = ['2e646e','9c4538','517367','bb8541','803f54','405d83','c46843','777333']


def cloth(x, y):
    # A plain patch for the boards, and thin horizontal rules for cut page edges.
    if y < 10:
        return bytes.fromhex('c2ac88' if x >= 64 and y in (3,6) else 'ffffff')
    slot, col = divmod(x,16)
    base = ['ecf8ff','fff1da','e3fff6','fff6de','fce3eb','ebecff','ffe4cc','eef3e5'][slot]
    if 2 <= col <= 13:
        if y in (12,13,112,113) or slot%2 and y in (18,108):
            base = 'e6bf70'
        if 4 <= col <= 11 and (28+slot*4 <= y <= 50+slot*4):
            base = 'fff9db' if y%5 else 'b1977c'
        if slot%3 == 0 and abs(col-8)*2+abs(y-84) < 7:
            base = 'c6ad7d'
    shade = (1 if 2 < col < 13 else .82) * (.97 if (y+col)%3 else 1)
    return bytes(int(c*shade) for c in bytes.fromhex(base))


def main():
    rng = Random(2183)
    p = Piece('bookshelf')
    wood = p.material('WalnutWood',.54,relief='walnut',base='a36a44')
    books = p.material('Spines',.81)
    p.diffuse[books] = tile(cloth)
    pottery = p.material('Glaze',.31)
    b = p.box
    # Side cheeks finish at 1.82 m. The face of each shelf stays at z=.153.
    b(wood,'593929',0,.96,-.148,.88,1.66,.01)
    for y,w,h,d,col in [(.035,.96,.07,.36,'825035'),(.086,.934,.032,.338,'aa6e47'),
                        (1.748,.928,.033,.324,'573826'),(1.774,.95,.035,.342,'925a38'),
                        (1.805,.98,.03,.37,'ad744c')]:
        b(wood,col,0,y,0,w,h,d,.006)
    for x in [-.448,0,.448]:
        b(wood,'915b3e',x,.93,0,.024,1.78,.32,.004)
        b(wood,'b07a54',x,.917,.162,.032,1.665,.012,.003)
        for y in [.149,1.69]:
            b(wood,'9c603f',x,y,.161,.043,.076,.028,.005)
    for y in [.5,.93,1.36]:
        b(wood,'aa724f',0,y,0,.89,.018,.306,.003)
        b(wood,'704633',0,y-.014,.145,.89,.013,.016,.002)

    def volume(x,base,z,w,h,slot,angle):
        # Vertex paint carries the cloth pigment through the one-draw distant copy.
        vertices = p.group.setdefault(books, ([],[]))[0]
        start = len(vertices)
        mid = x - sin(angle)*h/2
        b(books,DYES[slot],mid,base+h/2,z-.114,w,h,.228,0,angle)
        for i in range(start,len(vertices)):
            pos,n,uv,color = vertices[i]
            a,bh = pos[0]-mid,pos[1]-base-h/2
            u = (a*cos(angle)+bh*sin(angle))/w+.5
            v = (bh*cos(angle)-a*sin(angle))/h+.5
            if n[2]<.9: u = .5
            vertices[i] = pos,n,((slot*16+1.5+13*u)/128,(3+121*(1-v))/128),color
        b(books,'f6dfb8',mid-sin(angle)*(h/2-.006),base+h-.005,z-.118,w-.006,.012,.211,0,angle)
        if slot%2 == 0:
            b(books,'f4cd88',mid-sin(angle)*h*.29,base+h*.79,z+.001,w*.8,.008,.003,0,angle)

    def stack_book(cx,y,h,slot,yaw,spine):
        vertices = p.group.setdefault(books, ([],[]))[0]
        def part(color,cy,z,w,height,d,face):
            start = len(vertices)
            b(books,color,0,cy,z,w,height,d)
            def turn(x,y,z):
                return x*cos(yaw)+z*sin(yaw),y,z*cos(yaw)-x*sin(yaw)
            for i in range(start,len(vertices)):
                pos,n,_,paint = vertices[i]
                a,t,c = pos
                uv = (32/128,4/128)
                if face == 'pages' and abs(n[1]) < .5:
                    uv = (96/128,(4.5+7*(t-cy)/height)/128)
                if face == 'spine' and abs(n[2]) > .9:
                    uv = ((slot*16+8+12*(t-cy)/height)/128,(64+106*a/w)/128)
                x,_,z1 = turn(*pos)
                vertices[i] = (x+cx,t,z1),turn(*n),uv,paint
        part('efdbb7',y+h/2,0,.259,h-.008,.19,'pages')
        for edge in (y+.002,y+h-.002):
            part(DYES[slot],edge,0,.27,.004,.205,'board')
        part(DYES[slot],y+h/2,spine*.099,.27,h,.009,'spine')

    for row,base in enumerate([.102,.509,.939,1.369]):
        for side in [-1,1]:
            x = side*.222
            flat = (row,side) in [(0,-1),(2,1)]
            if flat:
                y = base
                for j in range(5):
                    h = rng.uniform(.032,.056)
                    cx = x+rng.uniform(-.032,.032)
                    stack_book(cx,y,h,(j+row)%8,[.09,-.04,.12,-.09,.025][j],-1 if j in (1,3) else 1)
                    y += h+.002
                continue
            if row==3 and side==1:
                p.turn(pottery,'4c9190',.30,0,.02,[(0,base),(.048,base),(.068,1.48),(.032,1.54),(.038,1.58),(.027,1.58),(.022,1.54),(0,1.47)],24,True)
                # The sprig is in the books' matte paint, on a plain spot of their tile: the vase alone is one tone, and
                # can be the surface without corner colours (Piece.settle).
                start = len(p.group[books][0])
                for j in range(5):
                    p.tube(books,'63895a',[(.3,1.54,.02),(.3+.024*(j-2),1.635+.009*j,.02+.021*sin(j))],.006,7)
                    b(books,'789c61',.3+.027*(j-2),1.638+j*.009,.02+.021*sin(j),.045,.069,.032,.015,j*.65)
                leaves = p.group[books][0]
                leaves[start:] = [(pos,n,(32/128,4/128),color) for pos,n,_,color in leaves[start:]]
            left = x-.2
            limit = x+(.2 if row!=3 or side!=1 else -.057)
            slot = -1
            while limit-left>.033:
                w = min(rng.uniform(.025,.055),limit-left)
                h = rng.uniform(.213,.347)
                slot = (slot+rng.randint(1,7))%8
                angle = -.105 if .073<limit-left<.108 and w<.043 else 0
                volume(left+w/2,base,rng.uniform(.098,.14),w,h,slot,angle)
                left += w+.004-sin(angle)*h
    p.save('public/models/props/study/bookshelf.glb',dict(hearth_id='bookshelf',hearth_kind='study',hearth_status='stylized'))


if __name__=='__main__':
    main()
