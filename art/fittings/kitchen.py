"""Ash appliances and fitted cabinets. Run with python3 -B art/fittings/kitchen.py."""
from math import sin, cos, tau
from build import laundry, Piece, ENAMEL, WHITE, STEEL, INK, WALNUT, BRASS, DARK


class Fitting(Piece):
    def __init__(self,name,sideways=False):
        super().__init__(name,sideways)
        self.paint = self.material('Porcelain',.36,.015)
        self.steel = self.material('Nickel',.23,.76)
        self.dark = self.material('CastIron',.64,.18,base='455359') if name=='Range.kit' else self.material('Gasket',.67)

    def pull(self,x,y,z,length,vertical=False,col=STEEL,reach=1):
        # Curled ends with mounting collars.
        path = []
        for a,h in [(-.5,0),(-.5,.029),(-.45,.039),(.45,.039),(.5,.029),(.5,0)]:
            path.append((x+(0 if vertical else a*length),y+(a*length if vertical else 0),z+h*reach))
        self.tube(self.steel,col,path,.012,10)
        for a in [-.5,.5]:
            self.disc(self.steel,col,x+(0 if vertical else a*length),y+(a*length if vertical else 0),z-.006,.021,.014,12)

    def control(self,x,y,z,r=.026,angle=0):
        self.disc(self.dark,INK,x,y,z,r+.004,.009,20)
        self.disc(self.steel,STEEL,x,y,z+.008,r,.022,20)
        self.disc(self.paint,ENAMEL,x,y,z+.029,r-.004,.004,20)
        self.box(self.dark,INK,x-r*.5*sin(angle),y+r*.5*cos(angle),z+.034,.004,r*.7,.003,0,angle)

    def feet(self,x,z):
        for i in [-1,1]:
            for j in [-1,1]:
                self.disc(self.dark,INK,i*x,0,j*z,.031,.083,12,True)

    def write(self,stem):
        self.save('src/building/assets/'+stem+'.glb',dict(hearth_kind='prop'))


def dryer():
    p = Fitting('Dryer.kit',True)
    b,c,t = p.box,p.disc,p.turn
    a,s,r = p.paint,p.steel,p.dark
    p.feet(.254,.218)
    b(a,ENAMEL,0,.469,-.024,.634,.81,.612,.021)
    b(r,INK,0,.876,-.015,.617,.012,.594)
    b(a,ENAMEL,0,.906,-.015,.64,.048,.613,.011)
    b(r,'7d8688',0,.468,.279,.61,.793,.012)
    b(a,ENAMEL,0,.436,.285,.615,.562,.025,.009)
    b(a,'e1e5e6',0,.108,.284,.613,.085,.027,.009)
    for j in range(4):
        for x in [-.169,0,.169]:
            b(r,'657076',x,.086+j*.014,.298,.145,.007,.003)
    b(a,ENAMEL,0,.793,.283,.62,.137,.03,.008)
    for i in range(2):
        x = -.206+.159*i
        p.control(x,.797,.299,.041,.38-i*.52)
        for j in range(11):
            angle = -.41+j*.395
            b(r,INK,x+.054*cos(angle),.797+.054*sin(angle),.3,.009,.004,.003,0,angle)
    for i in range(3):
        x = .103+.066*i
        c(r,'4b585d',x,.786,.297,.019,.009,16)
        c(a,'e4ac5d' if i==1 else '8ba99d',x,.836,.297,.007,.004,10)
    # A deep cream port, darker perforated drum and a lint hatch below.
    for m,col,profile in [
        (a,'dfe3e0',[(.19,.293),(.19,.322),(.168,.324)]),
        (r,INK,[(.168,.335),(.143,.309),(0,.308)]),
        (s,'829395',[(.14,.311),(.12,.314),(0,.313)])]:
        t(m,col,0,.44,0,profile,40)
    # Two foreshortened paddles disappear behind a small load of towels.
    for angle in [.45,2.5]:
        u,v = cos(angle),sin(angle)
        p.tube(s,'b3bec1',[(.079*u,.44+.079*v,.314),(.122*u,.44+.122*v,.326),
                           (.146*u,.44+.146*v,.333)],.014,10)
    cloth = p.material('Towels',.92)
    p.hinge('Load',(0,.44,.33))
    laundry(p,cloth,['de8656','83c9b8','f7dda1'],.331)
    glass = p.material('Smoked port',.19,.09,.31)
    p.hinge('Door',(-.222,.44,.312))
    for m,col,profile in [
        (a,ENAMEL,[(.196,.3),(.236,.3),(.239,.318),(.23,.338),(.195,.342),(.187,.331)]),
        (s,STEEL,[(.19,.33),(.18,.339),(.167,.334),(.167,.31),(.196,.3)])]:
        t(m,col,0,.44,0,profile,40)
    t(glass,'304757',0,.44,0,[(.167,.334),(.144,.34),(.084,.347),(0,.349)],40)
    b(r,INK,-.212,.44,.337,.026,.112,.018,.009)
    b(s,STEEL,.222,.44,.318,.037,.086,.03,.005)
    p.write('dryer')


