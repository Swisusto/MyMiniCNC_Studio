/* MiniCNC Workshop: geometria 2D e generazione G-code, senza collegamento alla macchina. */
(function(root,factory){const api=factory();if(typeof module==='object'&&module.exports)module.exports=api;else root.Workshop=api;})(typeof globalThis!=='undefined'?globalThis:this,function(){
'use strict';
const numeric=(n,min,max,label)=>{if(!Number.isFinite(n)||n<min||n>max)throw Error(label+' must be between '+min+' and '+max+'.');return n;};
const integer=(n,min,max,label)=>{numeric(n,min,max,label);if(!Number.isInteger(n))throw Error(label+' must be an integer.');return n;};
const fmt=n=>String(Number(n.toFixed(3)));
function rectangle(w,h){numeric(w,0.1,400,'Width');numeric(h,0.1,200,'Height');return [[[0,0],[w,0],[w,h],[0,h],[0,0]]];}
function circle(d){numeric(d,0.1,200,'Diameter');const r=d/2;const segments=Math.min(720,Math.max(32,Math.ceil(Math.PI*d/0.4)));const p=Array.from({length:segments},(_,i)=>[r+r*Math.cos(i*2*Math.PI/segments),r+r*Math.sin(i*2*Math.PI/segments)]);p.push([...p[0]]);return [p];}
function grid(nx,ny,sx,sy){integer(nx,1,100,'Columns');integer(ny,1,100,'Rows');numeric(sx,0.1,400,'X spacing');numeric(sy,0.1,200,'Y spacing');if(nx*ny>1000)throw Error('Maximum 1000 points.');const paths=[];for(let y=0;y<ny;y++)for(let i=0;i<nx;i++){const x=y%2? nx-1-i:i;paths.push([[x*sx,y*sy]]);}return paths;}
function ring(n,d,angle){integer(n,2,100,'Number of points');numeric(d,0.1,200,'Pitch diameter');numeric(angle,-360,360,'Initial angle');const r=d/2,a=angle*Math.PI/180;return Array.from({length:n},(_,i)=>[[r+r*Math.cos(a+i*2*Math.PI/n),r+r*Math.sin(a+i*2*Math.PI/n)]]);}
function raster(w,h,step){numeric(w,0.1,400,'Width');numeric(h,0.1,200,'Height');numeric(step,0.05,200,'Spacing');const count=Math.ceil(h/step)+1;if(count>1000)throw Error('Too many passes: increase the spacing.');const paths=[];for(let i=0;i<count;i++){const y=Math.min(i*step,h);paths.push(i%2?[[w,y],[0,y]]:[[0,y],[w,y]]);}return paths;}
function transform(paths,ox,oy){numeric(ox,0,400,'X offset');numeric(oy,0,200,'Y offset');return paths.map(p=>p.map(([x,y])=>[x+ox,y+oy]));}
function validatePaths(paths,limitX,limitY){
 numeric(limitX,0.1,400,'X area');numeric(limitY,0.1,200,'Y area');
 if(!Array.isArray(paths)||!paths.length||paths.length>12000)throw Error('No valid paths or too many paths.');
 let n=0,minX=Infinity,minY=Infinity,maxX=-Infinity,maxY=-Infinity,len=0;
 for(const p of paths){if(!Array.isArray(p)||!p.length)throw Error('Empty path.');n+=p.length;if(n>90000)throw Error('Path too detailed: simplify the drawing.');
 for(let i=0;i<p.length;i++){const [x,y]=p[i];if(!Number.isFinite(x)||!Number.isFinite(y)||x< -1e-7||y< -1e-7||x>limitX+1e-7||y>limitY+1e-7)throw Error('Path exceeds configured XY area. Reduce dimensions or offsets.');minX=Math.min(minX,x);minY=Math.min(minY,y);maxX=Math.max(maxX,x);maxY=Math.max(maxY,y);if(i)len+=Math.hypot(x-p[i-1][0],y-p[i-1][1]);}}
 return {minX,minY,maxX,maxY,width:maxX-minX,height:maxY-minY,len,points:n};
}
function generate(paths,p){
 const stats=validatePaths(paths,p.limitX,p.limitY);
 numeric(p.maxZ,0.1,60,'Available Z travel');numeric(p.safe,0.1,p.maxZ,'Z clearance');numeric(p.feed,1,10000,'XY feed');
 if(!['dry','cut'].includes(p.mode))throw Error('Select an export mode.');
 let levels=[null];
 if(p.mode==='cut'){
 numeric(p.depth,0.01,p.maxZ,'Total depth');numeric(p.step,0.01,p.depth,'Depth per pass');numeric(p.plunge,1,10000,'Z feed');numeric(p.rpm,1,100000,'Spindle S command');numeric(p.spin,0.1,60,'Spindle delay');
 if(p.depth+p.safe>p.maxZ+1e-7)throw Error('Depth and clearance exceed configured Z travel.');
 const count=Math.ceil(p.depth/p.step);if(count>100)throw Error('Maximum 100 passes.');
 levels=Array.from({length:count},(_,i)=>Math.min(p.depth,(i+1)*p.step));
 if(stats.points*count>150000)throw Error('Too many commands: simplify the path or check passes.');
 }
 const lines=['(MiniCNC Workshop - experimental 2D path)','(mm; absolute coordinates; G54; Z0 work surface)','(Check configuration, tool, workholding, limits and simulate)',p.mode==='dry'?'(DRY RUN - no plunge into material - M5)':'(MACHINING - tool-centre path - no compensation)','G21','G90','G17','G94','G54','M5','G0 Z'+fmt(p.safe)];
 if(p.mode==='cut')lines.push('M3 S'+fmt(p.rpm),'G4 P'+fmt(p.spin));
 for(const z of levels){if(z!==null)lines.push('(Pass Z-'+fmt(z)+')');for(const path of paths){
  lines.push('G0 X'+fmt(path[0][0])+' Y'+fmt(path[0][1]));
  if(z!==null)lines.push('G1 Z'+fmt(-z)+' F'+fmt(p.plunge));
  for(let i=1;i<path.length;i++)lines.push('G1 X'+fmt(path[i][0])+' Y'+fmt(path[i][1])+' F'+fmt(p.feed));
  lines.push('G0 Z'+fmt(p.safe));
 }}
 lines.push('M5','M30','');return {code:lines.join('\n'),stats,passes:levels.length};
}
function calculate(vc,d,z,fz,rpm){numeric(vc,0.01,10000,'Cutting speed');numeric(d,0.01,1000,'Diameter');integer(z,1,100,'Taglienti');numeric(fz,0.0001,10,'Feed per tooth');const theoretical=1000*vc/(Math.PI*d);if(rpm!==null)numeric(rpm,1,100000,'Actual RPM');const n=rpm??theoretical;return {theoretical,rpm:n,feed:n*z*fz,actualVc:Math.PI*d*n/1000};}
return {rectangle,circle,grid,ring,raster,transform,validatePaths,generate,calculate};});
