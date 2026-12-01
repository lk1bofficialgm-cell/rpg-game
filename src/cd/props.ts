// @ts-nocheck
// Owner's Claude Design model code (three-d-stage export), ported as-is. Do not hand-edit: re-export from Claude Design instead.
// Low-poly environment props for Malgrath's world. Flat-shaded, y-up, meters, origin on the ground.
// buildProp(THREE, id) → Group; userData.box = bounds, userData.tris = triangle count.
import { weather } from './weather';
import { kit } from './mobs';
const PI = Math.PI, S = Math.sin, C = Math.cos;

export const PROPS = [
  { id: 'lime', name: 'Lime Tree', cat: 'Plants' }, { id: 'pine', name: 'Pine', cat: 'Plants' }, { id: 'dead', name: 'Dead Tree', cat: 'Plants' },
  { id: 'bush', name: 'Berry Bush', cat: 'Plants' }, { id: 'grass', name: 'Grass Tuft', cat: 'Plants' }, { id: 'mushrooms', name: 'Mushrooms', cat: 'Plants' },
  { id: 'boulder', name: 'Boulder', cat: 'Rocks' }, { id: 'cluster', name: 'Rock Cluster', cat: 'Rocks' }, { id: 'stone', name: 'Waystone', cat: 'Rocks' },
  { id: 'fence', name: 'Rail Fence', cat: 'Fences' }, { id: 'broken', name: 'Broken Fence', cat: 'Fences' }, { id: 'palisade', name: 'Palisade', cat: 'Fences' }, { id: 'wall', name: 'Stone Wall', cat: 'Fences' },
  { id: 'stump', name: 'Stump', cat: 'Camp' }, { id: 'log', name: 'Fallen Log', cat: 'Camp' }, { id: 'barrel', name: 'Barrel', cat: 'Camp' }, { id: 'crate', name: 'Crate', cat: 'Camp' },
  { id: 'signpost', name: 'Signpost', cat: 'Camp' }, { id: 'campfire', name: 'Campfire', cat: 'Camp' }, { id: 'banner', name: 'Horde Banner', cat: 'Camp' },
];

const rng = (s) => () => { s = (s + 0x6D2B79F5) | 0; let t = Math.imul(s ^ (s >>> 15), 1 | s); t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t; return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };

