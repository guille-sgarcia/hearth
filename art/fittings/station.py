"""Lane constabulary. Rebuild with python3 -B art/fittings/station.py.

Dimensions in Station.Plan world metres. The glTF origin sits at the centre of
the ground floor. The roof and front share a cutaway, including the porch.
"""
import json
from math import pi, sin, cos
from bath import basin_model, toilet_model
from kit import Piece, ROOT
from station_atlas import atlas, print_face

p = Piece('Yard')
stone = p.material('Limestone', .87)
metal = p.material('Enamel', .38, .32)
wood = p.material('Timber', .64, relief='oak')
cloth = p.material('Wool', .89, relief='linen')
light = p.material('Opal', .23)
ink = p.material('Stationery', .75)
p.atlases[ink] = atlas()
glass = p.material('Paned', .33)
navy, slate, gold = '203d52', '445964', 'e1b969'
cream, pale, paper = 'e4cda6', 'c1d4ce', 'fff1cf'
oak, blue, red = 'a36945', '407780', 'ab5140'


def b(c,x,y,z,w,h,d,r=0,m=stone,angle=0):
    p.box(m,c,x-76,y,z+19,w,h,d,r,angle)


def tube(c,path,r=.018):
    p.tube(metal,c,[(x-76,y,z+19) for x,y,z in path],r)


def disc(c,x,y,z,r,h,up=False,m=metal):
    p.disc(m,c,x-76,y,z+19,r,h,22,up)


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
    if side:
        return  # Cards and strings come from the selected public file.
    for i,(u,y) in enumerate([(-.6,1.45),(-.27,1.04),(.05,1.45),(.34,.98),(.61,1.45)]):
        layer([paper,cream,pale][i%3],u,y,.09,.29,.35,.014)
        layer(red,u,y+.13,.106,.04,.04,.02)
        for j in range(3):
            layer(slate,u,y+.055-j*.065,.101,.21-j*.025,.018,.006)



# Paving, planting and street fittings remain visible during cutaway.
b('c4b6a2',76,.012,-19,16.25,.024,12.25)
for i in range(5):
    b('c4b6a2',76,.016+i*.006,-10.33-i*.56,2.16,.032+i*.012,.545,.01)
p.hinge('Frontage',(0,0,0))
board(79,-12.5)
for x in (69,70,71,82,83):
    b('625f50',x,.14,-12.27,.98,.28,.57,.025)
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
    b(navy if j!=3 else gold,83.6-j*.115,4.02,-11.72+.02*sin(j),.12,.64,.05,0,cloth)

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
    if x in (71.97,81.15):
        b('ffffff',x,1.66,-12.704,1.34,1.5,.012,0,glass)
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
    b('ffffff',x,1.61,-12.838,.69,1.01,.025,0,glass)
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
    side = d > w
    for dx in (-1,1):
        if side:
            b(c,x,h/2-.02,z+dx*(d/2-.09),w-.08,h-.04,.115,.014)
        else:
            b(c,x+dx*(w/2-.09),h/2-.02,z,.115,h-.04,d-.08,.014)
    b(oak,x,h-.04,z,w,.08,d,.014,wood)
    if side:
        b(c,x+w/2-.07,h*.54,z,.09,h*.67,d-.19,.015)
    else:
        b(c,x,h*.54,z+d/2-.07,w-.19,h*.67,.09,.015)
    for i in range(3):
        b(paper if i!=1 else cream,x+.06*i,h+.006+i*.009,z,.22,.009,.29)
    lamp(x+w/2-.16,h,z-d/2+.16) if side else lamp(x-w/2+.16,h,z-.16)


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
    b(pale,x+3,.58,-23.2,2,1.16,.12,.012)
    b(slate,x+3,1.16,-23.2,2,.035,.135,.006)
    b(navy,x+2,1.97,-24.84,1.24,.67,.1)
    b('abcdde',x+2,1.97,-24.78,1.12,.55,.03)
    for j in range(5):
        b(slate,x+1.58+j*.21,1.97,-24.73,.042,.6,.04)
    for dx in (-.1,2.9):
        for j in range(7):
            b(navy,x+dx+.05+j*.18,1.04,-19.5,.044,2.08,.05,0,metal)
        for y in (.15,1.04,2.08):
            b(navy,x+dx+.6,y,-19.5,1.2,.066,.08)

