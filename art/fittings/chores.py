"""What is in the hands in the chores: python3 -B art/fittings/chores.py. Origins are the middle between the hands."""
from math import cos, sin, tau
from kit import Piece, cross, unit


def laundry():
    """An armful of washing, X from hand to hand."""
    p = Piece('Laundry.kit')
    cloth = p.material('Washing',.92)
    def rumple(u,v,d):
        fold = sin(47*u+31*v+23*d)
        return (u+.008*sin(61*v),v+.010*fold,d+.010*sin(53*u)),.86+.14*fold
    for x,y,z,w,h,d,col,angle in [(0,-.02,0,.27,.10,.17,'4d8898',.12),(-.05,.05,.02,.17,.085,.15,'efe6d4',-.35),
                                  (.07,.045,-.01,.15,.08,.16,'c8694c',.4),(.0,.095,.0,.13,.06,.12,'d9b45c',.1)]:
        p.box(cloth,col,x,y,z,w,h,d,.028,angle,rumple)
    # A sleeve that hangs out of it.
    p.box(cloth,'efe6d4',-.10,-.10,.05,.06,.15,.035,.014,.15,rumple)
    return p


def lap_towel():
    """A towel laid over two thighs: X across, Z toward the knees, the underside at Y 0. Its sides and its front hang."""
    p = Piece('LapTowel.kit')
    cloth = p.material('Terry',.95)
    def at(i,j,sign):
        u,v = i/12-1,j/9
        side,front = max(0,abs(u)-.68)/.32,max(0,v-.72)/.28
        x = u*.205+(.012 if u>0 else -.012)*side
        y = .012*cos(3*u)-.105*side**1.4-.10*front**1.6+.005*sin(9*u+4*v)+(.006 if sign>0 else 0)
        z = -.17+.36*v-.035*front
        return x,y,z
    for sign,flip in ((1,False),(-1,True)):
        rows = []
        for j in range(10):
            row = []
            for i in range(25):
                a,b,c,d = at(i-.4,j,sign),at(i+.4,j,sign),at(i,j-.4,sign),at(i,j+.4,sign)
                n = unit(cross(tuple(q-r for q,r in zip(d,c)),tuple(q-r for q,r in zip(b,a))))
                row.append((at(i,j,sign),tuple(sign*k for k in n),(i/12,j/9),.9+.1*cos(5*i/12)))
            rows.append(row)
        p.grid(cloth,'f4f8fb',rows,not flip)
    # Its border, woven a tone deeper.
    p.box(cloth,'7fa3c0',0,-.052,.158,.30,.014,.012,.004)
    return p


def lowered_trousers():
    """Trousers down round two ankles, white to be dyed: X across, the floor at Y 0, between the feet at 0."""
    p = Piece('Lowered.kit')
    cloth = p.material('Trousers',.9)
    for sign in (-1,1):
        for y,r,w,shade in ((.075,.066,.034,'e6e6e6'),(.118,.062,.032,'ffffff'),(.156,.058,.026,'dcdcdc')):
            profile = [(r+w*cos(-tau*k/8),y+w*.8*sin(-tau*k/8)) for k in range(9)]
            p.turn(cloth,shade,sign*.105,0,-.01+.012*sin(40*y),profile,20,True)
    def rumple(u,v,d):
        fold = sin(60*u+30*d)
        return (u,v+.010*fold,d+.006*sin(50*u)),.84+.16*fold
    p.box(cloth,'f2f2f2',0,.105,.012,.16,.085,.09,.03,0,rumple)
    return p


def chessman():
    """A knight's plain cousin, a bishop: held by the head between finger and thumb, its foot down the fingers (Z)."""
    p = Piece('Chessman.kit')
    wood = p.material('Ivory',.5)
    p.turn(wood,'efe2c4',0,-.052,0,[(.001,0),(.016,0),(.017,.004),(.015,.009),(.009,.014),(.0065,.03),(.0105,.036),(.0075,.04),(.0105,.05),(.009,.06),(.003,.068),(.001,.07)],20,True)
    return p


if __name__ == '__main__':
    chessman().save('public/models/props/acts/chessman.glb',{'hearth_kind':'prop'},'accessory')
    lap_towel().save('public/models/props/acts/lap-towel.glb',{'hearth_kind':'prop'},'accessory')
    lowered_trousers().save('public/models/props/acts/lowered-trousers.glb',{'hearth_kind':'prop'},'accessory')
    laundry().save('public/models/props/acts/laundry.glb',{'hearth_kind':'prop'},'accessory')
