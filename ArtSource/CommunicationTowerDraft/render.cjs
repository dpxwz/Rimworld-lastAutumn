// RimWorld-style 2x2 Communications Tower (orthographic 3D-to-2D ink renderer).
// Pure procedural geometry & shading; no external image models or textures.
const fs = require('node:fs');
const path = require('node:path');
const { spawnSync } = require('node:child_process');
const { Mesh, PI, TAU, add, sub, mul, dot, cross, unit, mix } = require('../geometry.cjs');

// Exact camera projection shared with the mod's RimWorld buildings (+Y north, +Z up).
const k = 0.815;
const v = Math.sqrt(1 - k * k);
const view = [0, -v, k];
const light = unit([-0.52, 0.34, 1.18]);
const lx = unit(cross([0, 0, 1], light));
const ly = cross(light, lx);
const clamp = (x, a, b) => Math.min(b, Math.max(a, x));

// Vanilla RimWorld warm-neutral industrial steel & comms palette.
const palette = {
  concrete:      '#8c8c80',
  concreteLight: '#9f9f92',
  concreteDark:  '#727368',
  steelLight:    '#a2a69b',
  steelMid:      '#868b82',
  steelDark:     '#656b64',
  iron:          '#525854',
  ironDark:      '#3e4341',
  charcoal:      '#2c302f',
  radome:        '#bdbeb3',
  radomeLight:   '#cfd0c5',
  radomeDark:    '#989b91',
  dishInner:     '#b5b7ac',
  dishRing:      '#9c9f95',
  dishShadow:    '#7f847b',
  oxideRed:      '#8c4940',
  oxideRedDark:  '#6b3731',
  beaconRed:     '#c75442',
  beaconGlow:    '#ea8a6e',
  brass:         '#a18c65',
  ledGreen:      '#7ab56d',
  ledAmber:      '#d6a652',
  cable:         '#353a38',
};

const matNames = Object.keys(palette);
const matIds = Object.fromEntries(matNames.map((n, i) => [n, i]));
const emissiveIds = new Set(['beaconGlow', 'ledGreen', 'ledAmber'].map(n => matIds[n]));
const matteIds = new Set(['concrete', 'concreteLight', 'concreteDark'].map(n => matIds[n]));

class TowerMesh extends Mesh {
  faceSmooth(points, normals, mat, id) {
    const fn = unit(cross(sub(points[1], points[0]), sub(points[2], points[0])));
    if (Math.hypot(...fn) < 0.01) return;
    for (let i = 1; i < points.length - 1; i++) {
      this.tris.push({
        p: [points[0], points[i], points[i + 1]],
        n: fn,
        vn: [normals[0], normals[i], normals[i + 1]],
        mat,
        id,
      });
    }
  }

  // Smoothly shaded surface of revolution (parabolic dish, cylindrical masts, beacons, collars).
  smoothTurn(c, profile, mat, { n = 44, phase = 0, angle = TAU, axis = null, id = this.part(), caps = false, bands = [], creaseDot = 0.45 } = {}) {
    const steps = Math.max(4, Math.round(n * angle / TAU));
    let ex = [1, 0, 0], ey = [0, 1, 0], ez = [0, 0, 1];
    if (axis) {
      ez = unit(axis);
      ex = unit(cross(Math.abs(ez[2]) < 0.85 ? [0, 0, 1] : [0, 1, 0], ez));
      ey = cross(ez, ex);
    }
    const rings = profile.map(([r, z]) =>
      Array.from({ length: steps + 1 }, (_, i) => {
        const a = phase + angle * i / steps;
        return add(c, add(mul(ez, z), add(mul(ex, r * Math.cos(a)), mul(ey, r * Math.sin(a)))));
      })
    );
    const segNorm2D = [];
    for (let j = 1; j < profile.length; j++) {
      const dr = profile[j][0] - profile[j - 1][0];
      const dz = profile[j][1] - profile[j - 1][1];
      const len = Math.hypot(dr, dz) || 1;
      segNorm2D.push([dz / len, -dr / len]);
    }
    const makeWorldNorm = (n2, a) => {
      const [nr, nz] = n2;
      return unit(add(mul(ez, nz), add(mul(ex, nr * Math.cos(a)), mul(ey, nr * Math.sin(a)))));
    };
    for (let j = 1; j < rings.length; j++) {
      const nSeg = segNorm2D[j - 1];
      let nStart = nSeg;
      let nEnd = nSeg;
      if (j > 1) {
        const prev = segNorm2D[j - 2];
        if (prev[0] * nSeg[0] + prev[1] * nSeg[1] > creaseDot) {
          const sx = prev[0] + nSeg[0], sz = prev[1] + nSeg[1], sl = Math.hypot(sx, sz) || 1;
          nStart = [sx / sl, sz / sl];
        }
      }
      if (j < segNorm2D.length) {
        const next = segNorm2D[j];
        if (next[0] * nSeg[0] + next[1] * nSeg[1] > creaseDot) {
          const sx = next[0] + nSeg[0], sz = next[1] + nSeg[1], sl = Math.hypot(sx, sz) || 1;
          nEnd = [sx / sl, sz / sl];
        }
      }
      const bandMat = bands[j - 1] || mat;
      for (let i = 0; i < steps; i++) {
        const a0 = phase + angle * i / steps;
        const a1 = phase + angle * (i + 1) / steps;
        const pts = [rings[j - 1][i], rings[j - 1][i + 1], rings[j][i + 1], rings[j][i]];
        const vns = [
          makeWorldNorm(nStart, a0),
          makeWorldNorm(nStart, a1),
          makeWorldNorm(nEnd, a1),
          makeWorldNorm(nEnd, a0),
        ];
        this.faceSmooth(pts, vns, bandMat, id);
      }
    }
    if (caps) {
      if (profile[0][0] > 0.001) this.face(rings[0].slice(0, -1).reverse(), mat, id);
      if (profile.at(-1)[0] > 0.001) this.face(rings.at(-1).slice(0, -1), mat, id);
    }
    return id;
  }

  smoothDrum(c, r, h, mat, bevel = 0.012, n = 36, axis = null) {
    const b = Math.min(bevel, h * 0.33, r * 0.3);
    return this.smoothTurn(c, [[r - b, 0], [r, b], [r, h - b], [r - b, h]], mat, { n, caps: true, axis });
  }