def fridge():
    p = Fitting('Fridge.kit')
    b,c = p.box,p.disc
    a,s,r = p.paint,p.steel,p.dark
    p.feet(.275,.25)
    # A case with a room in it: the doors open (nodes DoorLow and DoorTop, hung on +X).
    for x in [-.331,.331]:
        b(a,ENAMEL,x,.907,-.044,.036,1.706,.562,.012)
    for y,h in [(.081,.054),(1.21,.05),(1.743,.034)]:
        b(a,ENAMEL,0,y,-.044,.664,h,.562,.008)
    b(a,ENAMEL,0,.907,-.307,.664,1.67,.036,.006)
    for y,h in [(.661,1.05),(1.48,.49)]:
        b(a,WHITE,0,y,-.284,.626,h,.012)
        for x in [-.31,.31]:
            b(r,INK,x,y,.24,.026,h,.014,.004)
    for y in [.36,.62,.9,1.45]:
        b(s,'d8e4e2',0,y,-.05,.622,.012,.45,.003)
        b(s,STEEL,0,y+.006,.178,.622,.022,.012,.004)
    # Something to eat: a drawer of greens, milk, jars, a covered dish, a cheese and what is frozen.
    b(a,'cfe0d8',0,.225,-.05,.58,.2,.42,.012)
    b(s,STEEL,0,.29,.166,.18,.014,.014,.004)
    for x,z,col,h in [(-.23,.02,WHITE,.21),(-.145,-.03,'e9b44c',.16),(-.06,.04,'a8413a',.13)]:
        c(a,col,x,.368,z,.034,h,12,True)
        c(s,STEEL,x,.368+h,z,.022,.02,10,True)
    b(a,'f0c75e',.16,.408,.0,.17,.075,.13,.008,0)
    c(a,'d9774f',.02,.627,.02,.1,.055,18,True)
    c(a,'f5ead2',.02,.682,.02,.092,.012,18,True)
    for x,z,col in [(-.2,.03,'7fae5a'),(-.14,-.05,'8fbb62'),(.2,.05,'c9543f'),(.24,-.03,'d8623f'),(.16,-.04,'c24b3a')]:
        c(a,col,x,.627,z,.038,.066,12,True)
    for x,col in [(-.18,'7f9fb8'),(.02,'e8e1cf'),(.19,'c98a62')]:
        b(a,col,x,.955,-.02,.14,.098,.19,.01)
    for x,col in [(-.14,'86b3c9'),(.13,'dfe9ec')]:
        b(a,col,x,1.51,-.03,.2,.108,.24,.01)
    b(s,STEEL,0,.082,.237,.635,.073,.03,.006)
    for i in range(19):
        b(r,INK,(i-9)*.03,.081,.254,.015,.043,.004)
    for node,y,h,grip in [('DoorTop',1.476,.523,1.408),('DoorLow',.661,1.086,1.01)]:
        p.hinge(node,(.332,y,.262))
        b(a,ENAMEL,0,y,.271,.694,h,.054,.023)
        b(a,WHITE,0,y,.243,.6,h-.09,.01,.006)
        p.pull(-.262,grip,.296,.282,True)
        for level in [y-h*.41,y+h*.41]:
            b(s,STEEL,.332,level,.249,.032,.066,.049,.006)
    # A rack with bottles inside the door, a postcard and a grocery list under a pair of button magnets.
    for y in [.38,.7]:
        b(s,STEEL,-.01,y,.208,.52,.03,.06,.006)
        for x,col in [(-.17,'5c7f4a'),(-.02,'b9473c'),(.14,'e2c266')]:
            c(a,col,x,y+.01,.208,.026,.15,10,True)
    b(a,'f3e8c9',.105,1.018,.3,.15,.19,.003,0,-.11)
    for j in range(5):
        b(r,'6b7470',.092,1.051-j*.021,.303,.085-.008*(j%3),.004,.002,0,-.11)
    p.group = p.groups['DoorTop']
    b(a,WHITE,-.071,1.434,.3,.177,.127,.003,0,.13)
    b(a,'558489',-.071,1.434,.303,.154,.098,.003,0,.13)
    c(a,'f5cb76',-.043,1.456,.305,.019,.003)
    for x,y,col in [(.1,1.102,'cf6946'),(-.105,1.486,'d9a455'),(.215,1.333,'417677')]:
        p.group = p.groups['DoorTop' if y>1.21 else 'DoorLow']
        c(r,INK,x,y,.299,.02,.009)
        c(a,col,x,y,.307,.018,.007)
    p.group = p.groups['DoorTop']
    b(s,STEEL,.189,1.623,.3,.183,.04,.006,.003)
    b(a,'436466',.189,1.623,.305,.146,.016,.004)
    p.fixed()
    for x in [-.271,.271]:
        b(s,STEEL,x,1.747,.231,.063,.02,.086,.007)
    # Exposed condenser lines on the rear service panel.
    for i in range(8):
        y = .38+.103*i
        p.tube(r,INK,[(-.24,y,-.323),(-.24,y+.02,-.329),(.24,y+.02,-.329),(.24,y+.06,-.329)],.006,8)
    p.write('fridge')


