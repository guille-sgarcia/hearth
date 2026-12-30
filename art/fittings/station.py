"""Lane constabulary. Rebuild with python3 -B art/fittings/station.py.

Dimensions in Station.Plan world metres. The glTF origin sits at the centre of
the ground floor. The roof and front share a cutaway, including the porch.
"""
import json
from math import pi, sin, cos
from kit import Piece, ROOT

p = Piece('Yard')
stone = p.material('Limestone', .87)
metal = p.material('Enamel', .38, .32)
wood = p.material('Timber', .64, relief='oak')
cloth = p.material('Wool', .89, relief='linen')
light = p.material('Opal', .23)
navy, slate, gold = '203d52', '445964', 'e1b969'
cream, pale, paper = 'e4cda6', 'c1d4ce', 'fff1cf'
oak, blue, red = 'a36945', '407780', 'ab5140'


def b(c,x,y,z,w,h,d,r=0,m=stone,angle=0):
    p.box(m,c,x-76,y,z+19,w,h,d,r,angle)


def tube(c,path,r=.018):
    p.tube(metal,c,[(x-76,y,z+19) for x,y,z in path],r)


def disc(c,x,y,z,r,h,up=False,m=metal):
    p.disc(m,c,x-76,y,z+19,r,h,24,up)


def board(x,z,side=False):
    def layer(c,u,y,v,w,h,d):
        if side:
            b(c,x+v,y,z+u,d,h,w)
        else:
            b(c,x+u,y,z+v,w,h,d)
    layer(navy,0,1.18,0,1.8,1.34,.12)
    layer('a6764a',0,1.18,.065,1.69,1.23,.025)
    for u in (-.73,.73):
        layer(navy,u,.29,0,.09,.58,.08)
    points = []
    for i,(u,y) in enumerate([(-.6,1.45),(-.27,1.04),(.05,1.45),(.34,.98),(.61,1.45)]):
        layer([paper,cream,pale][i%3],u,y,.09,.29,.35,.014)
        layer(red,u,y+.13,.106,.04,.04,.02)
        for j in range(3):
            layer(slate,u,y+.055-j*.065,.101,.21-j*.025,.018,.006)
        points.append((x+.13,y+.13,z+u))
    if side:
        tube(red,points,.011)


# Paving, planting and street fittings remain visible during cutaway.
b('c4b6a2',76,.012,-19,16.25,.024,12.25)
for i in range(5):
    b('c4b6a2',76,.016+i*.006,-10.33-i*.56,2.16,.032+i*.012,.545,.01)
board(79,-12.5)
for x in (69,70,71,82,83):
    b('625f50',x,.14,-12.27,.98,.28,.57,.025)
    for j in range(3):
        b(['506845','60794c','647f55'][j],x+(j-1)*.32,.46,-12.27,.43,.46+.08*cos(x+j),.56,.09)
for x in (72,72.58,73.16):
    tube(navy,[(x,0,-12.5),(x,.66,-12.5),(x,.76,-12.4),(x,.76,-11.87),(x,.66,-11.77),(x,0,-11.77)],.037)
for x in (80.24,81.25):
    b(navy,x,.22,-11.74,.09,.44,.52,.015,metal)
    b(navy,x,.63,-11.98,.07,.53,.07)
for i in range(5):
    b(oak,80.75,.46 if i<3 else .65+(i-3)*.16,-11.91+i*.16 if i<3 else -11.94,1.5,.05 if i<3 else .13,.14 if i<3 else .05,.009,wood)
disc(navy,83.7,0,-11.72,.17,.24,True)
disc(gold,83.7,.24,-11.72,.045,4.2,True)
for j in range(9):
    b(navy if j!=3 else gold,83.62-j*.115,4.02,-11.72+.08*sin(j),.12,.64,.045,0,cloth)

p.hinge('Facade',(0,0,0))
for x in (68,84):
    b('ae6249',x,1.44,-19,.22,2.88,12)
    b(cream,x,.35,-19,.33,.7,12)
    for z in (-23,-19,-15):
        b(navy,x,1.6,z,.34,1.63,1.52,.025)
        b('82a3ac',x,1.6,z,.36,1.43,1.32)
        b(cream,x,1.6,z,.39,1.5,.07)
        b(cream,x,.8,z,.47,.13,1.69)
