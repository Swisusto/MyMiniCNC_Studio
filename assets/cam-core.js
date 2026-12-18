/* MiniCNC – pure geometry and G-code functions, dependency-free. */
(function(root,factory){const api=factory();if(typeof module==='object'&&module.exports)module.exports=api;else root.MiniCAM=api;})(typeof globalThis!=='undefined'?globalThis:this,function(){
'use strict';
const clamp=(v,min,max)=>Math.min(max,Math.max(min,v));
function maskFromRGBA(data,w,h,threshold,invert){
 if(data.length!==w*h*4)throw Error('Immagine non valida.');
 const mask=new Uint8Array(w*h);
 for(let i=0;i<mask.length;i++){const j=i*4,a=data[j+3]/255;const gray=(0.2126*data[j]+0.7152*data[j+1]+0.0722*data[j+2])*a+255*(1-a);mask[i]=Number(invert?gray>threshold:gray<=threshold);}
 return mask;
}
function simplify(p){
 if(p.length<3)return p;
 const out=[p[0]];
 for(let i=1;i<p.length-1;i++){
   const a=out[out.length-1],b=p[i],c=p[i+1];
   const dx1=b[0]-a[0],dy1=b[1]-a[1],dx2=c[0]-b[0],dy2=c[1]-b[1];
   if(dx1*dy2!==dy1*dx2||dx1*dx2+dy1*dy2<=0)out.push(b);
 }
 out.push(p[p.length-1]);return out;
}
function contours(mask,w,h){
 const edges=[],starts=new Map(),key=(x,y)=>y*(w+1)+x;
 function add(ax,ay,bx,by,d){const i=edges.length;edges.push({a:[ax,ay],b:[bx,by],d,k:key(bx,by)});const k=key(ax,ay);if(!starts.has(k))starts.set(k,[]);starts.get(k).push(i);}
 const on=(x,y)=>x>=0&&x<w&&y>=0&&y<h&&mask[y*w+x]!==0;
 for(let y=0;y<h;y++)for(let x=0;x<w;x++){if(!on(x,y))continue;
  if(!on(x,y-1))add(x,y,x+1,y,0);
  if(!on(x+1,y))add(x+1,y,x+1,y+1,1);
  if(!on(x,y+1))add(x+1,y+1,x,y+1,2);
  if(!on(x-1,y))add(x,y+1,x,y,3);
 }
 const used=new Uint8Array(edges.length),paths=[];
 // Prefer right turns at touching corners; separates diagonally adjacent islands.
 const preference=[1,0,3,2];
 for(let i=0;i<edges.length;i++){
  if(used[i])continue;let current=i,first=edges[i],path=[first.a],closed=false;
  while(current!==-1){
   const edge=edges[current];used[current]=1;path.push(edge.b);
   if(edge.b[0]===first.a[0]&&edge.b[1]===first.a[1]){closed=true;break;}
   let choices=(starts.get(edge.k)||[]).filter(n=>!used[n]);let next=-1;
   for(const turn of preference){const candidate=choices.find(n=>(edges[n].d-edge.d+4)%4===turn);if(candidate!==undefined){next=candidate;break;}}
   current=next;
  }
  if(closed&&path.length>=4)paths.push(simplify(path));
 }
 return paths;
}
function hatch(mask,w,h,stepPx){
 const paths=[];let reverse=false,step=Math.max(1,Math.round(stepPx));
 for(let y=Math.floor((step-1)/2);y<h;y+=step){
  let row=[],x=0;
  while(x<w){if(!mask[y*w+x]){x++;continue;}const start=x;while(x<w&&mask[y*w+x])x++;row.push([[start,y+0.5],[x,y+0.5]]);}
  if(reverse)row=row.reverse().map(p=>p.reverse());
  if(row.length){paths.push(...row);reverse=!reverse;}
 }
 return paths;
}
function toMM(paths,w,h,width){const scale=width/w;return paths.map(p=>p.map(([x,y])=>[x*scale,(h-y)*scale]));}
function validate(p){
 const fields={width:[1,400],height:[0.001,200],depth:[0.01,59],safe:[0.1,59],feed:[1,10000],plunge:[1,10000]};
 if(p.mode==='cut'){fields.rpm=[1,100000];fields.spinup=[0.1,60];}
 if(!['cut','dry'].includes(p.mode))throw Error('Modalità di esportazione non valida.');
 for(const [k,[min,max]] of Object.entries(fields))if(!Number.isFinite(p[k])||p[k]<min||p[k]>max)throw Error('Parametro non valido: '+{width:'larghezza',height:'altezza',depth:'profondità',safe:'quota libera',feed:'avanzamento XY',plunge:'discesa Z',rpm:'RPM mandrino',spinup:'attesa di avvio'}[k]+'.');
 if(p.depth+p.safe>60)throw Error('Profondità + quota libera superano la corsa Z nominale di 60 mm.');
}
function gcode(paths,p){
 validate(p);
 if(!paths.length)throw Error('Nessun percorso: cambia soglia o usa un’immagine con contrasto maggiore.');
 if(paths.length>12000||paths.reduce((a,x)=>a+x.length,0)>160000)throw Error('Troppi segmenti: scegli un’immagine più semplice o modifica la soglia.');
 for(const path of paths){
  if(path.length<2)throw Error('Percorso non valido.');
  for(const [x,y] of path)if(!Number.isFinite(x)||!Number.isFinite(y)||x<0||y<0||x>p.width+1e-6||y>p.height+1e-6)throw Error('Percorso oltre l’area impostata.');
 }
 const fmt=n=>{let v=Number(n.toFixed(3));return Object.is(v,-0)?'0':String(v);};
 const lines=['(MiniCNC - percorso 2D sperimentale)','(Unita mm; coordinate assolute; G54; Z0 superficie pezzo)','(Validare origine, quote, staffe, limiti e simulare prima del lavoro)',p.mode==='dry'?'(TEST A VUOTO - nessuna discesa in materiale; mandrino spento)':'(INCISIONE - M3; verificare configurazione mandrino e parametri)','G21','G90','G17','G94','G54','M5','G0 Z'+fmt(p.safe)];
 if(p.mode==='cut')lines.push('M3 S'+fmt(p.rpm),'G4 P'+fmt(p.spinup));
 for(const path of paths){
  lines.push('G0 X'+fmt(path[0][0])+' Y'+fmt(path[0][1]));
  if(p.mode==='cut')lines.push('G1 Z'+fmt(-p.depth)+' F'+fmt(p.plunge));
  for(let i=1;i<path.length;i++)lines.push('G1 X'+fmt(path[i][0])+' Y'+fmt(path[i][1])+' F'+fmt(p.feed));
  lines.push('G0 Z'+fmt(p.safe));
 }
 lines.push('M5','M30','');return lines.join('\n');
}
function distance(paths){return paths.reduce((sum,p)=>sum+p.slice(1).reduce((s,v,i)=>s+Math.hypot(v[0]-p[i][0],v[1]-p[i][1]),0),0);}
return {maskFromRGBA,contours,hatch,toMM,validate,gcode,distance,clamp};
});
