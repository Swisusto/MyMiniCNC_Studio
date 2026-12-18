'use strict';
(()=>{
const $=id=>document.getElementById(id), W=window.Workshop,G=window.PcbCAM,CAM=window.MiniCAM,prefix='pcb-',num=id=>$(prefix+id).value.trim()===''?NaN:Number($(prefix+id).value);
const preview=$('pcb-preview'),ctx=preview.getContext('2d');let parsed=null,generated='',paths=[],mask=null,expanded=null,frame=null,seq=0,fileName='';const status=(s,error=false)=>{$('pcb-message').textContent=s;$('pcb-message').classList.toggle('error',error);};
const example=`G04 MiniCNC PCB semplice dimostrativo*
%FSLAX46Y46*%
%MOMM*%
%TF.FileFunction,Copper,L1,Top*%
%LPD*%
%ADD10C,0.5*%
%ADD11C,2.4*%
%ADD12R,2.4X2.4*%
D12*
X2000000Y2000000D03*
D11*
X2000000Y22000000D03*
X18000000Y2000000D03*
X18000000Y22000000D03*
X34000000Y2000000D03*
X34000000Y22000000D03*
D10*
G01*
X2000000Y2000000D02*
X10000000Y2000000D01*
X10000000Y7000000D01*
X18000000Y7000000D01*
X18000000Y2000000D01*
X2000000Y22000000D02*
X10000000Y22000000D01*
X10000000Y17000000D01*
X18000000Y17000000D01*
X18000000Y22000000D01*
X34000000Y2000000D02*
X28000000Y2000000D01*
X28000000Y12000000D01*
X22000000Y12000000D01*
X34000000Y22000000D02*
X28000000Y22000000D01*
X28000000Y18000000D01*
M02*`;
function update(){const can=!!generated&&$('pcb-confirm').checked;$('pcb-copy').disabled=$('pcb-download').disabled=!can;}
function clear(msg){generated='';paths=[];mask=null;expanded=null;frame=null;$('pcb-code').value='';$('pcb-confirm').checked=false;$('pcb-export').textContent='';$('pcb-status').textContent='Da generare';for(const k of ['size','count','offset','layer'])$('pcb-'+k).textContent='—';$('pcb-origin').textContent='';status(msg);update();draw();}
function draw(){const w=preview.width,h=preview.height;ctx.fillStyle='#19292f';ctx.fillRect(0,0,w,h);ctx.strokeStyle='#30474e';for(let x=0;x<w;x+=40){ctx.beginPath();ctx.moveTo(x,0);ctx.lineTo(x,h);ctx.stroke();}for(let y=0;y<h;y+=40){ctx.beginPath();ctx.moveTo(0,y);ctx.lineTo(w,y);ctx.stroke();}if(!frame){ctx.fillStyle='#b7c9cd';ctx.font='22px Arial';ctx.textAlign='center';ctx.fillText('Carica il Gerber o prova l’esempio',w/2,h/2);return;}const s=Math.min((w-85)/frame.width,(h-70)/frame.height),ox=(w-frame.width*s)/2,oy=(h-frame.height*s)/2,cv=document.createElement('canvas');cv.width=frame.pw;cv.height=frame.ph;const r=cv.getContext('2d'),im=r.createImageData(frame.pw,frame.ph);for(let i=0;i<mask.length;i++){if(mask[i]){im.data[i*4]=180;im.data[i*4+1]=119;im.data[i*4+2]=73;im.data[i*4+3]=255;}else if(expanded[i]){im.data[i*4]=65;im.data[i*4+1]=100;im.data[i*4+2]=110;im.data[i*4+3]=255;}}r.putImageData(im,0,0);ctx.imageSmoothingEnabled=false;ctx.drawImage(cv,ox,oy,frame.width*s,frame.height*s);ctx.strokeStyle='#f6a66a';ctx.lineWidth=1.5;for(const p of paths){ctx.beginPath();p.forEach(([x,y],i)=>{const xx=ox+x*s,yy=oy+(frame.height-y)*s;i?ctx.lineTo(xx,yy):ctx.moveTo(xx,yy);});ctx.stroke();}ctx.strokeStyle='#91a5a9';ctx.setLineDash([6,5]);ctx.strokeRect(ox,oy,frame.width*s,frame.height*s);ctx.setLineDash([]);ctx.fillStyle='#e3f0ef';ctx.textAlign='left';ctx.font='15px Arial';ctx.fillText('0,0',ox,oy+frame.height*s+22);ctx.textAlign='right';ctx.fillText(frame.width.toFixed(2)+' mm',ox+frame.width*s,oy+frame.height*s+22);}
function rasterize(p,res,pad,mirror){const b=p.bounds,pw=Math.ceil((b.width+pad*2)/res),ph=Math.ceil((b.height+pad*2)/res);if(pw>5000||ph>5000||pw*ph>4000000)throw Error('Scheda troppo grande per la risoluzione scelta (max 4 milioni di pixel). Aumenta la risoluzione numerica o usa un CAM desktop.');if(pw*ph<4)throw Error('Gerber privo di superficie.');
const cv=document.createElement('canvas');cv.width=pw;cv.height=ph;const c=cv.getContext('2d',{willReadFrequently:true});const x0=b.minX-pad,y0=b.minY-pad,scale=1/res;c.setTransform(mirror?-scale:scale,0,0,-scale,mirror?(pw+x0*scale):-x0*scale,ph+y0*scale);c.fillStyle='#000';c.strokeStyle='#000';c.lineJoin='round';c.lineCap='round';
function poly(pts){pts.forEach(([x,y],i)=>i?c.lineTo(x,y):c.moveTo(x,y));}
for(const g of p.geometry){c.globalCompositeOperation=g.pol?'source-over':'destination-out';c.beginPath();if(g.type==='stroke'){c.lineWidth=g.width;poly(g.path);if(g.path.every(p=>p[0]===g.path[0][0]&&p[1]===g.path[0][1])){c.arc(g.path[0][0],g.path[0][1],g.width/2,0,Math.PI*2);c.fill();}else c.stroke();}
else if(g.type==='region'){for(const pts of g.contours){poly(pts);c.closePath();}c.fill('evenodd');}else {const [x,y]=g.at,a=g.ap;
 if(a.kind==='C')c.arc(x,y,a.w/2,0,Math.PI*2);else if(a.kind==='R')c.rect(x-a.w/2,y-a.h/2,a.w,a.h);else if(a.kind==='O'){const r=Math.min(a.w,a.h)/2;if(a.w>=a.h){c.moveTo(x-(a.w-a.h)/2,y);c.lineTo(x+(a.w-a.h)/2,y);}else{c.moveTo(x,y-(a.h-a.w)/2);c.lineTo(x,y+(a.h-a.w)/2);}if(a.w===a.h){c.beginPath();c.arc(x,y,r,0,Math.PI*2);c.fill();}else{c.lineWidth=r*2;c.stroke();}continue;}else if(a.kind==='P'){for(let i=0;i<a.vertices;i++){const t=a.angle*Math.PI/180+i*2*Math.PI/a.vertices,xx=x+a.w/2*Math.cos(t),yy=y+a.w/2*Math.sin(t);i?c.lineTo(xx,yy):c.moveTo(xx,yy);}c.closePath();}c.fill();}}
const d=c.getImageData(0,0,pw,ph).data,m=new Uint8Array(pw*ph);let n=0;for(let i=0;i<m.length;i++){m[i]=d[i*4+3]>0?1:0;n+=m[i];}if(!n)throw Error('Nessun rame rilevabile.');return {mask:m,pw,ph,width:pw*res,height:ph*res,x0,y0};}
async function generate(){const token=++seq;clear('Calcolo isolamento in corso…');await new Promise(r=>setTimeout(r,25));if(token!==seq)return;try{if(!parsed)throw Error('Carica prima un Gerber valido.');const res=num('resolution'),d=num('tool'),margin=num('clearance');if(![.01,.02,.04,.05].includes(res)||!Number.isFinite(d)||d<.05||d>5||!Number.isFinite(margin)||margin<0||margin>5)throw Error('Diametro, margine o risoluzione non validi.');
if(res>d/3)throw Error('Risoluzione troppo grossolana per la fresa. Seleziona un valore mm/pixel più piccolo.');
const offset=d/2+margin+1.5*res,pad=offset+res*5;frame=rasterize(parsed,res,pad,$('pcb-mirror').checked);mask=frame.mask;expanded=G.dilate(mask,frame.pw,frame.ph,offset/res);
const raw=CAM.contours(expanded,frame.pw,frame.ph);paths=raw.map(p=>p.map(([x,y])=>[x*res,(frame.ph-y)*res]));const p={limitX:num('limitX'),limitY:num('limitY'),maxZ:num('maxZ'),safe:num('safe'),feed:num('feed'),mode:$('pcb-mode').value,depth:num('depth'),step:num('step'),plunge:num('plunge'),rpm:num('rpm'),spin:num('spin')};if(frame.width>p.limitX||frame.height>p.limitY)throw Error('Ingombro normalizzato oltre l’area impostata.');const r=W.generate(paths,p);generated='(MINICNC PCB - ISOLAMENTO RASTER - origine normalizzata)\n(Offset mm '+offset.toFixed(3)+'; risoluzione mm '+res+'; specchio '+($('pcb-mirror').checked?'SI':'NO')+')\n'+r.code;
const sourceContours=CAM.contours(mask,frame.pw,frame.ph).length;const merged=sourceContours!==paths.length;
$('pcb-code').value=generated;$('pcb-size').textContent=frame.width.toFixed(2)+' × '+frame.height.toFixed(2)+' mm';$('pcb-count').textContent=paths.length+' ('+sourceContours+' rame)';$('pcb-offset').textContent=offset.toFixed(3)+' mm';$('pcb-layer').textContent=parsed.layer;$('pcb-status').textContent=p.mode==='dry'?'Test a vuoto':'Incisione';$('pcb-origin').textContent='Origine Gerber del riquadro (prima dell’eventuale specchio): X '+frame.x0.toFixed(3)+' mm, Y '+frame.y0.toFixed(3)+' mm. I file fori e profilo non sono riallineati automaticamente.';
status(merged?'Attenzione: il numero di contorni è cambiato dopo l’offset. Alcune zone potrebbero essere unite o troppo strette per l’utensile. Controlla attentamente le piste e riduci il diametro solo se appropriato.':'Percorso calcolato. Verifica ogni separazione tra le piste; questo strumento non controlla cortocircuiti.');$('pcb-message').classList.toggle('pcb-status-warn',merged);draw();update();
}catch(e){clear('Impossibile generare: '+e.message);status('Impossibile generare: '+e.message,true);}}
function load(text,name){try{parsed=G.parse(text);fileName=name;$('pcb-file-name').textContent=name;generate();}catch(e){++seq;parsed=null;clear(e.message);status(e.message,true);}}
$('pcb-example').addEventListener('click',()=>{$('pcb-file').value='';$('pcb-mode').value='dry';$('pcb-cut').hidden=true;$('pcb-mirror').checked=false;load(example,'Esempio dimostrativo');});
$('pcb-file').addEventListener('change',async e=>{const f=e.target.files[0];if(!f)return;const token=++seq;parsed=null;clear('Lettura Gerber…');if(f.size>3000000){status('File troppo grande (massimo 3 MB).',true);return;}try{const t=await f.text();if(token===seq)load(t,f.name);}catch{if(token===seq)status('Impossibile leggere il file.',true);}});
document.querySelector('.pcb-layout .controls').addEventListener('input',e=>{if(e.target.id==='pcb-file')return;++seq;if(e.target.id==='pcb-mode')$('pcb-cut').hidden=$('pcb-mode').value!=='cut';clear('Impostazioni modificate. Calcola di nuovo.');});
$('pcb-generate').addEventListener('click',generate);$('pcb-confirm').addEventListener('change',update);
$('pcb-copy').addEventListener('click',async()=>{if(!generated||!$('pcb-confirm').checked)return;try{await navigator.clipboard.writeText(generated);$('pcb-export').textContent='G-code copiato.';}catch{$('pcb-code').select();$('pcb-export').textContent='Testo selezionato: copialo manualmente.';}});
$('pcb-download').addEventListener('click',()=>{if(!generated||!$('pcb-confirm').checked)return;const u=URL.createObjectURL(new Blob([generated],{type:'text/plain;charset=utf-8'})),a=document.createElement('a');a.href=u;a.download='minicnc-isolamento-pcb-'+$('pcb-mode').value+'.nc';a.click();setTimeout(()=>URL.revokeObjectURL(u),2000);$('pcb-export').textContent='Download avviato.';});
load(example,'Esempio dimostrativo');
})();
