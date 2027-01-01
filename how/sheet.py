import sys
from PIL import Image,ImageDraw
out,cols,*fs=sys.argv[1:];cols=int(cols);W,H=800,450
rows=-(-len(fs)//cols);im=Image.new('RGB',(W*cols,(H+24)*rows),'white');d=ImageDraw.Draw(im)
for i,f in enumerate(fs):
    f,_,t=f.partition('=');a=Image.open(f'/tmp/shots/{f}.png').convert('RGB').resize((W,H));x,y=(i%cols)*W,(i//cols)*(H+24)
    im.paste(a,(x,y+24));d.text((x+6,y+6),t or f,fill='black')
im.save(out,quality=88)
