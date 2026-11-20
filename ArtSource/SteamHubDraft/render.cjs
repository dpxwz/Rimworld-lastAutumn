// Auxiliary Steam Hub (2x2 footprint). Dimensions are in map tiles.
const path = require('node:path');
const { Mesh, PI, TAU, polar, add, mul, unit, cross } = require('../geometry.cjs');
const { ring, radialBox, sector } = require('../tower.cjs');
const { flange, wheel } = require('../fittings.cjs');
const { render } = require('../illustrate.cjs');
const { towerMaterials } = require('../generator.cjs');

const m = new Mesh();
const origin = [0, 0, 0];
const up = [0, 0, 1];
const cols = Array.from({ length: 6 }, (_, i) => -PI / 2 + (i + 0.5) * TAU / 6);

function connect(mesh, r, a, z, R, b, Z, w, mat, d = w) {
  mesh.beam(polar(r, a, z), polar(R, b, Z), w, d, mat);
}

// Detailed industrial dial matching the Energy Tower's clockwork gauge language.
function hubDial(angle, z, r, hot = false) {
  const axis = unit(polar(1, angle, 0.14));
  const u = unit(cross(up, axis));
  const v = cross(axis, u);
  const c = polar(0.67, angle, z);
  const p = (x, y, d) => add(c, add(mul(u, x), add(mul(v, y), mul(axis, d))));
  m.drum(p(0, 0, -0.18), r * 0.68, 0.24, 'gunmetal', 0.022, 28, axis);
  m.turn(c, [
    [r * 0.74, -0.04], [r * 0.92, -0.01], [r, 0.05], [r, 0.105],
    [r * 0.91, 0.135], [r * 0.81, 0.135], [r * 0.77, 0.11]
  ], 'girder', {
    n: 44, axis,
    bands: ['ironDark', 'girder', 'iron', 'brassDark', 'brass', 'charcoal']
  });
  m.drum(p(0, 0, 0.095), r * 0.79, 0.025, hot ? 'amberGlass' : 'gaugeFace', 0.003, 40, axis);
  const at = (a, rad, d) => p(Math.cos(a) * rad * r, Math.sin(a) * rad * r, d);
  for (let i = 0; i < 13; i++) {
    const a = PI * (1.20 - i * 1.40 / 12);
    m.rod(at(a, i % 2 ? 0.64 : 0.54, 0.125), at(a, 0.73, 0.125), r * (i % 2 ? 0.018 : 0.028), i > 9 ? 'redDark' : 'dial', 6);
  }
  const heading = 0.68;
  m.beam(at(heading + PI, 0.18, 0.136), at(heading, 0.60, 0.136), r * 0.068, r * 0.024, 'dial');
  m.drum(p(0, 0, 0.124), r * 0.115, 0.022, 'brassDark', 0.004, 10, axis);
  for (let i = 0; i < 6; i++) {
    const a = TAU * i / 6 + PI / 6;
    m.drum(at(a, 0.91, 0.122), r * 0.042, 0.012, 'gunmetal', 0.002, 6, axis);
  }
}

// 1. Tight boiler-bottom seating collar and 6 individual bolted iron feet (no plaza or wide base ring).
ring(m, 0.665, 0.48, 0.02, 0.12, 'ironDark', 0.015, 56);
ring(m, 0.675, 0.60, 0.105, 0.032, 'ironLight', 0.006, 56);
for (const a of cols) {
  radialBox(m, 0.75, a, 0.012, 0.21, 0.23, 0.088, 'ironDark', 0.012);
  radialBox(m, 0.72, a, 0.092, 0.155, 0.175, 0.055, 'ironLight', 0.009);
  for (const s of [-0.060, 0.060]) {
    const side = polar(1, a + PI / 2, 0);
    const bp = add(polar(0.81, a, 0.095), mul(side, s));
    m.drum(bp, 0.023, 0.024, 'charcoal', 0.003, 6);
  }
}

