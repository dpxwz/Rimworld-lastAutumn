// Run with Node to rebuild all drafts, or pass a concept code (e.g. B2).
const path = require('node:path');
const {Mesh, PI, TAU, mix} = require('../geometry.cjs');
const {render, k, v} = require('../illustrate.cjs');
const {wheel, gauge} = require('../fittings.cjs');
const {detailBeamRig} = require('./beam-details.cjs');
const X = [1,0,0], Y = [0,1,0], Z = [0,0,1];
const root = path.join(__dirname, 'Sprites');
const dirs = [['south',0], ['east',PI/2], ['north',PI], ['west',-PI/2]];

function collar(m, x, y, z, r, mat='ironLight') {
  m.turn([x,y,z], [[r*.65,0],[r,0],[r,.052],[r*.69,.052],[r*.65,0]], mat, {n:24});
}

function coalBox(m,x,y,w,d,h) {
  m.box([x,y,.095],w,d,.09,'charcoal');
  for (const s of [-1,1]) {
    m.box([x+s*(w/2-.023),y,.16],.046,d,h,'ironDark');
    m.box([x,y+s*(d/2-.023),.16],w,.046,h,'ironLight');
  }
  const stones=[[-.26,-.14,.21],[.22,-.16,.23],[-.12,.22,.22],[.26,.21,.16],[-.05,-.05,.19]];
  for (const [i,[dx,dy,size]] of stones.entries()) {
    const r=size*Math.min(w,d), z=.14+h*.72+(i===4?r*.48:0);
    m.turn([x+dx*w,y+dy*d,z],[[r*.65,0],[r,r*.45],[r*.53,r*1.08],[r*.17,r*1.16]],
      i%3===0?'gunmetal':'black',{n:5,phase:i*1.18,caps:true});
  }
}

function timberFloor(m,w,d) {
  const n=w>1?9:4, pitch=w/n;
  for (let i=0;i<n;i++) m.box([(i+.5)*pitch-w/2,0,.025],pitch-.009,d,.085,
    i%3===0?'woodDark':'wood',{corner:.018});
  for (const y of [-d*.39,d*.39]) {
    m.box([0,y,.102],w*.98,.037,.02,'ironDark');
    for(const x of [-w*.43,w*.43]) m.drum([x,y,.122],.018,.012,'silver',.002,6);
  }
}

function winch(m,x,y,z,r,length,hand) {
  for(const s of [-1,1]) {
    m.box([x+s*length*.52,y,.12],r*.44,r*1.8,z-.09,'ironDark');
    m.drum([x+s*length*.45-.022,y,z],r*1.23,.044,'brassDark',.009,20,X);
  }
  m.drum([x-length/2,y,z],r*.84,length,'copperDark',.008,18,X);
  for(let i=1;i<=6;i++) m.drum([x-length*.45+length*.112*i,y,z],r*.94,length*.095,'oak',.01,18,X);
  if(hand) {
    const u=x+length*.65;
    m.rod([x+length*.48,y,z],[u,y,z],r*.22,'silver');
    m.beam([u,y,z],[u,y-r*.95,z+r*.54],r*.24,r*.22,'ironLight');
    m.rod([u,y-r*.95,z+r*.54],[u+r*.55,y-r*.95,z+r*.54],r*.19,'wood');
  }
}

function firebox(m,x,y,r,h,body) {
  m.turn([x,y,.12],[[r*.86,0],[r,.055],[r,.16],[r*.94,.19],[r*.94,h*.76],
    [r*.89,h*.88],[r*.64,h*.97],[r*.26,h]],body,{caps:true,n:28});
  for(const z of [.18,h*.62]) m.drum([x,y,z],r*.99,.043,'brassDark',.009,24);
  m.box([x,y-r*.91,.18],r*1.15,.09,.19,'black',{corner:.045});
  for(const dx of [-.28,0,.28]) m.box([x+r*dx,y-r*.97-.032,.235],r*.12,.025,.079,'heat');
  m.turn([x,y,.12+h],[[r*.32,0],[r*.27,.055],[r*.21,.075],[r*.21,.30],
    [r*.32,.33],[r*.32,.39],[r*.19,.39],[r*.18,.30]],'charcoal',{n:20});
  gauge(m,[x,y-r*.86,h*.85],r*.33);
}