def stove():
    p = Fitting('Range.kit')
    b,c = p.box,p.disc
    a,s,r = p.paint,p.steel,p.dark
    p.feet(.302,.233)
    b(a,ENAMEL,0,.479,-.02,.741,.835,.58,.023)
    b(r,INK,0,.883,-.01,.752,.035,.6,.011)
    b(a,ENAMEL,0,.956,-.268,.76,.226,.077,.017)
    b(r,INK,0,.989,-.227,.172,.063,.009,.004)
    for j in range(4):
        b(a,'91edcf',(j-1.5)*.028,.99,-.22,.012,.027,.003)
    b(r,INK,0,.444,.274,.718,.674,.012)
    b(a,ENAMEL,0,.166,.284,.704,.122,.042,.013)
    b(a,ENAMEL,0,.489,.286,.706,.506,.04,.012)
    b(s,STEEL,0,.457,.309,.59,.319,.015,.007)
    window = p.material('OvenWindow',.19,.22,base='263941')
    b(window,'1d3038',0,.457,.318,.568,.295,.008,.004)
    for y in [.353,.446,.537]:
        b(s,'606e6d',0,y,.323,.509,.009,.002)
    p.pull(0,.685,.307,.56)
    p.pull(0,.177,.306,.27)
    b(a,ENAMEL,0,.817,.285,.735,.108,.05,.012)
    for i in range(5):
        p.control((i-2)*.139,.816,.309,.031,[0,.46,0,-.51,0][i])
    for i in [-1,1]:
        for j in [-1,1]:
            x,z = i*.176,j*.126+.02
            radius = .092 if i==j else .074
            c(s,STEEL,x,.9,z,radius,.009,24,True)
            c(r,INK,x,.908,z,radius*.75,.019,24,True)
            for k in range(4):
                u,v = cos(tau*k/4),sin(tau*k/4)
                b(r,'455359',x+.096*u,.925,z+.096*v,.019+.072*abs(u),.05,.019+.072*abs(v),.005)
    p.write('range')


