"""Regenerate the four Hearth trials with python3 -B art/fittings/build.py."""
from math import cos, sin, tau
from random import Random
from kit import Piece, cross, unit

STEEL = 'bdcace'
INK = '293841'
WHITE = 'fbfaf7'
ENAMEL = 'fcfbf9'
BRASS = 'dfae64'
WALNUT = '875137'
DARK = '573325'


def laundry(p, material, colours, depth):
    """Bunched cloth compressed against the window. Hide the hems in the drum."""
    for k,(x,y,w,h,angle) in enumerate([(-.05,.411,.076,.051,-.41),(.052,.429,.068,.062,.64),(.008,.374,.088,.042,.19)]):
        def point(u,v):
            ripple = sin(8*u+2*sin(3*v+k)+k)
            a = w*u*(1-.37*v*v)+.005*sin(5*v+k)
            b = h*v*(1-.47*u*u)+.008*sin(5*u+k)+.005*ripple
            z = depth+.003*k+.006*ripple-.013*(u*u+v*v)
            return (x+a*cos(angle)-b*sin(angle),y+b*cos(angle)+a*sin(angle),z)
        def vertex(u,v):
            def diff(a,b):
                return tuple(i-j for i,j in zip(point(u+a,v+b),point(u-a,v-b)))
            n = unit(cross(diff(.001,0),diff(0,.001)))
            pos = point(u,v)
            shade = .76+14*(pos[2]-depth)
            return pos,n,(u*w*2,v*h*2),max(.26,shade)
        p.grid(material,colours[k],[[vertex(i/6-1,j/3-1) for i in range(13)] for j in range(7)])


def washer():
    p = Piece('Washer.kit',True)
    b,t,c = p.box,p.turn,p.disc
    shell = p.material('Porcelain',.36,.015)
    steel = p.material('Nickel',.23,.75)
    seal = p.material('Gasket',.72)
    glass = p.material('Porthole',.11,.22,.32)
    fabric = p.material('Laundry',.89,relief='linen')
    b(seal,INK,0,.875,-.014,.618,.014,.573)
    b(shell,ENAMEL,0,.463,-.024,.632,.816,.571,.023)
    b(shell,WHITE,0,.905,-.016,.64,.05,.594,.012)
    for x in [-.249,.249]:
        for z in [-.225,.22]:
            c(seal,INK,x,0,z,.035,.061,12,True)
        b(shell,'c2cfcc',x,.44,-.306,.04,.69,.026,.009)
    b(seal,'697579',0,.464,.259,.613,.802,.014)
    b(shell,ENAMEL,0,.431,.267,.615,.605,.036,.011)
    b(shell,'d1dad9',0,.096,.263,.606,.057,.026,.009)
    for i in range(12):
        b(seal,'495659',-.252+.022*i,.096,.277,.011,.031,.003)
    c(shell,'bac8c7',.224,.195,.285,.046,.004,24)
    c(shell,WHITE,.224,.195,.289,.039,.003,24)
    # An opaque shadow well behind the convex window gives the drum visual depth.
    for m,col,profile in [
        (seal,INK,[(.2,.283),(.198,.306),(.171,.31),(.157,.31),(.154,.302)]),
        (steel,'8b999c',[(.157,.31),(.148,.303),(.13,.291),(0,.291)])]:
        t(m,col,0,.441,0,profile,48)
    c(seal,'152735',0,.441,.292,.133,.002,40)
    for i in range(36):
        a = tau*i/36
        c(seal,INK,.143*cos(a),.441+.143*sin(a),.302,.005,.001,6)
    # The lifters turn with the washing. Nickel is shared with the fixed drum,
    # so the load can keep the corner colours of all three pieces of cloth.
    p.hinge('Load',(0,.441,.314))
    for i in range(3):
        a = tau*i/3
        b(steel,STEEL,.115*cos(a),.441+.115*sin(a),.303,.057,.023,.013,.006,a)
    laundry(p,fabric,['bc735e','539aad','efd5a3'],.319)
    # The door: node Door, hung on -X.
    p.hinge('Door',(-.223,.441,.305))
    for m,col,profile in [
        (steel,STEEL,[(.2,.297),(.226,.297),(.229,.306),(.221,.32),(.207,.328),(.201,.32)]),
        (seal,INK,[(.202,.318),(.198,.332),(.171,.335),(.156,.315),(.156,.303),(.2,.299)]),
        (glass,'72adc1',[(.157,.311),(.143,.329),(.101,.341),(.048,.348),(0,.349)])]:
        t(m,col,0,.441,0,profile,48)
    b(steel,STEEL,-.223,.441,.308,.033,.112,.035,.007)
    b(seal,INK,.205,.441,.329,.029,.106,.029,.01)
    b(steel,STEEL,.207,.441,.342,.022,.094,.014,.006)
    p.fixed()
    b(shell,ENAMEL,0,.806,.264,.619,.128,.044,.009)
    b(seal,'829192',-.194,.807,.287,.199,.096,.009)
    b(shell,WHITE,-.194,.809,.293,.191,.086,.014,.005)
    b(seal,'526469',-.194,.818,.301,.136,.018,.004)
    b(steel,STEEL,-.194,.825,.307,.142,.009,.013)
    for i in range(13):
        a = -.55+i*.35
        b(seal,INK,.053*cos(a),.806+.053*sin(a),.288,.009,.004,.002,0,a)
    c(steel,STEEL,0,.806,.286,.043,.025,28)
    c(seal,WHITE,0,.806,.311,.036,.005,28)
    b(seal,INK,0,.83,.317,.005,.017,.003)
    b(seal,INK,.18,.822,.288,.192,.056,.006,.003)
    # Seven segment timer, 1:24. (In the seal's finish, which no swatch paints: it has to be read on any case.)
    for x,segments in [(.141,'bc'),(.18,'abdeg'),(.205,'bcfg')]:
        for seg,dx,dy in [('a',0,2),('b',1,1),('c',1,-1),('d',0,-2),('e',-1,-1),('f',-1,1),('g',0,0)]:
            if seg in segments:
                b(seal,'9bf9e6',x+dx*.007,.822+dy*.008,.294,.003 if dx else .014,.014 if dx else .003,.003)
    for y in [.815,.829]:
        b(seal,'9bf9e6',.159,y,.294,.004,.004,.003)
    for i in range(4):
        c(steel,STEEL,.116+i*.042,.775,.286,.012,.009,12)
    p.tube(seal,'495758',[(.18,.74,-.317),(.14,.23,-.317),(.08,.17,-.317),(-.08,.17,-.317),(-.17,.32,-.317),(-.17,.8,-.317)],.012)
    b(seal,INK,-.17,.823,-.314,.048,.061,.032,.007)
    p.save('src/building/assets/washer.glb',{})


