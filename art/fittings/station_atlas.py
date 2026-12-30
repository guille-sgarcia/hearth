"""A single original 512 x 256 print sheet for the whole station."""
import struct
import zlib
from math import sin,cos,pi


def atlas():
    w,h = 512,256
    sheet = bytearray(bytes.fromhex('f7e6c4') * (w*h))

    def rect(x,y,a,b,c):
        for v in range(y,y+b):
            i = ((oy+v)*w+ox+x)*3
            sheet[i:i+a*3] = bytes.fromhex(c)*a

    navy,red,teal,cream = '233948','ae4836','397a80','eedca4'
    for k in range(8):
        ox,oy = k%4*128,k//4*128
        if k == 0:  # street map
            rect(0,0,128,128,'95ab78')
            rect(0,57,128,13,cream)
            rect(0,4,128,16,teal)
            for j in range(2):
                for i in range(6):
                    x = i*20+6
                    y = 33 if not j else 79
                    rect(x+5,y+12 if not j else y-10,4,14,cream)
                    rect(x,y,14,16,navy)
                    rect(x+1,y+1,12,14,red if i%3 else cream)
            rect(7,109,74,4,navy)
            rect(7,115,52,2,navy)
        elif k == 1:  # duty rota
            rect(5,6,118,18,navy)
            for j in range(6):
                for i in range(5):
                    rect(7+i*23,29+j*15,20,12,[cream,teal,red][(i+j*j)%3])
                    rect(9+i*23,33+j*15,13,2,navy)
        elif k == 2:  # harbour print
            rect(0,0,128,128,'8ab6bd')
            rect(0,71,128,57,teal)
            for i in range(45):
                rect(32+i,65-i,1,i+1,cream)
                rect(86+i//2,48+i//2,1,22-i//2,red)
            rect(79,16,4,65,navy)
            for i in range(12):
                rect(23+i,76+i,91-2*i,1,navy)
            for j in range(5):
                rect(9+(17*j)%47,94+j*6,55,2,cream)
        elif k == 3:  # dial
            for j in range(12):
                a=j*pi/6
                rect(int(61+48*cos(a)),int(61+48*sin(a)),6,6,navy)
            for j in range(34):
                rect(63+j,63-j//2,4,4,navy)
                rect(63-j//2,63-j//2,4,4,navy)
        elif k == 4:  # call log
            rect(0,0,128,128,navy)
            for i in range(5):
                rect(7,10+i*22,9,12,red if i==1 else teal)
                rect(23,10+i*22,68+i*6,4,cream)
                rect(23,17+i*22,44,3,teal)
        elif k == 5:
            rect(4,3,120,16,teal)
            for j in range(8):
                rect(8,26+j*12,111,1,navy)
                rect(11,29+j*12,20+(j*31)%58,3,navy)
            rect(90,22,1,100,red)
        elif k == 6:
            for x in (25,64,103):
                for y in (34,91):
                    for r in range(3,18,3):
                        for j in range(75):
                            a=j*.083
                            rect(int(x+cos(a)*r),int(y+1.4*sin(a)*r),2,2,navy)
        else:
            rect(0,0,128,128,teal)
            for j in range(8):
                for i in range(8):
                    rect(i*16+1,j*16+1,14,14,cream if (i+j)%2 else navy)

    def chunk(key,data):
        return struct.pack('>I',len(data))+key+data+struct.pack('>I',zlib.crc32(key+data))
    raw = b''.join(bytes(1)+sheet[y*w*3:(y+1)*w*3] for y in range(h))
    return (b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('>2I5B',w,h,8,2,0,0,0))+
            chunk(b'IDAT',zlib.compress(raw,9))+chunk(b'IEND',b''))


def print_face(p,tile,x,y,z,w,h,flat=False,reverse=False):
    def vertex(u,v):
        sign = -1 if reverse else 1
        pos=(x-76+sign*(u-.5)*w,y if flat else y+(.5-v)*h,z+19+(sign*(v-.5)*h if flat else 0))
        uv=((tile%4+.015+.97*u)/4,(tile//4+.015+.97*v)/2)
        return pos, (0,1,0) if flat else (0,0,sign), uv, 1
    p.grid('Stationery','ffffff',[[vertex(u,v) for u in (0,1)] for v in (1,0)])
