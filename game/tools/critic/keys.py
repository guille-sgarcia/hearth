import sys
P="mira jonah adele ren nia soren maren tess hugo".split(); H="lane cottage hut".split()
lo,hi=int(sys.argv[1]),int(sys.argv[2]); part,of=int(sys.argv[3]),int(sys.argv[4]); tail=sys.argv[5] if len(sys.argv)>5 else ""
for i in range(hi-lo+1):
    if i%of==part: print(f"{lo+i}-{P[i%9]}-{H[(i//9+i)%3]}{tail}")
