// A small z-buffered triangle rasteriser: interpolates k attributes a vertex. cc -O3 -shared -o raster.so raster.c
#include <math.h>
void raster(int w,int h,int nt,const int*tri,const float*xyz,int k,const float*attr,float*z,float*out){
 for(int t=0;t<nt;t++){int a=tri[3*t],b=tri[3*t+1],c=tri[3*t+2];
  float ax=xyz[3*a],ay=xyz[3*a+1],bx=xyz[3*b],by=xyz[3*b+1],cx=xyz[3*c],cy=xyz[3*c+1];
  float area=(bx-ax)*(cy-ay)-(by-ay)*(cx-ax); if(fabsf(area)<1e-9f)continue;
  int x0=(int)floorf(fminf(ax,fminf(bx,cx))),x1=(int)ceilf(fmaxf(ax,fmaxf(bx,cx)));
  int y0=(int)floorf(fminf(ay,fminf(by,cy))),y1=(int)ceilf(fmaxf(ay,fmaxf(by,cy)));
  if(x0<0)x0=0;if(y0<0)y0=0;if(x1>=w)x1=w-1;if(y1>=h)y1=h-1;
  for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){float px=x+.5f,py=y+.5f;
   float u=((bx-px)*(cy-py)-(by-py)*(cx-px))/area,v=((cx-px)*(ay-py)-(cy-py)*(ax-px))/area,s=1-u-v;
   if(u<0||v<0||s<0)continue; float d=u*xyz[3*a+2]+v*xyz[3*b+2]+s*xyz[3*c+2]; int i=y*w+x; if(d>=z[i])continue; z[i]=d;
   for(int q=0;q<k;q++)out[i*k+q]=u*attr[a*k+q]+v*attr[b*k+q]+s*attr[c*k+q];}}
}
