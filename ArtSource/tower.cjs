const {PI,TAU,polar,add,shift}=require('./geometry.cjs');
const center=[0,0,0];
function ring(m,r,inside,z,h,mat,b=.025,n=72){
  const v=Math.min(b,h*.32,(r-inside)*.26);
  m.turn(center,[[r-v,z],[r,z+v],[r,z+h-v],[r-v,z+h],[inside+v,z+h],[inside,z+h-v],[inside,z]],mat,{n});
}
function radialBox(m,r,a,z,w,d,h,mat,b=.025) {
  m.box(polar(r,a,z),w,d,h,mat,{a:a-PI/2,b,corner:b*1.5});
}
function sector(m,profile,a,angle,mat,bands=[]){m.turn(center,profile,mat,{n:96,phase:a,angle,bands});}
function foundation(m,stage){
  const radius=3.18;
  ring(m,radius,1.98,.015,.12,'mortar',.035,80);
  m.drum([0,0,-.58],2.12,.04,'soot',.006,64);
  m.turn(center,[[2.05,.28],[2.02,.08],[1.83,-.44],[1.75,-.54]],'charcoal',{n:72,bands:['ironDark','firebrick','soot']});
  for(let i=0;i<12;i++){
    const a=TAU*i/12;
    m.beam(polar(1.84,a,-.46),polar(2.02,a,.19),.079,.07,'ironDark');
  }
  // Individual ashlar voussoirs expose the winding of the circular foundation.
  const stone=['masonry','stoneLight','masonry','stoneDark','masonry','stoneLight'];
  for(let i=0;i<20;i++){
    const a=i*TAU/20+.078;
    sector(m,[[3.13,.07],[3.20,.12],[3.20,.235],[3.15,.29],[2.23,.29],[2.19,.255],[2.19,.13]],a+.004,TAU/20-.008,stone[(i*7+Math.floor(i/5))%stone.length]);
  }
  ring(m,2.29,2.025,.2,.16,'ironDark',.028);
  ring(m,2.18,2.05,.35,.031,'ironLight',.005);
  // Eight tie plates and pairs of oversized anchor nuts remain in all five phases.
  for(let i=0;i<8;i++){
    const a=TAU*(i+.5)/8;
    radialBox(m,2.57,a,.292,.37,.56,.046,'ironDark');
    for(const r of [2.41,2.73]){
      const p=polar(r,a,.332);
      m.drum(p,.085,.045,'edge',.012,10);m.drum([p[0],p[1],.371],.061,.052,'charcoal',.006,6);
    }
  }
  if(stage===0) {
    for(let j=-2;j<=2;j++) {
      const y=j*.53,half=Math.sqrt(1.98**2-y*y);
      m.beam([-half,y,-.10],[half,y,-.10],.085,.075,'ironDark');
    }
    for(const x of [-.84,.84])m.beam([x,-1.83,-.09],[x,1.83,-.09],.1,.13,'ironLight');
    for(let i=0;i<8;i++){
      const a=i*TAU/8+.15,p=polar(2.08,a,.34);
      m.rod(p,[p[0],p[1],.55+(i%3)*.065],.039,'copperDark',8);
    }
    // Temporary boards bridge the excavation, slightly staggered.
    for(let j=0;j<3;j++) {
      const x=-1.03+j*.23;
      m.box([x,.12+j*.045,.389],.211,4.12-j*.12,.083,'wood',{a:-.13,b:.012,corner:.01});
    }
    for(const y of [-1.48,1.74])for(let j=0;j<3;j++) {
      const p=shift([0,y,0],[-1.03+j*.23,.12+j*.045,.476],-.13);m.drum(p,.024,.008,'ironDark',.001,6);
    }
    return;
  }
  ring(m,2.06,1.02,.18,.174,'charcoal');
  for(let i=0;i<12;i++){
    const a=i*TAU/12+.032;
    sector(m,[[2.38,.307],[2.40,.34],[2.38,.382],[1.87,.382],[1.85,.31]],a,TAU/12-.014,i%4===1?'stoneDark':'masonry');
    sector(m,[[1.863,.321],[1.877,.35],[1.86,.385],[1.28,.385],[1.26,.318]],a+.12,TAU/12-.014,i%3?'stoneDark':'masonry');
  }
  ring(m,1.884,1.854,.373,.023,'girder',.003);
}
function towerFooting(m,stage){
  ring(m,1.37,1.01,.315,.117,'ironDark');
  for(let i=0;i<8;i++){
    const a=(i+.5)*TAU/8;
    radialBox(m,1.24,a,.401,.21,.35,.085,'ironLight');
  }
  if(stage===1){
    for(let i=0;i<8;i++){
      const a=(i+.5)*TAU/8,b=a+TAU/8;
      m.beam(polar(1.16,a,.45),polar(1.145,a,2.30),.10,.10,'iron');
      m.beam(polar(1.15,a,.60),polar(1.145,b,1.82),.075,.065,'ironDark');
    }
    ring(m,1.198,1.06,.52,.13,'girder');
    ring(m,1.198,1.08,1.83,.14,'iron');
  }
}
function scaffold(m,stage){
  const h=[0,2.70,3.75,5.0][stage],a=stage===1?.32:.15;
  const p=(x,y,z)=>shift([x,y,z],[stage===1?-2.31:-2.43,stage===1?.21:.10,0],a);
  const w=stage===1?.92:.82,d=1.40;
  for(const x of [-w/2,w/2])for(const y of [-d/2,d/2]){
    m.beam(p(x,y,.32),p(x,y,h+.39),.108,.112,'woodDark');
    m.box(p(x,y,.31),.24,.24,.075,'ironDark',{a});
  }
  const levels=stage===1?[1.27,h-.18]:[1.54,h-.22];
  for(const z of levels){
    for(const y of [-d/2,d/2])m.beam(p(-w*.62,y,z-.09),p(w*.62,y,z-.09),.14,.16,'woodDark');
    for(let i=0;i<4;i++) m.box(p((i-1.5)*w*.27,0,z),w*.255,d+.28+(i%2)*.09,.09,i%3?'wood':'oak',{a,b:.009,corner:.012});
  }
  for(const y of [-d/2,d/2]){
    m.beam(p(-w/2,y,.44),p(w/2,y,levels[0]-.13),.08,.076,'oak');
    m.beam(p(w/2,y,levels[0]+.08),p(-w/2,y,h-.35),.086,.073,'wood');
  }
  m.beam(p(-w/2,-d/2,levels[0]),p(-w/2,d/2,h-.31),.095,.083,'oak');
  m.beam(p(-w/2,-d/2,h+.31),p(-w/2,d/2,h+.31),.08,.068,'wood');
  if(stage===1){
    const end=p(w/2+.82,d/2,h+.92);
    m.beam(p(-w/2,d/2,h+.37),end,.15,.19,'oak');
    m.beam(p(-w/2,d/2,h-.41),p(w/2,d/2,h+.71),.105,.12,'woodDark');
    const bottom=[end[0],end[1],end[2]-.62];
    m.rod(end,bottom,.022,'ironDark',6);
    m.bent([bottom,add(bottom,[0,0,-.12]),add(bottom,[.13,0,-.14]),add(bottom,[.13,0,-.055])],.026,'ironLight');
  }
}
module.exports={foundation,towerFooting,scaffold,ring,radialBox,sector};
