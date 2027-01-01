const fs=require('fs');const d=process.argv[2]+'/';
for(const [side,p] of [['road',3],['road',1],['next',3]]){const T={},jump={},meets=[],long={},ex={};let ops=0;
for(const f of fs.readdirSync(d).filter(f=>new RegExp(`^odd-${side}-\\d+-p${p}.txt$`).test(f))){const last={};
for(const l of fs.readFileSync(d+f,'utf8').split(/\r?\n/)){const c=l.split('\t');
if(c[0]=='OP'){ops++;const id=(c[5].match(/^(\w+)\(/)||[])[1];last[id]=c[3];if(/^social/.test(c[3]))for(const q of c[5].matchAll(/(\w+)\(/g))last[q[1]]=c[3]}
if(c[0]=='FAULT'){const id=c[2].startsWith('jump')?(c[4].match(/ (?:to|in) (\w+)\(/)||[])[1]:(c[4].match(/(\w+)\(/)||[])[1];const m=parseFloat(c[4]);const k=c[2]+(c[2]=='jump-in-ride'?(m<1.6?' 1.45':m<3.2?' <3.2':' >3.2'):c[2]=='jump-out'?(m<3?' <3':' >3'):'');const o=last[id]||'none';
T[k]=T[k]||{};T[k][o]=(T[k][o]||0)+1;(ex[k]=ex[k]||[]).push(f.slice(4,-4)+' '+c.slice(3).join(' ')+' <- '+o);if(/^jump-in|jump-out/.test(k))jump[k]=Math.max(jump[k]||0,m)}}}
console.log('==',side,'p'+p,'orders',ops);for(const k in T)console.log(k,Object.values(T[k]).reduce((a,b)=>a+b),jump[k]||'',JSON.stringify(T[k]));
if(side=='road')for(const k of ['cars-meet','jump-out >3','out-in-the-road','jump-board','ride-over-90-min'])if(ex[k]){console.log('--',k);console.log(ex[k].slice(0,12).join('\n').slice(0,3200))}}
