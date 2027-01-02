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
    folded = p.material('Folded',.92)
    for x,y,z,w,h,d,col,angle in [(0,-.02,0,.27,.10,.17,'4d8898',.12),(-.05,.05,.02,.17,.085,.15,'efe6d4',-.35),
                                  (.07,.045,-.01,.15,.08,.16,'c8694c',.4),(.0,.095,.0,.13,.06,.12,'d9b45c',.1)]:
        p.box(folded if col == '4d8898' else cloth,col,x,y,z,w,h,d,.028,angle,rumple)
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
    p.box(p.material('Border',.95),'7fa3c0',0,-.052,.158,.30,.014,.012,.004)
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

def sprigs():
    """Herbs just picked, in the left fist: the stems down through it, the leaves over the thumb."""
    p = Piece('Sprigs.kit')
    leaf = p.material('Leaf',.8)
    stalk = p.material('Stem',.8)
    for i in range(7):
        a,r = tau*i/7+.4,.010 if i<6 else 0
        tip = (cos(a)*(.030+.008*(i%3)),.125+.014*(i%4),sin(a)*(.030+.006*(i%2)))
        p.tube(stalk,'6f8f4c',[(cos(a)*r*.6,-.075,sin(a)*r*.6),(cos(a)*r*.6,.03,sin(a)*r*.6),tip],.0022,5)
        for k,(t,w) in enumerate(((.55,.030),(.75,.028),(1,.026))):
            x,y,z = cos(a)*r*.6+(tip[0]-cos(a)*r*.6)*t,.03+(tip[1]-.03)*t,sin(a)*r*.6+(tip[2]-sin(a)*r*.6)*t
            p.box(leaf,('4f7f3e','5c8f48','6a9d52')[k],x+cos(a+k*2.1)*.010,y,z+sin(a+k*2.1)*.010,w,.004,.017,0,a+k*2.1)
    return p


def griddle():
    """What is on the grate, laid on the bars: four rounds of meat, two cobs. The underside at Y 0."""
    p = Piece('Griddle.kit')
    food = p.material('Food',.7)
    for i,(x,z) in enumerate(((-.045,-.06),(.055,-.065),(-.05,.05),(.05,.045))):
        p.turn(food,('7a4128','8a4a2c','6d3922','844629')[i],x,0,z,[(.001,0),(.040,0),(.045,.008),(.042,.017),(.030,.020),(.001,.021)],18,True)
        # The marks of the bars.
        for k in (-1,0,1): p.box(food,'3a2016',x+.018*k,.0205,z,.004,.0025,.066-.02*abs(k),.001)
    corn = p.material('Corn',.7)
    for x in (-.14,.145): p.tube(corn,'e3b23c',[(x,.017,-.082),(x,.017,-.078),(x+.002,.018,0),(x,.017,.073),(x,.016,.078)],.0165,9)
    return p


def dough():
    """A lump of dough on a floured board; the underside at Y 0."""
    p = Piece('Dough.kit')
    board,soft = p.material('Beech',.7),p.material('Dough',.9)
    p.box(board,'c79a63',0,.009,0,.42,.018,.28,.006)
    p.turn(soft,'ecdcb8',0,.018,0,[(.001,0),(.085,0),(.105,.014),(.100,.036),(.070,.054),(.030,.060),(.001,.061)],24,True)
    p.box(soft,'f3ece0',.12,.0195,.07,.10,.002,.07,.001,.3)
    return p


def paddle():
    """The pole a vat is stirred with: held at 0, its blade 0.8 m under the fist."""
    p = Piece('Paddle.kit')
    wood = p.material('Ash',.75)
    p.tube(wood,'a97a4b',[(0,.16,0),(0,-.62,0)],.014,10)
    p.box(p.material('Blade',.75),'6d5f8f',0,-.76,0,.11,.30,.018,.008)
    return p


def pot():
    """A bowl on the wheel-head, still wet; the underside at Y 0."""
    p = Piece('Pot.kit')
    clay = p.material('Clay',.45)
    p.turn(p.material('Wheel',.45),'8a6a52',0,0,0,[(.001,0),(.13,0),(.13,.014),(.001,.015)],24,True)
    p.turn(clay,'b5714b',0,.015,0,[(.001,0),(.045,0),(.066,.03),(.074,.07),(.066,.115),(.060,.145),(.054,.146),(.058,.115),(.064,.07),(.055,.03),(.001,.014)],28,True)
    return p