b('aa5c44',76,1.44,-25,16,2.88,.22)
for x in (71.45,80.55):
    b('934b38',x,1.44,-13,6.9,2.88,.22)
    for j in range(15):
        for i in range(13):
            width = 6.9/12
            u = max(0,i-.5*(j%2))
            v = min(12,i+1-.5*(j%2))
            if u<v:
                b(['b86950','b86547','c07257','b66048'][(j*j+i*7+j*i)%4],x-3.45+(u+v)*width/2,.1+j*.19,-12.877,(v-u)*width-.012,.179,.045)
    for j in range(2):
        for i in range(8):
            b('c3b194',x+(i-3.5)*.861,.155+j*.31,-12.84,.85,.304,.17,.012)
    b(cream,x,.67,-12.83,6.92,.11,.23,.012)
for x in (69.45,71.97,81.15,83):
    b(navy,x,1.66,-12.81,1.55,1.7,.14,.026)
    b('79a0b2',x,1.66,-12.73,1.34,1.5,.035)
    for dx in (-.72,0,.72):
        b(cream,x+dx,1.66,-12.65,.084,1.62,.16,.012)
    for y in (.84,1.9,2.48):
        b(cream,x,y,-12.65,1.69 if y!=1.9 else 1.45,.14 if y!=1.9 else .065,.22,.012)
# Glazed oak doors below a transom. Entering the lobby removes this group.
for sign in (-1,1):
    x = 76 + sign*.54
    b(navy,x,1.19,-13,1.074,2.36,.13,.015)
    b(oak,x,1.16,-12.925,.96,2.17,.066,.014,wood)
    b(navy,x,1.61,-12.875,.8,1.11,.062,.012)
    b('63869b',x,1.61,-12.838,.69,1.01,.025)
    for y in (1.43,1.8):
        b(cream,x,y,-12.81,.71,.037,.04)
    b(cream,x,1.62,-12.81,.033,1.02,.04)
    b(navy,x,.56,-12.877,.78,.71,.05,.01)
    b(oak,x,.56,-12.843,.69,.61,.042,.012,wood)
    u = 76+sign*.18
    tube(gold,[(u,.83,-12.85),(u,.83,-12.74),(u,1.13,-12.74),(u,1.13,-12.85)],.026)
b(navy,76,2.6,-13,2.25,.5,.2)
for i in range(6):
    b('789aa4',75.13+i*.348,2.6,-12.88,.29,.36,.04)
for x in (74.46,77.54):
    b(cream,x,.23,-11.69,.44,.46,.44,.027)
    b(navy,x,1.46,-11.69,.27,2.06,.27,.025,metal)
    b(cream,x,2.46,-11.69,.42,.18,.42,.02)
    b(navy,x,1.31,-12.87,.27,2.62,.32,.015)
    for y in (1.85,2.23):
        b(gold,x,y,-11.53,.27,.05,.25,.009,metal)
    b('379aff',x,2.04,-11.5,.21,.34,.22,.035,light)
for j in range(2):
    b(cream,76,.026+j*.033,-12.22-j*.28,3.58-j*.18,.052+j*.066,1.58-j*.56,.02)
b(navy,76,2.67,-12.12,3.98,.38,1.69,.035,metal)
b(gold,76,2.9,-12.12,4.1,.11,1.8,.02,metal)
# Front-facing gable clock and a copper ridge.
for j in range(17):
    b(navy,76,2.98+j*.105,-12.28,4.1-j*.23,.11,1.85)
for sign in (-1,1):
    b(cream,76+sign*1.045,3.91,-12.26,2.93,.16,2.18,.022,stone,-sign*.746)
disc(gold,76,3.69,-11.31,.65,.1)
disc(paper,76,3.69,-11.2,.55,.035)
for i in range(12):
    a = i*pi/6
    b(navy,76-.47*sin(a),3.69+.47*cos(a),-11.153,.035,.082,.02,angle=a)
