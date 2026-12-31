"""Cinder Lane's short-wheelbase town car. Metres, nose along +Z."""
from math import sin, cos, pi, tau
from furn import FurnPiece, _safe_unit, write_contract

# Everything below is drawn at the size of a toy and made this much larger, so that the roof stands above a shoulder.
SCALE = 1.08
ARCH = .305


def side(p, m, color, s):
    """The skin from sill to waist in one sheet, cut out round both wheels, with a return into each arch."""
    def bulge(y):
        return .550+.017*sin(max(0,min(1,(y-.20)/.50))*pi)
    def foot(z):
        d = abs(abs(z)-.72)
        return .28+(ARCH*ARCH-d*d)**.5 if d<ARCH else .285
    arc = [.72-ARCH*cos(i*pi/14) for i in range(15)]
    half = [0,.14,.28,.40]+arc+[1.045,1.075,1.10]
    line = [-z for z in reversed(half[1:])]+half
    rows = []
    for k in range(6):
        row = []
        for z in line:
            y = foot(z)+(.665-foot(z))*k/5
            tuck = .035*max(0,(abs(z)-1.03)/.07)
            slope = .017*cos(max(0,min(1,(y-.20)/.50))*pi)*pi/.50
            row.append(((s*(bulge(y)-tuck),y,z),_safe_unit((s,-slope,0)),(z,y),1))
        rows.append(row)
    p.grid(m,color,rows,reverse=s>0)
    for w in (-.72,.72):
        rows = [[((s*x,.28+ARCH*sin(i*pi/14),w-ARCH*cos(i*pi/14)),(0,-sin(i*pi/14),cos(i*pi/14)),(x,i/14),.55) for i in range(15)] for x in (bulge(.45),.42)]
        p.grid(m,color,rows,reverse=s<0)
    return bulge


def weather(vertices):
    """Road dust low on the body, a paler top and slow changes of tone, all in the corners."""
    for i,((x,y,z),n,uv,(r,g,b)) in enumerate(vertices):
        dust = max(0,min(1,(.52-y)/.30))**1.4*.34
        tone = 1+.045*sin(3.1*z+1.7*x+.6)+.03*sin(7.3*z-4.1*y+2*x)
        r,g,b = (c*tone*(.93+.07*max(0,n[1])) for c in (r,g,b))
        vertices[i] = ((x,y,z),n,uv,tuple(min(1,c+(d-c)*dust) for c,d in zip((r,g,b),(.235,.185,.135))))