  smoothRod(p, q, r, mat, n = 16) {
    const d = sub(q, p);
    const len = Math.hypot(...d);
    if (len < 1e-5) return;
    return this.smoothDrum(p, r, len, mat, r * 0.14, n, d);
  }
}

function basis(axis) {
  const n = unit(axis);
  const u = unit(cross(Math.abs(n[2]) > 0.92 ? [0, 1, 0] : [0, 0, 1], n));
  return [u, cross(n, u), n];
}

function localPt(c, u, vAxis, n, x, y, z) {
  return add(c, add(mul(u, x), add(mul(vAxis, y), mul(n, z))));
}

function buildTower() {
  const m = new TowerMesh();

  // =========================================================================
  // 1. GROUNDED 2x2 REINFORCED CONCRETE & STEEL BASE (aligned to 2x2 tile square)
  // =========================================================================
  const footSpanX = 0.68;
  const footSpanY = 0.74;
  const corners = [
    [-footSpanX, -footSpanY],
    [ footSpanX, -footSpanY],
    [ footSpanX,  footSpanY],
    [-footSpanX,  footSpanY],
  ];

  // Heavy dark-steel perimeter sill beams connecting all 4 corner footings
  const sillZ = 0.035;
  for (let i = 0; i < 4; i++) {
    const a = corners[i], b = corners[(i + 1) % 4];
    const mid = [(a[0] + b[0]) / 2, (a[1] + b[1]) / 2, sillZ];
    const horiz = Math.abs(a[1] - b[1]) < 0.01;
    const spanLen = horiz ? footSpanX * 2 : footSpanY * 2;
    m.box(mid, horiz ? spanLen : 0.13, horiz ? 0.13 : spanLen, 0.095, 'ironDark', { b: 0.014, corner: 0.022 });
    m.box([mid[0], mid[1], sillZ + 0.078], horiz ? spanLen * 0.80 : 0.09, horiz ? 0.09 : spanLen * 0.80, 0.028, 'steelDark', { b: 0.006, corner: 0.01 });
  }

  // Clean central equipment sub-pad inside the sills
  m.box([0, 0.02, 0.02], 1.16, 1.16, 0.11, 'ironDark', { b: 0.015, corner: 0.05 });
  m.box([0, 0.02, 0.105], 1.02, 1.02, 0.045, 'steelDark', { b: 0.008, corner: 0.04 });

  // Four chunky beveled reinforced-concrete corner plinths + bolted steel leg sockets
  for (const [cx, cy] of corners) {
    m.box([cx, cy, 0.0], 0.48, 0.50, 0.15, 'concrete', { b: 0.024, corner: 0.07 });
    m.box([cx, cy, 0.142], 0.30, 0.31, 0.052, 'ironDark', { b: 0.010, corner: 0.035 });
    for (const dx of [-0.102, 0.102]) {
      for (const dy of [-0.106, 0.106]) {
        m.smoothDrum([cx + dx, cy + dy, 0.188], 0.023, 0.024, 'steelLight', 0.004, 8);
      }
    }
    m.smoothTurn([cx, cy, 0.186], [[0.115, 0], [0.098, 0.11], [0.078, 0.15]], 'iron', { n: 8, phase: PI / 8, caps: true });
  }

  // =========================================================================
  // 2. GROUND TRANSCEIVER & POWER RELAY CABINET (clearly visible through front portal!)
  // =========================================================================
  const cabX = -0.04, cabY = 0.04, cabZ = 0.15;
  // Main steel enclosure
  m.box([cabX, cabY, cabZ], 0.84, 0.66, 0.54, 'steelMid', { b: 0.022, corner: 0.048 });
  // Overhanging beveled weatherproof roof cap
  m.box([cabX, cabY, cabZ + 0.52], 0.88, 0.70, 0.072, 'steelLight', { b: 0.018, corner: 0.048 });
  // Recessed dark front ventilation panel (left half)
  m.box([cabX - 0.145, cabY - 0.315, cabZ + 0.06], 0.42, 0.055, 0.39, 'ironDark', { b: 0.008, corner: 0.02 });
  for (let i = 0; i < 3; i++) {
    m.box([cabX - 0.155, cabY - 0.34, cabZ + 0.125 + i * 0.088], 0.31, 0.030, 0.038, 'steelLight', { b: 0.005, corner: 0.008 });
  }
  // Muted RimWorld oxide-red electrical control box on right-front (authentic RimWorld Chemfuel/Comms DNA!)
  m.box([cabX + 0.245, cabY - 0.295, cabZ + 0.065], 0.27, 0.13, 0.38, 'oxideRed', { b: 0.016, corner: 0.028 });
  m.box([cabX + 0.245, cabY - 0.355, cabZ + 0.31], 0.17, 0.030, 0.075, 'ironDark', { b: 0.005, corner: 0.01 });
  // Status indicator LEDs (fully unobstructed!)
  m.smoothDrum([cabX + 0.205, cabY - 0.372, cabZ + 0.346], 0.021, 0.018, 'ledGreen', 0.003, 12, [0, -1, 0]);
  m.smoothDrum([cabX + 0.280, cabY - 0.372, cabZ + 0.346], 0.019, 0.018, 'ledAmber', 0.003, 12, [0, -1, 0]);
  // Heavy coaxial cable exit flange on cabinet roof
  m.smoothDrum([0.0, 0.16, cabZ + 0.59], 0.088, 0.055, 'ironDark', 0.008, 16);

  // =========================================================================
  // 3. TAPERED 4-LEGGED STEEL LATTICE TOWER (sleeker classic radio-tower taper!)
  // =========================================================================
  const tiers = [
    [0.24, 0.67, 0.73], // base socket [z, hwX, hwY]
    [0.98, 0.53, 0.56], // bay 1 top
    [1.72, 0.40, 0.41], // bay 2 top
    [2.44, 0.29, 0.29], // platform underside
  ];
  const cornerSigns = [[-1, -1], [1, -1], [1, 1], [-1, 1]];
  const ptAt = (tierIdx, cornerIdx) => {
    const [z, hwX, hwY] = tiers[tierIdx];
    const [sx, sy] = cornerSigns[cornerIdx];
    return [sx * hwX, sy * hwY, z];
  };

  // Central armored coaxial feeder conduit & cable tray rising cleanly up the spine
  m.smoothRod([0.0, 0.16, cabZ + 0.62], [0.0, 0.11, 2.50], 0.048, 'cable', 14);
  m.smoothRod([0.078, 0.16, cabZ + 0.62], [0.062, 0.11, 2.50], 0.024, 'steelDark', 10);
  for (const z of [0.98, 1.35, 1.72, 2.08]) {
    m.box([0.03, 0.13, z - 0.02], 0.17, 0.085, 0.042, 'ironDark', { b: 0.006, corner: 0.01 });
  }

  for (let b = 0; b < 3; b++) {
    const legW = 0.104 - b * 0.008;
    const braceW = 0.052 - b * 0.003;
    const horizW = 0.072 - b * 0.005;

    // 4 main corner legs
    for (let c = 0; c < 4; c++) {
      const p0 = ptAt(b, c);
      const p1 = ptAt(b + 1, c);
      const isFront = cornerSigns[c][1] < 0;
      const legMat = isFront ? 'steelLight' : 'steelDark';
      if (b === 2) {
        // Aviation warning red-oxide painted upper leg band
        const pMid = mix(p0, p1, 0.40);
        m.beam(p0, pMid, legW, legW, legMat);
        m.beam(pMid, p1, legW * 1.03, legW * 1.03, isFront ? 'oxideRed' : 'oxideRedDark');
      } else {
        m.beam(p0, p1, legW, legW, legMat);
      }
      // Bolted splice collar at bay joints
      if (b > 0) {
        m.box([p0[0], p0[1], p0[2] - 0.042], legW * 1.46, legW * 1.46, 0.092, 'ironDark', { b: 0.008, corner: 0.016 });
      }
    }

    // Horizontal perimeter collar beams at top of each bay
    const topRing = b + 1;
    for (let c = 0; c < 4; c++) {
      const a = ptAt(topRing, c);
      const d = ptAt(topRing, (c + 1) % 4);
      const isFront = c === 0;
      const isBack = c === 2;
      const mat = isFront ? 'steelLight' : (isBack ? 'iron' : 'steelMid');
      m.beam(a, d, horizW, horizW * 0.88, mat);
    }

    // Structural bracing:
    // - Bay 0 Front (c === 0): Portal chevron / K-brace at upper corners so the ground
    //   transceiver cabinet & red breaker panel stay cleanly visible and accessible!
    // - Bays 1 & 2 Front + All Side faces: Crisp X-braces!
    // - Back face (c === 2): Single shaded diagonal so the interior truss never gets muddy!
    for (let c = 0; c < 4; c++) {
      const a0 = ptAt(b, c);
      const b0 = ptAt(b, (c + 1) % 4);
      const a1 = ptAt(b + 1, c);
      const b1 = ptAt(b + 1, (c + 1) % 4);

      if (c === 2) {
        // Rear face: clean single dark-iron diagonal
        if (b % 2 === 0) m.beam(a0, b1, braceW * 0.88, braceW * 0.88, 'ironDark');
        else m.beam(b0, a1, braceW * 0.88, braceW * 0.88, 'ironDark');
      } else if (c === 0 && b === 0) {
        // Bottom front bay: high portal corner knee-braces so the transceiver cabinet & red breaker box stay 100% unobstructed!
        const leftMid = mix(a0, a1, 0.72);
        const rightMid = mix(b0, b1, 0.72);
        const topLeft = mix(a1, b1, 0.24);
        const topRight = mix(a1, b1, 0.76);
        m.beam(leftMid, topLeft, braceW * 1.05, braceW * 1.05, 'steelMid');
        m.beam(rightMid, topRight, braceW * 1.05, braceW * 1.05, 'steelLight');
        m.box([topLeft[0], topLeft[1] - 0.008, topLeft[2] - 0.036], 0.085, 0.075, 0.075, 'ironDark', { b: 0.007, corner: 0.012 });
        m.box([topRight[0], topRight[1] - 0.008, topRight[2] - 0.036], 0.085, 0.075, 0.075, 'ironDark', { b: 0.007, corner: 0.012 });
      } else if (c === 0) {
        // Upper front bays: crisp X-brace with central bolted gusset
        m.beam(a0, b1, braceW, braceW, 'steelMid');
        m.beam(b0, a1, braceW, braceW, 'steelLight');
        const mid = mix(mix(a0, b1, 0.5), mix(b0, a1, 0.5), 0.5);
        m.box([mid[0], mid[1] - 0.008, mid[2] - 0.042], 0.105, 0.072, 0.086, 'ironDark', { b: 0.008, corner: 0.015 });
      } else {
        // East & West side bays: clean X-brace in mid-dark steel
        m.beam(a0, b1, braceW * 0.90, braceW * 0.90, 'steelDark');
        m.beam(b0, a1, braceW * 0.90, braceW * 0.90, 'steelMid');
      }
    }
  }

  // =========================================================================
  // 4. UPPER SERVICE PLATFORM & GUARDRAIL (sleeker, cleaner RimWorld deck!)
  // =========================================================================
  const platZ = 2.42;
  // Supporting knee-brackets under platform corners
  for (const [sx, sy] of cornerSigns) {
    m.beam([sx * 0.30, sy * 0.30, platZ - 0.18], [sx * 0.41, sy * 0.41, platZ + 0.02], 0.056, 0.056, 'ironDark');
  }
  // Chamfered octagonal steel platform fascia + clean top deck plate
  m.box([0, 0, platZ], 0.90, 0.86, 0.10, 'ironDark', { b: 0.014, corner: 0.12 });
  m.box([0, 0, platZ + 0.088], 0.80, 0.76, 0.036, 'steelMid', { b: 0.008, corner: 0.10 });
  // Small bolted floor access hatch on front-right of platform (clean vanilla RimWorld detail)
  m.box([0.19, -0.17, platZ + 0.12], 0.22, 0.18, 0.018, 'steelDark', { b: 0.004, corner: 0.015 });

  // Chunky RimWorld perimeter safety rail (stanchions + clean top rail)
  const railH = 0.22;
  const rx = 0.39, ry = 0.37;
  const railPosts = [
    [-rx, -ry], [0, -ry], [rx, -ry],
    [rx, 0], [rx, ry], [0, ry],
    [-rx, ry], [-rx, 0],
  ];
  for (const [px, py] of railPosts) {
    m.smoothRod([px, py, platZ + 0.09], [px, py, platZ + 0.09 + railH], 0.022, 'steelDark', 10);
  }
  const railZ = platZ + 0.09 + railH;
  const railCorners = [[-rx, -ry], [rx, -ry], [rx, ry], [-rx, ry]];
  for (let i = 0; i < 4; i++) {
    const a = railCorners[i], b = railCorners[(i + 1) % 4];
    m.smoothRod([a[0], a[1], railZ], [b[0], b[1], railZ], 0.024, i === 0 ? 'steelLight' : 'steelMid', 10);
  }

  // =========================================================================
  // 5. COMMUNICATIONS HARDWARE CROWN (Tall Stepped Mast + Dish + Sector Panels + Beacon)
  // =========================================================================
  const mastBaseZ = platZ + 0.115;

  // Heavy bolted mast pedestal flange
  m.smoothDrum([0, 0.03, mastBaseZ], 0.175, 0.058, 'ironDark', 0.012, 24);
  for (let i = 0; i < 6; i++) {
    const a = TAU * i / 6;
    m.smoothDrum([0.132 * Math.cos(a), 0.03 + 0.132 * Math.sin(a), mastBaseZ + 0.052], 0.018, 0.022, 'steelLight', 0.003, 8);
  }

  // Tall, proud stepped central tubular antenna mast (extending cleanly up to z = 4.14!)
  m.smoothTurn([0, 0.03, mastBaseZ + 0.045], [
    [0.098, 0.00],
    [0.088, 0.05],
    [0.086, 0.62], // main lower column (dish & lower sector mount)
    [0.104, 0.64], // flange collar
    [0.104, 0.71],
    [0.074, 0.73], // mid mast (red warning band)
    [0.070, 1.08],
    [0.086, 1.10], // upper collar
    [0.086, 1.15],
    [0.056, 1.17], // upper VHF spire (light steel, cleanly clearing sector panels)
    [0.050, 1.54],
    [0.060, 1.55], // beacon pedestal collar
    [0.060, 1.60],
  ], 'steelMid', {
    n: 32,
    caps: true,
    bands: [
      'ironDark', 'steelMid', 'ironDark', 'ironDark', 'steelDark',
      'oxideRed', 'ironDark', 'ironDark', 'steelLight', 'steelLight',
      'ironDark', 'ironDark',
    ],
  });

  // Clean, chunky RimWorld VHF dipole cross-bar in open air above the sector array!
  const dip1Z = mastBaseZ + 1.40;
  m.smoothRod([-0.28, 0.03, dip1Z], [0.28, 0.03, dip1Z], 0.028, 'steelLight', 12);
  m.smoothDrum([0, 0.03, dip1Z - 0.028], 0.076, 0.056, 'ironDark', 0.008, 18);
  for (const sx of [-0.28, 0.28]) {
    m.smoothDrum([sx, 0.03, dip1Z - 0.065], 0.025, 0.13, 'steelMid', 0.006, 12);
  }

  // Glowing aviation obstruction red warning beacon dome crowning the spire cleanly!
  const tipZ = mastBaseZ + 1.645;
  m.smoothTurn([0, 0.03, tipZ], [
    [0.054, 0.00],
    [0.058, 0.048],
    [0.050, 0.100],
    [0.030, 0.132],
    [0.001, 0.145],
  ], 'beaconRed', {
    n: 24,
    bands: ['beaconRed', 'beaconRed', 'beaconGlow', 'beaconGlow'],
  });

  // -------------------------------------------------------------------------
  // 5A. HERO PARABOLIC MICROWAVE / SATELLITE RELAY DISH (West-Southwest)
  // -------------------------------------------------------------------------
  const dishMountZ = mastBaseZ + 0.48;
  m.smoothDrum([0, 0.03, dishMountZ - 0.065], 0.128, 0.13, 'ironDark', 0.012, 24);
  m.beam([-0.03, 0.01, dishMountZ], [-0.33, -0.14, dishMountZ + 0.05], 0.088, 0.088, 'ironDark');
  m.smoothDrum([-0.33, -0.14, dishMountZ + 0.03], 0.084, 0.11, 'iron', 0.012, 20);

  const dishCenter = [-0.37, -0.18, dishMountZ + 0.10];
  const dishAxis = unit([-0.44, -0.74, 0.51]);
  const [du, dv, dn] = basis(dishAxis);
  const dp = (x, y, z) => localPt(dishCenter, du, dv, dn, x, y, z);

  // Smoothly turned 3D parabolic dish with concentric subtle metallic shading bands
  const dishR = 0.375;
  const dishProfile = [
    [0.001, -0.088], // back hub
    [0.13,  -0.084], // backing dome
    [0.24,  -0.040], // outer shell
    [0.35,   0.036], // outer rim back
    [dishR,  0.068], // outer rim crest
    [dishR,  0.096], // rim front lip
    [0.335,  0.098], // inner rim bevel
    [0.265,  0.050], // upper concave bowl
    [0.185,  0.012], // subtle concentric seam band
    [0.155,  0.001], // mid concave bowl
    [0.085, -0.018], // inner concave bowl
    [0.001, -0.024], // bowl center
  ];
  m.smoothTurn(dishCenter, dishProfile, 'radome', {
    axis: dishAxis,
    n: 44,
    creaseDot: 0.55,
    bands: [
      'ironDark',    // back hub
      'iron',        // backing dome
      'steelDark',   // outer shell
      'steelMid',    // rim back
      'radomeLight', // rim crest
      'radomeLight', // rim bevel
      'radome',      // upper bowl
      'dishInner',   // mid-upper bowl
      'dishRing',    // concentric structural ring
      'dishInner',   // inner bowl
      'dishShadow',  // center pocket
    ],
  });
  m.smoothDrum(dp(0, 0, -0.024), 0.062, 0.044, 'ironDark', 0.008, 20, dishAxis);

  // Three sturdy feed-horn tripod struts meeting at the cylindrical feed horn
  const hornPos = dp(0, 0, 0.275);
  for (let i = 0; i < 3; i++) {
    const a = 0.50 + TAU * i / 3;
    const anchor = dp(0.29 * Math.cos(a), 0.29 * Math.sin(a), 0.064);
    m.smoothRod(anchor, hornPos, 0.018, 'ironDark', 10);
  }
  m.smoothTurn(dp(0, 0, 0.23), [
    [0.030, 0.00],
    [0.052, 0.018],
    [0.052, 0.078],
    [0.038, 0.096],
    [0.038, 0.114],
    [0.001, 0.118],
  ], 'ironDark', {
    axis: dishAxis,
    n: 20,
    bands: ['ironDark', 'steelDark', 'ironDark', 'brass', 'ironDark'],
  });

  // -------------------------------------------------------------------------
  // 5B. BASE-STATION SECTOR ANTENNA PANELS (East-Southeast + East-Northeast)
  // -------------------------------------------------------------------------
  function sectorPanel(angleDeg, dist, zCenter, height = 0.62, width = 0.20, depth = 0.125) {
    const rad = angleDeg * PI / 180;
    const dir = [Math.cos(rad), Math.sin(rad), 0];
    const center = [dir[0] * dist, 0.03 + dir[1] * dist, zCenter];
    for (const dz of [-height * 0.27, height * 0.27]) {
      const pMast = [0, 0.03, zCenter + dz];
      const pArm = [dir[0] * (dist - depth * 0.35), 0.03 + dir[1] * (dist - depth * 0.35), zCenter + dz];
      m.beam(pMast, pArm, 0.048, 0.048, 'ironDark');
      m.smoothDrum([0, 0.03, zCenter + dz - 0.028], 0.106, 0.056, 'ironDark', 0.008, 18);
    }
    const backC = [dir[0] * (dist - depth * 0.32), 0.03 + dir[1] * (dist - depth * 0.32), zCenter - height / 2];
    m.box(backC, depth * 0.56, width * 0.78, height * 0.92, 'ironDark', { a: rad, b: 0.012, corner: 0.02 });
    const bodyC = [center[0], center[1], zCenter - height / 2];
    m.box(bodyC, depth, width, height, 'radome', { a: rad, b: 0.022, corner: 0.034 });
    // Two dark-steel mounting strap bands wrapping the sector radome
    for (const dz of [-height * 0.18, height * 0.18]) {
      m.box([center[0], center[1], zCenter + dz], depth * 1.03, width * 1.03, 0.024, 'steelDark', { a: rad, b: 0.004, corner: 0.025 });
    }
    m.smoothDrum([center[0], center[1], zCenter - height / 2 - 0.045], 0.022, 0.048, 'ironDark', 0.004, 10);
  }

  // Primary East-Southeast base-station sector antenna (bold counter-balance to the dish)
  sectorPanel(-22, 0.34, mastBaseZ + 0.52, 0.62, 0.21, 0.13);
  // Secondary East-Northeast sector antenna (staggered slightly higher for 3D multi-sector depth)
  sectorPanel(36, 0.34, mastBaseZ + 0.78, 0.54, 0.18, 0.115);

  // Compact Northwest microwave relay drum on the upper mast collar
  {
    const podZ = mastBaseZ + 0.86;
    const podAxis = unit([-0.62, 0.62, 0.18]);
    m.beam([0, 0.03, podZ], [-0.18, 0.18, podZ], 0.048, 0.048, 'ironDark');
    m.smoothTurn([-0.19, 0.19, podZ], [
      [0.001, -0.04],
      [0.120, -0.03],
      [0.130,  0.00],
      [0.130,  0.12],
      [0.116,  0.14],
      [0.001,  0.145],
    ], 'steelDark', {
      axis: podAxis,
      n: 24,
      bands: ['ironDark', 'steelDark', 'steelMid', 'radome', 'radomeLight'],
    });
  }

  // Curved armored coaxial jumper cables running cleanly from mast to dish & sector panel
  m.bent([[0.04, 0.05, mastBaseZ + 0.14], [0.22, -0.03, mastBaseZ + 0.15], [0.31, -0.09, mastBaseZ + 0.20]], 0.019, 'cable', 0.05);
  m.bent([[-0.04, 0.02, mastBaseZ + 0.18], [-0.21, -0.08, mastBaseZ + 0.22], [-0.31, -0.14, dishMountZ]], 0.020, 'cable', 0.05);

  return m;
}

