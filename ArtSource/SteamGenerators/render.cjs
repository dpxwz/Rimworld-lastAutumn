// Original beam engine and radial turbine, drawn in tile units.
const path = require('node:path');
const { Mesh, TAU } = require('../geometry.cjs');
const { flange, gauge } = require('../fittings.cjs');
const { render } = require('../illustrate.cjs');

const up = [0, 0, 1], front = [0, -1, 0];
const output = path.join(__dirname, '../../Textures/Things/Building/LastAutumn/SteamGenerators');

function terminal(m, x, y, z, r) {
  m.turn([x,y,z], [[r*.72,0],[r,.025],[r*.65,.04],[r,.057],[r*.57,.074],[r*.43,.085]],
    'cream', {caps:true, n:16});
  m.drum([x,y,z+.08],r*.33,.033,'brassDark',.004,6);
}

function beamEngine() {
  const m = new Mesh();
  for (const x of [-.64,.64]) m.box([x,0,.025],.21,1.57,.13,'ironDark',{corner:.055});
  m.box([0,0,.13],1.71,1.39,.13,'blueSteel',{corner:.14,b:.033});
  m.box([0,.03,.25],1.57,1.18,.055,'iron',{corner:.12});

  // Slide valve and piston share the left cylinder. The bare rod reaches the beam above.
  const pistonX = -.57, beamY = .13;
  m.turn([pistonX,beamY,.285],[[.245,0],[.255,.06],[.218,.09],[.218,.43],[.252,.45],[.252,.51],[.113,.55]],
    'enamel',{caps:true,bands:['ironDark','iron','enamel','brassDark','ironLight','enamel']});
  m.rod([pistonX,beamY,.80],[pistonX,beamY,1.22],.057,'silver');
  for(const x of [-.73,-.41]) m.rod([x,beamY,.76],[x,beamY,1.01],.026,'gunmetal',10);
  m.box([pistonX,beamY,.986],.39,.12,.07,'ironLight');
  m.box([pistonX,-.074,.38],.265,.163,.32,'gunmetal',{corner:.035});
  m.bent([[-.57,-.07,.49],[-.57,-.48,.49],[-.73,-.48,.49],[-.73,-.48,.16]],.088,'copper',.12);
  flange(m,[-.73,-.48,.20],up,.134,'ironLight',6);
  m.rod([-.56,-.36,.49],[-.56,-.36,.66],.042,'brassDark');
  gauge(m,[-.56,-.37,.69],.097,[0,-.70,.72]);
  // Condensate returns through the low front manifold, clear of the moving rods.
  m.bent([[-.49,-.12,.405],[-.36,-.12,.405],[-.36,-.56,.405],[.14,-.56,.405],
    [.14,-.56,.17]],.047,'copperDark',.09);
  flange(m,[-.108,-.56,.405],[1,0,0],.068,'brassDark');

  // The open trestle lets the cylinder and the crank throw read through the frame.
  for (const y of [-.035,.32]) {
    m.beam([-.27,y,.29],[-.055,y,1.13],.093,.102,'enamelDark');
    m.beam([.19,y,.29],[-.055,y,1.13],.093,.102,'enamelDark');
  }
  m.rod([-.055,-.125,1.115],[-.055,.40,1.115],.082,'brassDark');
  const beam = [[-.57,1.22],[-.055,1.115],[.58,.982]];
  m.beam([-.57,beamY,1.22],[.58,beamY,.982],.138,.116,'enamel');
  m.beam([-.57,beamY,1.258],[-.055,beamY,1.248],.085,.075,'ironLight');
  m.beam([-.055,beamY,1.248],[.58,beamY,1.022],.085,.075,'ironLight');
  for(const [x,z] of beam) m.drum([x,beamY+.09,z],.085,.19,'brass',.012,22,front);

  // A broad iron flywheel drives the recessed dynamo through a common shaft.
  const center = [.45,.30,.68], radius=.365;
  m.turn(center,[[.29,-.070],[radius,-.070],[radius,.070],[.29,.070],[.29,-.070]],
    'ironLight',{axis:front,bands:['iron','ironLight','brassDark','ironDark']});
  for(let i=0;i<5;i++) {
    const a=TAU*i/5+.32;
    m.beam(center,[center[0]+.321*Math.cos(a),center[1],center[2]+.321*Math.sin(a)],.057,.054,'enamelDark');
  }
  m.rod([.45,.46,.68],[.45,-.53,.68],.073,'silver');
  m.rod([.45,.22,.68],[.591,.22,.776],.061,'iron');
  m.rod([.591,.16,.776],[.58,.13,.982],.037,'silver');
  m.drum([.591,.23,.776],.048,.104,'brass',.007,12,front);
  m.box([.45,-.39,.29],.63,.44,.106,'ironDark',{corner:.065});
  m.turn([.45,-.18,.68],[[.245,0],[.276,.045],[.276,.29],[.252,.37],[.16,.42]],
    'enamel',{axis:front,caps:true,bands:['ironDark','copper','enamel','iron']});
  for(const y of [-.27,-.40]) flange(m,[.45,y,.68],front,.281,'gunmetal');
  m.drum([.45,-.59,.68],.151,.04,'ironLight',.015,28,front);
  for(const x of [.382,.45,.518]) {
    m.rod([x,-.632,.643],[x,-.632,.720],.015,'charcoal',8);
  }
  m.box([.45,-.36,.862],.23,.22,.116,'enamelDark',{corner:.032});
  for(const x of [.382,.518]) terminal(m,x,-.35,.974,.045);
  return m;
}