// 2. Ground-diving supply & return manifold stubs tucked cleanly inside the 2x2 footprint.
// East/front-right: enamel-teal supply pipe with a red shutoff handwheel inside the cell border.
{
  const a = -0.38;
  const q = (r, z) => polar(r, a, z);
  m.bent([q(0.46, 0.90), q(0.81, 0.90), q(0.81, 0.09)], 0.094, 'enamelDark', 0.15);
  flange(m, q(0.65, 0.90), polar(1, a, 0), 0.128, 'ironLight', 6);
  m.drum(q(0.81, 0.012), 0.148, 0.052, 'ironDark', 0.012, 24);
  flange(m, q(0.81, 0.082), up, 0.140, 'ironLight', 6);
  // Red valve wheel angled cleanly front-right/upward so it stays inside the 2x2 footprint.
  const vAxis = unit(polar(0.68, a - 0.55, 0.72));
  const vBase = add(q(0.81, 0.86), mul(vAxis, 0.05));
  m.drum(vBase, 0.058, 0.068, 'brassDark', 0.008, 8, vAxis);
  m.drum(add(vBase, mul(vAxis, 0.065)), 0.026, 0.082, 'brass', 0.004, 8, vAxis);
  wheel(m, add(vBase, mul(vAxis, 0.148)), 0.142, vAxis, 'red');
}
// West/front-left: copper return pipe with brass flange.
{
  const a = PI + 0.38;
  const q = (r, z) => polar(r, a, z);
  m.bent([q(0.46, 0.86), q(0.81, 0.86), q(0.81, 0.09)], 0.086, 'copper', 0.14);
  flange(m, q(0.65, 0.86), polar(1, a, 0), 0.118, 'brassDark', 6);
  m.drum(q(0.81, 0.012), 0.142, 0.052, 'ironDark', 0.012, 24);
  flange(m, q(0.81, 0.082), up, 0.134, 'ironLight', 6);
}

// 3. Lower firebox & cylindrical boiler drum (z = 0.08 to 1.56).
m.turn(origin, [
  [0.54, 0.08], [0.60, 0.16], [0.62, 0.34], [0.585, 0.44],
  [0.585, 0.78], [0.615, 0.88], [0.605, 1.35], [0.55, 1.50], [0.46, 1.57]
], 'boilerGrey', {
  caps: true, n: 56,
  bands: ['charcoal', 'ironDark', 'gunmetal', 'charcoal', 'blueSteel', 'boilerGrey', 'ironLight', 'ironDark']
});
// Glowing recessed firebox belt behind dark vertical grate bars.
for (let i = 0; i < 12; i++) {
  const a = TAU * i / 12;
  sector(m, [[0.594, 0.43], [0.608, 0.47], [0.608, 0.75], [0.594, 0.78]], a + 0.08, 0.36, i % 2 === 0 ? 'hot' : 'heat');
  connect(m, 0.616, a, 0.40, 0.616, a, 0.82, 0.044, 'ironDark', 0.036);
}
for (const [z, r, mat] of [[0.35, 0.648, 'ironLight'], [0.79, 0.648, 'ironDark'], [1.36, 0.630, 'ironDark']]) {
  ring(m, r, r - 0.065, z, 0.064, mat, 0.009, 56);
}
// Rivet bosses around the upper boiler collar.
for (let i = 0; i < 12; i++) {
  const a = TAU * (i + 0.5) / 12;
  const p = polar(0.605, a, 1.18);
  m.drum(p, 0.032, 0.022, 'ironLight', 0.004, 8, polar(1, a, 0));
}

// 4. Upper heat-exchanger gallery (z = 1.52 to 2.72): enamel-teal armor panels & glowing thermal flues.
m.turn(origin, [
  [0.48, 1.52], [0.57, 1.62], [0.57, 2.56], [0.50, 2.70]
], 'charcoal', {
  caps: true, n: 48,
  bands: ['ironDark', 'soot', 'gunmetal']
});
for (let i = 0; i < 12; i++) {
  const a = TAU * i / 12;
  if (i % 2 === 0) {
    // Recessed glowing thermal flue slot with a dark horizontal louver crossbar.
    sector(m, [[0.570, 1.67], [0.604, 1.74], [0.604, 2.46], [0.572, 2.54]], a - 0.145, 0.29, 'heatLow');
    sector(m, [[0.608, 1.78], [0.608, 2.42]], a - 0.072, 0.144, 'heat');
    sector(m, [[0.614, 2.08], [0.614, 2.14]], a - 0.145, 0.29, 'ironDark');
  } else {
    // Alternating enamel-teal armored heat-exchanger panels with a center iron rib.
    sector(m, [[0.575, 1.67], [0.625, 1.73], [0.625, 2.47], [0.575, 2.54]], a - 0.140, 0.28, i % 4 === 1 ? 'enamel' : 'enamelDark');
    sector(m, [[0.628, 2.06], [0.634, 2.08], [0.634, 2.15], [0.628, 2.17]], a - 0.135, 0.27, 'ironDark');
  }
  // Vertical steam transfer pipes framing every bay.
  m.bent([
    polar(0.55, a + TAU / 24, 1.58),
    polar(0.612, a + TAU / 24, 1.70),
    polar(0.612, a + TAU / 24, 2.50),
    polar(0.56, a + TAU / 24, 2.62)
  ], 0.036, i % 2 ? 'copperDark' : 'ironLight', 0.055);
}
ring(m, 0.648, 0.54, 1.58, 0.075, 'ironDark', 0.01, 56);
ring(m, 0.648, 0.54, 2.52, 0.075, 'ironDark', 0.01, 56);