def apple():
    """One apple, lying in the fingers."""
    p = Piece('Apple.kit')
    skin = p.material('Apple',.4)
    p.turn(skin,'b8372c',0,-.034,0,[(.001,.004),(.014,0),(.030,.014),(.037,.036),(.033,.056),(.018,.066),(.006,.060),(.001,.057)],20,True)
    p.tube(p.material('Stem',.8),'5b4026',[(0,.024,0),(.003,.041,0)],.0018,5)
    return p



def notepad():
    """An officer's pad open on the palm: the page up, its spine away, the underside at Y 0."""
    p = Piece('Notepad.kit')
    paper = p.material('Paper',.85)
    p.box(p.material('Spine',.85),'26313d',0,.003,0,.096,.006,.146,.002)
    p.box(paper,'f6f1e2',0,.009,.002,.088,.007,.136,.001)
    for i in range(6): p.box(paper,'9fb0c0',0,.0129,-.045+.017*i,.070,.001,.0022)
    for x in (-.030,-.010,.010,.030): p.box(paper,'aeb4ba',x,.012,.072,.004,.012,.006,.001)
    return p


def camera():
    """A camera in the right fist: the grip at 0, the lens ahead (Z), the back toward the eye."""
    p = Piece('Camera.kit')
    body,glass = p.material('Body',.55),p.material('Lens',.12,.2)
    p.box(body,'24272b',0,0,.012,.034,.086,.052,.008)
    p.box(body,'2d3136',.070,.004,.006,.112,.084,.044,.007)
    p.box(body,'24272b',.070,.054,.004,.048,.026,.040,.006)
    p.box(body,'c8392f',.0,.047,.016,.010,.006,.010,.002)
    # The barrel, a ring to turn on its end, and the glass domed inside that.
    p.turn(body,'1c1e21',.070,.002,0,[(.031,.026),(.031,.082),(.026,.082)],20)
    p.turn(body,'3b4046',.070,.002,0,[(.031,.076),(.034,.078),(.034,.092),(.029,.0935),(.026,.088)],20)
    p.turn(glass,'41607c',.070,.002,0,[(.026,.086),(.019,.0895),(.009,.0915),(0,.092)],20)
    return p


def swab():
    """A cotton bud in the fingers: along Z, its tip 0.10 ahead of the grip."""
    p = Piece('Swab.kit')
    stick = p.material('Bud',.8)
    p.tube(stick,'e9e4d8',[(0,0,-.03),(0,0,.092)],.0018,12)
    p.tube(p.material('Cotton',.95),'ffffff',[(0,0,.088),(0,0,.092),(0,0,.096),(0,0,.100),(0,0,.103)],.0045,16)
    return p


def sample_card():
    """A card with a print on it, on the bench, the underside at Y 0."""
    p = Piece('SampleCard.kit')
    card = p.material('Card',.85)
    p.box(p.material('Paper',.85),'f4f1e8',0,.0015,0,.13,.003,.18,.001)
    p.box(card,'2f4a66',0,.0033,.075,.12,.0008,.016)
    for i in range(4): p.turn(card,'4a4f58',0,.0032,-.005,[(.006+.007*i,0),(.0078+.007*i,.0006),(.0086+.007*i,0)],20,True)
    return p


def handcuffs():
    """Two steel rings and the links between: X from wrist to wrist, 0.10 apart, at 0."""
    p = Piece('Handcuffs.kit')
    clasp = p.material('Clasp',.3,.9)
    steel = p.material('Steel',.3,.9)
    for sign in (-1,1):
        p.tube(steel,'c9cdd2',[(sign*.052,.034*sin(tau*k/20),.034*cos(tau*k/20)) for k in range(21)],.0052,6)
        p.box(clasp,'aeb3ba',sign*.044,-.036,0,.020,.018,.022,.003)
    p.tube(steel,'c9cdd2',[(-.036,-.042,0),(0,-.050,0),(.036,-.042,0)],.0036,6)
    return p


if __name__ == '__main__':
    chessman().save('public/models/props/acts/chessman.glb',{'hearth_kind':'prop'},'accessory')
    lap_towel().save('public/models/props/acts/lap-towel.glb',{'hearth_kind':'prop'},'accessory')
    lowered_trousers().save('public/models/props/acts/lowered-trousers.glb',{'hearth_kind':'prop'},'accessory',lead='Trousers')
    laundry().save('public/models/props/acts/laundry.glb',{'hearth_kind':'prop'},'accessory',lead='Folded')
    for name,made in (('sprigs',sprigs),('griddle',griddle),('dough',dough),('paddle',paddle),('pot',pot),('apple',apple),
                      ('notepad',notepad),('camera',camera),('swab',swab),('sample-card',sample_card),('handcuffs',handcuffs)):
        made().save(f'public/models/props/acts/{name}.glb',{'hearth_kind':'prop'},'accessory')
