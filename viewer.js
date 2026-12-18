'use strict';
const $=id=>document.getElementById(id),en=document.documentElement.lang==='en',ctx=$('view').getContext('2d');
let steps=[],scale,ox,oy;
function clearPath(){steps=[];ctx.clearRect(0,0,1080,610);$('stat').textContent='—';$('pos').textContent='';$('step').disabled=true}
function simulate(){
 clearPath();let line=0,mm=false,abs=false,mode=null,point=[0,0,0],xmin=0,xmax=0,ymin=0,ymax=0;
 try{
 const src=$('code').value;if(src.length>3000000)throw Error('3 MB');
 for(let row of src.split(/\r?\n/)){
 line++;row=row.replace(/\([^()]*\)/g,'').split(';')[0].trim().toUpperCase();if(!row)continue;
 let next=point.slice(),move=false,dwell=false;
 while(row){
 const token=/^([A-Z])([+-]?(?:\d+(?:\.\d*)?|\.\d+))/.exec(row);if(!token)throw Error(row.slice(0,14));
 const [word,k,v]=token,n=Number(v);row=row.slice(word.length).trimStart();
 if(!Number.isFinite(n))throw Error(word);
 if(k==='G'){if(n===21)mm=true;else if(n===90)abs=true;else if(n===0||n===1)mode=n;else if(n===4)dwell=true;else if(![17,54,94].includes(n))throw Error(word)}
 else if('XYZ'.includes(k)){next['XYZ'.indexOf(k)]=n;move=true;if(Math.abs(n)>1e6)throw Error(word)}
 else if(!'FNS'.includes(k)&&!(k==='P'&&dwell)&&!(k==='M'&&[2,3,4,5,30].includes(n)))throw Error(word)
 }
 if(move){if(!mm||!abs||mode===null||dwell)throw Error('G21 G90 G0/G1');
 if(steps.length>=100000)throw Error('100000');
 steps.push({a:point,b:next,mode});point=next;xmin=Math.min(xmin,point[0]);xmax=Math.max(xmax,point[0]);ymin=Math.min(ymin,point[1]);ymax=Math.max(ymax,point[1])}
 }
 if(!steps.length)throw Error('G0/G1');
 scale=Math.min(980/Math.max(.001,xmax-xmin),510/Math.max(.001,ymax-ymin));ox=540-(xmin+xmax)*scale/2;oy=305+(ymin+ymax)*scale/2;
 $('stat').textContent='XY · '+(xmax-xmin).toFixed(2)+' × '+(ymax-ymin).toFixed(2)+' mm';
 $('step').disabled=false;$('step').max=steps.length;$('step').value=steps.length;draw()
 }catch(e){clearPath();$('stat').textContent=(en?'Unsupported or invalid line ':'Riga non supportata o non valida ')+line+' · '+e.message}
}
function draw(){
 if(!steps.length)return;
 let count=+$('step').value,p=[0,0,0];ctx.clearRect(0,0,1080,610);
 ctx.fillStyle='#284153';for(let x=0;x<1080;x+=24)for(let y=0;y<610;y+=24)ctx.fillRect(x,y,2,2);
 for(let i=0;i<count;i++){let s=steps[i];p=s.b;ctx.strokeStyle=s.mode?'#63efd4':'#ff995c';ctx.lineWidth=s.mode?3:1.6;ctx.beginPath();ctx.moveTo(ox+s.a[0]*scale,oy-s.a[1]*scale);ctx.lineTo(ox+p[0]*scale,oy-p[1]*scale);ctx.stroke()}
 ctx.fillStyle='white';ctx.beginPath();ctx.arc(ox+p[0]*scale,oy-p[1]*scale,7,0,7);ctx.fill();
 $('pos').textContent=count+' / '+steps.length+'　'+p.map((v,i)=>'XYZ'[i]+v.toFixed(3)).join('　')
}
$('run').onclick=simulate;$('code').oninput=clearPath;$('step').oninput=draw;
$('file').onchange=async e=>{let f=e.target.files[0];if(!f)return;clearPath();$('code').value='';if(f.size>3000000){$('stat').textContent='Max 3 MB';return}let s=await f.text();if(f===$('file').files[0]){$('code').value=s;simulate()}};
for(let i=0;i<3;i++)$('n'+i).oninput=()=>{let [r,z,f]=[0,1,2].map(j=>+$('n'+j).value);$('result').textContent=(r>0&&z>0&&Number.isInteger(z)&&f>0&&Number.isFinite(r*z*f)?(r*z*f).toFixed(2):'—')+' mm/min'};
simulate();