"""What is in the hands in training: python3 -B art/fittings/training.py. Origins are the middle of the grip."""
from kit import Piece

STEEL, INK, RED = 'c6d2d6', '2a3036', 'b5473a'


def plate(p, m, color, at, r, wide, up, count=24):
    """A bevelled plate round the bar."""
    e = min(.006, wide*.25)
    # (The middle is the bar's: no face is drawn there.)
    p.turn(m,color,0,at if up else 0,0 if up else at,[(.012,0),(r-e,0),(r,e),(r,wide-e),(r-e,wide),(.012,wide)],count,up)


def dumbbell():
    p = Piece('Dumbbell.kit')
    steel, rubber = p.material('Grip',.32,.7), p.material('Rubber',.7)
    p.tube(steel,STEEL,[(0,-.07,0),(0,-.035,0),(0,0,0),(0,.035,0),(0,.07,0)],.015,12)
    for sign in (-1,1):
        for at,r,wide,color in [(.062,.050,.030,INK),(.092,.044,.022,INK),(.114,.018,.008,RED)]:
            plate(p,rubber,color,at if sign>0 else -at-wide,r,wide,True)
    return p


def barbell():
    p = Piece('Barbell.kit',True) # (made along Z, turned to lie along X)
    steel, rubber = p.material('Bar',.26,.8), p.material('Rubber',.7)
    p.tube(steel,STEEL,[(0,0,x) for x in (-.92,-.66,-.3,0,.3,.66,.92)],.0145,12)
    for sign in (-1,1):
        for at,r,wide,color,m in [(.655,.032,.02,STEEL,steel),(.675,.19,.042,INK,rubber),(.717,.13,.03,RED,rubber),(.750,.026,.024,STEEL,steel)]:
            plate(p,m,color,at if sign>0 else -at-wide,r,wide,False,28)
    return p


if __name__ == '__main__':
    for name, made in (('dumbbell',dumbbell()),('barbell',barbell())):
        made.save(f'public/models/props/acts/{name}.glb',{'hearth_kind':'prop'},'accessory')