function cableRig(t) {
  const m=new Mesh(), small=t===1, auto=t===3;
  const x=small?-.08:-.51, y=small?.03:.12, z=small?.75:auto?1.37:1.29;
  const dx=small?.275:.51, dy=small?.24:.50, b=small?.065:.125;
  timberFloor(m,small?.88:2.79,small?.82:1.68);
  collar(m,x,y,.125,small?.17:.29);
  const timber=auto?'girder':'oak', tip=dx*(auto?.56:.16);
  m.drum([x,y,.124],small?.15:.24,.008,'soot',.002,24);
  for(const s of [-1,1]) {
    for(const f of [-1,1]) {
      const foot=[x+s*dx,y+f*dy,.12], crown=[x+s*tip,y+f*dy*.22,z];
      m.beam(foot,crown,b,b,timber);
      m.beam(mix(foot,crown,.05),mix(foot,crown,.19),b*1.22,b*1.22,'ironDark');
    }
    m.beam([x+s*dx*.63,y-dy*.63,z*.55],[x+s*dx*.63,y+dy*.63,z*.55],b*.7,b*.7,'woodDark');
  }
  m.box([x,y,z-.045],tip*2+b*1.5,dy*.64,.09,'ironDark');
  const pr=small?.085:.15;
  m.drum([x-.05,y,z+.015],pr,.10,'brassDark',.015,20,X);
  m.rod([x,y-pr,z+.016],[x,y-pr,.44],small?.012:.023,'woodDark');
  m.turn([x,y-pr,.135],[[.04,0],[pr*.71,.05],[pr*.76,.20],[pr*.47,.24],[pr*.47,.31]],'ironLight',{n:10,caps:true});
  const wx=small?.09:auto?.05:.62, wy=small?-.25:-.33, wz=small?.23:.36;
  winch(m,wx,wy,wz,small?.09:.21,small?.36:.62,!auto);
  m.rod([x,y+pr,z+.02],[wx,wy+.06,wz+.09],small?.012:.021,'woodDark');
  if(!small) {
    coalBox(m,.92,auto?-.48:.47,.81,.55,.19);
    if(auto) {
      firebox(m,.84,.34,.37,.73,'copper');
      m.bent([[.62,.23,.55],[.29,.23,.55],[.29,-.31,.55],[.22,-.31,.38]],.055,'brass');
      m.box([x,y,z+.09],.88,.43,.078,'copperDark',{corner:.07});
      for(const s of [-1,1]) m.box([x+s*.28,y,z+.165],.044,.40,.022,'brassDark');
    } else {
      wheel(m,[1.03,wy,wz],.27,X,'redDark');
      m.box([.67,-.70,.13],.65,.22,.12,'oak');
    }
  }
  return m;
}