// ===========================================================================
// RIMWORLD VANILLA ORTHOGRAPHIC INK RENDERER
// ===========================================================================
function rasterizeTriangle(a, b, c, na, nb, nc, width, height, paint) {
  const x0 = Math.max(0, Math.ceil(Math.min(a[0], b[0], c[0])));
  const x1 = Math.min(width - 1, Math.floor(Math.max(a[0], b[0], c[0])));
  const y0 = Math.max(0, Math.ceil(Math.min(a[1], b[1], c[1])));
  const y1 = Math.min(height - 1, Math.floor(Math.max(a[1], b[1], c[1])));
  const dx1 = b[0] - a[0], dy1 = b[1] - a[1];
  const dx2 = c[0] - a[0], dy2 = c[1] - a[1];
  const det = dx1 * dy2 - dy1 * dx2;
  if (Math.abs(det) < 1e-9) return;
  const ux = dy2 / det, vx = -dy1 / det;
  const uy = -dx2 / det, vy = dx1 / det;
  for (let y = y0; y <= y1; y++) {
    let u = (x0 - a[0]) * ux + (y - a[1]) * uy;
    let w = (x0 - a[0]) * vx + (y - a[1]) * vy;
    for (let x = x0; x <= x1; x++, u += ux, w += vx) {
      if (u >= -1e-6 && w >= -1e-6 && u + w <= 1.000001) {
        const s = 1 - u - w;
        const z = a[2] * s + b[2] * u + c[2] * w;
        paint(y * width + x, z,
          na[0] * s + nb[0] * u + nc[0] * w,
          na[1] * s + nb[1] * u + nc[1] * w,
          na[2] * s + nb[2] * u + nc[2] * w);
      }
    }
  }
}