// 5. External 6-column steel girder cage (distinct from Energy Tower's 8-column + 8 spires).
for (const a of cols) {
  connect(m, 0.74, a, 0.10, 0.71, a, 0.36, 0.088, 'girder', 0.082);
  connect(m, 0.71, a, 0.36, 0.695, a, 1.54, 0.080, 'iron', 0.084);
  connect(m, 0.732, a, 0.36, 0.717, a, 1.54, 0.038, 'ironLight', 0.050);
  connect(m, 0.695, a, 1.54, 0.675, a, 2.72, 0.074, 'iron', 0.080);
  connect(m, 0.717, a, 1.54, 0.697, a, 2.72, 0.035, 'ironLight', 0.046);
  // Bolted knee bracket clutching the upper crown ring (no needle spires!).
  radialBox(m, 0.705, a, 2.68, 0.115, 0.135, 0.11, 'girder', 0.012);
}

// Heavy horizontal structural rings (waist & crown).
for (const [z, rOuter, rInner, h] of [
  [1.48, 0.760, 0.640, 0.125],
  [2.62, 0.742, 0.625, 0.135]
]) {
  ring(m, rOuter, rInner, z, h, 'girder', 0.013, 60);
  ring(m, rOuter + 0.010, rOuter - 0.042, z + h * 0.72, 0.032, 'ironLight', 0.005, 60);
  for (const a of cols) {
    m.drum(polar(rOuter + 0.005, a, z + h * 0.45), 0.030, 0.018, 'ironDark', 0.003, 6, polar(1, a, 0));
  }
}

// Structural bracing in the lower bay:
// - Full X-braces on rear bays (i = 1, 2, 3)
// - Clean angled gusset struts framing the manifold pipe exits on bays i = 0 & 4 (zero pipe clipping!)
// - Front bay (i = 5) open for the firebox & pressure gauge.
for (let i = 0; i < 6; i++) {
  const a = cols[i], b = cols[(i + 1) % 6];
  if (i === 1 || i === 2 || i === 3) {
    connect(m, 0.688, a, 0.24, 0.678, b, 1.48, 0.052, 'girder', 0.040);
    connect(m, 0.662, b, 0.24, 0.652, a, 1.48, 0.048, 'iron', 0.036);
  } else if (i === 0 || i === 4) {
    // Upper corner gussets bracing the waist ring cleanly above the pipe exit.
    const midA = i === 0 ? -0.38 : PI + 0.38;
    const pz = i === 0 ? 1.00 : 0.96;
    connect(m, 0.685, a, 1.48, 0.65, midA, pz, 0.046, 'girder', 0.038);
    connect(m, 0.685, b, 1.48, 0.65, midA, pz, 0.046, 'iron', 0.038);
  }
}

// 6. Asymmetric side copper/brass steam relief condenser & safety whistle stack (back-right).
{
  const a = 0.52;
  const q = (r, z) => polar(r, a, z);
  radialBox(m, 0.77, a, 1.49, 0.25, 0.27, 0.095, 'ironLight', 0.012);
  m.bent([q(0.52, 1.26), q(0.83, 1.26), q(0.83, 1.64)], 0.055, 'copperDark', 0.09);
  m.turn(q(0.83, 1.58), [
    [0.095, 0], [0.130, 0.07], [0.130, 0.57], [0.116, 0.66], [0.075, 0.73]
  ], 'blueSteel', {
    caps: true, n: 28,
    bands: ['ironDark', 'boilerGrey', 'enamelDark', 'ironLight']
  });
  flange(m, q(0.83, 1.74), up, 0.142, 'brassDark', 6);
  flange(m, q(0.83, 2.06), up, 0.142, 'ironDark', 0);
  // Relief whistle pipe rising beside the conical hood.
  m.rod(q(0.83, 2.28), q(0.83, 3.16), 0.044, 'copper', 16);
  flange(m, q(0.83, 2.62), up, 0.072, 'brassDark', 0);
  m.turn(q(0.83, 3.14), [
    [0.046, 0], [0.074, 0.04], [0.074, 0.14], [0.056, 0.20], [0.025, 0.22]
  ], 'brass', { caps: true, n: 20, bands: ['brassDark', 'brass', 'brassLight', 'brassDark'] });
  m.beam(q(0.67, 2.69), q(0.83, 2.69), 0.055, 0.055, 'girder');
}