// A curved horsehead and its counterweight stay on opposite ends of the beam.
function beamRig(t, revised=false) {
  const m=new Mesh(), small=t===1, auto=t===3;
  const h=small?.44:auto?1.08:.94, span=small?.29:.92, y=small?0:-.07, w=small?.12:.24;
  const frame=small?'ironLight':'redOxide';
  for(const s of [-1,1]) {
    m.box([0,y+s*(small?.26:.59),.025],small?.85:2.77,small?.126:.22,.10,'ironDark',{corner:.065});
    for(const u of [-1,1]) m.box([u*span,y+s*(small?.22:.43),.07],small?.12:.19,small?.21:.49,.07,'girder');
    const foot=[s*span*.52,y,.13], pivot=[0,y,h];
    m.beam(foot,pivot,w*.77,w*.70,frame);
  }
  for(const u of [-1,0,1]) m.box([u*span,y,.077],small?.12:.24,small?.58:1.28,.085,'gunmetal');
  m.box([0,y,.095],span*1.31,w*1.35,.065,'ironDark');
  const lo=[-span,y,h-.06], hi=[span*.80,y,h+(small?.08:.16)];
  m.beam(lo,hi,w,w*1.10,small?'oak':'red');
  m.rod([0,y-w*.77,h],[0,y+w*.77,h],w*.63,'brass',20);
  // Faceted curved guide plate, extruded across Y.
  const guide=[[-.02,.12],[-.13,.06],[-.18,-.10],[-.17,-.28],[-.07,-.25],[.035,.055]];
  const profile=guide.map(([dx,dz])=>[lo[0]+dx*(small?.52:1),lo[2]+dz*(small?.65:1)]);
  const rings=[y+w*.58,y-w*.58].map(v=>profile.map(([x,z])=>[x,v,z]));
  m.rings(rings,'brassDark');
  const bx=lo[0]-(small?.071:.14);
  collar(m,bx,y,.15,small?.10:.21,'ironLight');
  m.rod([bx,y,.15],[bx,y,lo[2]-.10],small?.029:.052,'silver');
  m.drum([bx,y,.18],small?.049:.094,small?.09:.20,'ironDark',.011,8);
  if(small) {
    m.rod(hi,[hi[0]+.13,y,hi[2]],.033,'ironDark');
    m.rod([hi[0]+.12,y-.14,hi[2]],[hi[0]+.12,y+.10,hi[2]],.033,'woodDark');
  } else {
    // Raised flange, tapered stiffening web and three inspection bolts.
    m.beam(mix(lo,hi,.10).map((n,i)=>i===2?n+.106:n),
      mix(lo,hi,.90).map((n,i)=>i===2?n+.106:n),.18,.042,'redOxide');
    for(const u of [.15,.52,.84]) {
      const [xx,yy,zz]=mix(lo,hi,u);
      m.drum([xx,yy,zz+.138],.049,.025,'brass',.005,6);
    }
    const fx=.78, fy=y-.25, fz=.46;
    m.box([fx,y,.12],.48,.64,.33,'ironDark');
    wheel(m,[fx,fy,fz],.35,[0,-1,0],auto?'brassDark':'red');
    for(const s of [-1,1]) {
      m.box([s*.98,y+.59,.118],.22,.20,.036,'ironLight');
      m.drum([s*.98,y+.59,.153],.041,.024,'charcoal',.006,6);
    }
    m.beam([fx+.15,fy-.04,fz-.15],[hi[0],fy-.04,hi[2]],.079,.074,'ironLight');
    m.rod([hi[0],fy-.06,hi[2]],hi,.063,'brass');
    coalBox(m,-.74,.50,.77,.41,.16);
    if(auto) {
      firebox(m,.58,.51,.31,.58,'redOxide');
      if(!revised) m.bent([[.48,.48,.55],[.10,.48,.55],[.10,-.49,.55],[.73,-.49,.55]],.052,'copper');
      m.box([.75,y+.04,hi[2]-.04],.42,.36,.24,'gunmetal',{corner:.07});
    } else {
      if(!revised) m.rod([fx+.17,fy,fz-.13],[fx+.17,fy-.28,fz-.13],.045,'oak');
      m.box([.72,-.71,.11],.64,.24,.13,'wood');
    }
  }
  if(revised) detailBeamRig(m,t);
  return m;
}

function auger(m,x,y,z,r,h) {
  m.rod([x,y,z],[x,y,z+h],r*.36,'ironLight');
  const id=m.part(), n=60;
  function blade(i,s) {
    const a=i/n*TAU*2.30;
    return [x+r*s*Math.cos(a),y+r*s*Math.sin(a),z+i/n*h-.032*s];
  }
  for(let i=0;i<n;i++) {
    const quad=[blade(i,.30),blade(i,1),blade(i+1,1),blade(i+1,.30)];
    m.face(quad,'brass',id);
    m.face([...quad].reverse(),'copperDark',id);
    const edge=[blade(i,.89),blade(i,1),blade(i+1,1),blade(i+1,.89)];
    m.face(edge.map(([x,y,z])=>[x,y,z+.004]),'silver',id);
  }
}