function compactTurbine() {
  const m=new Mesh();
  // An integral vertical dynamo leaves room for the tangential inlet on one side.
  const cx=.032, cy=-.023;
  m.box([.005,0,.022],.77,.76,.115,'ironDark',{corner:.14,b:.022});
  m.turn([cx,cy,.128],[[.293,0],[.325,.035],[.291,.066],[.291,.194],[.32,.213]],
    'iron',{caps:true,bands:['gunmetal','iron','copper','gunmetal']});
  for(let i=0;i<6;i++) {
    const angle=TAU*i/6;
    m.box([cx+.289*Math.cos(angle),cy+.289*Math.sin(angle),.165],.064,.082,.17,
      'enamelDark',{a:angle,corner:.012});
  }
  // Cast the spiral chest from sections of increasing diameter. The largest
  // section runs tangentially into the pipe flange at the rim of the foot.
  const sections=[];
  for(let i=0;i<=40;i++) {
    const t=i/40, angle=Math.PI*.5+TAU*t;
    const inner=.126, outer=.242+.101*t, h=.428+.070*t;
    sections.push([[inner,.333],[outer-.027,.331],[outer,.366],[outer,h-.035],
      [outer-.034,h],[inner+.025,h+.013],[inner,h-.011]].reverse().map(([r,z])=>
      [cx+r*Math.cos(angle),cy+r*Math.sin(angle),z]));
  }
  m.rings(sections,'enamel');
  const seam=[];
  for(let i=0;i<=24;i++) {
    const t=i/24, angle=1.86+4.88*t, r=.205+.075*t;
    seam.push([cx+r*Math.cos(angle),cy+r*Math.sin(angle),.442+.059*t]);
  }
  m.tube(seam,.014,'enamelDark',8);
  m.bent([[cx,.256,.415],[-.20,.256,.415],[-.302,.256,.415],[-.302,.256,.12]],.092,'copper',.105);
  flange(m,[-.302,.256,.145],up,.133,'ironLight',4);
  m.drum([cx,cy,.326],.147,.155,'ironLight',.012);
  m.turn([cx,cy,.464],[[.155,0],[.144,.035],[.093,.063],[.081,.107],[.103,.115],
    [.105,.145],[.069,.145],[.069,.104]],'brassDark',{bands:['iron','ironLight','iron','copper','brass','brass','soot']});
  m.drum([cx,cy,.557],.072,.006,'soot',.001);
  for(const angle of [-.58,2.73]) {
    const x=cx+.246*Math.cos(angle),y=cy+.246*Math.sin(angle);
    m.drum([x,y,.451],.031,.038,'brassDark',.004,6);
  }
  m.box([-.14,-.292,.15],.25,.132,.136,'gunmetal',{corner:.034});
  terminal(m,-.15,-.30,.276,.057);
  return m;
}

const ink={ss:3,outer:.021,inner:.007,inkColor:[29,32,30],
  materials:{enamel:'#879890',enamelDark:'#61756e',copper:'#bb8963', brass:'#bda277',ironLight:'#92998f'}};
render(beamEngine().transform(.12),path.join(output,'SteamBeamGenerator.png'),
  {...ink,width:256,height:256,ppu:132,cx:128,cy:156});
render(compactTurbine().transform(.08),path.join(output,'SteamTurbineCompact.png'),
  {...ink,width:128,height:128,ppu:128,cx:66,cy:79,outer:.016,inner:.005});
