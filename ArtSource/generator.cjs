// Frostpunk (2018) in-game Generator. Reference is the right-hand model on
// Mateusz Bednarz's evolution sheet, checked against the operating in-game tower.
const {Mesh,PI,TAU,polar,add,mul,sub,unit,cross}=require('./geometry.cjs');
const {foundation,towerFooting,scaffold,ring,radialBox,sector}=require('./tower.cjs');
const {flange}=require('./fittings.cjs');
const {apronPipework}=require('./pipework.cjs');
const origin=[0,0,0],vertical=[0,0,1];
const bodyWidth=1.5, bodyHeight=1.85, deckZ=.38;
// Top azimuth, foot azimuth and anchor radius. The southwest cable clears the return header.
const stays=[[-2.77,-2.65,3.01],[-.44,-.48,2.83],[.72,.79,2.83],[2.26,2.19,2.83]];
const towerMaterials={
  iron:'#41494b',ironLight:'#616b6c',ironDark:'#2d3437',charcoal:'#282c2e',
  gunmetal:'#333c43',blueSteel:'#4b575f',boilerGrey:'#56616a',silver:'#8a9290',
  masonry:'#515455',stoneLight:'#656666',stoneDark:'#434747',mortar:'#303333',
  girder:'#494842',umber:'#4d4139',redOxide:'#65463e',edge:'#747e7c',
  crown:'#795a48',crownLight:'#957259',firebrick:'#503f34',
  wood:'#836c54',woodDark:'#625545',oak:'#967c5e',
  copper:'#956147',copperDark:'#704d3d',copperLight:'#a67a54',
  brass:'#a58a5c',brassDark:'#746349',soot:'#202222',
  enamelDark:'#596d69',enamel:'#74827b',red:'#a8533a'
};
const elevation=z=>deckZ+(z-deckZ)*bodyHeight;