const BUILD = {
  lime({ seg, point, add }, root, P, rnd, blob) {
    seg(root, [0, 0, 0], [.08, 2.4, 0], .36, .24, P.bark, 'trunk', 7);
    for (let i = 0; i < 5; i++) { const a = i / 5 * PI * 2 + rnd(); point(root, [S(a) * .2, .3, C(a) * .2], [S(a), -.35, C(a)], .15, .6, P.bark, 'root_flare', 4); }
    for (const b of [[.9, 3.6, .3], [-1, 3.5, -.2], [.1, 3.7, -1], [-.2, 4.2, .8]]) seg(root, [.08, 2.3, 0], b, .14, .07, P.bark, 'branch', 5);
    [[0, 4.9, 0, 1.9, 0], [1.5, 4.1, .5, 1.3, 1], [-1.4, 4, .6, 1.35, 0], [-.9, 4.2, -1.3, 1.3, 1], [1, 4.3, -1.2, 1.25, 2], [.2, 6, .1, 1.25, 2], [0, 3.9, 1.5, 1.1, 2]].forEach(([x, y, z, r, c], i) => add(root, blob(r, [1, .85, 1], false), [P.lime, P.lime2, P.lime3][c], 'crown_' + i, [x, y, z]));
  },
  pine({ THREE, seg, add }, root, P, rnd) {
    seg(root, [0, 0, 0], [0, 7.6, 0], .26, .04, P.bark2, 'trunk', 6);
    for (let i = 0; i < 6; i++) { const h = 1.9 - i * .12; add(root, new THREE.ConeGeometry(2 - i * .3, h, 7), i % 2 ? P.pine : P.pine2, 'bough_' + i, [0, 1.4 + i * 1.05 + h / 2, 0], [(rnd() - .5) * .08, rnd() * 6, (rnd() - .5) * .08]); }
  },
  dead({ seg, lump }, root, P) {
    seg(root, [0, 0, 0], [.15, 1.6, 0], .3, .2, P.bark2, 'trunk_low'); seg(root, [.15, 1.6, 0], [-.1, 3.2, .1], .2, .12, P.bark2, 'trunk_high');
    for (const [a, b, r1, r2] of [[[.15, 1.6, 0], [1.3, 2.6, .2], .1, .05], [[1.3, 2.6, .2], [1.9, 3.6, .1], .05, .015], [[1.3, 2.6, .2], [2.1, 2.5, .6], .04, .01], [[-.1, 3.2, .1], [-1.1, 4.2, -.2], .1, .04], [[-1.1, 4.2, -.2], [-1.3, 5, .2], .04, .01], [[-1.1, 4.2, -.2], [-1.9, 4.3, -.5], .035, .01], [[-.1, 3.2, .1], [.4, 4.6, -.4], .09, .02], [[0, 2.4, .05], [-.8, 2.9, .7], .06, .015]]) seg(root, a, b, r1, r2, P.bark2, 'branch', 5);
    lump(root, [.1, 1, .22], .12, [.8, 1.3, .4], P.char, 'hollow');
  },
  bush({ add, ball }, root, P, rnd, blob) {
    [[0, .5, 0, .55], [.5, .36, .2, .4], [-.45, .34, .25, .42], [.1, .32, -.45, .4]].forEach(([x, y, z, r], i) => add(root, blob(r, [1, .9, 1], false), i % 2 ? P.leaf2 : P.leaf, 'bush_' + i, [x, y, z]));
    for (let i = 0; i < 7; i++) { const a = rnd() * 6.3, e = .2 + rnd() * .9; ball(root, [S(a) * C(e) * .6, .45 + S(e) * .5, C(a) * C(e) * .6], .045, P.berry, 'berry'); }
  },
  grass({ point }, root, P, rnd) { for (let i = 0; i < 11; i++) { const a = rnd() * 6.3, r = rnd() * .22; point(root, [S(a) * r, 0, C(a) * r], [S(a) * .35, 1, C(a) * .35], .035, .3 + rnd() * .4, i % 3 ? P.grass : P.leaf2, 'blade', 3); } },
  mushrooms({ THREE, seg, add, lump }, root, P) {
    for (const [x, z, h, r] of [[0, 0, .26, .14], [.16, .08, .15, .09], [-.1, .14, .1, .07]]) {
      seg(root, [x, 0, z], [x + .01, h, z], .035, .025, P.stem, 'stem', 5); add(root, new THREE.SphereGeometry(r, 6, 3, 0, PI * 2, 0, PI / 2), P.cap, 'cap', [x + .01, h - .01, z], [0, 0, 0], [1, .8, 1]);
      for (let i = 0; i < 3; i++) lump(root, [x + .01 + S(i * 2.1) * r * .55, h + r * .5, z + C(i * 2.1) * r * .55], r * .14, [1, .5, 1], P.stem, 'cap_spot');
    }
  },
  boulder({ add }, root, P, rnd, blob) { add(root, blob(.9, [1.2, .85, 1]), P.rock, 'boulder'); add(root, blob(.4, [1, .8, 1.1]), P.rock2, 'boulder_small', [1.15, 0, .5]); add(root, blob(.45, [1.4, .3, 1.2]), P.moss, 'moss_cap', [-.1, .98, 0]); },
  cluster({ add }, root, P, rnd, blob) { [[0, 0, .5], [.65, .2, .35], [-.55, .3, .3], [.2, -.55, .25], [-.35, -.45, .18]].forEach(([x, z, r], i) => add(root, blob(r, [1, .8 + rnd() * .3, 1]), i % 2 ? P.rock2 : P.rock, 'rock_' + i, [x, 0, z], [0, rnd() * 6, 0])); },
  stone({ THREE, add, box }, root, P, rnd, blob) {
    const g = new THREE.CylinderGeometry(.32, .48, 2.6, 5, 3), p = g.attributes.position, memo = {};
    for (let i = 0; i < p.count; i++) { const key = [p.getX(i), p.getY(i), p.getZ(i)].map((v) => Math.round(v * 50)).join(), o = memo[key] ??= [(rnd() - .5) * .1, (rnd() - .5) * .1]; p.setXYZ(i, p.getX(i) + o[0], p.getY(i) + 1.3, p.getZ(i) + o[1]); }
    add(root, g, P.rock2, 'waystone', [0, 0, 0], [0, PI / 5, .05]); add(root, blob(.3, [1.3, .35, 1.2]), P.moss, 'moss_cap', [-.1, 2.52, 0]); add(root, blob(.28, [1.2, .7, 1]), P.rock, 'base_rock', [.5, 0, .25]);
    for (const [x, y, w, h, r] of [[0, 1.75, .04, .34, 0], [.07, 1.82, .04, .2, -.8], [-.02, 1.25, .2, .04, .3], [-.02, 1.12, .04, .26, 0]]) add(root, box(w, h, .08), P.rune, 'rune', [x - .09, y, .31 + (2 - y) * .04], [0, 0, r]);
  },
  fence({ seg, add, box, point }, root, P) {
    for (const x of [-1.1, 1.1]) { seg(root, [x, 0, 0], [x, 1.15, 0], .08, .07, P.wood2, 'post'); point(root, [x, 1.15, 0], [0, 1, 0], .07, .1, P.wood2, 'post_cap', 6); }
    add(root, box(2.5, .11, .05), P.plank, 'rail_low', [0, .45, .09], [0, 0, .02]); add(root, box(2.5, .11, .05), P.plank, 'rail_high', [0, .86, .09], [0, 0, -.025]);
    for (const x of [-1.1, 1.1]) for (const y of [.45, .86]) add(root, box(.03, .03, .03), P.iron, 'nail', [x, y, .12]);
  },
  broken({ seg, add, box, point }, root, P) {
    seg(root, [-1.1, 0, 0], [-1.22, 1.1, .1], .08, .07, P.wood2, 'post_leaning'); seg(root, [1.1, 0, 0], [1.12, .45, 0], .08, .075, P.wood2, 'post_stump'); point(root, [1.12, .45, 0], [.2, 1, .1], .07, .22, P.cut, 'post_splinter', 3);
    seg(root, [-1.18, .8, .1], [.9, .08, .32], .05, .05, P.plank, 'rail_fallen', 4); add(root, box(1.6, .1, .05), P.plank, 'rail_ground', [.2, .05, -.4], [PI / 2, 0, .4]); seg(root, [-1.16, .45, .09], [-.3, .5, .12], .05, .05, P.plank, 'rail_snapped', 4);
  },
  palisade({ seg, point, add, box }, root, P, rnd) {
    for (let i = 0; i < 7; i++) { const x = -1.05 + i * .35, h = 2.3 + rnd() * .4, m = i % 2 ? P.wood2 : P.bark; seg(root, [x, 0, 0], [x, h, 0], .17, .15, m, 'log_' + i, 7); point(root, [x, h, 0], [0, 1, 0], .15, .36, P.cut, 'log_tip_' + i, 7); }
    for (const y of [.8, 1.7]) add(root, box(2.5, .07, .36), P.rope, 'lashing', [0, y, 0]);
  },
  wall({ add, box }, root, P, rnd, blob) {
    for (let c = 0; c < 3; c++) for (let x = -1.2 + (c % 2) * .2; x < 1.15;) { const w = .4 + rnd() * .3; if (c < 2 || rnd() > .35) add(root, box(w - .03, .3, .42 + rnd() * .08), rnd() > .5 ? P.rock : P.rock2, 'block', [x + w / 2, .16 + c * .32, (rnd() - .5) * .05], [0, (rnd() - .5) * .08, (rnd() - .5) * .04]); x += w; }
    add(root, blob(.22, [1.5, .3, 1]), P.moss, 'moss', [-.5, .93, 0]); add(root, blob(.2, [1, .8, 1]), P.rock, 'fallen_block', [.9, 0, .5]);
  },
  stump({ THREE, add, point, seg }, root, P) {
    add(root, new THREE.CylinderGeometry(.36, .46, .5, 8), P.bark, 'stump', [0, .25, 0]); add(root, new THREE.CylinderGeometry(.33, .33, .02, 8), P.cut, 'cut_face', [0, .505, 0]); add(root, new THREE.CylinderGeometry(.14, .14, .02, 8), P.wood2, 'heartwood', [.03, .51, .02]);
    for (let i = 0; i < 4; i++) { const a = i * 1.6 + .4; point(root, [S(a) * .3, .22, C(a) * .3], [S(a), -.4, C(a)], .14, .5, P.bark, 'root', 4); }
    seg(root, [.42, .2, .1], [.47, .3, .12], .02, .015, P.stem, 'shelf_stem', 4); add(root, new THREE.SphereGeometry(.08, 6, 2, 0, PI * 2, 0, PI / 2), P.cap, 'shelf_cap', [.47, .29, .12], [0, 0, 0], [1, .6, 1]);
  },
  log({ THREE, seg, add }, root, P, rnd, blob) {
    seg(root, [-1.1, .3, 0], [1.1, .3, 0], .3, .26, P.bark, 'log', 8);
    add(root, new THREE.CylinderGeometry(.27, .27, .02, 8), P.cut, 'cut_end', [-1.11, .3, 0], [0, 0, PI / 2]); add(root, new THREE.CylinderGeometry(.23, .23, .02, 8), P.cut, 'cut_end2', [1.11, .3, 0], [0, 0, PI / 2]);
    seg(root, [.3, .5, 0], [.5, .88, .15], .07, .05, P.bark, 'branch_nub', 5); add(root, blob(.25, [1.6, .3, .9]), P.moss, 'moss', [-.4, .53, .02]);
  },
  barrel({ THREE, add }, root, P) {
    [[.34, .28, .15], [.34, .34, .45], [.28, .34, .75]].forEach(([rt, rb, y], i) => add(root, new THREE.CylinderGeometry(rt, rb, .3, 10), P.plank, 'staves_' + i, [0, y, 0]));
    for (const y of [.3, .6]) add(root, new THREE.TorusGeometry(.345, .02, 4, 10), P.iron, 'hoop', [0, y, 0], [PI / 2, 0, 0]);
    add(root, new THREE.CylinderGeometry(.26, .26, .02, 10), P.wood2, 'lid', [0, .88, 0]);
  },
  crate({ add, box }, root, P) {
    add(root, box(.78, .78, .78), P.plank, 'crate', [0, .4, 0]);
    for (const x of [-1, 1]) for (const z of [-1, 1]) add(root, box(.08, .84, .08), P.wood2, 'corner', [x * .38, .42, z * .38]);
    for (const y of [.04, .8]) for (const s of [-1, 1]) { add(root, box(.84, .08, .08), P.wood2, 'frame', [0, y, s * .38]); add(root, box(.08, .08, .84), P.wood2, 'frame', [s * .38, y, 0]); }
    add(root, box(.98, .07, .02), P.wood2, 'brace', [0, .42, .4], [0, 0, PI / 4]);
  },
  signpost({ seg, add, box, point }, root, P, rnd, blob) {
    seg(root, [0, 0, 0], [.03, 2.1, 0], .08, .065, P.wood2, 'post');
    add(root, box(.8, .22, .04), P.plank, 'board_a', [.22, 1.78, .07], [0, .15, .03]); point(root, [.6, 1.79, .01], [1, .03, -.15], .13, .2, P.plank, 'board_a_tip', 4).scale.set(1, 1, .16);
    add(root, box(.7, .2, .04), P.plank, 'board_b', [-.2, 1.42, .07], [0, -.2, -.04]); point(root, [-.53, 1.435, 0], [-1, .04, -.2], .12, .18, P.plank, 'board_b_tip', 4).scale.set(1, 1, .16);
    add(root, blob(.16, [1, .8, 1]), P.rock, 'base_rock', [.14, 0, .08]); add(root, blob(.12, [1, .8, 1]), P.rock2, 'base_rock2', [-.12, 0, -.08]);
  },
  campfire({ THREE, seg, add }, root, P, rnd, blob) {
    add(root, new THREE.CylinderGeometry(.5, .52, .02, 9), P.char, 'ash', [0, .01, 0]); add(root, new THREE.CylinderGeometry(.26, .28, .03, 7), P.ember, 'embers', [0, .03, 0]);
    for (let i = 0; i < 8; i++) { const a = i / 8 * PI * 2; add(root, blob(.13 + rnd() * .04, [1, .8, 1]), i % 2 ? P.rock : P.rock2, 'ring_stone', [S(a) * .56, 0, C(a) * .56], [0, rnd() * 6, 0]); }
    for (let i = 0; i < 4; i++) { const a = i / 4 * PI * 2 + .4; seg(root, [S(a) * .4, .05, C(a) * .4], [-S(a) * .08, .5, -C(a) * .08], .06, .05, i % 2 ? P.char : P.bark2, 'firewood', 5); }
    for (const [x, z, r, h] of [[0, 0, .16, .6], [.1, .06, .1, .4], [-.08, -.05, .09, .34]]) add(root, new THREE.ConeGeometry(r, h, 5), P.fire, 'flame', [x, .22 + h / 2, z]);
    add(root, new THREE.ConeGeometry(.07, .3, 4), P.fireCore, 'flame_core', [0, .42, 0]);
  },
  banner({ seg, add, box, lump, point }, root, P, rnd, blob) {
    seg(root, [0, 0, 0], [0, 3.3, 0], .055, .045, P.wood2, 'pole'); seg(root, [-.55, 2.9, 0], [.55, 2.9, 0], .03, .03, P.wood2, 'crossbar', 5); add(root, box(.1, .1, .1), P.rope, 'lashing', [0, 2.9, 0]);
    add(root, box(.9, 1.3, .015), P.cloth, 'banner_cloth', [0, 2.25, .04]);
    for (const [x, h] of [[-.3, .45], [0, .3], [.3, .55]]) point(root, [x, 1.6, .04], [0, -1, 0], .15, h, P.cloth, 'banner_tatter', 4).scale.set(1, 1, .06);
    add(root, box(.3, .3, .017), P.paint, 'banner_mark', [0, 2.35, .045], [0, 0, PI / 4]); for (const s of [-1, 1]) add(root, box(.06, .26, .017), P.paint, 'banner_tusk', [s * .2, 2.02, .045], [0, 0, s * .35]);
    lump(root, [0, 3.4, .02], .12, [1, 1, 1.1], P.bone, 'skull'); add(root, box(.1, .05, .08), P.bone, 'skull_jaw', [0, 3.3, .07]); for (const s of [-1, 1]) add(root, box(.035, .035, .02), P.char, 'skull_socket', [s * .04, 3.41, .135]);
    add(root, blob(.2, [1, .8, 1]), P.rock, 'base_rock', [.16, 0, .1]); add(root, blob(.15, [1, .8, 1]), P.rock2, 'base_rock2', [-.15, 0, -.06]);
  },
};

