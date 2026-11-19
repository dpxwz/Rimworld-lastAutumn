const {TAU} = require('../geometry.cjs');
const {wheel, gauge, flange} = require('../fittings.cjs');

const AXLE = [0,-1,0], X = [1,0,0];

function handPress(m) {
  // Outboard return spring runs from the near skid to a lug on the handle.
  const x=.16, y=-.19;
  m.box([x,y,.11],.16,.18,.059,'ironDark');
  m.rod([x,y,.16],[x,y,.45],.021,'silver',10);
  const coil=Array.from({length:55},(_,i)=>{
    const u=i/54, a=u*TAU*3.5;
    return [x+.048*Math.cos(a),y+.048*Math.sin(a),.17+.23*u];
  });
  m.tube(coil,.013,'brass',8);
  m.beam([x,-.02,.48],[x,y,.44],.056,.050,'gunmetal');
  m.drum([x,y,.40],.060,.041,'copperDark',.006,14);
  for(const s of [-1,1]) {
    m.drum([0,s*.082,.44],.083,.032,'copper',.009,14,[0,s,0]);
    m.drum([0,s*.113,.44],.045,.016,'brassDark',.003,6,[0,s,0]);
  }
}

// Each tooth has a broad root and a narrower flat tip. Open spokes let the
// darker crank and frame behind the brass rim show through at game scale.
function gear(m,x,y,z,r,teeth,phase,mat) {
  const angles=[], radii=[];
  for(let n=0;n<teeth;n++) for(const [f,s] of [[0,.84],[.18,.84],[.31,1],[.63,1],[.76,.84]]) {
    angles.push((n+f)*TAU/teeth+phase);
    radii.push(r*s);
  }
  const ring=(edge,depth)=>angles.map((a,i)=>{
    const radius=edge?radii[i]:r*.63;
    return [x+radius*Math.cos(a), y+depth, z+radius*Math.sin(a)];
  });
  m.rings([ring(false,.035),ring(true,.035),ring(true,-.035),ring(false,-.035),
    ring(false,.035)],mat,{caps:false});
  for(let i=0;i<4;i++) {
    const a=phase+TAU*i/4;
    m.beam([x,y,z],[x+r*.70*Math.cos(a),y,z+r*.70*Math.sin(a)],r*.14,.047,mat);
  }
  m.drum([x,y+.049,z],r*.31,.127,'gunmetal',.009,12,AXLE);
  m.drum([x,y-.078,z],r*.17,.027,'brass',.003,6,AXLE);
}

function crosshead(m) {
  // The moving shoe holds the drill rod between two fixed guides.
  for(const y of [-.245,.105]) {
    m.box([-1.06,y,.14],.17,.116,.117,'ironDark');
    m.rod([-1.06,y,.245],[-1.06,y,.624],.041,'silver',12);
    m.drum([-1.06,y,.575],.065,.063,'brassDark',.009,12);
  }
  m.box([-1.06,-.07,.34],.171,.423,.135,'blueSteel',{corner:.048});
  m.drum([-1.06,-.07,.469],.084,.051,'brass',.008,12);
}

function reductionDrive(m,manual) {
  const y=manual?-.467:-.505;
  m.box([.52,-.405,.138],.92,.24,.158,'gunmetal',{corner:.065});
  m.box([.337,-.402,.287],.23,.19,.096,'ironLight');
  m.rod([.78,-.30,.46],[.78,y-.07,.46],.063,'silver');
  gear(m,.78,y,.46,.298,12,.09,'brassDark');
  gear(m,.337,y,.371,.172,7,.44,'copper');
  if(manual) {
    m.beam([.337,y-.11,.371],[.20,y-.11,.48],.055,.042,'ironLight');
    m.rod([.20,y-.10,.48],[.20,y-.29,.48],.039,'oak');
  }
}

function steamCylinder(m) {
  const y=-.545, z=.47;
  m.box([-.22,y,.136],.79,.36,.128,'ironDark',{corner:.08});
  for(const x of [-.48,.06]) m.box([x,y,.255],.11,.24,.20,'girder');
  m.drum([-.58,y,z],.184,.71,'blueSteel',.026,24,X);
  for(const x of [-.55,-.39,-.12,.09]) {
    m.drum([x,y,z],.193,.045,'brassDark',.008,24,X);
  }
  m.rod([.12,y,z],[.39,y,z],.044,'silver');
  m.beam([.38,y,z],[.63,y,.62],.060,.056,'ironLight');
  // The steam main crosses the rocker axis below the moving beam and
  // rises on its far side. Leave a clear opening below the upper pipe.
  m.bent([[.37,.48,.54],[.24,.48,.54],[.24,.48,1.045],
    [-.32,.48,1.045],[-.32,.48,.59],[-.32,y,.59]],.054,'copper',.112);
  for(const x of [-.22,.13]) flange(m,[x,.48,1.045],X,.080,'brassDark');
  // Valve and dial sit on a T above the cylinder, facing the operator.
  m.rod([-.48,y,.57],[-.48,y,.83],.045,'copper');
  wheel(m,[-.48,y,.845],.111,[0,0,1],'redDark');
  m.rod([-.21,y,.59],[-.21,y,.765],.037,'brassDark');
  gauge(m,[-.21,y-.02,.783],.115,[0,-.60,.80]);
  // Flared, hollow chimney slips over the original boiler flue.
  m.turn([.58,.51,.99],[[.086,0],[.112,.04],[.099,.075],[.097,.225],
    [.147,.265],[.147,.30],[.10,.30],[.091,.22]],'gunmetal',{n:20});
  m.drum([.58,.51,1.20],.092,.012,'soot',.002,20);
  m.drum([.58,.51,1.065],.103,.032,'copperDark',.005,20);
}

function detailBeamRig(m,tier) {
  if(tier===1) return handPress(m);
  crosshead(m);
  reductionDrive(m,tier===2);
  if(tier===3) steamCylinder(m);
}

module.exports={detailBeamRig};
