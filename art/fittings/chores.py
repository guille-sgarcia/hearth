"""What is in the hands in the chores: python3 -B art/fittings/chores.py. Origins are the middle between the hands."""
from math import sin
from kit import Piece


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


if __name__ == '__main__':
    laundry().save('public/models/props/acts/laundry.glb',{'hearth_kind':'prop'},'accessory')
