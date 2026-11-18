// Orthographic ink renderer. No external models, textures or image service.
const {dot,sub,unit,cross}=require('./geometry.cjs');
const {spawnSync}=require('node:child_process');
const fs=require('node:fs'), path=require('node:path');
const palette={
  iron:'#596263', ironLight:'#76817c', ironDark:'#394344', charcoal:'#303736',
  edge:'#89918a', black:'#242b2a', soot:'#292723', firebrick:'#665041',
  masonry:'#827e70', stoneLight:'#959182', stoneDark:'#706d61', mortar:'#494944',
  copper:'#a76c46', copperDark:'#81543d', copperLight:'#bb865a',
  brass:'#b49864', brassDark:'#88734d', brassLight:'#c9ad76',
  enamel:'#8e9d91', enamelDark:'#687c74', sage:'#a2aba0', cream:'#b6b5a3', creamDark:'#8b9388',
  wood:'#a48765', woodDark:'#796851', oak:'#b29570',
  red:'#a35742', redDark:'#784738', paper:'#d1cbb2', dial:'#352f2b',
  heatLow:'#a14f31', heat:'#dc8744', hot:'#f1b262', glow:'#ffd48a', glass:'#718987',
  gunmetal:'#48545a', blueSteel:'#65757b', silver:'#99a3a0', girder:'#625e53',
  crown:'#a98062', crownLight:'#b89370', umber:'#716052', redOxide:'#895e4e',
  gaugeFace:'#e2ddc6', amberGlass:'#efb964', ember:'#e67f39', boilerGrey:'#798286'
};
const entries=Object.entries(palette);
const ids=Object.fromEntries(entries.map(([key],i)=>[key,i]));
const heatIds=new Set(['heat','hot','glow','amberGlass','ember'].map(k=>ids[k]));
const rocks=new Set(['masonry','stoneLight','stoneDark','wood','oak','woodDark'].map(k=>ids[k]));
const k=.815, v=Math.sqrt(1-k*k);
const view=[0,-v,k], light=unit([-.63,.32,1.1]);
const lx=unit(cross([0,0,1],light)),ly=cross(light,lx);
const clamp=(x,a,b)=>Math.min(b,Math.max(a,x));