function buildShadowMap(tris, scale) {
  const project = p => [dot(p, lx), dot(p, ly), dot(p, light)];
  let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity;
  const list = tris.map(t => t.p.map(p => {
    const q = project(p);
    if (q[0] < x0) x0 = q[0];
    if (q[1] < y0) y0 = q[1];
    if (q[0] > x1) x1 = q[0];
    if (q[1] > y1) y1 = q[1];
    return q;
  }));
  const w = Math.ceil((x1 - x0) * scale) + 7;
  const h = Math.ceil((y1 - y0) * scale) + 7;
  const depth = new Float32Array(w * h).fill(-Infinity);
  const dummyN = [0, 0, 1];
  for (const pts of list) {
    const [a, b, c] = pts.map(([x, y, z]) => [(x - x0) * scale + 3, (y - y0) * scale + 3, z]);
    rasterizeTriangle(a, b, c, dummyN, dummyN, dummyN, w, h, (j, z) => {
      if (z > depth[j]) depth[j] = z;
    });
  }
  return (x, y, z) => {
    const u = Math.round((x * lx[0] + y * lx[1] + z * lx[2] - x0) * scale) + 3;
    const b = Math.round((x * ly[0] + y * ly[1] + z * ly[2] - y0) * scale) + 3;
    if (u < 1 || u >= w - 1 || b < 1 || b >= h - 1) return 0;
    const d = x * light[0] + y * light[1] + z * light[2] + 0.022;
    const j = b * w + u;
    return (
      (depth[j] > d) + (depth[j - 1] > d) + (depth[j + 1] > d) +
      (depth[j - w] > d) + (depth[j + w] > d) +
      (depth[j - w - 1] > d) + (depth[j - w + 1] > d) +
      (depth[j + w - 1] > d) + (depth[j + w + 1] > d)
    ) / 9;
  };
}

