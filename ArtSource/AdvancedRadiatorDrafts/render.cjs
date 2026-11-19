const path = require('node:path');
const { PI } = require('../geometry.cjs');
const { gauge, flange } = require('../fittings.cjs');
const { radiators } = require('../radiators.cjs');
const { render } = require('../illustrate.cjs');

const X = [1, 0, 0];
const directions = { north: PI, east: PI / 2, south: 0, west: -PI / 2 };
const colors = {
  enamel: '#51766e', sage: '#63867a', cream: '#9daea0', creamDark: '#657d73',
  blueSteel: '#42645e', copper: '#b37b54', brass: '#bd9f67', paper: '#e9dfc4'
};

// A spun copper receiver with domed shoulders and two wide retaining straps.
function receiver(m, x, y, z, length, radius) {
  const half = length / 2;
  m.turn([x,y,z], [
    [radius * .34, -half], [radius * .79, -half + radius * .19],
    [radius, -half + radius * .53], [radius, half - radius * .53],
    [radius * .79, half - radius * .19], [radius * .34, half]
  ], 'copper', { axis: X, caps: true, n: 28 });
  for (const offset of [-length * .26, length * .26]) {
    const width = Math.min(.084, length * .11);
    m.drum([x+offset-width/2,y,z], radius * 1.08, width, 'brass', .008, 24, X);
    m.box([x+offset,y,z-radius*1.5], width, radius*1.45, radius*.80, 'ironDark');
  }
}

function dial(m, x, y, z, radius) {
  m.rod([x,y,z-.062], [x,y,z], .035, 'brassDark');
  gauge(m, [x,y,z], radius, [0,-.48,.88]);
}

function castUpgrade(m, long) {
  const length = long ? 1.08 : .49;
  const x = long ? -.12 : -.066, y = .124, z = long ? .533 : .507;
  receiver(m, x,y,z, length, long ? .115 : .098);
  const left = x - length/2, right = x + length/2;
  for (const [end, sign] of [[left,-1], [right,1]]) {
    const joint = end + sign*.068;
    m.bent([[end,y,z],[joint,y,z],[joint,y,.30],[joint,0,.30]], .034, 'brassDark', .045);
  }
  dial(m, x + length*.13, y-.029, z+(long ? .185 : .157), long ? .108 : .081);
}

function manifoldUpgrade(m) {
  receiver(m, -.085,0,.558, 1.29,.208);
  // The header feeds the existing regulator at the right end of the twin bank.
  m.rod([.55,0,.555], [.74,0,.555], .076, 'brassDark');
  m.bent([[-.728,0,.558],[-.826,0,.558],[-.826,.154,.558],[-.826,.154,.621]],
    .047, 'brass', .058);
  for (const y of [-.41,.40]) {
    m.bent([[-.36,0,.49],[-.36,y,.49],[-.36,y,.355]], .06, 'copperDark', .08);
  }
  // Raised hex cleanout on the crown. The instrument remains on the service end.
  m.drum([-.12,0,.739], .119,.048, 'brassDark', .009, 16);
  m.drum([-.12,0,.779], .082,.036, 'brass', .006, 6);
}

function wallUpgrade(m, long) {
  const w = long ? 1.48 : .645, h = long ? .379 : .35, top = .14+h;
  const left = -w/2+.025, control = w/2-.092;
  const ventWidth = control-left-.075, cx = left+ventWidth/2;
  // A folded canopy with a dark recessed vent and individually pitched blades.
  m.plate(0,w+.024, [[-.102,top-.030],[-.105,top+.021],[-.070,top+.09],
    [.163,top+.09],[.177,top+.052],[.177,top-.028]], 'blueSteel');
  m.box([cx,.040,top+.088], ventWidth,.209,.009,'black',{b:.003,corner:.024});
  for (const y of [-.037,.036,.109]) {
    m.plate(cx,ventWidth-.025, [[y-.027,top+.099],[y-.027,top+.111],
      [y+.015,top+.142],[y+.021,top+.126]], 'sage');
  }
  const straps = long ? [left,cx,left+ventWidth] : [left,left+ventWidth];
  for (const edge of straps) {
    m.plate(edge,.035, [[-.111,top-.025],[-.115,top+.028],[-.070,top+.15],
      [.147,top+.15],[.161,top+.096],[-.068,top+.087]], 'brass');
  }
  m.box([control,-.008,top+.082], .152,.179,.037, 'brassDark', {corner:.025});
  gauge(m,[control,-.014,top+.131],.072,[0,-.37,.93]);
  const feedZ = .218;
  m.bent([[left,.19,feedZ],[left,.29,feedZ],[control,.29,feedZ],
    [control,.29,top+.018],[control,.12,top+.018]], .038, 'copper', .056);
  for (const pos of [left+ventWidth*.24, left+ventWidth*.76]) {
    flange(m,[pos,.29,feedZ],X,.051,'brassDark');
  }
}

const upgrades = {
  CastRadiator1x1: m => castUpgrade(m,false),
  CastRadiator1x2: m => castUpgrade(m,true),
  ManifoldRadiator2x2: manifoldUpgrade,
  WallRadiator1x1: m => wallUpgrade(m,false),
  WallRadiator1x2: m => wallUpgrade(m,true)
};

for (const spec of radiators) {
  const mesh = spec.model();
  upgrades[spec.name](mesh);
  const name = 'Advanced'+spec.name;
  for (const [direction,angle] of Object.entries(directions)) {
    const side = direction === 'east' || direction === 'west';
    const [width,height] = (side ? [...spec.size].reverse() : spec.size).map(n => n*128);
    const scale = spec.size[0] === spec.size[1] ? (width === 128 ? .85 : .94) : 1;
    const tris = mesh.transform(angle+spec.base);
    for (const t of tris) t.p = t.p.map(p => p.map(n => n*scale));
    render(tris,path.join(__dirname,'Sprites',name,name+'_'+direction+'.png'),
      {width,height,cy:height/2+18,ss:4,outer:.019,inner:.0075,materials:colors});
  }
}
