/* MiniCNC PCB: strict subset of RS-274X; unsupported constructs fail closed. */
(function(root,factory){const api=factory();if(typeof module==='object'&&module.exports)module.exports=api;else root.PcbCAM=api;})(typeof globalThis!=='undefined'?globalThis:this,function(){
'use strict';
const fail=m=>{throw Error(m);};
function parse(input){
 if(typeof input!=='string'||input.length>3000000)fail('Gerber troppo grande (massimo 3 MB).');
 const text=input.replace(/^\uFEFF/,'').replace(/\r?\n/g,'').trim();let i=0,unit=null,fmt=null,ap=null,mode=1,interp=1,quadrant=75,pol=true,pos=null,region=null,ended=false,geometry=[],aps={},attributes={},seenGeometry=false;
 const requireFormat=()=>{if(unit===null||!fmt)fail('Mancano formato FS o unità MO. È richiesto Gerber RS-274X.');};
 function coord(raw,axis){requireFormat();if(raw.includes('.'))fail('Coordinate decimali non supportate: esportare con formato FS.');const digits=fmt[axis],neg=raw.startsWith('-'),s=raw.replace(/^[+-]/,'');if(!/^\d+$/.test(s)||s.length>digits[0]+digits[1])fail('Coordinata Gerber non valida.');const padded=fmt.zero==='T'?s.padEnd(digits[0]+digits[1],'0'):s.padStart(digits[0]+digits[1],'0');const n=(neg?-1:1)*Number(padded)*10**(-digits[1])*unit;if(!Number.isFinite(n)||Math.abs(n)>100000)fail('Coordinata fuori intervallo.');return n;}
 function push(g){seenGeometry=true;geometry.push({...g,pol});if(geometry.length>30000)fail('Troppe entità nel Gerber.');}
 function ext(s){
  if(/^AM/.test(s))fail('Macro di apertura non supportate. In KiCad attiva “Disabilita macro di apertura” e rigenera il Gerber.');
  for(let cmd of s.split('*')){cmd=cmd.trim();if(!cmd)continue;
   let m=cmd.match(/^FS([LT])A X?(\d)(\d)Y(\d)(\d)$/i)||cmd.match(/^FS([LT])AX(\d)(\d)Y(\d)(\d)$/i);
   if(m){if(seenGeometry||fmt)fail('Formato FS ripetuto o modificato.');fmt={zero:m[1].toUpperCase(),X:[+m[2],+m[3]],Y:[+m[4],+m[5]]};if(fmt.X[1]>7||fmt.Y[1]>7)fail('Precisione FS non supportata.');continue;}
   if(cmd==='MOMM'||cmd==='MOIN'){if(seenGeometry||unit!==null)fail('Unità ripetute o modificate.');unit=cmd==='MOMM'?1:25.4;continue;}
   if(cmd==='LPD'||cmd==='LPC'){pol=cmd==='LPD';continue;}
   if(/^TF,?\.?FileFunction,/.test(cmd)){attributes.layer=cmd.split(',').slice(1).join(',');if(!attributes.layer.startsWith('Copper'))fail('Il file non è identificato come strato di rame: '+attributes.layer+'.');continue;}
   if(/^TF,?\.?FilePolarity,/.test(cmd)){if(!cmd.endsWith(',Positive'))fail('Gerber con polarità negativa non supportato.');continue;}
   if(/^(TF|TA|TO|TD)/.test(cmd))continue;
   if(['IPPOS','LMN','LR0','LR0.0','LS1','LS1.0','SR'].includes(cmd))continue;
   m=cmd.match(/^ADD(\d+)([CROP]),([0-9.+\-X]+)$/);
   if(m){requireFormat();const n=+m[1],kind=m[2],v=m[3].split('X').map(Number);if(n<10||aps[n]||v.some(x=>!Number.isFinite(x)))fail('Apertura non valida.');
    if(kind==='C'&&v.length===1&&v[0]>=0)aps[n]={kind,w:v[0]*unit,h:v[0]*unit};
    else if((kind==='R'||kind==='O')&&v.length===2&&v[0]>0&&v[1]>0)aps[n]={kind,w:v[0]*unit,h:v[1]*unit};
    else if(kind==='P'&&(v.length===2||v.length===3)&&v[0]>0&&Number.isInteger(v[1])&&v[1]>=3&&v[1]<=12)aps[n]={kind,w:v[0]*unit,h:v[0]*unit,vertices:v[1],angle:v[2]||0};
    else fail('Apertura non supportata (foro interno o parametri non validi): '+cmd+'.');
    continue;
   }
   fail('Comando Gerber esteso non supportato: '+cmd.slice(0,100));
  }
 }
 function arc(from,to,I,J,clockwise){
  if(quadrant!==75)fail('Archi a quadrante singolo (G74) non supportati.');
  const cx=from[0]+I,cy=from[1]+J,r=Math.hypot(I,J);if(r<=0||Math.abs(Math.hypot(to[0]-cx,to[1]-cy)-r)>Math.max(.002,r*0.0001))fail('Arco Gerber incoerente.');
  const a=Math.atan2(from[1]-cy,from[0]-cx),b=Math.atan2(to[1]-cy,to[0]-cx);let delta=b-a;
  if(clockwise){while(delta>=-1e-10)delta-=Math.PI*2;}else{while(delta<=1e-10)delta+=Math.PI*2;}
  const n=Math.max(2,Math.ceil(Math.abs(delta)*Math.max(8,Math.sqrt(r/.002))));if(n>10000)fail('Arco troppo complesso.');const p=[from];for(let j=1;j<n;j++){let q=a+delta*j/n;p.push([cx+r*Math.cos(q),cy+r*Math.sin(q)]);}p.push(to);return p;
 }
 function normal(cmd){cmd=cmd.trim();if(!cmd)return;if(ended)fail('Dati dopo M02.');
  if(/^G04/.test(cmd))return;
  if(cmd==='M02'){if(region)fail('Regione non chiusa.');ended=true;return;}
  if(cmd==='G36'){if(region)fail('Regione annidata.');region={contours:[],active:null};return;}
  if(cmd==='G37'){if(!region||!region.contours.length)fail('Regione non valida.');for(let p of region.contours){if(p.length<4||Math.hypot(p[0][0]-p.at(-1)[0],p[0][1]-p.at(-1)[1])>1e-5)fail('Regione Gerber non chiusa.');}push({type:'region',contours:region.contours});region=null;return;}
  if(cmd==='G74'||cmd==='G75'){quadrant=Number(cmd.slice(1));return;}
  cmd=cmd.replace(/^G54(?=D\d+$)/,'');
  let select=cmd.match(/^D(\d+)$/);if(select&&+select[1]>=10){ap=aps[+select[1]];if(!ap)fail('Apertura non definita: '+cmd);return;}
  const tokens=Array.from(cmd.matchAll(/([GXYIJD])([+-]?\d+(?:\.\d+)?)/g));if(tokens.map(m=>m[0]).join('')!==cmd)fail('Comando Gerber non supportato: '+cmd.slice(0,100));
  let xy={},hasXY=false,d=null;
  for(const [,k,v] of tokens){if(k==='G'){if(![1,2,3].includes(+v))fail('Interpolazione G'+v+' non supportata.');interp=+v;}else if(k==='D'){d=+v;if(![1,2,3].includes(d))fail('Operazione D non supportata.');mode=d;}else{if(xy[k]!==undefined)fail('Coordinata ripetuta.');xy[k]=coord(v,k==='I'?'X':k==='J'?'Y':k);if(k==='X'||k==='Y')hasXY=true;}}
  if(!hasXY&&d===null)return;
  if(!hasXY&&d!==3&&!('I' in xy||'J'in xy))return;
  let to=[xy.X??pos?.[0],xy.Y??pos?.[1]];if(to.some(x=>!Number.isFinite(x)))fail('Prima posizione X/Y incompleta.');
  if(mode===2){pos=to;if(region){region.active=[to];region.contours.push(region.active);}return;}
  if(mode===3){if(region||!ap)fail('Flash non valido.');if(ap.w>0)push({type:'flash',at:to,ap});pos=to;return;}
  if(mode!==1||!pos)fail('Traccia senza posizione iniziale.');
  if(interp===1&&('I'in xy||'J'in xy))fail('Offset arco su segmento lineare.');
  const p=interp===1?[pos,to]:arc(pos,to,xy.I??0,xy.J??0,interp===2);
  if(region){if(!region.active)fail('Regione senza spostamento iniziale D02.');region.active.push(...p.slice(1));}
  else {if(!ap||ap.kind!=='C')fail('Le tracce richiedono un’apertura circolare standard.');if(ap.w>0)push({type:'stroke',path:p,width:ap.w});}
  pos=to;
 }
 while(i<text.length){if(/\s/.test(text[i])){i++;continue;}if(text[i]==='%'){const e=text.indexOf('%',i+1);if(e<0||ended)fail('Blocco Gerber esteso non valido.');ext(text.slice(i+1,e));i=e+1;}else{const e=text.indexOf('*',i);if(e<0)fail('Comando Gerber senza terminatore.');normal(text.slice(i,e));i=e+1;}}
 if(!ended||!geometry.length)fail('Gerber incompleto: nessuna geometria o terminatore M02 mancante.');
 let minX=Infinity,minY=Infinity,maxX=-Infinity,maxY=-Infinity;
 function bounds(p,rx=0,ry=rx){minX=Math.min(minX,p[0]-rx);maxX=Math.max(maxX,p[0]+rx);minY=Math.min(minY,p[1]-ry);maxY=Math.max(maxY,p[1]+ry);}
 for(const g of geometry){if(g.type==='flash')bounds(g.at,g.ap.w/2,g.ap.h/2);else if(g.type==='stroke')g.path.forEach(p=>bounds(p,g.width/2));else g.contours.forEach(p=>p.forEach(q=>bounds(q)));}
 if(maxX-minX>400||maxY-minY>200)fail('Estensione Gerber oltre l’area nominale MiniCNC.');
 return {geometry,bounds:{minX,minY,maxX,maxY,width:maxX-minX,height:maxY-minY},layer:attributes.layer||'Non dichiarato'};
}
// Squared Euclidean distance transform of a binary pixel mask.
function dilate(mask,w,h,r){
 if(mask.length!==w*h||!Number.isFinite(r)||r<0)fail('Maschera non valida.');
 const max=Math.max(w,h),f=new Float64Array(max),d=new Float64Array(max),v=new Int32Array(max),z=new Float64Array(max+1),tmp=new Float32Array(w*h),out=new Uint8Array(w*h),INF=1e12;
 function dt(n){let k=0;v[0]=0;z[0]=-Infinity;z[1]=Infinity;for(let q=1;q<n;q++){let s=((f[q]+q*q)-(f[v[k]]+v[k]*v[k]))/(2*(q-v[k]));while(s<=z[k]){k--;s=((f[q]+q*q)-(f[v[k]]+v[k]*v[k]))/(2*(q-v[k]));}k++;v[k]=q;z[k]=s;z[k+1]=Infinity;}k=0;for(let q=0;q<n;q++){while(z[k+1]<q)k++;d[q]=(q-v[k])**2+f[v[k]];}}
 for(let y=0;y<h;y++){for(let x=0;x<w;x++)f[x]=mask[y*w+x]?0:INF;dt(w);for(let x=0;x<w;x++)tmp[y*w+x]=d[x];}
 const r2=r*r;for(let x=0;x<w;x++){for(let y=0;y<h;y++)f[y]=tmp[y*w+x];dt(h);for(let y=0;y<h;y++)out[y*w+x]=d[y]<=r2?1:0;}return out;
}
return {parse,dilate};});
