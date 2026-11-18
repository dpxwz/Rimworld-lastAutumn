// Exposed supply and return headers on the south half of the circular plaza.
const {PI,TAU,polar,add,mul,unit,shift}=require('./geometry.cjs');
const {radialBox}=require('./tower.cjs');
const {flange,wheel}=require('./fittings.cjs');
const up=[0,0,1];
const supply={track:2.38,bore:.125,level:.65,start:-2.36,end:-.57,tapZ:1.66,port:2.93,metal:'enamelDark'};
const returning={track:2.76,bore:.085,level:.568,start:-2.94,end:-1.20,tapZ:1.17,port:2.96,metal:'copper'};
const tangent=a=>[-Math.sin(a),Math.cos(a),0];

function around(line,start,end){
  const count=Math.max(2,Math.ceil((end-start)/.095));
  return Array.from({length:count+1},(_,i)=>polar(line.track,start+(end-start)*i/count,line.level));
}
function floorSocket(m,line){
  const {port,end,bore}=line,p=polar(port,end,.305),r=bore*1.75;
  m.drum(p,r,.079,'ironDark',.014,28);
  // Open sleeves are visible in the site and frame textures before the downpipes arrive.
  m.turn(p,[[r*.90,.072],[r,.086],[r,.112],[r*.69,.112],[r*.63,.097],[r*.63,.055]],
    'ironLight',{n:32,bands:['gunmetal','iron','edge','ironDark','soot']});
  m.drum(add(p,[0,0,.074]),r*.66,.006,'soot',.001,24);
  for(let i=0;i<4;i++){
    const a=TAU*i/4+PI/4;
    m.drum(add(p,polar(r*.839,a,.111)),.021,.014,'brassDark',.002,6);
  }
}
function pipeShoe(m,line,a){
  const {track,level,bore}=line;
  radialBox(m,track,a,.332,.158,bore*2+.17,.058,'gunmetal',.013);
  radialBox(m,track,a,.388,.110,bore*1.48,level-bore-.37,'iron',.012);
  for(const sign of [-1,1]){
    m.drum(polar(track+sign*(bore+.038),a,.386),.025,.023,'brassDark',.003,6);
  }
}
function band(m,line,a,material='ironLight'){
  const p=polar(line.track,a,line.level),axis=tangent(a),r=line.bore;
  m.drum(add(p,mul(axis,-.044)),r*1.14,.088,material,.011,20,axis);
}
function openSpool(m){
  const a=-2.24,b=-1.70;
  m.tube(around(supply,a,b),supply.bore,supply.metal,24);
  for(const [angle,sign] of [[a,-1],[b,1]]){
    const axis=mul(tangent(angle),sign),p=polar(supply.track,angle,supply.level);
    flange(m,p,axis,.166,'ironLight',4);
    m.drum(add(p,mul(axis,.020)),.108,.006,'soot',.001,20,axis);
  }
}
function installLine(m,line){
  const {track,bore,level,start,end,tapZ,port,metal}=line;
  const p=(r,z)=>polar(r,start,z);
  const lead=[p(1.29,tapZ),p(1.91,tapZ),p(2.01,tapZ-.10),p(2.01,level),p(track,level)];
  const arc=around(line,start,end);
  const path=[...lead,...arc.slice(1),polar(port,end,level),polar(port,end,.359)];
  m.bent(path,bore,metal,bore*1.68);
  flange(m,p(1.70,tapZ),polar(1,start,0),bore*1.43,'ironLight',6);
  flange(m,polar(port,end,.425),up,bore*1.34,'iron',4);
  if(line===supply){
    // Expansion joint with a castellated gland on either side of the slip sleeve.
    const a=-1.94,axis=tangent(a),centre=polar(track,a,level);
    m.drum(add(centre,mul(axis,-.13)),bore*1.20,.26,'umber',.014,24,axis);
    for(const offset of [-.111,-.040,.038,.109]){
      m.drum(add(centre,mul(axis,offset-.014)),bore*1.34,.028,'ironLight',.005,24,axis);
    }
  }else{
    for(const a of [-2.56,-1.55])band(m,line,a,'brassDark');
  }
}
function isolationValve(m){
  const a=-1.06,axis=tangent(a),p=polar(supply.track,a,supply.level);
  m.turn(p,[[.129,-.247],[.177,-.16],[.186,-.07],[.186,.09],[.159,.19],[.132,.24]],
    'copperDark',{axis,n:24,caps:true});
  for(const d of [-.245,.240]){
    flange(m,add(p,mul(axis,d)),mul(axis,Math.sign(d)),.184,'ironLight',6);
  }
  const stem=[0,-.24,.971];
  m.drum(add(p,mul(stem,.11)),.111,.136,'brassDark',.014,12,stem);
  m.drum(add(p,mul(stem,.226)),.078,.074,'ironLight',.008,6,stem);
  m.rod(add(p,mul(stem,.248)),add(p,mul(stem,.39)),.034,'brass',10);
  wheel(m,add(p,mul(stem,.398)),.197,stem,'red');
}
function returnStrainer(m){
  const a=-2.32,axis=tangent(a),p=polar(returning.track,a,returning.level);
  m.drum(add(p,mul(axis,-.123)),.114,.246,'copperDark',.021,18,axis);
  const branch=unit(add(polar(.73,a,.61),mul(axis,.48)));
  m.drum(p,.089,.193,'copper',.012,18,branch);
  m.drum(add(p,mul(branch,.178)),.104,.060,'brass',.009,6,branch);
  for(const d of [-.145,.145]){
    m.drum(add(p,mul(axis,d-.020)),.108,.041,'brassDark',.006,10,axis);
  }
}
function serviceHatch(m){
  const a=.04,centre=polar(2.56,a,.374),rotation=a-PI/2;
  const p=(x,y,z)=>shift([x,y,z],centre,rotation);
  m.box(centre,.80,.51,.057,'charcoal',{a:rotation,b:.025,corner:.061});
  m.box(p(0,0,.048),.724,.440,.049,'iron',{a:rotation,b:.017,corner:.044});
  for(const x of [-.28,.28]){
    m.drum(p(x,-.150,.098),.027,.018,'edge',.003,6);
    m.rod(p(x-.048,.205,.095),p(x+.048,.205,.095),.033,'copperDark',10);
  }
  m.bent([p(-.111,-.044,.099),p(-.111,-.044,.162),p(.111,-.044,.162),p(.111,-.044,.099)],.022,'edge',.031);
}
function apronPipework(m,stage){
  for(const line of [supply,returning])floorSocket(m,line);
  if(stage===0)return;
  for(const a of [-2.17,-1.76,-.83])pipeShoe(m,supply,a);
  for(const a of [-2.70,-2.02,-1.44])pipeShoe(m,returning,a);
  if(stage===1){openSpool(m);return;}
  for(const line of [supply,returning])installLine(m,line);
  for(const a of [-2.17,-1.76,-.83])band(m,supply,a);
  serviceHatch(m);
  if(stage>=3){
    isolationValve(m);
    returnStrainer(m);
  }
}
module.exports={apronPipework};
