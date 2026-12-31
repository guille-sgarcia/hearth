"""Hall telephone on a narrow oak end table. Run with python3 -B art/fittings/phone.py."""
from math import pi, sin, cos
from kit import Piece


def phone():
    p = Piece('Phone.kit')
    oak = p.material('HallOak', .5, relief='oak')
    brass = p.material('AgedBrass', .28, .72)
    enamel = p.material('BottleGreen', .34)
    screen = p.material('Glass', .17)
    # Turned shoes, a low shelf and a shallow drawer under a stepped top.
    for x in (-.123, .123):
        for z in (-.123, .123):
            p.turn(oak,'835732',x,0,z,[(0,0),(.019,0),(.022,.013),(.016,.03),
                   (.016,.061),(.024,.079),(.022,.098)],12,True)
            p.box(oak,'986433',x,.337,z,.042,.49,.042,.004)
            for y in (.122,.537):
                p.box(oak,'805739',x,y,z,.049,.016,.049,.003)
    for w,y,h,c in [(.297,.101,.024,'9b6538'),(.295,.573,.025,'805331'),
                    (.281,.647,.125,'73452a'),(.301,.718,.021,'835433'),
                    (.32,.744,.032,'a36f42')]:
        p.box(oak,c,0,y,0,w,h,w,.005)
    p.box(oak,'9c663a',0,.647,.145,.259,.102,.016,.004)
    p.box(oak,'8b5831',0,.647,.154,.231,.075,.006,.002)
    p.turn(brass,'d39e53',0,.647,.156,[(0,0),(.022,0),(.019,.005),(.008,.006),
           (.007,.018),(.014,.021),(.015,.028),(.012,.032),(0,.032)],16)
    # Weighted charging dock, with a sloping slot matching the old handset pivot.
    p.box(enamel,'183935',0,.775,0,.165,.03,.104,.011)
    p.box(brass,'cca260',0,.789,0,.147,.005,.091,.002)
    p.box(enamel,'295450',.02,.801,0,.09,.028,.062,.009)
    p.box(enamel,'193839',0,.831,-.021,.068,.077,.022,.006,pi/6)
    p.hinge('Phone.handset',(0,.86,0))
    def key(mat,color,x,y,z,w,h,d,r):
        a = pi/6
        p.box(mat,color,x*cos(a)-y*sin(a),.86+x*sin(a)+y*cos(a),z,w,h,d,r,a)
    key(enamel,'f2ddac',0,0,0,.064,.136,.021,.009)
    key(screen,'2e564e',0,.022,.011,.048,.038,.003,.001)
    key(enamel,'243d36',0,.052,.011,.032,.005,.003,.001)
    for x in (-.016,0,.016):
        for y in (-.012,-.024,-.036,-.048):
            key(enamel,'28433c',x,y,.012,.011,.008,.004,.0015)
    p.save('src/building/assets/phone.glb',dict(hearth_kind='prop'))


if __name__ == '__main__':
    phone()