def shower():
    p = Piece('Shower.kit')
    b,c = p.box,p.disc
    china = p.material('BathPorcelain',.26)
    metal = p.material('BathChrome',.24,.73)
    panel = p.material('BathTile',.41)
    rubber = p.material('Seal',.74)
    frost = p.material('Mist',.67,.025,.94)
    clear = p.material('Crystal',.16,.025,.17)

    def pane(x, z, width, side=False):
        # One thin sheet per zone, drawn on either face. No overlapping transparent boxes.
        for lo,hi,mat,col in [(.15,.56,clear,'d5edea'),(.56,1.64,frost,'b7d7d4'),(1.64,2.065,clear,'d5edea')]:
            def corner(offset,y):
                point = (x,y,z+offset) if side else (x+offset,y,z)
                return point,(1,0,0) if side else (0,0,1),(offset,y),.86+.13*(y-lo)/(hi-lo)
            p.grid(mat,col,[[corner(a,y) for a in [-width/2,width/2]] for y in [lo,hi]],side)

    b(china,'d5e1dc',0,.032,0,1,.064,.92,.014)
    # Four falls meet at a recessed central drain. One continuous opaque base below.
    for i in range(4):
        def corner(j,r,y):
            x = (-1,1,1,-1)[j%4]
            z = (1,1,-1,-1)[j%4]
            return ((x*.46*r,y,z*.42*r),(0,1,0),(x*r,z*r),.86+.14*r)
        p.grid(china,WHITE,[[corner(j,r,y) for j in [i,i+1]] for r,y in [(.07,.065),(1,.091)]],True)
    for sign in [-1,1]:
        b(china,WHITE,.473*sign,.085,0,.054,.092,.91,.012)
        b(china,WHITE,0,.085,.433*sign,.944,.092,.054,.012)
        for i in range(9):
            z = .075*(i-4)
            for n in range(3):
                x = .137+.104*n
                top = .065+.026*(max(x/.46,abs(z)/.42)-.07)/.93
                b(china,'e2eae4',sign*x,top,z,.092,.008,.016)
    c(rubber,INK,0,.065,0,.048,.004,24,True)
    c(metal,STEEL,0,.069,0,.041,.004,24,True)
    for i in range(8):
        a = tau*i/8
        c(rubber,INK,.028*cos(a),.073,.028*sin(a),.005,.001,6,True)
    b(panel,'7d9898',0,1.108,-.424,.928,1.984,.043,.012)
    for j in range(10):
        for i in range(5):
            b(panel,['b4d1c8','aec8bf','bad3c8'][(i+j*2)%3] if j!=5 else '528884',
              (i-2)*.178,.231+j*.196,-.397,.174,.192,.014)
    for s in [-1,1]:
        for z in [-.403,.414]:
            b(metal,STEEL,s*.456,1.11,z,.033,1.98,.038,.008)
        for y in [.149,2.08]:
            b(metal,STEEL,s*.456,y,.006,.031,.035,.84,.006)
        pane(s*.456,.006,.81,True)
        for y in [.57,1.63]:
            b(panel,'a9cfc7',s*.456,y,0,.012,.025,.79)
    # Sliding handset, hose, thermostatic mixer and wall brackets.
    c(metal,STEEL,0,.993,-.334,.014,.926,16,True)
    for y in [.996,1.79]:
        c(metal,STEEL,0,y,-.395,.032,.077)
    b(metal,STEEL,0,.947,-.32,.342,.059,.083,.018)
    for s in [-1,1]:
        c(metal,STEEL,s*.129,.947,-.322,.034,.076)
        c(panel,'bd6551' if s>0 else '407799',s*.129,.947,-.245,.021,.004)
    p.tube(metal,STEEL,[(.09,.924,-.316),(.12,.52,-.284),(.104,.444,-.264),(.064,.41,-.256),(-.04,.41,-.256),(-.089,.46,-.256),(-.099,.61,-.255),(-.034,1.58,-.252),(0,1.862,-.30),(0,1.987,-.30),(0,2.042,-.253),(0,2.042,-.146)],.011)
    c(metal,STEEL,0,2.014,-.15,.098,.042,32,True)
    c(rubber,INK,0,2.01,-.15,.088,.007,28,True)
    for j in range(16):
        a = tau*j/16
        c(china,WHITE,.064*cos(a),2.006,-.15+.064*sin(a),.004,.006,6,True)
    b(metal,STEEL,.294,1.177,-.309,.253,.021,.158,.008)
    for i,col in enumerate(['cc8546','f5eee0','417b78']):
        x = .214+.077*i
        h = [.156,.192,.117][i]
        c(panel,col,x,1.188,-.304,.032,h,12,True)
        c(rubber,INK,x,1.188+h,-.304,.02,.025,12,True)
        b(china,WHITE,x,1.188+h*.51,-.272,.037,.05,.004)
    c(metal,STEEL,0,1.86,-.354,.027,.085)
    for y in [.38,1.67]:
        c(metal,STEEL,-.431,y,.428,.021,.115,16,True)
    p.hinge('ShowerDoor',(-.431,.14,.428))
    for x in [-.416,.416]:
        b(metal,STEEL,x,1.11,.423,.029,1.936,.03,.006)
    for y in [.157,2.064]:
        b(rubber,INK,0,y,.423,.814,.022,.025)
    pane(0,.423,.81)
    for y in [.57,.602,1.598,1.63]:
        b(metal,STEEL,0,y,.424,.815,.008,.005)
    for y in [.81,1.19]:
        c(metal,STEEL,.344,y,.404,.022,.04)
    c(metal,STEEL,.344,.798,.444,.016,.408,14,True)
    p.save('src/building/assets/shower.glb',{'hearth_kind':'prop'})