for a,h in ((1.04,.32),(-1.04,.43)):
    b(navy,76-h/2*sin(a),3.69+h/2*cos(a),-11.125,.043,h,.035,angle=a)
for sign in (-1,1):
    # Shear each roof plane along Z. Narrow standing seams run with the fall.
    def slope(x,y,z):
        return (x,y-sign*.35*z,z),.96
    p.box(metal,slate,0,4.06,sign*3.24,16.94,.19,6.5,warp=slope)
    for j in range(25):
        p.box(metal,'536d76',(j-12)*.69,4.18,sign*3.24,.05,.075,6.47,warp=slope)
    b(navy,76,2.88,-19+sign*6.45,17,.21,.19,.035,metal)
    for x in (68.22,83.78):
        tube(navy,[(x,2.9,-19+sign*6.45),(x,2.64,-19+sign*6.22),(x,.1,-19+sign*6.22)],.063)
    for j in range(21):
        b('965340',76+sign*8,2.92+j*.104,-19,.22,.106,12-j*.57)
b(navy,76,5.25,-19,17,.24,.32,.08,metal)
b('ad6145',70.5,4.95,-20.5,1,2.02,.87,.018)
for y in (5.76,6.02):
    b(cream,70.5,y,-20.5,1.16,.14,1,.02)
for x in (70.23,70.77):
    disc('a75537',x,6.08,-20.5,.18,.37,True)

p.hinge('Rooms',(0,0,0))
for j in range(24):
    b('bdb69d' if j%2 else 'c8c2aa',76,.031,-24.75+j*.5,15.96,.018,.493)
board(68.25,-15.2,True)


def lamp(x,y,z):
    disc(navy,x,y,z,.105,.026,True)
    tube(gold,[(x,y,z),(x,y+.37,z),(x+.14,y+.43,z)],.019)
    disc(blue,x+.14,y+.34,z,.12,.12,True)
    disc('ffe4a6',x+.14,y+.328,z,.103,.012,True,light)


def desk(x,z,w,d,h,c):
    for dx in (-1,1):
        b(c,x+dx*(w/2-.09),h/2-.02,z,.115,h-.04,d-.08,.014)
    b(oak,x,h-.04,z,w,.08,d,.014,wood)
    b(c,x,h*.54,z+d/2-.07,w-.19,h*.67,.09,.015)
    for i in range(3):
        b(paper if i!=1 else cream,x+.06*i,h+.006+i*.009,z,.22,.009,.29)
    lamp(x-w/2+.16,h,z-.16)


desk(76,-15.45,2.25,.72,1,navy)
desk(70.35,-13.85,1.4,.75,.76,blue)
desk(72.25,-15.5,.75,1.45,.76,blue)
desk(71,-24.25,2.1,.85,.9,pale)
b(gold,76,.59,-15.41+.32,1.85,.03,.03,0,metal)
# Microscope with two objectives, slide and focusing wheel.
b(navy,71.53,.93,-24.19,.32,.06,.38,.016,metal)
tube(pale,[(71.53,.93,-24.32),(71.53,1.33,-24.32),(71.53,1.38,-24.13)],.044)
b(navy,71.53,1.1,-24.14,.25,.03,.2)
disc(navy,71.53,1.27,-24.13,.057,.24,True)
for x in (71.49,71.57):
    disc(gold,x,1.2,-24.13,.026,.09,True)
disc(gold,71.53,1.29,-24.29,.054,.056)
# Interview table leaves knee room on both long sides.
b(oak,81.5,.72,-15.2,.8,.08,1.5,.014,wood)
for z in (-15.8,-14.6):
    b(navy,81.5,.36,z,.61,.72,.085,.014)
b(paper,81.5,.769,-15.55,.22,.012,.29)
for x,z,d,sign in [(80.7,-15.2,.5,-1),(82.3,-15.2,.5,1),(73.55,-14.35,1.7,-1)]:
    b(blue,x,.41,z,.5,.1,d,.033,cloth)
    b(blue,x+sign*.22,.68,z,.07,.49,d,.027,cloth)
    for dz in (-1,1):
        for dx in (-1,1):
            b(navy,x+dx*.19,.18,z+dz*(d/2-.06),.05,.36,.05)