def tap(p,x,y,z):
    for side in [-1,1]:
        p.disc(p.steel,STEEL,x+side*.087,y,z,.026,.055,16,True)
        p.box(p.steel,STEEL,x+side*.113,y+.061,z,.083,.018,.025,.008)
        p.disc(p.paint,'b85645' if side<0 else '4e879f',x+side*.087,y+.07,z,.009,.003,10,True)
    p.disc(p.steel,STEEL,x,y,z,.033,.021,18,True)
    p.tube(p.steel,STEEL,[(x,y,z),(x,y+.15,z),(x,y+.182,z+.015),(x,y+.194,z+.05),
                          (x,y+.194,z+.121),(x,y+.179,z+.154),(x,y+.129,z+.154)],.015,12)
    p.disc(p.steel,STEEL,x,y+.115,z+.154,.02,.028,16,True)


def cabinet(sink):
    p = Fitting('Sink.kit' if sink else 'Counter.kit')
    b,c = p.box,p.disc
    a,s,r = p.paint,p.steel,p.dark
    oak = p.material('SinkWood' if sink else 'CounterWood',.5,relief='oak')
    width,depth = (1.3,.56) if sink else (1.51,.66)
    front = depth/2-.071
    b(oak,DARK,0,.068,-.029,width-.118,.136,depth-.122,.008)
    if sink:
        # Hollow the carcase above the shelf, behind the false drawer.
        b(oak,WALNUT,0,.413,-.028,width-.036,.626,depth-.092,.012)
        for side in (-1,1):
            b(oak,WALNUT,side*.454,.783,-.028,.356,.134,depth-.092,.008)
        b(oak,WALNUT,0,.783,-.217,.558,.134,.085,.006)
    else:
        b(oak,WALNUT,0,.475,-.028,width-.036,.75,depth-.092,.012,upright=True)
    b(r,'482f24',0,.469,front,width-.071,.722,.014)
    for i in range(3):
        w = (width-.086)/3
        x = (i-1)*w
        for y,h in ([(.23,.22),(.469,.227),(.712,.237)] if i==2 else [(.39,.547),(.754,.143)]):
            b(oak,'a37145',x,y,front+.02,w-.009,h,.035,.006)
            b(oak,'80533c',x,y,front+.039,w-.067,h-.06,.01,.004)
            if h>.5:
                p.pull(x+(.14 if i==0 else -.14),.553,front+.044,.124,True,BRASS)
            else:
                p.pull(x,y,front+.044,.132,False,BRASS)
    if not sink:
        b(a,'d7cebd',0,.868,.015,width,.064,.69,.014)
        # A framed back within the slab overhang for freestanding islands.
        for i in range(4):
            b(oak,'ab7348',(i-1.5)*.472,.467,-.319,.053,.724,.021,.004)
        for level in (.14,.794):
            b(oak,'ab7348',0,level,-.318,1.454,.068,.018,.004)
        for i in range(2):
            b(oak,DARK,0,.824-i*.022,.3,width-.02,.015,.041,.004)
        # Carry the edge detail round both exposed ends, leaving the worktop clear.
        for sign in [-1,1]:
            for z in [-.232,.196]:
                b(oak,'ad7047',sign*(width/2-.015),.48,z,.022,.681,.053,.006)
        p.write('counter')
        return
    # Split slab around the basin. A closed pan stands below the bevelled rim.
    for sign in [-1,1]:
        b(a,'dad6c7',sign*.461,.873,0,.378,.054,.56,.009)
    for z,d in [(-.213,.134),(.239,.082)]:
        b(a,'dad6c7',0,.873,z,.549,.054,d,.007)
    # A satin pan scatters the sky colour. Keep polished nickel for the rim and tap.
    b(a,'b8b9b5',0,.743,.026,.552,.013,.351)
    for x in [-.268,.268]:
        b(a,'c7c8c4',x,.825,.026,.017,.169,.353,.006)
    for z in [-.14,.192]:
        b(a,'c7c8c4',0,.825,z,.53,.168,.016,.006)
    for i in range(7):
        b(s,STEEL,.318+i*.042,.901,.021,.009,.005,.312,.002)
    c(r,INK,0,.75,-.079,.041,.004,24,True)
    c(s,STEEL,0,.754,-.079,.029,.003,20,True)
    tap(p,0,.9,-.217)
    p.write('sink')