function rotaryRig(t) {
  const m=new Mesh(), small=t===1, auto=t===3, x=small?0:-.48, y=small?0:-.06;
  const r=small?.27:.54, h=small?.43:auto?1.02:.85;
  if(!small) {
    m.box([0,0,.022],2.66,1.62,.12,'ironDark',{corner:.29,b:.026});
    m.box([0,0,.135],2.55,1.52,.055,'enamelDark',{corner:.25});
    coalBox(m,.86,-.48,.76,.42,.17);
  }
  m.turn([x,y,.055],[[r*.94,0],[r*1.35,.06],[r*1.35,.14],[r*1.16,.19],[r*.82,.19]],
    'gunmetal',{n:8,caps:true});
  m.drum([x,y,.24],r*.77,.025,'black',.008,24);
  collar(m,x,y,.23,r*.95,'silver');
  auger(m,x,y,.245,r*.55,h-.13);
  for(const s of [-1,1]) {
    m.box([x+r*s,y,.18],r*.35,r*.47,h-.09,auto?'enamel':'ironLight');
    m.drum([x+s*r,y,.21],r*.25,.091,'brassDark',.012,8);
  }
  m.box([x,y,h+.07],r*2.29,r*.60,.096,'enamel',{corner:.068});
  if(small) {
    m.drum([x,y,h+.16],.078,.071,'copper',.011,8);
    wheel(m,[x,y,h+.245],.235,Z,'brassDark');
    m.rod([x+.19,y+.08,h+.24],[x+.19,y+.08,h+.35],.028,'woodDark');
  } else if(!auto) {
    m.drum([x,y,h+.16],.19,.12,'enamelDark',.022,12);
    wheel(m,[x,y,h+.31],.39,Z,'brass');
    for(const s of [-1,1]) m.rod([x+s*.34,y,h+.31],[x+s*.34,y,h+.47],.038,'woodDark');
    winch(m,.73,.23,.37,.20,.61,true);
    m.box([.60,-.27,.19],.55,.25,.14,'woodDark');
  } else {
    m.turn([x,y,h+.14],[[.48,0],[.58,.085],[.58,.21],[.52,.30],[.38,.36],[.21,.38]],
      'enamel',{n:32,caps:true});
    m.drum([x,y,h+.50],.24,.057,'brassDark',.015,20);
    for(let i=0;i<8;i++) {
      const a=i*TAU/8;
      m.drum([x+.49*Math.cos(a),y+.49*Math.sin(a),h+.433],.037,.022,'ironLight',.004,6);
    }
    for(let i=0;i<3;i++) m.box([x,y+(i-1)*.072,h+.556],.24,.026,.016,'black');
    m.box([.79,.21,.19],.91,.81,.43,'enamelDark',{corner:.13,b:.05});
    for(let i=0;i<5;i++) m.box([.56+i*.102,.21,.60],.047,.54,.073,'silver');
    for(const s of [-1,1]) m.bent([[.62,.21+s*.20,.60],[.35,.21+s*.20,.81],
      [x+.34,y+s*.21,1.20]],.060,'copper');
    gauge(m,[.81,-.215,.49],.114);
  }
  return m;
}

const selected=new Set(process.argv.slice(2));
for (const [name,build] of Object.entries({A:cableRig,B:beamRig,C:rotaryRig,B2:t=>beamRig(t,true)})) {
  if(selected.size && !selected.has(name)) continue;
  for (const t of [1,2,3]) {
    const model=build(t);
    const lift=t===1?17:31;
    let scale=1;
    // Use one model scale across all views, including tall parts facing north.
    for(const [dir,angle] of dirs) {
      const side=dir==='east'||dir==='west', half=t===1?64:side?192:128;
      for(const tri of model.transform(angle)) for(const [,y,z] of tri.p) {
        const dy=128*(k*y+v*z);
        if(dy>0) scale=Math.min(scale,(half+lift-4)/dy);
        if(dy<0) scale=Math.min(scale,(half-lift-4)/-dy);
      }
    }
    for (const [dir,angle] of dirs) {
      const side=dir==='east'||dir==='west', w=t===1?1:side?2:3, d=t===1?1:side?3:2;
      const tris=model.transform(angle), cy=d*64+lift;
      for(const tri of tris) tri.p=tri.p.map(p=>p.map(n=>n*scale));
      // Leave room for the antialiasing filter at every edge of the sprite.
      for (const tri of tris) for (const [x,y,z] of tri.p) {
        if (Math.abs(x)*128>w*64-3 || Math.abs(cy-128*(k*y+v*z)-d*64)>d*64-3)
          throw Error('Geometry exceeds footprint: '+[name,t,dir,x,y,z].join(' '));
      }
      render(tris,path.join(root,name,`T${t}_${dir}.png`),{width:w*128,height:d*128,cy,
        ss:3,outer:.019,inner:.008,inkColor:[32,34,31]});
    }
  }
}