function triangle(a,b,c,width,height,paint) {
  const x0=Math.max(0,Math.ceil(Math.min(a[0],b[0],c[0]))),x1=Math.min(width-1,Math.floor(Math.max(a[0],b[0],c[0])));
  const y0=Math.max(0,Math.ceil(Math.min(a[1],b[1],c[1]))),y1=Math.min(height-1,Math.floor(Math.max(a[1],b[1],c[1])));
  const dx1=b[0]-a[0],dy1=b[1]-a[1],dx2=c[0]-a[0],dy2=c[1]-a[1],det=dx1*dy2-dy1*dx2;
  if(Math.abs(det)<1e-9) return;
  const ux=dy2/det,vx=-dy1/det,uy=-dx2/det,vy=dx1/det;
  for(let y=y0;y<=y1;y++){
    let u=(x0-a[0])*ux+(y-a[1])*uy,w=(x0-a[0])*vx+(y-a[1])*vy;
    for(let x=x0;x<=x1;x++,u+=ux,w+=vx){
      if(u>=-1e-6&&w>=-1e-6&&u+w<=1.000001) paint(y*width+x,a[2]+u*(b[2]-a[2])+w*(c[2]-a[2]));
    }
  }
}
function shadowMap(tris,scale) {
  const project=p=>[dot(p,lx),dot(p,ly),dot(p,light)];
  let x0=Infinity,y0=Infinity,x1=-Infinity,y1=-Infinity;
  const list=tris.map(t=>t.p.map(p=>{
    const q=project(p);x0=Math.min(q[0],x0);y0=Math.min(q[1],y0);x1=Math.max(q[0],x1);y1=Math.max(q[1],y1);return q;
  }));
  const w=Math.ceil((x1-x0)*scale)+5,h=Math.ceil((y1-y0)*scale)+5,depth=new Float32Array(w*h).fill(-Infinity);
  for(const pts of list){
    const [a,b,c]=pts.map(([x,y,z])=>[(x-x0)*scale+2,(y-y0)*scale+2,z]);
    triangle(a,b,c,w,h,(j,z)=>{if(z>depth[j]) depth[j]=z;});
  }
  return (x,y,z)=>{
    const u=Math.round((x*lx[0]+y*lx[1]+z*lx[2]-x0)*scale)+2,b=Math.round((x*ly[0]+y*ly[1]+z*ly[2]-y0)*scale)+2;
    const d=x*light[0]+y*light[1]+z*light[2]+.024;
    const j=b*w+u;
    return ((depth[j]>d)+(depth[j-1]>d)+(depth[j+1]>d)+(depth[j-w]>d)+(depth[j+w]>d))/5;
  };
}
function render(tris,file,{width,height,cx=width/2,cy=height/2,ppu=128,ss=2,outer=.021,inner=.009,materials={},inkColor=[41,43,39]}){
  const colors=entries.map(([name,defaultHex])=>{
    const hex=materials[name]??defaultHex;
    return [1,3,5].map(k=>parseInt(hex.slice(k,k+2),16));
  });
  const W=width*ss,H=height*ss,sc=ppu*ss,ox=cx*ss-.5,oy=cy*ss-.5,total=W*H;
  const depth=new Float32Array(total).fill(-Infinity), face=new Int32Array(total).fill(-1);
  const project=p=>[ox+sc*p[0],oy-sc*(k*p[1]+v*p[2]),dot(p,view)];
  const shadow=shadowMap(tris,Math.min(180,sc));
  const faceMat=[],lighting=[],normals=[];
  tris.forEach((t,i)=>{
    if(ids[t.mat]===undefined) throw Error('Unknown material '+t.mat);
    faceMat[i]=ids[t.mat]; normals[i]=t.n;
    const l=dot(t.n,light);
    lighting[i]=.765+.22*Math.max(0,l)+.079*t.n[2]-.042*t.n[0];
    if(dot(t.n,view)<0.00001) return;
    const [a,b,c]=t.p.map(project);
    triangle(a,b,c,W,H,(j,z)=>{if(z>=depth[j]){depth[j]=z;face[j]=i;}});
  });
  const pixels=Buffer.alloc(total*4);
  const outR=Math.max(1,Math.round(outer*sc)),inR=Math.max(1,Math.round(inner*sc));
  const dirs=r=>[r,-r,r*W,-r*W,Math.max(1,Math.round(r*.707))*(1+W),-Math.max(1,Math.round(r*.707))*(1+W),Math.max(1,Math.round(r*.707))*(1-W),-Math.max(1,Math.round(r*.707))*(1-W)];
  const outerSamples=dirs(outR), innerSamples=dirs(inR);
  const thinDepth=Math.max(.044,inR/sc*3.5);
  for(let y=0;y<H;y++) for(let x=0;x<W;x++){
    const j=y*W+x,f=face[j],idx=j*4;
    if(f<0)continue;
    const d=depth[j],n=normals[f],m=faceMat[f];
    const screenY=(oy-y)/sc,wx=(x-ox)/sc,wy=k*screenY-v*d,wz=v*screenY+k*d;
    const cast=shadow(wx,wy,wz);
    let shade=lighting[f]*(1-.14*cast);
    const grain=Math.sin(wx*14.7+wy*9.2+wz*2.7)*Math.sin(wy*6.8-wz*3.2+wx*7.1);
    shade+=(rocks.has(m)?.025:.009)*grain;
    if(heatIds.has(m)) shade=.99+.014*n[2];
    let ink=0;
    for(const dj of outerSamples){if(face[j+dj]<0){ink=.96;break;}}
    if(!ink) for(const dj of innerSamples){
      const g=face[j+dj];if(g===undefined||g<0||g===f)continue;
      if(d-depth[j+dj]>thinDepth){ink=.79;break;}
      if(tris[f].id!==tris[g].id && d>=depth[j+dj]-.003){ink=Math.max(ink,.54);}
      else if(dot(n,normals[g])<.54 && dot(n,view)<dot(normals[g],view)){ink=Math.max(ink,.38);}
    }
    for(let h=0;h<3;h++)pixels[idx+h]=clamp(Math.round(colors[m][h]*shade*(1-ink)+inkColor[h]*ink),0,255);
    pixels[idx+3]=255;
  }
  writePNG(file,pixels,W,H,width,height);
}
function writePNG(file,pixels,W,H,width,height) {
  fs.mkdirSync(path.dirname(file),{recursive:true});
  const script="from PIL import Image; import sys; a,b,c,d=map(int,sys.argv[2:]); im=Image.frombytes('RGBA',(a,b),sys.stdin.buffer.read()); im.resize((c,d),Image.Resampling.LANCZOS).save(sys.argv[1],compress_level=8)";
  const r=spawnSync(process.env.PYTHON||'python',['-c',script,file,W,H,width,height],{input:pixels,maxBuffer:Math.max(1e7,pixels.length+1024)});
  if(r.status!==0)throw Error(String(r.stderr || r.error));
}
module.exports={render,writePNG,k,v};