export function buildProp(THREE, id) {
  const k = kit(THREE), { mk } = k, rnd = rng(PROPS.findIndex((p) => p.id === id) * 97 + 11);
  const P = {
    bark: mk('bark_wood', 0x5a432c, .95), bark2: mk('bark_wood_grey', 0x4a4038, .95), char: mk('char_wood', 0x1c1a18, 1), cut: mk('cut_wood', 0xb89868, .9), plank: mk('plank_wood', 0x7a5a36, .9), wood2: mk('old_wood', 0x5e4a34, .95),
    lime: mk('lime_leaf', 0x9ab83a, .9), lime2: mk('lime_leaf_deep', 0x7fa02f, .9), lime3: mk('lime_leaf_light', 0xb7cc55, .9), pine: mk('pine_needle', 0x2f5a34, .9), pine2: mk('pine_needle_dark', 0x24452a, .9),
    leaf: mk('bush_leaf', 0x4f7a32, .9), leaf2: mk('bush_leaf_light', 0x6a9438, .9), grass: mk('grass_blade', 0x7fa63e, .9), berry: mk('berry', 0xa02030, .5), cap: mk('mushroom_cap', 0xb5382a, .7), stem: mk('mushroom_stem', 0xd8cfae, .8),
    rock: mk('rock', 0x7d7a72, .9), rock2: mk('rock_dark', 0x5c5a55, .9), moss: mk('moss', 0x5d7a35, 1), rune: mk('rune_glow', 0x9fd8ff, .4, 0, 0x3aa0ff, 1.4),
    iron: mk('iron', 0x5a554e, .6, .4), rope: mk('rope_wrap', 0x8a7448, .95), cloth: mk('banner_cloth', 0x9a2414, .95), paint: mk('paint_bone', 0xcfc39a, .9), bone: mk('bone', 0xc8b88e, .6),
    fire: mk('fire', 0xffb040, .3, 0, 0xff6a10, 3.5), fireCore: mk('fire_core', 0xfff0b0, .3, 0, 0xffd060, 5), ember: mk('embers', 0xff7030, .5, 0, 0xff3a08, 2),
  };
  // Faceted blob: jittered icosphere; flat = sits on the ground (y ≥ 0), else centred.
  const blob = (r, sc, flat = true) => {
    const g = new THREE.IcosahedronGeometry(r, 1), p = g.attributes.position, memo = {};
    for (let i = 0; i < p.count; i++) { const x = p.getX(i), y = p.getY(i), z = p.getZ(i), f = memo[[x, y, z].map((v) => Math.round(v * 100 / r)).join()] ??= .78 + rnd() * .38; p.setXYZ(i, x * f * sc[0], (flat ? Math.max(y * f, -r * .45) + r * .45 : y * f) * sc[1], z * f * sc[2]); }
    g.computeVertexNormals(); return g;
  };
  const root = new THREE.Group(); root.name = 'prop_' + id;
  BUILD[id](k, root, P, rnd, blob);
  weather(THREE, root, { seed: id.length * 7 + id.charCodeAt(0), dirt: .3, dent: .6, blood: 0, rust: id === 'barrel' ? .3 : 0, ground: .15 });
  const b = new THREE.Box3().setFromObject(root); let tris = 0;
  root.traverse((o) => { if (o.isMesh) tris += (o.geometry.index ? o.geometry.index.count : o.geometry.attributes.position.count) / 3; });
  root.userData.box = { min: b.min.toArray(), max: b.max.toArray() }; root.userData.tris = Math.round(tris);
  return root;
}