def bookcase():
    p = Piece('Bookcase.kit',True)
    b,c = p.box,p.disc
    oak = p.material('Bookcase_wood',.48,relief='oak')
    paper = p.material('Paper',.78)
    metal = p.material('Brass',.29,.69)
    # Recesses and the projecting shadow lines of the cornice.
    b(oak,DARK,0,.883,-.162,.839,1.57,.036)
    b(oak,DARK,0,.272,0,.765,.291,.266)
    for y,w,h,d,col in [(.064,.9,.066,.336,DARK),(.116,.9,.04,.35,WALNUT),
                        (.433,.873,.043,.338,WALNUT),(1.62,.87,.048,.31,DARK),
                        (1.657,.896,.033,.334,'b07247'),(1.696,.92,.048,.36,WALNUT)]:
        b(oak,col,0,y,0,w,h,d,.009)
    for s in [-1,1]:
        for z in [-.115,.115]:
            b(oak,DARK,s*.397,.032,z,.084,.064,.08,.008)
        b(oak,WALNUT,s*.405,.862,-.006,.056,1.529,.306,.006)
        b(oak,'a96741',s*.405,.87,.145,.066,1.472,.031,.006)
        b(oak,DARK,s*.405,.904,.161,.018,1.29,.005)
        for y in [.2,1.536]:
            b(oak,WALNUT,s*.405,y,.14,.081,.083,.058,.006)
        b(oak,DARK,s*.185,.275,.105,.37,.273,.049)
        for y in [.205,.343]:
            b(oak,'9d603c',s*.185,y,.139,.355,.126,.033,.006)
            b(oak,WALNUT,s*.185,y,.158,.305,.084,.01,.004)
            c(metal,BRASS,s*.185,y,.163,.024,.005)
            c(metal,'efc37a',s*.185,y,.168,.014,.012)
    rng = Random(54)
    palette = ['345858','b66244','35536b','a47839','6d3231','69816c','825248','d7b578']
    for row in range(4):
        y = .456+row*.288
        if row:
            b(oak,WALNUT,0,y-.018,0,.763,.036,.303,.006)
        # Horizontal folios alternate sides. Each book has two covers and a page block.
        side = (-1)**row
        if row==2:
            b(oak,DARK,.22,y+.115,.059,.201,.229,.031,.006)
            b(metal,BRASS,.22,y+.115,.076,.183,.211,.009)
            b(paper,'f7e6bf',.22,y+.115,.082,.166,.192,.005)
            b(paper,'739e9a',.22,y+.12,.086,.13,.144,.004)
            c(paper,'f9cd7a',.248,y+.149,.09,.026,.002)
            for x,h,col in [(.19,.066,'446b65'),(.24,.042,'254853')]:
                b(paper,col,x,y+.064,.092,.077,h,.004,0,.13)
        else:
            a = y
            for i in range([4,3,0,5][row]):
                w,h = rng.uniform(.187,.22),rng.uniform(.027,.043)
                x = side*(.23+rng.uniform(-.017,.017))
                col = rng.choice(palette)
                b(paper,'e5ca99',x,a+h/2,.021,w-.009,h,.182)
                for edge in [a+.002,a+h-.002]:
                    b(paper,col,x,edge,.021,w,.004,.191)
                b(paper,col,x+w*.46,a+h/2,.116,.015,h,.006)
                a += h+.002
        x = -.365
        while x<.065:
            w,h = rng.uniform(.031,.053),rng.uniform(.164,.25)
            angle = -.16*side if x>.012 else 0
            mid = (x+w/2)*side
            front = rng.uniform(.084,.126)
            col = rng.choice(palette)
            b(paper,col,mid,y+h/2,front-.091,w,h,.182,0,angle)
            b(paper,'f1ddb9',mid-sin(angle)*(h/2-.008),y+h-.007,front-.093,w-.008,.012,.163,0,angle)
            for level in [.16,.82] if rng.random()>.4 else [.67]:
                dy = h*(level-.5)
                b(paper,'dfbb76',mid-sin(angle)*dy,y+h/2+dy,front+.001,w*.89,.006,.003,0,angle)
            if rng.random()>.46:
                b(paper,'e8d5ab',mid,y+h*.52,front+.002,w*.68,.051,.004,0,angle)
            x += w+.004
    p.save('src/building/assets/bookcase.glb',dict(hearth_kind='prop',hearth_status='stylized',name=p.name))