# Card index, evidence shelves and numbered locker doors.
b(blue,68.55,.65,-16.97,.62,1.3,.62,.02)
for j in range(4):
    b(pale,68.87,.2+j*.304,-16.97,.04,.27,.57,.008)
    b(gold,68.91,.2+j*.304,-16.97,.05,.05,.18)
for z in (-22.95,-21.05):
    b(navy,68.55,.95,z,.7,1.9,.06)
for j in range(5):
    y=.1+j*.44
    b(slate,68.55,y,-22,.7,.06,2)
    if j==4:
        break
    for i in range(3):
        z=-22.6+i*.6
        b(cream,68.55,y+.19,z,.56,.32,.52,.009)
        b('ad8254',68.55,y+.34,z,.6,.06,.55)
        b(paper,68.835,y+.21,z,.012,.11,.25)
b(navy,73.55,.95,-22.5,.62,1.9,3)
for i in range(6):
    z=-23.75+i*.5
    b(blue,73.87,.97,z,.05,1.78,.477,.012,metal)
    b(gold,73.91,.99,z+.14,.04,.14,.04)
    for j in range(3):
        b(navy,73.9,1.6+j*.05,z,.015,.02,.29)
# Tea corner opposite the lockers.
b(blue,74.85,.43,-24.55,1.46,.86,.57,.02)
b(oak,74.85,.89,-24.55,1.5,.06,.6,.01,wood)
disc(pale,74.6,.92,-24.55,.136,.22,True)
disc(navy,74.6,1.14,-24.55,.108,.04,True)
tube(navy,[(74.48,1,-24.55),(74.36,1.02,-24.55),(74.36,1.14,-24.55),(74.49,1.14,-24.55)])
tube(pale,[(74.69,1,-24.55),(74.82,1.16,-24.55)],.038)
for x in (75.08,75.29):
    disc(cream,x,.92,-24.53,.063,.1,True)
for x in (76,80):
    b(navy,x+.6,.22,-21.5,.65,.35,1.9,.017,metal)
    b(paper,x+.6,.41,-21.5,.65,.1,1.9,.035,cloth)
    b(pale,x+.6,.51,-22.19,.56,.1,.36,.045,cloth)
    b(blue,x+.6,.46,-21.16,.68,.065,1.21,.03,cloth)
    for z in (-21.65,-21.58):
        b(cream,x+.6,.496,z,.65,.009,.033,0,cloth)
    b(pale,x+3,.975,-23.2,2,1.95,.12,.02)
    b(cream,x+3.35,.41,-24.35,.53,.8,.57,.033)
    b(paper,x+3.35,.8,-24.35,.75,.1,.75,.038)
    b(blue,x+3.35,.852,-24.35,.54,.012,.46,.005)
    b(navy,x+2,1.97,-24.84,1.24,.67,.1)
    b('abcdde',x+2,1.97,-24.78,1.12,.55,.03)
    for j in range(5):
        b(slate,x+1.58+j*.21,1.97,-24.73,.042,.6,.04)
    for dx in (0,3.1):
        for j in range(6):
            b(navy,x+dx+.05+j*.16,1.04,-19.5,.044,2.08,.05,0,metal)
        for y in (.15,1.04,2.08):
            b(navy,x+dx+.45,y,-19.5,.94,.066,.08)

path = 'public/models/shells/police-station.glb'
meta = {'class':'building','source':'art/fittings/station.py','far':'game/src/View/StationShell.cs',
        'contacts':{'floor':[0,0,0],'desk':[0,1,3.55],'lab':[-5,.9,-4.98],
                    'board':[-7.62,1.45,3.8],'interview':[5.5,.76,3.8],
                    'bunk':[.6,.46,-2.5],'notice':[3,1.45,6.6]}}
p.save(path,{},'building')
(ROOT/path).with_suffix('.model.json').write_text(json.dumps(meta,indent=2)+'\n')