function diskOffsets(r, W) {
  const out = [];
  const ri = Math.max(1, Math.round(r));
  for (let dy = -ri; dy <= ri; dy++) {
    for (let dx = -ri; dx <= ri; dx++) {
      if (dx === 0 && dy === 0) continue;
      if (dx * dx + dy * dy <= r * r + 0.25) out.push(dy * W + dx);
    }
  }
  return out;
}

function renderRimWorldSprite(tris, outFile, {
  width = 512, height = 896, ppu = 256, cx = 256, cy = 682, ss = 3,
  outer = 0.023, hole = 0.011, inner = 0.0068, inkColor = [20, 22, 21],
} = {}) {
  const colors = matNames.map(n => {
    const hex = palette[n];
    return [1, 3, 5].map(o => parseInt(hex.slice(o, o + 2), 16));
  });
  const W = width * ss, H = height * ss, sc = ppu * ss;
  const ox = cx * ss - 0.5, oy = cy * ss - 0.5;
  const total = W * H;

  const depth = new Float32Array(total).fill(-Infinity);
  const face = new Int32Array(total).fill(-1);
  const nxBuf = new Float32Array(total);
  const nyBuf = new Float32Array(total);
  const nzBuf = new Float32Array(total);

  const project = p => [ox + sc * p[0], oy - sc * (k * p[1] + v * p[2]), dot(p, view)];
  const shadow = buildShadowMap(tris, Math.min(200, sc));

  const faceMat = new Int32Array(tris.length);
  const facePart = new Int32Array(tris.length);

  for (let i = 0; i < tris.length; i++) {
    const t = tris[i];
    if (matIds[t.mat] === undefined) throw Error('Unknown material ' + t.mat);
    faceMat[i] = matIds[t.mat];
    facePart[i] = t.id;
    if (dot(t.n, view) < 1e-5) continue;
    const [a, b, c] = t.p.map(project);
    const vn = t.vn || [t.n, t.n, t.n];
    rasterizeTriangle(a, b, c, vn[0], vn[1], vn[2], W, H, (j, z, nx, ny, nz) => {
      if (z >= depth[j]) {
        depth[j] = z;
        face[j] = i;
        nxBuf[j] = nx;
        nyBuf[j] = ny;
        nzBuf[j] = nz;
      }
    });
  }

  // Separate EXTERIOR silhouette from INTERIOR lattice holes via border flood-fill.
  const outside = new Uint8Array(total);
  const queue = new Int32Array(total);
  let qh = 0, qt = 0;
  const pushBg = idx => {
    if (face[idx] < 0 && !outside[idx]) {
      outside[idx] = 1;
      queue[qt++] = idx;
    }
  };
  for (let x = 0; x < W; x++) { pushBg(x); pushBg((H - 1) * W + x); }
  for (let y = 0; y < H; y++) { pushBg(y * W); pushBg(y * W + W - 1); }
  while (qh < qt) {
    const cur = queue[qh++];
    const x = cur % W, y = (cur - x) / W;
    if (x > 0) pushBg(cur - 1);
    if (x + 1 < W) pushBg(cur + 1);
    if (y > 0) pushBg(cur - W);
    if (y + 1 < H) pushBg(cur + W);
  }

  const outR = Math.max(1.5, outer * sc);
  const holeR = Math.max(1.0, hole * sc);
  const inR = Math.max(1.0, inner * sc);
  const outerRing = diskOffsets(outR, W);
  const holeRing = diskOffsets(holeR, W);
  const innerRing = diskOffsets(inR, W);
  const aoStep = Math.max(2, Math.round(0.022 * sc));
  const aoDirs = [aoStep, -aoStep, aoStep * W, -aoStep * W, aoStep * (1 + W), -aoStep * (1 + W), aoStep * (1 - W), -aoStep * (1 - W)];
  const thinDepth = Math.max(0.048, inR / sc * 3.8);

  const pixels = Buffer.alloc(total * 4);
  const pad = Math.ceil(outR) + 2;

  for (let y = pad; y < H - pad; y++) {
    for (let x = pad; x < W - pad; x++) {
      const j = y * W + x;
      const f = face[j];
      if (f < 0) continue;

      const d = depth[j];
      const m = faceMat[f];
      const nLen = Math.hypot(nxBuf[j], nyBuf[j], nzBuf[j]) || 1;
      const nx = nxBuf[j] / nLen, ny = nyBuf[j] / nLen, nz = nzBuf[j] / nLen;

      const screenY = (oy - y) / sc;
      const wx = (x - ox) / sc;
      const wy = k * screenY - v * d;
      const wz = v * screenY + k * d;

      // Soft vanilla RimWorld directional lighting
      const nl = nx * light[0] + ny * light[1] + nz * light[2];
      let shade = 0.77 + 0.24 * Math.max(0, nl) + 0.08 * nz - 0.035 * nx;

      // Cast shadow
      const cast = shadow(wx, wy, wz);
      shade *= (1 - 0.14 * cast);

      // Gentle crevice AO
      let occ = 0;
      for (let t = 0; t < aoDirs.length; t++) {
        const kIdx = j + aoDirs[t];
        if (face[kIdx] >= 0) {
          const dd = depth[kIdx] - d;
          if (dd > 0.015 && dd < 0.35) occ += Math.min(1, dd / 0.18);
        }
      }
      shade *= (1 - 0.016 * occ);

      // Subtle weathered texture grain
      const grain = Math.sin(wx * 16.3 + wy * 10.7 + wz * 3.1) * Math.sin(wy * 7.9 - wz * 4.2 + wx * 8.3);
      shade += (matteIds.has(m) ? 0.022 : 0.008) * grain;

      if (emissiveIds.has(m)) {
        shade = 1.03 + 0.06 * nz;
      }

      // RimWorld outline hierarchy
      let ink = 0;
      for (let t = 0; t < outerRing.length; t++) {
        if (outside[j + outerRing[t]]) { ink = 0.96; break; }
      }
      if (!ink) {
        for (let t = 0; t < holeRing.length; t++) {
          if (face[j + holeRing[t]] < 0) { ink = 0.85; break; }
        }
      }
      if (!ink) {
        const pId = facePart[f];
        const nv = nx * view[0] + ny * view[1] + nz * view[2];
        for (let t = 0; t < innerRing.length; t++) {
          const kIdx = j + innerRing[t];
          const g = face[kIdx];
          if (g < 0 || g === f) continue;
          if (d - depth[kIdx] > thinDepth) {
            ink = Math.max(ink, 0.70);
            break;
          }
          if (facePart[g] !== pId && d >= depth[kIdx] - 0.003) {
            ink = Math.max(ink, 0.40);
          } else {
            const gnLen = Math.hypot(nxBuf[kIdx], nyBuf[kIdx], nzBuf[kIdx]) || 1;
            const dotN = (nx * nxBuf[kIdx] + ny * nyBuf[kIdx] + nz * nzBuf[kIdx]) / gnLen;
            const gnv = (nxBuf[kIdx] * view[0] + nyBuf[kIdx] * view[1] + nzBuf[kIdx] * view[2]) / gnLen;
            if (dotN < 0.45 && nv < gnv) {
              ink = Math.max(ink, 0.25);
            }
          }
        }
      }

      const idx = j * 4;
      const col = colors[m];
      for (let ch = 0; ch < 3; ch++) {
        pixels[idx + ch] = clamp(Math.round(col[ch] * shade * (1 - ink) + inkColor[ch] * ink), 0, 255);
      }
      pixels[idx + 3] = 255;
    }
  }

  fs.mkdirSync(path.dirname(outFile), { recursive: true });
  const py = [
    'from PIL import Image; import sys',
    'a,b,c,d = map(int, sys.argv[2:])',
    'im = Image.frombytes("RGBA", (a, b), sys.stdin.buffer.read())',
    'im.resize((c, d), Image.Resampling.LANCZOS).save(sys.argv[1], compress_level=8)',
  ].join('; ');
  const res = spawnSync(process.env.PYTHON || 'python', ['-c', py, outFile, W, H, width, height], {
    input: pixels,
    maxBuffer: Math.max(2e7, pixels.length + 4096),
  });
  if (res.status !== 0) throw Error(String(res.stderr || res.error));
}

