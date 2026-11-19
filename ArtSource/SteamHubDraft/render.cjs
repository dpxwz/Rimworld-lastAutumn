const path = require('node:path');
const { Mesh, PI, TAU, polar } = require('../geometry.cjs');
const { ring, radialBox } = require('../tower.cjs');
const { flange, gauge } = require('../fittings.cjs');
const { render } = require('../illustrate.cjs');
const { towerMaterials } = require('../generator.cjs');

const m = new Mesh();
const origin = [0, 0, 0];
const up = [0, 0, 1];

// The receiver hangs between individual iron shoes and two turned-down steam mains.
m.turn(origin, [[.24,.26],[.35,.34],[.39,.50],[.38,.87],[.33,1.02]],
  'boilerGrey', {caps:true, bands:['ironDark','blueSteel','boilerGrey','iron']});
for (const z of [.40,.82]) ring(m,.405,.365,z,.060,'ironDark',.009);
for (const a of [-.20, PI+.15]) {
  const q = (r,z) => polar(r,a,z);
  m.bent([q(.30,.63),q(.68,.63),q(.78,.48),q(.78,.09)],.078,'gunmetal',.14);
  flange(m,q(.51,.63),q(1,0),.106,'copperDark',6);
  flange(m,q(.78,.08),up,.12,'ironLight',6);
}

// Black seams between curved, heated ribs run from the lower basket into the neck.
const ribs = [
  [.31,.88],[.38,.98],[.405,1.33],[.405,1.88],[.447,2.10],
  [.531,2.27],[.543,2.44],[.488,2.62],[.392,2.76],
  [.366,2.93],[.307,3.12],[.293,3.27],[.225,3.40],[.168,3.46]
];
m.turn(origin,ribs.map(([r,z])=>[r-.025,z]),'soot',{n:64});
for (let i=0; i<14; i++) {
  const a = TAU*i/14, halfWidth = TAU/14*.37;
  const rows = ribs.map(([r,z]) => [-1,-.66,0,.66,1].map(t =>
    polar(r+.034*(1-t*t),a+t*halfWidth,z)));
  const part = m.part();
  for (let j=1; j<rows.length; j++) {
    for (let k=0; k<4; k++) {
      const mat = ['heatLow','copperLight',i%3===0?'amberGlass':'hot','copper'][k];
      m.face([rows[j-1][k],rows[j-1][k+1],rows[j][k+1],rows[j][k]],mat,part);
    }
  }
}

// A continuous cage holds three crown bands and the narrower lower vessel.
for (const [r,z,h] of [[.448,.94,.105],[.482,1.68,.088],[.582,2.32,.105],
  [.457,2.74,.080],[.342,3.11,.073]]) {
  ring(m,r,r-.081,z,h,'ironDark',.012);
  ring(m,r+.004,r-.008,z+h-.020,.021,'ironLight',.004);
}
for (let i=0; i<8; i++) {
  const a = TAU*(i+.5)/8, foot = polar(.52,a,.05);
  const footing = polar(.52,a,.02);
  m.box(footing,.112,.16,.059,'ironDark',{a:a-PI/2});
  m.beam(foot,polar(.465,a,.43),.052,.062,'iron');
  m.beam(polar(.465,a,.43),polar(.455,a,1.71),.051,.056,'iron');
  m.beam(polar(.455,a,1.71),polar(.563,a,2.38),.046,.054,'iron');
  m.rod(polar(.563,a,2.38),polar(.552,a,2.79+(i%2)*.14),.020,'ironDark',10);
  m.drum(polar(.552,a,2.77+(i%2)*.14),.022,.051,'ironLight',.004,8);
  if (i%2===0) {
    const b=a+TAU/8;
    m.beam(polar(.46,a,1.74),polar(.54,b,2.31),.036,.031,'girder');
    m.beam(polar(.46,b,1.74),polar(.54,a,2.31),.032,.031,'ironDark');
  }
}

// Recessed exhaust throat, with the orange interior visible behind the rolled lip.
m.turn(origin,[[.20,3.42],[.208,3.46],[.196,3.50],[.120,3.50],[.112,3.46],[.097,3.399]],
  'ironLight',{bands:['ironDark','iron','ironLight','soot','copperDark']});
m.drum([0,0,3.394],.098,.008,'heat',.001,32);
m.drum([0,0,3.400],.062,.006,'hot',.001,32);

const dialAxis = [.28,-.87,.40];
m.rod([.10,-.32,.64],[.12,-.395,.68],.081,'gunmetal');
gauge(m,[.12,-.40,.69],.103,dialAxis);

// Paired safety pots sit on small ledges below the wide shoulder.
for (const a of [-2.78,-.36]) {
  const q=(r,z)=>polar(r,a,z);
  radialBox(m,.48,a,.88,.21,.29,.065,'ironLight');
  m.bent([q(.30,.71),q(.57,.71),q(.57,1.03)],.051,'copperDark',.08);
  m.turn(q(.57,1.00),[[.071,0],[.096,.06],[.096,.34],[.086,.40],[.061,.43]],
    'blueSteel',{caps:true,bands:['ironDark','blueSteel','iron','ironLight']});
  flange(m,q(.57,1.09),up,.101,'brassDark');
  m.drum(q(.57,1.424),.041,.038,'brassDark',.004,6);
}

render(m.tris,path.join(__dirname,'SteamHub.png'),{
  width:480,height:850,ppu:256,cx:240,cy:686,ss:2,
  outer:.014,inner:.005,inkColor:[24,28,29],
  materials:{...towerMaterials, hot:'#efac6d', amberGlass:'#f1bd85', copperLight:'#c68d62'}
});
