"""The yard grill and the one on the shelf: python3 -B art/fittings/grill.py. Metres, front (where the cook stands) +Z.

The lid is a node of its own, Lid, hung along the back edge at HINGE. It opens by turning back about X (minus is up)."""
from math import cos, sin, tau, pi
from kit import Piece

HINGE = (0,.892,-.196)
GRATE = .88
IRON = '34393b'


def grill(path, enamel, shade):
    p = Piece('Grill.kit')
    b,t,c = p.box,p.disc,p.tube
    # (Iron first: its paint is lost by the engine's reader, so that is its colour outright.)
    iron = p.material('GrillIron',.62,.35,base=IRON)
    coat = p.material('GrillEnamel',.30,.12)
    steel = p.material('GrillSteel',.27,.78)
    oak = p.material('GrillWood',.5,relief='oak')
    coal = p.material('GrillCoal',.95)
    # Four legs with a rail each side, two of them on wheels.
    for x in (-.272,.272):
        for z in (-.158,.158):
            c(iron,IRON,[(x,.004 if x>0 else .075,z),(x,.70,z)],.0135,12)
            if x>0: t(iron,IRON,x,0,z,.024,.012,14,True)
        c(iron,IRON,[(x,.255,-.158),(x,.255,.158)],.010,8)
    c(steel,'bdcace',[(-.272,.075,-.205),(-.272,.075,.205)],.009,10)
    for z in (-.205,.183):
        p.turn(iron,IRON,-.272,.075,z,[(.012,0),(.068,.002),(.075,.008),(.075,.016),(.068,.022),(.012,.024)],28)
        p.turn(steel,'cfd8da',-.272,.075,z,[(0,-.002),(.026,-.002),(.026,.026),(0,.026)],18)
    # A slatted shelf, with the charcoal kept on it.
    for z in (-.155,.155): b(oak,'7b4a30',0,.262,z,.55,.034,.022,.005)
    for i in range(6): b(oak,('a97648','9d6b40')[i%2],0,.284,-.128+.0512*i,.548,.016,.044,.004)
    def slump(u,v,d):
        return (u+.010*sin(31*v+9*d),v+.007*sin(40*u)+.004*cos(33*d),d+.008*sin(37*u+21*v)),.86+.14*sin(23*u+31*v)
    b(coal,'b9a07a',-.10,.372,-.01,.20,.155,.15,.034,.06,slump)
    b(coal,'8c3f2e',-.10,.375,.068,.12,.075,.012,.005,.06)
    # The firebox: four walls round the fire, a sloping skirt and an ash drawer.
    b(coat,shade,0,.716,0,.555,.040,.355,.014)
    for z in (-.192,.192): b(coat,enamel,0,.792,z,.604,.166,.020,.009)
    for x in (-.292,.292): b(coat,enamel,x,.792,0,.020,.166,.372,.009)
    b(iron,IRON,0,.742,0,.572,.012,.366)
    for z in (-.196,.196): b(steel,'c6d0d2',0,.878,z,.616,.012,.022,.005)
    for x in (-.297,.297): b(steel,'c6d0d2',x,.878,0,.022,.012,.392,.005)
    b(steel,'aab6b9',0,.690,.06,.30,.030,.24,.006)
    b(steel,'d7dfe0',0,.690,.187,.32,.038,.014,.006)
    c(iron,IRON,[(-.05,.690,.194),(-.05,.690,.212),(.05,.690,.212),(.05,.690,.194)],.005,8)
    # Coals, grey at the crown and red between.
    for i in range(9):
        for j in range(5):
            k = i*5+j
            x,z = -.236+.059*i+.012*sin(k*2.1),-.136+.068*j+.010*cos(k*3.3)
            b(coal,('6a625c','4b4643','c4502a','837a72','a63a22')[(k*7+i)%5],x,.772+.008*sin(k*1.7),z,.046,.034,.050,0,.5*sin(k))
    # The grate: rods to and fro on three bars.
    for i in range(23): c(steel,'8f999b',[(-.275+.025*i,GRATE-.004,-.180),(-.275+.025*i,GRATE-.004,.180)],.0036,6)
    for z in (-.150,0,.150): c(steel,'7c8688',[(-.284,GRATE-.011,z),(.284,GRATE-.011,z)],.005,6)
    # Front: two knobs with their marks, and a maker's plate without a name.
    for x in (-.19,.19):
        p.turn(steel,'dbe3e4',x,.785,.200,[(.034,0),(.034,.006),(.027,.010),(.024,.030),(0,.031)],24)
        b(iron,IRON,x,.797,.232,.005,.022,.004,.001)
    b(steel,'d9b264',0,.785,.203,.11,.030,.004,.002)
    for x in (-.30,.30): b(steel,'9ca7aa',x,.880,HINGE[2]-.012,.05,.05,.018,.006)
    # The lid: a barrel, lined, with its two cheeks, a rim, a dial and a wooden grip out on two brackets.
    p.hinge('Lid',HINGE)
    n = 18
    def at(j,wide,r,h):
        a = pi*j/n
        return wide,.888+h*sin(a)**.86,r*cos(a)
    for r,h,col,flip in ((.204,.186,enamel,False),(.190,.172,'2f3436',True)):
        rows = []
        for j in range(n+1):
            row = []
            for i in range(9):
                x = (-1+i/4)*(.300 if not flip else .288)
                _,y,z = at(j,0,r,h)
                a = pi*j/n
                m = (0,sin(a),cos(a))
                row.append(((x,y,z),tuple(-q for q in m) if flip else m,(x*2,j/n),.84+.16*sin(a)))
            rows.append(row)
        p.grid(coat,col,rows,not flip)
    for side in (-1,1):
        for x,flip,col in ((.300*side,side>0,shade),(.288*side,side<0,'2f3436')):
            rows = [[((x,.888+(y-.888)*k,z*(.72+.28*k)),((1 if flip else -1),0,0),(z*2,y*2),.80+.2*k) for _,y,z in (at(j,0,.204,.186) for j in range(n+1))] for k in (0,.5,1)]
            p.grid(coat,col,rows,not flip)
        # A rolled edge over each cheek.
        c(steel,'c9d3d5',[at(j,.300*side,.205,.187) for j in range(n+1)],.0065,8)
    for z in (-.197,.197): b(steel,'c9d3d5',0,.894,z,.604,.013,.016,.005)
    for x in (-.17,.17):
        c(steel,'aab6b9',[(x,.940,.190),(x,.952,.226),(x,.955,.237)],.0075,10)
        t(steel,'c9d3d5',x,.940,.186,.018,.008,14)
    c(oak,'8a5634',[(-.205,.955,.237),(-.12,.955,.238),(.12,.955,.238),(.205,.955,.237)],.0165,14)
    for x in (-.207,.207): p.turn(steel,'d9b264',x,.955,.237,[(0,-.018),(.018,-.018),(.018,.018),(0,.018)],16)
    p.turn(steel,'e8edec',0,1.028,.128,[(.034,-.02),(.034,.022),(.029,.026),(0,.024)],26)
    b(iron,IRON,.006,1.034,.154,.004,.026,.003,0,-.6)
    p.fixed()
    p.save(path,{})


if __name__ == '__main__':
    grill('src/building/assets/grill.glb','3f5d56','33504a')
    grill('src/building/assets/lidded-grill.glb','9c3b2c','7f2f24')
