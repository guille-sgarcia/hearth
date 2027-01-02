"""The bathroom fittings keep the 460 mm toilet seat and the 140 mm tub floor."""
from math import copysign, cos, sin, tau
from kitchen import Fitting, tap, WHITE, STEEL, INK, ENAMEL
from kit import unit, cross


def vessel(p, material, col, x, z, profile, exponent=1, count=48):
    """Concentric oval sections. Wind up the outside, over the lip, then down the bowl."""
    def power(a):
        return copysign(abs(a)**exponent,a)

    def at(ring,t):
        rx,rz,h = profile[ring]
        return x+rx*power(cos(t)),h,z-rz*power(sin(t))

    def sub(a,b):
        return tuple(i-j for i,j in zip(a,b))

    rows=[]
    for i,(rx,rz,h) in enumerate(profile):
        row=[]
        for j in range(count+1):
            t = j*tau/count
            tangent = sub(at(i,t+.001),at(i,t-.001))
            along = sub(at(min(i+1,len(profile)-1),t),at(max(0,i-1),t))
            row.append((at(i,t),unit(cross(tangent,along)),(j/count,h*2),.83+.17*h))
        rows.append(row)
    p.grid(material,col,rows)


def basin():
    basin_model().write("bath-sink")


def basin_model():
    p=Fitting('Sink.kit')
    a,s,r=p.paint,p.steel,p.dark
    p.turn(a,ENAMEL,0,0,-.024,[(.119,0),(.118,.022),(.109,.032),(.094,.04),
            (.087,.075),(.066,.222),(.06,.563),(.074,.646),(.121,.713)],36,True)
    vessel(p,a,WHITE,0,.02,[(.075,.067,.645),(.165,.117,.684),(.233,.161,.748),
            (.263,.19,.806),(.265,.2,.831),(.261,.195,.848),(.243,.177,.854),
            (.223,.151,.843),(.195,.134,.79),(.132,.095,.748),(.032,.029,.731)],.82,64)
    p.box(a,WHITE,0,.847,-.132,.392,.047,.1,.017)
    vessel(p,a,WHITE,0,-.155,[(.185,.024,.842),(.186,.025,.875),(.18,.019,.887),
            (.167,.011,.89),(.001,.001,.89)],.7,32)
    for side in (-1,1):
        p.tube(s,STEEL,[(side*.077,.68,-.075),(side*.077,.51,-.075),
                        (side*.077,.478,-.103),(side*.077,.478,-.179)],.009,8)
    tap(p,0,.87,-.115)
    p.disc(r,INK,0,.726,.02,.035,.009,24,True)
    p.disc(s,STEEL,0,.735,.02,.029,.006,24,True)
    p.box(r,'586565',0,.817,-.116,.043,.013,.017,.004)
    return p


def toilet():
    toilet_model().write("toilet")


def toilet_model():
    p=Fitting('Toilet.kit')
    a,s,r=p.paint,p.steel,p.dark
    vessel(p,a,WHITE,0,.042,[(.001,.001,0),(.144,.193,0),(.15,.2,.021),(.144,.194,.036),
            (.127,.162,.056),(.103,.14,.16),(.124,.167,.238),(.17,.209,.289),
            (.196,.249,.377),(.196,.252,.405),(.187,.243,.421),(.158,.216,.42),
            (.142,.193,.403),(.123,.162,.333),(.068,.1,.267),(.011,.014,.244)])
    p.disc(a,'94c5c5',0,.253,.042,.06,.018,24,True)
    vessel(p,a,'e3e9e4',0,.065,[(.177,.214,.425),(.187,.23,.434),(.187,.23,.451),
        (.18,.221,.46),(.133,.172,.46),(.124,.159,.45),(.124,.159,.435),(.137,.17,.426),(.177,.214,.425)])
    p.box(a,WHITE,0,.368,-.184,.288,.194,.193,.021)
    p.box(a,WHITE,0,.592,-.217,.332,.333,.164,.025)
    p.box(r,'8d9a96',0,.756,-.211,.322,.013,.158,.006)
    p.box(a,WHITE,0,.784,-.211,.347,.043,.178,.016)
    p.disc(s,STEEL,0,.804,-.214,.031,.005,24,True)
    p.box(r,INK,0,.81,-.214,.003,.001,.054)
    for sign in [-1,1]:
        p.disc(s,STEEL,sign*.123,.032,.02,.014,.012,12,True)
        p.box(s,STEEL,sign*.085,.437,-.126,.052,.036,.062,.009)
    p.tube(s,STEEL,[(.123,.412,-.219),(.16,.351,-.223),(.164,.107,-.233),(.146,.08,-.26)],.011)
    return p


def tub():
    p=Fitting('Tub.kit')
    a,s,r=p.paint,p.steel,p.dark
    # The continuous rolled rim and inner wall share vertices. Floor extends beneath both.
    vessel(p,a,ENAMEL,0,0,[(.001,.001,0),(.744,.311,0),(.748,.316,.04),(.769,.334,.074),
        (.787,.352,.092),(.809,.371,.437),(.815,.377,.486),(.842,.403,.503),
        (.85,.41,.527),(.842,.401,.551),(.823,.386,.56),(.728,.289,.56),
        (.708,.271,.542),(.699,.262,.504),(.671,.246,.225),(.647,.228,.173),
        (.6,.202,.14),(.001,.001,.14)],.38,64)
    p.box(a,WHITE,0,.069,0,1.283,.138,.485,.043)
    p.disc(s,STEEL,.513,.14,0,.041,.005,24,True)
    p.disc(r,INK,.513,.145,0,.032,.003,24,True)
    for i in range(6):
        t=tau*i/6
        p.disc(s,STEEL,.513+.018*cos(t),.148,.018*sin(t),.004,.003,8,True)
    for sign in [-1,1]:
        p.disc(s,STEEL,.773,.559,sign*.093,.028,.06,20,True)
        p.box(s,STEEL,.773,.623,sign*.093,.063,.016,.027,.005)
        p.disc(a,'bb5244' if sign>0 else '577f99',.773,.631,sign*.093,.009,.003,10,True)
    p.tube(s,STEEL,[(.773,.55,0),(.773,.666,0),(.752,.689,0),(.621,.689,0),(.6,.672,0),(.6,.633,0)],.019,16)
    p.disc(s,STEEL,.6,.621,0,.024,.029,16,True)
    for x,col,h in [(-.606,'538381',.134),(-.504,'d29d53',.108)]:
        p.disc(a,col,x,.56,-.336,.035,h,16,True)
        p.disc(s,STEEL,x,.56+h,-.336,.022,.021,12,True)
        p.box(a,WHITE,x,.614,-.302,.046,.041,.004)
    p.write('tub')


if __name__=='__main__':
    basin()
    toilet()
    tub()