// Fittings can keep round sections while their mounting points follow the taller shell.
function sizeAssembly(m,draw,{width=bodyWidth,height=bodyHeight,mount=deckZ}={}){
  const first=m.tris.length;
  draw();
  for(let i=first;i<m.tris.length;i++){
    const face=m.tris[i];
    face.p=face.p.map(([x,y,z])=>[x*width,y*width,elevation(mount)+(z-mount)*height]);
    const [nx,ny,nz]=face.n;
    face.n=unit([nx/width,ny/width,nz/height]);
  }
}
function connect(m,r,a,z,R,b,Z,w,mat,d=w){
  m.beam(polar(r,a,z),polar(R,b,Z),w,d,mat);
}
function landing(m,a,span,z,outer,n=8){
  const inner=1.155;
  sector(m,[[outer-.014,z-.065],[outer,z-.04],[outer,z],[inner,z],[inner,z-.06]],a,span,'ironDark');
  for(let i=0;i<n;i++){
    const t=a+i*span/n,u=t+span/n;
    sector(m,[[outer-.03,z],[outer-.03,z+.023],[inner+.018,z+.023],[inner+.018,z]],t+.007,u-t-.014,i%3?'ironLight':'iron');
  }
  const intervals=Math.max(3,Math.round(span*3.3));
  for(let i=0;i<=intervals;i++){
    const t=a+span*i/intervals;
    m.rod(polar(outer-.026,t,z),polar(outer-.026,t,z+.34),.021,'girder',8);
    if(i===intervals)break;
    const u=t+span/intervals;
    for(const [dz,r] of [[.17,.013],[.34,.020]])m.rod(polar(outer-.026,t,z+dz),polar(outer-.026,u,z+dz),r,'ironLight',8);
    if(i%2===0)connect(m,1.14,t,z-.34,outer-.04,t,z-.055,.045,'girder');
  }
}
function accessLadder(m,a,z,h){
  const r=1.32, da=.090;
  for(const side of [-1,1])m.rod(polar(r,a+side*da,z),polar(r,a+side*da,z+h),.026,'edge',8);
  const count=Math.round(h/.215);
  for(let i=0;i<=count;i++)m.rod(polar(r+.007,a-da,z+h*i/count),polar(r+.007,a+da,z+h*i/count),.016,'brassDark',8);
}
function serviceApron(m,active){
  // Segmented heat grilles and twin rails on the generator's circular plaza.
  for(let i=0;i<16;i++){
    const a=i*TAU/16+PI/32,t=TAU/16-.025;
    sector(m,[[2.88,.284],[2.88,.306],[2.34,.306],[2.34,.284]],a,t,i%2?'stoneDark':'masonry');
    if(i%2===1)continue;
    const s=a+.048,g=t-.096;
    sector(m,[[2.86,.309],[2.86,.328],[2.43,.328],[2.43,.309]],s,g,'charcoal');
    sector(m,[[2.815,.328],[2.815,.335],[2.47,.335],[2.47,.328]],s+.018,g-.036,active?'heatLow':'soot');
    for(let j=0;j<6;j++){
      const t=s+.022+(g-.044)*j/5;
      connect(m,2.46,t,.347,2.83,t,.347,.038,'ironDark',.029);
    }
  }
  ring(m,3.048,2.986,.293,.042,'girder',.008);
  ring(m,2.40,2.35,.307,.051,'ironLight',.008);
  // Low brackets tie the guy ropes to the edging, as in the game plaza.
  for(const [,a,r] of stays){
    radialBox(m,r,a,.307,.23,.31,.08,'ironDark',.012);
    const pin=polar(r,a,.464),along=polar(1,a+PI/2,0);
    for(const side of [-1,1]){
      m.box(add(polar(r,a,.378),mul(along,side*.052)),.035,.11,.12,'iron',{a:a-PI/2,b:.009});
    }
    m.rod(add(pin,mul(along,-.081)),add(pin,mul(along,.081)),.027,'brassDark',10);
  }
}
function bottomPlant(m,active){
  // Pressure vessel in its own open frame, visible between the lower columns.
  m.turn(origin,[[.75,.37],[.98,.49],[1.02,.66],[.98,.83],[.91,1.02],[.84,1.43],[.71,1.60],[.50,1.70]],'boilerGrey',{caps:true,n:64,
    bands:['charcoal','ironDark','blueSteel','boilerGrey','boilerGrey','ironLight','ironDark']});
  m.turn(origin,[[.47,1.49],[.69,1.57],[.79,1.72],[.81,1.95],[.72,2.09],[.53,2.13]],'charcoal',{caps:true,n:48});
  for(let i=0;i<12;i++){
    const a=i*TAU/12;
    m.bent([polar(.98,a,.63),polar(.95,a,.94),polar(.84,a,1.23)],.042,'blueSteel',.09);
    if(i%2)continue;
    const p=polar(.88,a,1.31),axis=polar(1,a,.08);
    m.drum(p,.106,.055,'gunmetal',.012,16,axis);
  }
  for(const [z,r] of [[.48,1.08],[.69,1.06],[1.58,.79]])ring(m,r,r-.1,z,.095,'ironLight');
  for(let i=0;i<10;i++){
    const a=TAU*i/10;
    sector(m,[[.835,1.63],[.848,1.68],[.848,1.86],[.83,1.88]],a+.077,.46,active?'hot':'redOxide');
  }
  ring(m,.869,.77,1.86,.075,'ironDark');
  m.turn(origin,[[.58,1.93],[.71,2.00],[.83,2.20],[.88,2.50],[.85,2.84],[.71,3.02],[.49,3.12]],'boilerGrey',{caps:true,n:56,
    bands:['gunmetal','blueSteel','boilerGrey','boilerGrey','ironLight','iron']});
  ring(m,.895,.83,2.49,.072,'ironDark',.013);
  for(let i=0;i<8;i++){
    const a=TAU*(i+.5)/8;
    const p=polar(.74,a,2.86),axis=polar(.87,a,.42);
    flange(m,p,axis,.115,'ironDark');m.drum(add(p,mul(axis,.02)),.078,.055,'brassDark',.007,8,axis);
  }
  for(const [a,r] of [[-.56,.077],[.20,.066],[2.97,.068],[-2.5,.052]]){
    m.bent([polar(.90,a,.62),polar(1.035,a,.72),polar(1.035,a,1.63),polar(.79,a,1.79)],r,'copperDark',.13);
    flange(m,polar(1.035,a,1.09),vertical,r*1.32,'brassDark');
  }
  // Removable inspection crowns on the unfinished pressure vessel.
  if(!active){
    m.drum([0,0,3.115],.45,.038,'ironDark',.008,32);
    for(let j=0;j<5;j++){
      const p=polar(.265,j*TAU/5,3.151);
      m.turn(p,[[.085,0],[.09,.058],[.080,.072],[.052,.072],[.050,.005]],'copper',{n:16});
    }
  }
}
function spine(m,height){
  const radius=1.145,angles=Array.from({length:8},(_,i)=>-PI/2+(i+.5)*TAU/8);
  for(const a of angles){
    // Upright columns continue above the crown as the characteristic eight thin spires.
    const top=Math.min(height,6.13);
    connect(m,radius+.06,a,.41,radius,a,.72,.093,'girder',.088);
    connect(m,radius,a,.72,radius,a,top,.084,'iron',.093);
    connect(m,radius+.033,a,.76,radius+.033,a,top,.041,'ironLight',.058);
    if(height>6.13){
      m.rod(polar(radius,a,6.12),polar(radius,a,height),.033,'girder',9);
      m.rod(polar(radius,a,height-.14),polar(radius,a,height-.02),.036,'edge',9);
    }
    radialBox(m,radius+.05,a,.382,.186,.22,.12,'ironLight');
  }
  for(const [z,w,h] of [[.47,.14,.14],[1.83,.10,.125],[3.66,.12,.15],[4.91,.11,.15],[5.995,.095,.14]]){
    if(z>height-.02)continue;
    ring(m,radius+.059,radius-w,z,h,'girder',.012);
    ring(m,radius+.07,radius+.008,z+h*.74,.036,'ironLight',.006);
    for(const a of angles) {
      const axis=polar(1,a,0);m.drum(polar(radius+.055,a,z+.063),.035,.018,'ironDark',.003,7,axis);
    }
  }
  const brace=(lo,hi)=>{
    if(height<hi)return;
    for(let i=0;i<8;i++){
      const a=angles[i],b=angles[(i+1)%8];
      // The two sections with gauges remain open in the lower frame.
      if(lo<2 && i===7)continue;
      connect(m,radius-.022,a,lo,radius-.022,b,hi,.066,'girder',.048);
      connect(m,radius-.057,b,lo,radius-.057,a,hi,.061,'iron',.042);
    }
  };
  brace(.68,1.82);brace(3.82,4.91);
}
function guyWires(m){
  for(const [a,b,r] of stays){
    const top=polar(1.17*bodyWidth,a,elevation(5.98)),bottom=polar(r,b,.464);
    const between=t=>top.map((v,i)=>v+(bottom[i]-v)*t);
    const middle=between(.54);
    middle[2]-=.19;
    m.tube([top,middle,bottom],.022,'charcoal',8);
    const sleeve=between(.96);
    m.rod(bottom,sleeve,.040,'iron',8);
  }
}
function dial(m,angle,z,r,hot){
  const axis=unit(polar(1,angle,.13)),u=unit(cross(vertical,axis)),v=cross(axis,u);
  const c=polar(1.115,angle,z),p=(x,y,d)=>add(c,add(mul(u,x),add(mul(v,y),mul(axis,d))));
  m.drum(p(0,0,-.23),r*.64,.31,'gunmetal',.032,32,axis);
  const R=r;
  m.turn(c,[[R*.75,-.05],[R*.92,-.012],[R,.073],[R,.137],[R*.91,.17],[R*.82,.17],[R*.785,.144]],
    'girder',{n:52,axis,bands:['ironDark','girder','iron','brassDark','brass','charcoal']});
  m.drum(p(0,0,.123),R*.801,.031,hot?'amberGlass':'gaugeFace',.004,48,axis);
  const at=(a,rad,d)=>p(Math.cos(a)*rad*R,Math.sin(a)*rad*R,d);
  for(let i=0;i<21;i++){
    const a=PI*(1.23-i*1.46/20);
    m.rod(at(a,i%2?.66:.56,.16),at(a,.739,.16),R*(i%2?.013:.022),i>17?'redDark':'dial',6);
  }
  const heading=hot?.76:1.94;
  m.beam(at(heading+PI,.16,.172),at(heading,.60,.172),r*.058,r*.021,'dial');
  m.drum(p(0,0,.158),r*.10,.026,'brassDark',.005,12,axis);
  m.beam(p(-r*.19,-r*.31,.163),p(r*.19,-r*.31,.163),r*.03,r*.02,'umber');
  for(let i=0;i<8;i++) {
    const a=TAU*i/8+PI/8;
    m.drum(at(a,.914,.153),r*.035,.012,'gunmetal',.002,7,axis);
  }
}
function upperPlant(m,finished){
  // A waisted pressure chamber below a straight bundle of vertical thermal flues.
  m.turn(origin,[[.51,2.94],[.52,3.14],[.68,3.21],[.79,3.42],[.79,3.73],[.72,3.92],[.60,4.02],[.68,4.11],[.83,4.21],[.89,4.41],[.87,4.73],[.77,5.04],[.77,5.99],[.46,5.99],[.40,5.75]],'gunmetal',
    {caps:true,n:56,bands:['ironDark','ironLight','boilerGrey','boilerGrey','blueSteel','iron','gunmetal','redOxide','blueSteel','blueSteel','iron','charcoal','gunmetal','soot']});
  for(const [z,r] of [[3.22,.71],[3.64,.82],[4.10,.75],[4.49,.92],[4.83,.87],[5.82,.86]])ring(m,r,r-.085,z,.076,'ironDark',.01);
  for(let i=0;i<16;i++){
    const a=TAU*i/16;
    const r=.846;
    if(finished && i%2===0){
      sector(m,[[.887,4.87],[.922,4.99],[.922,5.87],[.891,5.96]],a-.104,.208,'heatLow');
      sector(m,[[.925,5.04],[.925,5.81]],a-.039,.078,'heat');
    }
    m.bent([polar(r*.88,a,4.76),polar(r,a,4.89),polar(r,a,5.91),polar(r*.91,a,6.06)],i%2?.072:.054,i%4===1?'redOxide':'ironLight',.075);
    if(finished&&i%2){
      sector(m,[[.915,4.99],[.947,5.04],[.947,5.91],[.91,5.98]],a-.083,.166,i%4===1?'umber':'blueSteel');
    }
  }
  for(const a of [PI*.06,PI*.84]){
    const q=(r,h)=>polar(r,a,h);
    m.bent([q(.68,2.76),q(.98,2.85),q(.98,3.85),q(.76,3.99)],.079,'copperDark',.15);
    m.bent([q(.75,4.15),q(.96,4.22),q(.96,5.57),q(.82,5.73)],.052,'copper',.11);
    flange(m,q(.98,3.19),vertical,.104,'ironLight');
  }
  if(!finished){
    m.drum([0,0,5.986],.69,.031,'charcoal',.009,56);
    for(let i=0;i<7;i++){
      const p=i?polar(.43,i*TAU/6,6.013):[0,0,6.013],r=i?.157:.203;
      m.turn(p,[[r,0],[r,.094],[r*.92,.12],[r*.72,.12],[r*.71,.007]],'copperDark',
        {n:20,bands:['ironDark','copperDark','copperLight','soot']});
    }
  }
}
function crown(m){
  // Fluted cast hood with a true hollow exhaust and a segmented toroidal shoulder.
  const rr=[[.86,5.89],[1.018,5.99],[1.041,6.14],[1.00,6.25],[.92,6.34],[.75,6.397],[.55,6.399],[.473,6.358],[.45,6.27],[.43,5.98]];
  m.turn(origin,rr.map(([r,z],j)=>[r*(j>6?1.015:.984),z-.024]),'umber',{n:72});
  for(let i=0;i<18;i++){
    const a=i*TAU/18,span=TAU/18;
    const arc=rr.map(([r,z],index)=>Array.from({length:7},(_,j)=>{
      const f=j/6,round=Math.sin(f*PI),outside=index>0&&index<7;
      return polar(r+(outside?.037*round:0),a+.009+(span-.018)*f,z+(index>=3&&index<=6?.018*round:0));
    }));
    const id=m.part(),mat=i%4===1?'crownLight':'crown';
    for(let j=1;j<arc.length;j++) for(let t=0;t<6;t++)m.face([arc[j-1][t],arc[j-1][t+1],arc[j][t+1],arc[j][t]],j>=8?'soot':j===1?'umber':mat,id);
    for(const side of [0,6])for(let j=1;j<arc.length;j++){
      const low=arc[j-1][side],high=arc[j][side];
      const dark=p=>[p[0]*.97,p[1]*.97,p[2]-.018];
      const points=[low,high,dark(high),dark(low)];m.face(side===0?points.reverse():points,'charcoal',id);
    }
  }
  ring(m,.57,.449,6.385,.053,'silver',.009);
  m.turn(origin,[[.446,6.39],[.435,6.28],[.415,6.16],[.412,6.067]],'soot',{n:52,bands:['ironDark','redOxide','heatLow']});
  m.turn(origin,[[.415,6.08],[.36,6.02],[.295,5.96],[.24,5.89]],'ember',{n:48,bands:['heatLow','heat','hot']});
  m.drum([0,0,5.88],.245,.011,'glow',.003,48);
  ring(m,1.071,1.01,5.99,.074,'girder',.011);
}
function tower(stage){
  const m=new Mesh();foundation(m,stage);
  if(stage>0)serviceApron(m,stage===4);
  apronPipework(m,stage);
  if(stage===0)return m;
  sizeAssembly(m,()=>{
    towerFooting(m,stage);
    if(stage>=2){
      bottomPlant(m,stage===4);
      landing(m,PI*.70,PI*.51,1.85,1.54);
      accessLadder(m,PI*1.15,.42,1.60);
      spine(m,[0,0,3.23,5.99,6.96][stage]);
    }
    if(stage>=3){
      upperPlant(m,stage===4);
      landing(m,-.22,1.46,4.91,1.48);
    }
    if(stage===4)accessLadder(m,.73,3.60,1.45);
  });
  if(stage>=3){
    sizeAssembly(m,()=>dial(m,-PI*.495,2.62,.44,stage===4),{height:bodyWidth,mount:2.62});
  }
  if(stage===4){
    sizeAssembly(m,()=>dial(m,-PI*.433,4.27,.374,false),{height:bodyWidth,mount:4.27});
    sizeAssembly(m,()=>crown(m),{height:bodyWidth,mount:5.99});
    guyWires(m);
  }else{
    sizeAssembly(m,()=>scaffold(m,stage),{width:1});
  }
  return m;
}
module.exports={tower,towerMaterials};