def car(patrol=False):
    stem = 'town-patrol' if patrol else 'town-cab'
    p = FurnPiece('Coach')
    paint = p.material('Enamel', .32, .15)
    satin = p.material('Rubber', .78, base_color='242c30')
    metal = p.material('Hardware', .26, .61)
    glass = p.material('Smoke', .13, opacity=.46)
    front = p.material('Headlamps', .19, emissive=(1, .78, .46))
    rear = p.material('TailLights', .2, emissive=(1, .045, .017))
    amber = p.material('Beacon', .22, emissive=(.05, .34, 1) if patrol else (1, .62, .09))
    rust, deep, pine = ('254967', '162c46', '192f4c') if patrol else ('c4552a', '81351f', '163828')
    shut = '0c1826' if patrol else '3d150c'
    ivory, gold, black = 'efe6d4', 'c8d4dc' if patrol else 'e2b664', '20272a'
    box, rod = p.box, p.tube
    # The lower tub stops inside the tyres. Separate wings bridge the cutouts.
    box(satin, black, 0,.32,0, .83,.21,2.36,.075)
    box(paint, rust, 0,.66,0, 1.14,.24,2.48,.114)
    box(paint, rust, 0,.47,0, 1.07,.40,.80,.05)
    for s in (-1,1):
        box(paint, rust, 0,.495,s*1.12, 1.11,.40,.30,.09)
        box(metal, gold, 0,.335,s*1.243, 1.15,.105,.105,.042)
        box(satin, black, 0,.334,s*1.295, .94,.035,.013,.006)
        box(metal, '485253', 0,.432,s*1.272, .318,.096,.026,.011)
        box(paint, ivory, 0,.432,s*1.286, .288,.074,.009)
        for i in range(5):
            box(satin, black,(i-2)*.045,.433,s*1.2915,.023,.039,.007)
    box(paint,rust,0,.751,.88,.925,.098,.678,.048)
    box(paint,rust,0,.742,-.993,.96,.10,.436,.047)
    box(paint,deep,0,.579,-1.238,.70,.205,.017,.008)
    box(paint,rust,0,.583,-1.25,.682,.184,.022,.01)
    box(metal,gold,0,.633,-1.271,.19,.026,.031,.012)
    # A dark opening with a rolled frame round it, the bars inside the frame from edge to edge.
    box(satin,black,0,.588,1.252,.560,.158,.052,.012)
    for y in (.512,.664):
        rod(metal,gold,[(-.268,y,1.277),(.268,y,1.277)],.0125,8)
    for s in (-1,1):
        rod(metal,gold,[(s*.268,.512,1.277),(s*.283,.532,1.277),(s*.283,.644,1.277),(s*.268,.664,1.277)],.0125,8)
    for i in range(-6,7):
        box(metal,gold,i*.0405,.588,1.281,.011,.150,.012,.004)
    box(metal,gold,0,.588,1.284,.545,.014,.013,.005)
    p.disc(metal,gold,0,.588,1.282,.047,.022)
    p.disc(paint,pine,0,.588,1.304,.032,.007)
    for s in (-1,1):
        # Arched rolled lips and dark inner returns above each tyre.
        for z in (-.72,.72):
            for mat,col,r,x,width in [(paint,deep,.3,.528,.036),(paint,rust,.323,.545,.038),(metal,gold,.319,.579,.007)]:
                rod(mat,col,[(s*x,.28+r*sin(i*pi/18),z+r*cos(i*pi/18)) for i in range(19)],width,7)
        box(metal,gold,s*.55,.269,0,.079,.047,.806,.018)
        box(satin,black,s*.565,.655,0,.012,.026,2.192)
        box(metal,gold,s*.572,.659,0,.012,.012,2.182)
        bulge = side(p,paint,rust,s)
        # Shut lines round both doors, half sunk in the skin. The rear one follows the wheel arch.
        rim = [(-.72+.372*cos(a),.28+.372*sin(a)) for a in (i*pi/18 for i in range(1,8))]
        for door in ([(.405,.700),(.405,.345),(.385,.325),(-.180,.325),(-.198,.345),(-.198,.700)],
                     [(-.222,.700),(-.222,.345),(-.240,.325),(-.335,.325)]+rim+[(-.605,.700)]):
            rod(paint,shut,[(s*(bulge(y) if y<.67 else .5665),y,z) for z,y in door],.0065,5)
        # Hinges at the front edge of each door.
        for z in (.418,-.209):
            for y in (.40,.56):
                box(satin,black,s*(bulge(y)+.002),y,z,.012,.034,.012,.003)
        box(metal,gold,s*.583,.606,-.130,.030,.027,.105,.012)
        box(metal,gold,s*.583,.606,-.500,.030,.027,.105,.012)
        if patrol:
            box(paint,ivory,s*.5665,.455,.104,.012,.235,.55,.004)
            box(metal,'cb973b',s*.5735,.463,.104,.010,.173,.079)
            rod(metal,gold,[(s*.578,.463+dy,.104+dz) for dy,dz in ((.047,-.071),(.069,0),(.047,.071),(-.027,.061),(-.073,0),(-.027,-.061),(.047,-.071))],.012)
        else:
            # The chequers run over both doors, two rows deep, a pale band behind them.
            for z,n in ((.104,14),(-.312,4)):
                box(paint,ivory,s*.568,.492,z,.008,.078,n*.036+.012,.002)
                for i in range(n):
                    box(paint,pine,s*.570,.474+.036*(i%2),z+(i-(n-1)/2)*.036,.007,.036,.036)
        # Recessed reflectors, rims, lenses and stop/turn pairs.
        x = s*.417
        p.turn(metal,gold,x,.584,1.20,[(0,0),(.115,0),(.116,.044),(.098,.062),(.085,.061),(.085,0)],24)
        p.turn(front,'fff0c9',x,.584,1.245,[(0,0),(.087,0),(.082,.02),(.056,.032),(0,.038)],24)
        box(metal,gold,x,.556,-1.222,.145,.204,.055,.026)
        box(rear,'d53727',x,.586,-1.256,.115,.105,.047,.023)
        box(paint,'ffae44',x,.501,-1.255,.112,.039,.041,.017)
        for h in (.563,.59,.617):
            box(rear,'ff7152',x,h,-1.281,.081,.008,.006)
    # Open pillar frame, quarterlights and wrap-around rain gutter.
    box(paint,ivory,0,.765,-.11,1.083,.103,1.47,.049)
    box(satin,'302f2c',0,.817,-.11,1.01,.035,1.34,.016)
    for s in (-1,1):
        for z,top in ((-.813,-.686),(.58,.393)):
            rod(paint,ivory,[(s*.506,.79,z),(s*.451,1.203,top)],.046,10)
        rod(paint,ivory,[(s*.506,.79,-.207),(s*.451,1.20,-.207)],.034)
        rod(metal,gold,[(s*.524,.826,-.776),(s*.524,.826,.555)],.012)
        rod(metal,black,[(s*.50,.847,.455),(s*.634,.923,.433)],.017)
        box(paint,pine,s*.627,.931,.434,.138,.094,.073,.031)
        box(metal,'abc8cc',s*.627,.931,.396,.107,.067,.012,.005)
        for z in (.136,-.506):
            box(paint,'824633',s*.228,.912,z,.411,.226,.118,.056)
            box(paint,'ad6846',s*.228,1.043,z,.244,.098,.092,.043)
        box(paint,'432f29',s*.228,.872,.472,.43,.101,.135,.034)
        rod(satin,black,[(s*.223,.854,.567),(s*.23-.173,.924,.529)],.009)
        rod(satin,black,[(s*.23-.222,.932,.525),(s*.23+.051,.901,.541)],.011)
    def pane(a,b,c,d,n):
        p.grid(glass,'587582',[[(pt,n,(0,0),1) for pt in row] for row in ((a,b),(d,c))])
    for s in (-1,1):
        pane((s*.506,.811,-.80),(s*.506,.811,.567),(s*.451,1.20,.39),(s*.451,1.20,-.683),(s*.99,.14,0))
    for z,t in [(-.805,-.686),(.572,.393)]:
        pane((-.50,.811,z),(.50,.811,z),(.45,1.20,t),(-.45,1.20,t),(0,.36,.933 if z>0 else -.933))
    rod(satin,black,[(.236+.115*cos(i*tau/24),.955+.107*sin(i*tau/24),.335-.036*sin(i*tau/24)) for i in range(25)],.014)
    rod(metal,gold,[(.125,.955,.335),(.351,.955,.335)],.009)
    rod(satin,black,[(.236,.955,.335),(.236,.849,.463)],.023)
    box(paint,ivory,0,1.192,-.145,1.008,.074,1.246,.036)
    box(paint,pine,0,1.238,-.145,1.055,.113,1.29,.056)
    box(paint,pine,0,1.28,-.145,.946,.065,1.153,.032)
    box(satin,black,0,1.327,-.147,.78 if patrol else .456,.054,.19,.024)
    if patrol:
        for s in (-1,1):
            box(amber,'548bff',s*.251,1.386,-.147,.243,.087,.166,.036)
        box(metal,'dde5de',0,1.383,-.147,.253,.08,.156,.022)
    else:
        box(amber,'f0c94a',0,1.393,-.147,.424,.126,.155,.032)
        for s in (-1,1):
            for j,row in enumerate(('1110111010101','0100101001001','0100111001001','0100101010101')):
                for i,c in enumerate(row):
                    if c=='1': box(satin,pine,s*(i-6)*.024,1.427-j*.023,-.147+s*.079,.024,.023,.006)
    # Model wheel profiles around Z then turn their local axle to X.
    contacts={'floor':[0,0,0]}
    for s in (-1,1):
        for z in (-.72,.72):
            name=('Front' if z>0 else 'Rear')+('L' if s<0 else 'R')
            pivot=(s*.52,.28,z)
            contacts[name]=pivot
            p.hinge(name,pivot)
            p.turn(satin,black,0,0,0,[(0,-.068),(.241,-.068),(.27,-.052),(.28,-.033),(.28,.033),(.27,.052),(.235,.068),(0,.068)],28)
            p.turn(metal,gold,0,0,0,[(0,.068),(.181,.068),(.18,.081),(.158,.088),(.141,.078),(0,.078)],24)
            p.disc(satin,pine,0,0,.079,.139,.005,24)
            p.turn(metal,ivory,0,0,.084,[(0,0),(.094,0),(.081,.012),(.041,.026),(0,.027)],20)
            for i in range(6):
                p.disc(metal,gold,.117*cos(i*tau/6),.117*sin(i*tau/6),.084,.014,.008,7)
            for vertices,_ in p.group.values():
                for i,((x,y,d),(a,b,c),uv,tint) in enumerate(vertices):
                    vertices[i]=((pivot[0]+s*d,.28+y,z-s*x),(s*c,b,-s*a),uv,tint)
    weather(p.groups['Coach'][paint][0])
    for group in p.groups.values():
        # (Rubber is every mesh's first surface. The importer drops corner colours there: its base colour is all there is.)
        vertices,indices = group[satin]
        group[satin] = ([(v,n,uv,(1,1,1)) for v,n,uv,_ in vertices],indices)
        for vertices,_ in group.values():
            vertices[:] = [(tuple(c*SCALE for c in v),*rest) for v,*rest in vertices]
    # The hips of whoever sits there. +X is the driver's own left: they sit behind the wheel.
    for name,x,z in (('SeatDriver',.228,.255),('SeatFront',-.228,.255),('SeatRearL',.228,-.385),('SeatRearR',-.228,-.385)):
        p.markers[name] = (x,.36,z)
    for places in (p.pivots,contacts,p.markers):
        for name,place in places.items(): places[name] = tuple(round(c*SCALE,4) for c in place)
    path='src/building/assets/'+stem+'.glb'
    p.save(path,{},model_class='vehicle')
    write_contract(path,'art/fittings/street.py','vehicle',stem,contacts)


if __name__=='__main__':
    car()
    car(True)