def compact_sink():
    """The seven furnished kitchens use the narrow room prop, facing local +Z."""
    p = Fitting('KitchenSink')
    b,c = p.box,p.disc
    oak = p.material('SinkWood',.5,relief='oak')
    # Recess the toe kick and leave room for the basin behind the false front.
    b(oak,DARK,0,.068,-.026,.66,.136,.39,.008)
    b(oak,WALNUT,0,.411,-.025,.744,.59,.425,.012)
    for side in (-1,1):
        b(oak,WALNUT,side*.354,.773,-.025,.036,.155,.425,.006)
        b(oak,'ad7047',side*.37,.472,-.192,.015,.684,.053,.005)
    b(oak,DARK,0,.773,-.224,.70,.156,.023)
    b(p.dark,'482f24',0,.477,.182,.722,.736,.014)
    for side in (-1,1):
        x=side*.178
        b(oak,'a37145',x,.398,.201,.348,.55,.034,.006)
        b(oak,'80533c',x,.398,.22,.281,.479,.01,.004)
        p.pull(side*.055,.55,.224,.124,True,BRASS,.60)
    b(oak,'a37145',0,.759,.201,.706,.149,.034,.007)
    b(oak,'80533c',0,.759,.22,.637,.087,.01,.004)
    # Continuous bottom below the basket, with deep walls and a rolled rim.
    for side in (-1,1):
        b(p.paint,'d7cebd',side*.318,.868,0,.144,.064,.52,.008)
        b(p.paint,'c7c8c4',side*.242,.818,.029,.016,.172,.326,.006)
        b(p.steel,STEEL,side*.247,.901,.029,.026,.014,.336,.006)
    for z,d in [(-.197,.126),(.226,.068)]:
        b(p.paint,'d7cebd',0,.868,z,.498,.064,d,.007)
    for z in (-.128,.186):
        b(p.paint,'c7c8c4',0,.818,z,.48,.172,.016,.006)
        b(p.steel,STEEL,0,.901,z,.50,.014,.024,.006)
    b(p.paint,'bbbfbc',0,.736,.029,.486,.018,.319,.006)
    # Offset the strainer towards the tap so the near lip does not hide it.
    c(p.dark,INK,0,.744,-.068,.046,.005,24,True)
    c(p.paint,WHITE,0,.749,-.068,.037,.003,24,True)
    for i in range(8):
        c(p.dark,INK,.023*cos(i*tau/8),.752,-.068+.023*sin(i*tau/8),.005,.002,8,True)
    tap(p,0,.9,-.195)
    p.save('public/models/props/kitchen/sink.glb',dict(hearth_kind='prop'))

if __name__ == '__main__':
    dryer()
    fridge()
    stove()
    cabinet(False)
    cabinet(True)
    compact_sink()
