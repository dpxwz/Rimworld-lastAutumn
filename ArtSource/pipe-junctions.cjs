const {Mesh, PI, add, mul} = require('./geometry.cjs');

// Offsets stay fixed in map space: the steel line is north of an E/W run
// and west of a N/S run, even when the fitting faces the opposite way.
const lines = [
  {offset: .074, z: .110, radius: .093, body: 'ironLight', gland: 'enamelDark'},
  {offset: -.107, z: .089, radius: .057, body: 'copper', gland: 'brassDark'}
];
const axes = {N: [0, 1, 0], E: [1, 0, 0], S: [0, -1, 0], W: [-1, 0, 0]};
const junctions = ['NE', 'ES', 'SW', 'NW', 'NES', 'ESW', 'NSW', 'NEW', 'NESW'];

function ports(mesh, direction, reach) {
  const axis = axes[direction];
  for (const {offset, z, radius, body, gland} of lines) {
    const center = axis[0] ? [0, offset, z] : [-offset, 0, z];
    const along = distance => add(center, mul(axis, distance));
    mesh.rod(along(reach - .07), along(.98), radius, body, 32);
    mesh.drum(along(reach - .04), radius * 1.22, .084, gland, .014, 24, axis);
    mesh.drum(along(reach + .021), radius * 1.26, .025, 'ironDark', .006, 24, axis);
  }
}

function elbow(mesh, directions) {
  const [a, b] = [...directions].map(side => axes[side]);
  const radius = .312;
  const pivot = mul(add(a, b), radius);
  // A single curved, oval-section casting encloses the two bores.
  const rings = Array.from({length: 19}, (_, i) => {
    const t = i * PI / 36;
    const radial = add(mul(b, -Math.cos(t)), mul(a, -Math.sin(t)));
    const center = add(pivot, mul(radial, radius));
    return Array.from({length: 32}, (_, j) => {
      const angle = j * PI / 16;
      const bead = i === 9 ? .012 : 0;
      const point = add(center, mul(radial, (.184 + bead) * Math.cos(angle)));
      point[2] = .109 + (.101 + bead) * Math.sin(angle);
      return point;
    });
  });
  rings.unshift(rings[0].map(point => add(point, mul(a, .021))));
  rings.push(rings.at(-1).map(point => add(point, mul(b, .021))));
  // Wind the swept surface outwards for either handedness.
  if (a[0] * b[1] - a[1] * b[0] < 0) rings.reverse();
  const bands = Array(rings.length - 1).fill('enamelDark');
  bands[0] = bands[bands.length - 1] = 'ironDark';
  mesh.rings(rings, 'enamelDark', {bands});
  const plug = mul(pivot, 1 - Math.SQRT1_2);
  mesh.drum(add(plug, [0, 0, .213]), .036, .023, 'brassDark', .005, 6);
  for (const direction of directions) ports(mesh, direction, radius + .035);
}

function manifold(mesh, directions) {
  // The tee has a blank back face. Only the connected faces carry glands.
  mesh.box([0, 0, .016], .424, .424, .183, 'ironDark', {b: .025, corner: .078});
  for (const direction of directions) ports(mesh, direction, .241);
  mesh.box([0, 0, .178], .405, .405, .042, 'enamelDark', {b: .012, corner: .073});
  const fourWay = directions.length === 4;
  mesh.drum([0, 0, .214], fourWay ? .118 : .087, .029, 'ironDark', .008, 24);
  mesh.drum([0, 0, .237], fourWay ? .091 : .063, .025, 'brassDark', .005, 6);
  for (const x of [-.134, .134]) for (const y of [-.134, .134])
    mesh.drum([x, y, .216], .019, .017, 'edge', .003, 6);
}

function junctionModel(directions) {
  const mesh = new Mesh();
  if (directions.length === 2) elbow(mesh, directions);
  else manifold(mesh, directions);
  return mesh;
}

module.exports = {junctions, junctionModel};
