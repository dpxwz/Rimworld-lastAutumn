// Review sprite only. Dimensions are in map cells.
const path = require('node:path');
const { Mesh, TAU, polar } = require('../geometry.cjs');
const { gauge, flange, wheel } = require('../fittings.cjs');
const { towerMaterials } = require('../generator.cjs');
const { render } = require('../illustrate.cjs');

const hub = new Mesh();
const center = [0, 0, 0];
const vertical = [0, 0, 1];

// Three branch pipes turn directly into the ground through separate glands.
for (const angle of [-2.40, -.65, 2.23]) {
  const at = (r, z) => polar(r, angle, z);
  const axis = at(1, 0);
  hub.drum(at(.99, .015), .225, .084, 'ironDark', .018);
  flange(hub, at(.99, .105), vertical, .214, 'ironLight', 6);
  hub.bent([at(.22, .57), at(.99, .57), at(.99, .11)], .144, 'enamelDark', .24);
  flange(hub, at(.58, .57), axis, .197, 'copperDark', 6);
  flange(hub, at(.64, .57), axis, .192, 'copper', 0);
}

// Cast receiver with a narrow bank of hot slits under its bolted shoulder.
hub.turn(center, [[.29,.07],[.36,.13],[.39,.24],[.44,.31],[.44,.81],
  [.38,.91],[.38,1.06]], 'boilerGrey', { caps:true });
hub.drum([0,0,.26], .455,.085,'ironDark');
hub.drum([0,0,.75], .455,.115,'ironDark');
for (let i=0; i<12; i++) {
  const phase = TAU*i/12;
  hub.turn(center, [[.438,.40],[.449,.42],[.449,.65],[.438,.68]],
    'heat', {phase, angle:.13});
}
hub.turn(center, [[.39,.85],[.463,.90],[.463,.973],[.39,1.01],[.32,1.13],
  [.18,1.19]], 'crownLight', {caps:true, bands:['ironDark','ironLight','copperDark','crownLight','copper']});
for (let i=0; i<8; i++) {
  hub.drum(polar(.428, TAU*i/8, .977), .031, .024, 'brassDark', .004, 6);
}

// The open red handwheel is the largest feature seen from overhead.
hub.drum([0,0,1.175], .14, .085, 'brassDark', .014, 8);
hub.drum([0,0,1.25], .057, .22, 'brass');
wheel(hub, [0,0,1.50], .403, vertical, 'red');
hub.drum([0,0,1.54], .059,.039,'brassLight',.009,6);

// An offset spring-loaded relief valve rises beside the wheel.
const relief = [.54,.08];
hub.bent([[.22,.08,.72],[.54,.08,.72],[.54,.08,1.05]], .065, 'copper');
hub.drum([...relief,1.0], .106, .086, 'brassDark', .011, 6);
hub.drum([...relief,1.08], .055, .242, 'ironDark');
for (const z of [1.10,1.165,1.23]) hub.drum([...relief,z], .077,.031,'brass');
hub.turn([...relief,1.30], [[.075,0],[.108,.026],[.108,.061],[.054,.088]],
  'brassLight', {caps:true});

hub.bent([[-.22,-.27,.82],[-.27,-.44,.82],[-.27,-.44,1.0]], .042, 'brassDark');
gauge(hub, [-.27,-.45,1.065], .154, [0,-.68,.73]);

render(hub.tris, path.join(__dirname,'SteamHub.png'), {
  width:600, height:600, ppu:256, cx:300, cy:356, ss:2,
  outer:.021, inner:.006, inkColor:[24,28,29],
  materials:{...towerMaterials, enamelDark:'#56736c', red:'#b6553c', paper:'#e5d4af'}
});