def bed():
    p = Piece('double_bed')
    b,c = p.box,p.disc
    oak = p.material('oak',.52,relief='oak')
    linen = p.material('linen',.92,relief='linen')
    quilt = p.material('clay',.86,relief='linen')
    brass = p.material('brass',.29,.73)
    for s in [-1,1]:
        for z,h in [(-1.01,1.092),(1.01,.59)]:
            b(oak,WALNUT,s*.80,h/2,z,.084,h,.084,.012)
            for y in [.074,h-.045]:
                c(brass,BRASS,s*.80,y,z,.044,.018,16,True)
            c(oak,'ad7047',s*.8,h,z,.042,.043,16,True)
        b(oak,DARK,s*.757,.343,0,.072,.164,1.955,.008)
        b(oak,'ae724b',s*.77,.412,0,.079,.041,1.955,.007)
        b(oak,WALNUT,0,.345,s*1.01,1.536,.179,.066,.009)
        b(oak,'aa6b45',0,.455,s*1.01,1.559,.051,.074,.009)
    b(oak,DARK,0,.756,-1.009,1.54,.596,.066,.012)
    for i in range(7):
        b(oak,'9e6541',(i-3)*.21,.798,-.965,.196,.455,.039,.012)
    b(oak,'b07950',0,1.058,-1.001,1.565,.073,.098,.017)
    b(oak,DARK,0,1.016,-.953,1.522,.018,.024)
    b(linen,'e7dbbd',0,.544,0,1.54,.259,1.906,.096)
    # Piping round the mattress: a cord that follows its rounded corners.
    for y in [.480,.608]:
        cord = [(x*(.674+.0925*cos(t)),y,z*(.857+.0925*sin(t))) for x,z,ts in
                ((1,1,(0,1,2,3,4)),(-1,1,(4,3,2,1,0)),(-1,-1,(0,1,2,3,4)),(1,-1,(4,3,2,1,0))) for t in (k*tau/16 for k in ts)]
        p.tube(linen,WHITE,cord+cord[:1],.0085,6)
    for s in [-1,1]:
        def puff(x,y,z):
            bulge = (1-(x/.355)**2)*(1-(z/.22)**2)
            return (x,y*(1+.45*bulge)-.19*z+.01*cos(21*x),z),.81+.19*bulge
        b(linen,WHITE,s*.37,.754,-.699,.704,.149,.438,.073,.024*s,puff)
        b(linen,'d3ba95',s*.37,.753,-.699,.709,.012,.443,.005,.024*s,puff)
        b(linen,'608580',s*.329,.807,-.541,.535,.147,.297,.07,-.037*s,puff)
    # A continuous quilt surface over both sides. Channel seams compress the filling.
    def surface(a,t):
        x = a*.839
        z = -.498+t*1.481
        side = max(0,(abs(a)-.89)/.11)
        foot = max(0,(t-.938)/.062)
        folds = .009*sin(17*x+3*z)+.006*sin(28*z+5*x)+.003*cos(41*x-13*z)
        channel = (.5+.5*cos(9*tau*a+2.3*sin(11*a)+.41*sin(6*z+17*a)))**4
        y = .765+folds-(.012+.007*cos(19*x))*channel-.135*side**2-.075*foot**2
        return (x*(1-.032*side**3)+folds*side,y,z-.027*foot**3)
    def sample(i,j):
        a,t = i/30-1,j/40
        def delta(u,v):
            return [b-c for b,c in zip(surface(a+u,t+v),surface(a-u,t-v))]
        n = unit(cross(delta(0,.001),delta(.001,0)))
        shade = .98-.15*(.5+.5*cos(9*tau*a+2.3*sin(11*a)))**4-.19*max(0,abs(a)-.85)*6
        return surface(a,t),n,(a*1.68+.24*max(0,(abs(a)-.89)/.11)**2*(1 if a>0 else -1),t),shade
    p.grid(quilt,'ffffff',[[sample(i,j) for i in range(61)] for j in range(41)],True)
    for s in [-1,1]:
        p.tube(quilt,'ffffff',[surface(s,i/40) for i in range(41)],.009,6)
    p.tube(quilt,'ffffff',[surface(i/30-1,1) for i in range(61)],.009,6)
    b(quilt,'ffffff',0,.774,-.406,1.656,.113,.221,.054)
    b(quilt,'ffffff',0,.797,-.306,1.606,.024,.045,.011)
    p.save('public/models/props/bedroom/double-bed.glb',dict(hearth_status='stylized',hearth_kind='bedroom_prop',hearth_id='double-bed'))


if __name__ == '__main__':
    washer()
    shower()
    bookcase()
    bed()