# The counter, desk chairs, lab tools and tea corner share the room mesh.
def chair(x,z,sgn=1,side=False):
    b(blue,x,.405,z,.54,.11,.49,.025,cloth)
    if side:
        b(blue,x+sgn*.215,.695,z,.063,.44,.51,.021,cloth)
    else:
        b(blue,x,.695,z+sgn*.215,.51,.44,.063,.021,cloth)
    for dx in (-.19,.19):
        for dz in (-.18,.18):
            b(navy,x+dx,.19,z+dz,.043,.38,.043)


def mug(x,y,z):
    disc(cream,x,y,z,.053,.105,True)
    disc('493323',x,y+.106,z,.044,.003,True)
    tube(gold,[(x+.04,y+.02,z),(x+.087,y+.02,z),(x+.087,y+.083,z),(x+.04,y+.083,z)],.009)


def clock(x,y,z):
    disc(navy,x,y,z,.24,.047)
    disc(paper,x,y,z+.047,.218,.016)
    print_face(p,3,x,y,z+.065,.34,.34)


def picture(x,y,z,w,h,tile):
    b(navy,x,y,z,w,h,.054,.011)
    print_face(p,tile,x,y,z+.03,w-.06,h-.06)


chair(76,-16.32,-1)
chair(70.35,-14.69,-1)
chair(71.39,-15.49,-1,side=True)
# Changing bench, with clear space between the seat and locker doors.
for x in (75.25,75.39,75.53):
    b(oak,x,.43,-21.9,.127,.066,1.38,.014,wood)
for z in (-22.41,-21.39):
    b(navy,75.39,.2,z,.34,.4,.06,.014,metal)
print_face(p,7,76,.043,-14.07,2.13,1.36,True)
# Bell with striker, cloth-bound register, call screen and telephone.
disc(navy,76.91,1,-15.26,.091,.025,True)
p.turn(metal,gold,.91,1.025,3.74,[(.082,0),(.074,.038),(.047,.06),(0,.07)],16,True)
disc(navy,76.91,1.095,-15.26,.016,.025,True)
b(red,76.5,1.016,-15.32,.38,.032,.28,.009)
print_face(p,5,76.5,1.034,-15.32,.35,.255,True,reverse=True)
b(navy,75.59,1.025,-15.41,.29,.05,.2,.009)
b(navy,75.59,1.17,-15.36,.059,.31,.065)
b(slate,75.59,1.345,-15.42,.47,.31,.054,.01)
print_face(p,4,75.59,1.345,-15.45,.435,.28,reverse=True)
# Leave the receiver at its grip point and put the keys on the near edge.
b(navy,75.68,1.012,-15.698,.398,.024,.148,.006)
for row in range(3):
    for col in range(11):
        b(pale,75.515+col*.033,1.028,-15.655-row*.029,.029,.009,.024)
b(pale,75.68,1.028,-15.744,.185,.009,.022)
b(navy,76.06,1.054,-15.65,.25,.108,.2,.023)
tube(navy,[(75.95,1.12,-15.65),(75.95,1.17,-15.65),(76.17,1.17,-15.65),(76.17,1.12,-15.65)],.031)
for i in range(3):
    for j in range(3):
        b(paper,76.113-i*.053,1.113,-15.70-j*.014,.027,.012,.01)
# Files, stacked letter trays, two mugs and a framed seascape.

for i in range(6):
    b([navy,red,blue][i%3],69.99+i*.091,.95,-13.61,.079,.38,.24)
    b(cream,69.99+i*.091,1,-13.486,.055,.12,.014)
for j in range(3):
    b(slate,72.27,.794+j*.078,-15.07,.41,.034,.36,.009)
    b(paper,72.27,.822+j*.078,-15.07,.355,.026,.315)