function makeReviewSheet(spritePath, reviewPath) {
  const py = `
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
import os

root = Path(r"${path.resolve(__dirname, '../..')}")
sprite = Image.open(r"${spritePath}").convert("RGBA")
steam_gen = Image.open(root / "Textures/Things/Building/LastAutumn/SteamGenerators/SteamBeamGenerator.png").convert("RGBA")
steam_hub = Image.open(root / "Textures/Things/Building/LastAutumn/SteamHub/SteamHub.png").convert("RGBA")
vanilla_ref = Image.open(root / ".scratch/vanilla-refs.png").convert("RGBA")

# Extract the 2x2 vanilla Chemfuel Generator and key out its flat reference background cleanly
cf_raw = vanilla_ref.crop((0, 0, 146, 152)).convert("RGBA")
bg_r, bg_g, bg_b, _ = cf_raw.getpixel((145, 151))
px = cf_raw.load()
for y in range(cf_raw.height):
    for x in range(cf_raw.width):
        r, g, b, a = px[x, y]
        if abs(r - bg_r) <= 6 and abs(g - bg_g) <= 6 and abs(b - bg_b) <= 6:
            px[x, y] = (r, g, b, 0)
chemfuel = cf_raw

def font(size, bold=False):
    fonts = Path(os.environ.get("WINDIR", "C:/Windows")) / "Fonts"
    return ImageFont.truetype(str(fonts / ("msyhbd.ttc" if bold else "msyh.ttc")), size)

W, H = 1400, 790
canvas = Image.new("RGB", (W, H), "#242a29")
draw = ImageDraw.Draw(canvas)

# Header
draw.rectangle((0, 0, W, 74), fill="#1b201f")
draw.rectangle((32, 20, 38, 54), fill="#9a5144")
draw.text((52, 37), "通信塔  Communication Tower  ·  2×2 美术草稿", font=font(28, True), fill="#edece2", anchor="lm")
draw.text((W - 34, 37), "环世界原版画风对照  /  同一格距", font=font(18), fill="#a8b0a8", anchor="rm")

# Panel 1: Large hero preview on RimWorld soil grid with 2x2 footprint markers
p1x, p1y, p1w, p1h = 34, 102, 470, 654
draw.rectangle((p1x, p1y, p1x + p1w, p1y + p1h), fill="#6d6f5c")
cell1 = 152
ox1 = p1x + (p1w - 2 * cell1) // 2
oy1 = p1y + p1h - 68 - 2 * cell1
for gx in range(ox1 - cell1, p1x + p1w + 1, cell1):
    if p1x <= gx <= p1x + p1w:
        draw.line((gx, p1y, gx, p1y + p1h), fill="#646654", width=1)
for gy in range(oy1 - 3 * cell1, p1y + p1h + 1, cell1):
    if p1y <= gy <= p1y + p1h:
        draw.line((p1x, gy, p1x + p1w, gy), fill="#646654", width=1)
for bx, sx in [(ox1, 1), (ox1 + 2 * cell1, -1)]:
    for by, sy in [(oy1, 1), (oy1 + 2 * cell1, -1)]:
        draw.line([(bx + sx * 18, by), (bx, by), (bx, by + sy * 18)], fill="#cfd0bc", width=2)
# Sprite footprint center is (cx=256, cy=674) in 512x896 at ppu=256
scale1 = cell1 / 256.0
sp1 = sprite.resize((round(sprite.width * scale1), round(sprite.height * scale1)), Image.Resampling.LANCZOS)
foot_cx1 = ox1 + cell1
foot_cy1 = oy1 + cell1
canvas.paste(sp1, (round(foot_cx1 - 256 * scale1), round(foot_cy1 - 674 * scale1)), sp1.getchannel("A"))
draw.text((p1x + 14, p1y + p1h - 24), "2×2 地格实装预览（放大）", font=font(16), fill="#e2e3d4", anchor="lm")

# Panel 2: Side-by-side RimWorld game-zoom scale comparison (92 px/tile on RimWorld soil)
p2x, p2y, p2w, p2h = 532, 102, 834, 376
draw.rectangle((p2x, p2y, p2x + p2w, p2y + p2h), fill="#6d6f5c")
cell2 = 92
base_y2 = p2y + p2h - 46
for gx in range(p2x + 30, p2x + p2w, cell2):
    draw.line((gx, p2y, gx, p2y + p2h), fill="#646654", width=1)
for gy in range(base_y2 - 4 * cell2, p2y + p2h, cell2):
    if p2y <= gy <= p2y + p2h:
        draw.line((p2x, gy, p2x + p2w, gy), fill="#646654", width=1)

foot_row_top = base_y2 - 2 * cell2
foot_row_cy = base_y2 - cell2

# 2a) Vanilla Chemfuel Generator (2x2)
cf_s = round(2 * cell2 * 0.96)
cf = chemfuel.resize((cf_s, round(cf_s * chemfuel.height / chemfuel.width)), Image.Resampling.LANCZOS)
c1x = p2x + 114
canvas.paste(cf, (c1x - cf.width // 2, foot_row_cy - cf.height // 2), cf.getchannel("A"))
draw.text((c1x, base_y2 + 22), "原版化合燃料发电机", font=font(14), fill="#e5e6d8", anchor="mm")

# 2b) Communication Tower (2x2)
sc_t = cell2 / 256.0
sp2 = sprite.resize((round(sprite.width * sc_t), round(sprite.height * sc_t)), Image.Resampling.LANCZOS)
c2x = p2x + 328
for bx, sx in [(c2x - cell2, 1), (c2x + cell2, -1)]:
    for by, sy in [(foot_row_top, 1), (base_y2, -1)]:
        draw.line([(bx + sx * 10, by), (bx, by), (bx, by + sy * 10)], fill="#cfd0bc", width=2)
canvas.paste(sp2, (round(c2x - 256 * sc_t), round(foot_row_cy - 674 * sc_t)), sp2.getchannel("A"))
draw.text((c2x, base_y2 + 22), "通信塔（本稿）", font=font(14, True), fill="#ffffff", anchor="mm")

# 2c) SteamBeamGenerator (2x2)
sg = steam_gen.resize((2 * cell2, 2 * cell2), Image.Resampling.LANCZOS)
c3x = p2x + 536
canvas.paste(sg, (c3x - sg.width // 2, foot_row_cy - sg.height // 2), sg.getchannel("A"))
draw.text((c3x, base_y2 + 22), "模组蒸汽发电机", font=font(14), fill="#e5e6d8", anchor="mm")

# 2d) SteamHub (2x2)
sh_sc = cell2 / 256.0
sh = steam_hub.resize((round(steam_hub.width * sh_sc), round(steam_hub.height * sh_sc)), Image.Resampling.LANCZOS)
c4x = p2x + 732
canvas.paste(sh, (round(c4x - 240 * sh_sc), round(foot_row_cy - 686 * sh_sc)), sh.getchannel("A"))
draw.text((c4x, base_y2 + 22), "模组蒸汽枢纽", font=font(14), fill="#e5e6d8", anchor="mm")

# Panel 3: Snow terrain game-zoom readability check (clean margins!)
p3x, p3y, p3w, p3h = 532, 502, 404, 254
draw.rectangle((p3x, p3y, p3x + p3w, p3y + p3h), fill="#ced6d8")
for gx in range(p3x + 24, p3x + p3w, 60):
    draw.line((gx, p3y, gx, p3y + p3h), fill="#c0c9cc", width=1)
for gy in range(p3y + 20, p3y + p3h, 60):
    draw.line((p3x, gy, p3x + p3w, gy), fill="#c0c9cc", width=1)
sc3 = 58 / 256.0
sp3 = sprite.resize((round(sprite.width * sc3), round(sprite.height * sc3)), Image.Resampling.LANCZOS)
canvas.paste(sp3, (p3x + 120 - sp3.width // 2, p3y + p3h - 14 - sp3.height), sp3.getchannel("A"))
sc3b = 44 / 256.0
sp3b = sprite.resize((round(sprite.width * sc3b), round(sprite.height * sc3b)), Image.Resampling.LANCZOS)
canvas.paste(sp3b, (p3x + 292 - sp3b.width // 2, p3y + p3h - 28 - sp3b.height), sp3b.getchannel("A"))
draw.text((p3x + 14, p3y + 18), "雪地实景缩放（58px / 44px 每格）", font=font(15), fill="#2a3133", anchor="lm")

# Panel 4: Close-up of head assembly + base cabinet
p4x, p4y, p4w, p4h = 958, 502, 408, 254
draw.rectangle((p4x, p4y, p4x + p4w, p4y + p4h), fill="#303635")
crop_head = sprite.crop((54, 18, 458, 452))
head_s = crop_head.resize((196, round(196 * crop_head.height / crop_head.width)), Image.Resampling.LANCZOS)
canvas.paste(head_s, (p4x + 14, p4y + 38), head_s.getchannel("A"))
crop_base = sprite.crop((18, 540, 494, 886))
base_s = crop_base.resize((172, round(172 * crop_base.height / crop_base.width)), Image.Resampling.LANCZOS)
canvas.paste(base_s, (p4x + 220, p4y + 106), base_s.getchannel("A"))
draw.text((p4x + 14, p4y + 18), "塔顶阵列与基座细节", font=font(15), fill="#dfe4df", anchor="lm")

canvas.save(r"${reviewPath}", optimize=True)
`;
  const res = spawnSync(process.env.PYTHON || 'python', ['-c', py]);
  if (res.status !== 0) throw Error(String(res.stderr || res.error));
}

const outDir = __dirname;
const spritePath = path.join(outDir, 'CommunicationTower.png');
const reviewPath = path.join(outDir, 'Review.png');

const mesh = buildTower();
renderRimWorldSprite(mesh.tris, spritePath, {
  width: 512,
  height: 896,
  ppu: 256,
  cx: 256,
  cy: 674,
  ss: 3,
  outer: 0.023,
  hole: 0.011,
  inner: 0.0068,
  inkColor: [20, 22, 21],
});
makeReviewSheet(spritePath, reviewPath);
console.log('Rendered:', spritePath, 'and', reviewPath);