// 7. Secondary vertical copper feed header along the back-left flank.
{
  const a = PI - 0.50;
  const q = (r, z) => polar(r, a, z);
  m.bent([q(0.56, 1.18), q(0.78, 1.25), q(0.78, 2.54), q(0.62, 2.68)], 0.052, 'copper', 0.10);
  flange(m, q(0.78, 1.56), up, 0.078, 'brassDark', 0);
  flange(m, q(0.78, 2.16), up, 0.078, 'ironLight', 0);
}

// 8. Distinctive Crown: Riveted Enamel-Teal & Steel Conical Hood + 6 Radial Ribs + Brass-Lipped Exhaust Throat.
m.turn(origin, [
  [0.68, 2.72], [0.66, 2.86], [0.56, 3.11], [0.43, 3.31], [0.35, 3.37]
], 'enamelDark', {
  caps: false, n: 48,
  bands: ['ironDark', 'enamelDark', 'enamel', 'gunmetal']
});
// Mid-hood structural strap & panel rivets.
ring(m, 0.60, 0.54, 3.01, 0.056, 'ironDark', 0.008, 48);
for (let i = 0; i < 6; i++) {
  const midA = (cols[i] + cols[(i + 1) % 6]) / 2 + (i === 5 ? PI : 0);
  const axis = unit(polar(1, midA, 0.68));
  for (const [r, z] of [[0.625, 2.86], [0.515, 3.16]]) {
    for (const da of [-0.14, 0.14]) {
      m.drum(polar(r, midA + da, z), 0.020, 0.015, 'brassDark', 0.003, 6, unit(polar(1, midA + da, 0.68)));
    }
  }
}
// Six heavy radial cast-iron ribs bridging the 6 columns up to the exhaust collar.
for (const a of cols) {
  connect(m, 0.692, a, 2.74, 0.40, a, 3.35, 0.088, 'girder', 0.078);
  connect(m, 0.710, a, 2.76, 0.418, a, 3.36, 0.042, 'ironLight', 0.042);
}
// Raised brass-and-steel circular exhaust collar with recessed glowing furnace core.
m.turn(origin, [
  [0.425, 3.30], [0.435, 3.36], [0.415, 3.51], [0.395, 3.57],
  [0.315, 3.57], [0.295, 3.51], [0.285, 3.33]
], 'gunmetal', {
  n: 48,
  bands: ['ironDark', 'gunmetal', 'brass', 'brassLight', 'ironLight', 'soot']
});
ring(m, 0.445, 0.395, 3.35, 0.055, 'copperDark', 0.008, 48);
ring(m, 0.398, 0.310, 3.555, 0.036, 'brass', 0.007, 48);
// Deep glowing exhaust throat.
m.turn(origin, [
  [0.295, 3.53], [0.285, 3.43], [0.265, 3.33], [0.225, 3.26], [0.175, 3.20]
], 'soot', {
  n: 44,
  bands: ['ironDark', 'heatLow', 'heat', 'hot']
});
m.drum([0, 0, 3.19], 0.178, 0.015, 'glow', 0.003, 40);

// 9. Single bold front pressure gauge (centered on the open front bay).
hubDial(-PI / 2, 1.15, 0.255, false);

// Canvas: 576x832 @ 256 ppu => drawSize (2.25, 3.25), cy=656 => drawOffset (0, 0, 0.9375).
render(m.tris, path.join(__dirname, 'SteamHub.png'), {
  width: 576, height: 832, ppu: 256, cx: 288, cy: 656, ss: 2,
  outer: 0.014, inner: 0.005, inkColor: [24, 28, 29],
  materials: {
    ...towerMaterials,
    enamelDark: '#4f6864',
    enamel: '#6e837b',
    brass: '#b79762',
    brassLight: '#cca971',
    red: '#b2533c'
  }
});
console.log('Rendered SteamHub.png successfully');
