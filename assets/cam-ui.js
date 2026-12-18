'use strict';
(() => {
 const $=id=>document.getElementById(id);
 const core=window.MiniCAM, preview=$('preview'), ctx=preview.getContext('2d');
 const ids=['strategy','threshold','invert','width','hatch','depth','safe','feed','plunge','mode','rpm','spinup'];
 const raster=document.createElement('canvas'), rc=raster.getContext('2d',{willReadFrequently:true});
 let source=null, paths=[], generated='', bounds=null, loadId=0;
 const num=id=>$(id).value.trim()===''?NaN:Number($(id).value);
 const status=(s,error=false)=>{$('generation-status').textContent=s;$('generation-status').classList.toggle('error',error);};
 function exportsState(){let active=Boolean(generated&&$('confirm').checked);$('copy-gcode').disabled=!active;$('download').disabled=!active;}
 function invalidate(message='Impostazioni modificate. Genera di nuovo il percorso.'){
  generated='';paths=[];bounds=null;$('gcode').value='';$('preview-status').textContent='Da generare';$('confirm').checked=false;
  $('stat-size').textContent='—';$('stat-paths').textContent='—';$('stat-distance').textContent='—';$('export-status').textContent='';
  exportsState();status(message);draw();
 }
 function dims(){
  if(!source)return NaN;let width=num('width');let h=width*source.height/source.width;
  $('height').value=Number.isFinite(h)&&h>0?h.toFixed(2):'—';
  return h;
 }
 function modeUI(){
  $('threshold-label').value=$('threshold').value;
  $('hatch-field').hidden=$('strategy').value!=='hatch';
  $('spindle-fields').hidden=$('mode').value!=='cut';
  dims();
 }
 function draw(){
  const W=preview.width,H=preview.height;ctx.fillStyle='#19292f';ctx.fillRect(0,0,W,H);
  ctx.strokeStyle='#30474e';ctx.lineWidth=1;
  for(let x=0;x<W;x+=35){ctx.beginPath();ctx.moveTo(x,0);ctx.lineTo(x,H);ctx.stroke();}
  for(let y=0;y<H;y+=35){ctx.beginPath();ctx.moveTo(0,y);ctx.lineTo(W,y);ctx.stroke();}
  if(!bounds){
   ctx.fillStyle='#b7c9cd';ctx.font='20px Arial';ctx.textAlign='center';ctx.fillText(source?'Premi “Genera percorso”':'Carica un’immagine o usa l’esempio',W/2,H/2);return;
  }
  const pad=52, scale=Math.min((W-pad*2)/bounds.width,(H-pad*2)/bounds.height),ox=(W-bounds.width*scale)/2,oy=(H+bounds.height*scale)/2;
  const pos=([x,y])=>[ox+x*scale,oy-y*scale];
  ctx.strokeStyle='#719196';ctx.setLineDash([6,5]);ctx.strokeRect(ox,oy-bounds.height*scale,bounds.width*scale,bounds.height*scale);ctx.setLineDash([]);
  let prev=null;ctx.lineWidth=1.4;
  for(const path of paths){
   const start=pos(path[0]);
   if(prev){ctx.setLineDash([4,7]);ctx.strokeStyle='#68888f85';ctx.beginPath();ctx.moveTo(...prev);ctx.lineTo(...start);ctx.stroke();ctx.setLineDash([]);}
   ctx.strokeStyle='#f0a267';ctx.beginPath();path.forEach((v,i)=>{let pt=pos(v);i?ctx.lineTo(...pt):ctx.moveTo(...pt);});ctx.stroke();prev=pos(path[path.length-1]);
  }
  ctx.fillStyle='#e3f0ef';ctx.textAlign='left';ctx.font='15px Arial';ctx.fillText('0,0',ox,oy+20);ctx.textAlign='right';ctx.fillText(bounds.width.toFixed(1)+' mm',ox+bounds.width*scale,oy+20);
  ctx.fillStyle='#f4ddca';ctx.beginPath();ctx.arc(ox,oy,5,0,Math.PI*2);ctx.fill();
 }
 function generate(){
  if(!source){status('Carica prima una foto oppure usa l’esempio.',true);return;}
  invalidate('Elaborazione…');
  try{
   let width=num('width'),height=dims();
   const p={width,height,depth:num('depth'),safe:num('safe'),feed:num('feed'),plunge:num('plunge'),rpm:num('rpm'),spinup:num('spinup'),mode:$('mode').value};
   core.validate(p);
   const maxPixels=320,scale=Math.min(1,maxPixels/Math.max(source.width,source.height));
   raster.width=Math.max(1,Math.round(source.width*scale));raster.height=Math.max(1,Math.round(source.height*scale));
   // Correct physical height to exact source proportions, despite raster rounding.
   const w=raster.width,h=raster.height;rc.clearRect(0,0,w,h);rc.drawImage(source,0,0,w,h);
   const mask=core.maskFromRGBA(rc.getImageData(0,0,w,h).data,w,h,num('threshold'),$('invert').checked);
   let points;
   if($('strategy').value==='hatch'){
    const step=num('hatch');if(!Number.isFinite(step)||step<0.1||step>30)throw Error('Passo tratteggio fuori intervallo (0,1–30 mm).');
    points=core.hatch(mask,w,h,step*h/height);
   }else points=core.contours(mask,w,h);
   paths=points.map(path=>path.map(([x,y])=>[x/w*width,(h-y)/h*height]));
   generated=core.gcode(paths,p);bounds={width,height};
   $('gcode').value=generated;$('preview-status').textContent=p.mode==='dry'?'Test a vuoto':'Incisione';
   $('stat-size').textContent=width.toFixed(1)+' × '+height.toFixed(1)+' mm';$('stat-paths').textContent=String(paths.length);$('stat-distance').textContent=core.distance(paths).toFixed(1)+' mm';
   status('Percorso generato. Controlla l’anteprima e verifica il file prima dell’esportazione.');
   draw();exportsState();
  }catch(err){invalidate();status(err.message||'Errore nella generazione.',true);}
 }
 function loadSample(){
  ++loadId;const c=document.createElement('canvas');c.width=640;c.height=380;const x=c.getContext('2d');x.fillStyle='#fff';x.fillRect(0,0,c.width,c.height);x.fillStyle='#111';x.strokeStyle='#111';x.lineWidth=22;x.lineJoin='round';
  x.beginPath();x.moveTo(70,300);x.lineTo(70,80);x.lineTo(160,80);x.lineTo(220,190);x.lineTo(280,80);x.lineTo(370,80);x.lineTo(370,300);x.stroke();
  x.beginPath();x.moveTo(430,80);x.lineTo(570,80);x.lineTo(570,300);x.lineTo(430,300);x.closePath();x.stroke();
  source=c;$('image-input').value='';$('image-name').textContent='Esempio MiniCNC';dims();generate();
 }
 async function loadFile(file){
  if(!file)return;const id=++loadId;
  if(!['image/png','image/jpeg','image/webp'].includes(file.type)||file.size>15*1024*1024){source=null;invalidate();status('Seleziona un file PNG, JPG o WebP fino a 15 MB.',true);return;}
  source=null;invalidate('Caricamento immagine…');$('image-name').textContent=file.name;
  let url=URL.createObjectURL(file);
  try{
   const img=new Image();img.src=url;await img.decode();
   if(id!==loadId)return;
   if(img.naturalWidth*img.naturalHeight>50000000)throw Error('Immagine troppo grande: ridimensionala prima di caricarla.');
   source=img;dims();generate();
  }catch(err){if(id===loadId)status(err.message||'Impossibile leggere l’immagine.',true);}
  finally{URL.revokeObjectURL(url);}
 }
 document.getElementById('letter').onclick=()=>{
 const t=$('words').value.trim();if(!t)return;
 const c=document.createElement('canvas'),x=c.getContext('2d'),font='bold 130px '+$('face').value;
 x.font=font;let w=x.measureText(t).width;c.width=Math.min(1800,Math.ceil(w)+50);c.height=205;x.fillStyle='white';x.fillRect(0,0,c.width,c.height);x.fillStyle='black';x.font=font;x.fillText(t,25,148,c.width-50);
 ++loadId;source=c;$('image-input').value='';$('image-name').textContent=t;dims();generate();
};
$('image-input').addEventListener('change',e=>loadFile(e.target.files[0]));
 $('sample-button').addEventListener('click',loadSample);
 $('generate').addEventListener('click',generate);
 for(const id of ids)$(id).addEventListener('input',()=>{modeUI();invalidate();});
 $('confirm').addEventListener('change',exportsState);
 const zone=$('upload-zone');zone.addEventListener('dragover',e=>{e.preventDefault();zone.classList.add('drag');});zone.addEventListener('dragleave',()=>zone.classList.remove('drag'));zone.addEventListener('drop',e=>{e.preventDefault();zone.classList.remove('drag');loadFile(e.dataTransfer.files[0]);});
 $('copy-gcode').addEventListener('click',async()=>{if(!generated||!$('confirm').checked)return;try{await navigator.clipboard.writeText(generated);$('export-status').textContent='G-code copiato.';}catch{$('gcode').focus();$('gcode').select();$('export-status').textContent='Testo selezionato: copialo manualmente.';}});
 $('download').addEventListener('click',()=>{if(!generated||!$('confirm').checked)return;let url=URL.createObjectURL(new Blob([generated],{type:'text/plain;charset=utf-8'}));let a=document.createElement('a');a.href=url;a.download=$('mode').value==='dry'?'minicnc-test-a-vuoto.nc':'minicnc-incisione.nc';document.body.appendChild(a);a.click();a.remove();setTimeout(()=>URL.revokeObjectURL(url),2000);$('export-status').textContent='Download avviato.';});
 modeUI();loadSample();
})();
