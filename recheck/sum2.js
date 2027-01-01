// sum2.js DIR PREFIX PACE : sides next / road, per run files PREFIX-SIDE-SEED-pPACE.txt
const fs=require('fs');const [,,dir,pre,pace]=process.argv;const q=(a,p)=>{a=[...a].sort((x,y)=>x-y);return a.length?a[Math.floor((a.length-1)*p)]:NaN},mean=a=>a.reduce((x,y)=>x+y,0)/a.length;
for(const side of ['next','road']){const sum={},rides=[],hits=[],faults={},came=[],ex=[];let missed=[],runs=0,sky={},dates={};
for(const f of fs.readdirSync(dir).filter(f=>new RegExp(`^${pre}-${side}-\\d+-p${pace}.txt$`).test(f))){runs++;const seed=f.split('-')[2];for(const l of fs.readFileSync(dir+'/'+f,'utf8').split(/\r?\n/)){const c=l.split('\t');
if(c[0]=='SUM')for(const x of c.slice(2)){const[k,v]=x.split(' ');sum[k]=k=='most'?Math.max(sum[k]||0,+v):+((sum[k]||0)+ +v).toFixed(1)}
if(c[0]=='RIDE')rides.push({m:+c[6],s:+c[9],l});if(c[0]=='HIT')hits.push({d:+c[3],l});
if(c[0]=='FAULT'||c[0]=='NOTE'){faults[c[0]+' '+c[2]]=(faults[c[0]+' '+c[2]]||0)+1;if(c[0]=='FAULT')ex.push(l)}
if(c[0]=='CAME')came.push({seed,d:+c[2],id:c[3],role:c[4],late:+c[5],by:c[7]});if(c[0]=='MISSED')missed.push(seed+' '+c.slice(2).join(' '));
if(c[0]=='SKY')for(const x of (c[2]||'').split(', ')){const[k,v]=x.split(' ');if(k)sky[k]=(sky[k]||0)+ +v}
if(c[0]=='DATE'){const k=c[5]=='never'?'never':+c[5]>10?'late10':'ok';dates[k]=(dates[k]||0)+1}}}
const first=Math.min(...came.map(x=>x.d));const v=came.filter(x=>x.d>first);const m=rides.map(x=>x.m);
console.log(`\n== ${pre} ${side} p${pace}: ${runs} runs`,JSON.stringify(sum));console.log(`rides ${rides.length} mean ${mean(m).toFixed(1)} p99 ${q(m,.99)} max ${Math.max(...m)} | stood >=5 s ${rides.filter(x=>x.s>=5).length} >=15 s ${rides.filter(x=>x.s>=15).length} longest ${Math.max(...rides.map(x=>x.s))}`);
console.log('faults',JSON.stringify(faults),'sky',JSON.stringify(sky),'dates',JSON.stringify(dates));console.log(`touches ${hits.length}, inside ${hits.filter(h=>h.d>.2).length}, deepest ${Math.max(0,...hits.map(h=>h.d))}`);
const by=f=>{const a=v.filter(f);return `${a.length} came, late ${a.filter(x=>x.late>0).length}, >6 ${a.filter(x=>x.late>6).length}, >15 ${a.filter(x=>x.late>15).length}, worst ${a.length?Math.max(...a.map(x=>x.late)):''}`};
console.log('residents rode:',by(x=>x.role!='player'&&x.by=='ride'),'| walked:',by(x=>x.role!='player'&&x.by!='ride'),'| played:',by(x=>x.role=='player'),'| missed',missed.length);
if(side=='road'){const L=v.filter(x=>x.late>0);const who={};for(const x of L)who[x.id+'/'+x.by+(x.role=='player'?'*':'')]=(who[x.id+'/'+x.by+(x.role=='player'?'*':'')]||0)+1;console.log('late by person',JSON.stringify(who));for(const x of L.sort((a,b)=>b.late-a.late).slice(0,6))console.log('  LATE',JSON.stringify(x));for(const x of [...rides].sort((a,b)=>b.s-a.s).slice(0,4))console.log('  ',x.l);for(const h of hits.sort((a,b)=>b.d-a.d).slice(0,6))console.log('  ',h.l.slice(0,250));for(const x of ex.slice(0,10))console.log('  ',x.slice(0,260));for(const x of missed.slice(0,6))console.log('  MISSED',x)}}