mug(70.82,.76,-13.91)
mug(72.36,.76,-15.49)
b(navy,70.75,.958,-13.61,.23,.23,.054,.011)
print_face(p,2,70.75,.958,-13.64,.17,.17,reverse=True)
b(navy,70.75,.81,-13.61,.053,.1,.06)
# Sink with an inset bowl, a curved spout, a magnifier and sealed exhibit bags.
picture(70.86,1.79,-24.81,1.39,.87,5)
print_face(p,6,70.63,.914,-24.12,.28,.28,True)
tube(navy,[(70.63+.102*cos(i*pi/10),.953,-24.12+.102*sin(i*pi/10)) for i in range(21)],.012)
tube(oak,[(70.73,.953,-24.12),(70.95,.953,-24.09)],.021)
for i in range(3):
    b('d1e3db',71.14,1.08,-24.56+i*.04,.24,.32,.032,.009)
    b(red,71.14,1.202,-24.54+i*.04,.23,.024,.014)
# Interview room, daily rota, locker seat and screened wash areas.
picture(74.84,1.68,-24.8,1.26,.85,1)
b(navy,81.5,.8,-15.06,.28,.08,.16,.012)
disc(red,81.57,.844,-15.06,.025,.008,True)
for x in (81.42,81.49):
    disc(pale,x,.844,-15.06,.026,.008,True)
for x in (81.26,81.74):
    disc('83afc1',x,.76,-14.79,.061,.139,True)
    disc('c3e2df',x,.9,-14.79,.053,.004,True)
for x in (76,80):
    b(blue,x+3.35,1.51,-24.82,.66,.67,.053,.012)
    b('aec6ce',x+3.35,1.51,-24.78,.56,.56,.036)
# Reuse the same geometry as bath-sink.glb and toilet.glb. Merge by finish.
def install(fixture,x,z):
    for material,(vertices,indices) in fixture.group.items():
        dest,faces=p.group.setdefault(metal if material==fixture.steel else stone,([],[]))
        start=len(dest)
        dest.extend(((x+u-76,y,z+v+19),normal,uv,color) for (u,y,v),normal,uv,color in vertices)
        faces.extend(start+i for i in indices)


sink,pan=basin_model(),toilet_model()
install(sink,69.25,-24.65)
for x in (76,80):
    install(sink,x+3.35,-24.65)
    install(pan,x+2.55,-24.55)

p.hinge('WallArt',(0,0,0))
# The wash screens rise with the interior walls.
for x in (76,80):
    b(pale,x+3,1.555,-23.2,2,.79,.12,.012)
for x,w in ((69,2),(74.6,5.6),(81.5,5)):
    b('ece1c9',x,1.92,-17.5,w,1.55,.16)
clock(76,1.72,-17.42)
picture(74.4,1.45,-17.42,1.62,.88,0)
b(oak,77,1.39,-17.41,.67,.41,.05,.012,wood)
for i in range(5):
    x=76.76+i*.12
    disc(gold,x,1.47,-17.38,.028,.035)
    b(gold,x,1.39,-17.33,.021,.15,.017)
    b(gold,x+.013,1.33,-17.33,.045,.029,.02)
picture(69.1,1.44,-17.39,1.23,.78,2)
clock(82.5,1.67,-17.41)
picture(80.72,1.48,-17.41,1.21,.77,2)
# A single sliding grille is instanced at both cells.
p.hinge('Grille',(0,0,0))
for i in range(11):
    b(navy,75.15+i*.17,1.08,-19,.045,2.12,.055,0,metal)
for y in (.11,1.01,2.1):
    b(navy,76,y,-19,1.81,.086,.09,.012,metal)
b(gold,76.74,1.08,-18.95,.16,.24,.046,.01,metal)
disc(navy,76.74,1.09,-18.922,.032,.02)

path = 'public/models/shells/police-station.glb'
meta = {'class':'building','source':'art/fittings/station.py','far':'levels','maxFarShare':.5,
        'contacts':{'floor':[0,0,0],'desk':[0,1,3.55],'lab':[-5,.9,-4.98],
                    'board':[-7.62,1.45,3.8],'interview':[5.5,.76,3.8],
                    'bunk':[.6,.46,-2.5],'notice':[3,1.45,6.6]}}
# Godot enables vertex colours on shared materials used after the first
# surface. Lead WallArt with enamel so both it and the masonry qualify.
art = p.groups['WallArt']
art[stone] = art.pop(stone)
p.save(path,{},'building')
(ROOT/path).with_suffix('.model.json').write_text(json.dumps(meta,indent=2)+'\n')
