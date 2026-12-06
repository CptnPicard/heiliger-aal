// Paper cut-outs: builds Three.js objects from the node trees in
// data/scene.json (exported from the old Unity scene). A node has a name, a
// local transform, maybe a picture ("tex", a PNG in assets/paper) on a quad,
// and children. Every picture is a lit card with a hard alpha cut, seen from
// both sides; units and buildings glow a little from inside ("glow") so they
// stand out bright against the duller meadow.

import * as THREE from 'three';

const loader = new THREE.TextureLoader();
const textures = new Map();
const materials = new Map();

export const Glow = 0.32;

export function texture(name, repeat = false) {
  const key = name + (repeat ? '#r' : '');
  let t = textures.get(key);
  if (t) return t;
  t = loader.load(`assets/paper/${name}.png`);
  t.colorSpace = THREE.SRGBColorSpace;
  t.anisotropy = 4;
  if (repeat) t.wrapS = t.wrapT = THREE.RepeatWrapping;
  textures.set(key, t);
  return t;
}

// one material per picture and kind (cards are shared by every copy)
export function cardMaterial(tex, { glow = false, blend = false, color = null, depthWrite = true } = {}) {
  const key = `${tex}|${glow}|${blend}|${color}`;
  let m = materials.get(key);
  if (m) return m;
  const map = texture(tex);
  m = new THREE.MeshLambertMaterial({
    map, side: THREE.DoubleSide,
    alphaTest: blend ? 0 : 0.5, transparent: blend, depthWrite: blend ? false : depthWrite,
  });
  if (color) { m.color.setRGB(color[0], color[1], color[2]); if (blend) m.opacity = color[3]; }
  if (glow) { m.emissive.setRGB(1, 1, 1); m.emissiveMap = map; m.emissiveIntensity = Glow; }
  materials.set(key, m);
  return m;
}

// shadows cut out like the pictures
const depthMaterials = new Map();
export function depthMaterial(tex) {
  let m = depthMaterials.get(tex);
  if (!m) {
    m = new THREE.MeshDepthMaterial({ depthPacking: THREE.RGBADepthPacking, map: texture(tex), alphaTest: 0.5, side: THREE.DoubleSide });
    depthMaterials.set(tex, m);
  }
  return m;
}

export const quad = new THREE.PlaneGeometry(1, 1);

// the flat quad lying on the ground (u along x, v north)
export const flatQuad = (() => {
  const g = new THREE.BufferGeometry();
  g.setAttribute('position', new THREE.Float32BufferAttribute([-0.5, 0, 0.5, -0.5, 0, -0.5, 0.5, 0, -0.5, 0.5, 0, 0.5], 3));
  g.setAttribute('uv', new THREE.Float32BufferAttribute([0, 0, 0, 1, 1, 1, 1, 0], 2));
  g.setAttribute('normal', new THREE.Float32BufferAttribute([0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0], 3));
  g.setIndex([0, 2, 1, 0, 3, 2]);
  return g;
})();

// Gives a card some thickness, like cardboard: copies of its outline stacked
// behind it, all in one plain colour (the stone of walls, gates and towers by
// default), so its rim shows that colour and not the picture's paper edge.
export const Thick = 0.08;
const edgeMaterials = new Map();
function edgeMaterial(tex, rgb, repeat) {
  const key = tex + '|' + rgb + '|' + repeat;
  let m = edgeMaterials.get(key);
  if (m) return m;
  m = new THREE.MeshLambertMaterial({ map: texture(tex, repeat), color: rgb, emissive: rgb, emissiveIntensity: Glow, side: THREE.DoubleSide, alphaTest: 0.5 });
  // only the outline of the picture: its alpha, not its colours
  m.onBeforeCompile = (sh) => {
    sh.fragmentShader = sh.fragmentShader.replace('#include <map_fragment>',
      'diffuseColor.a *= texture2D( map, vMapUv ).a;');
  };
  m.customProgramCacheKey = () => 'edge';
  edgeMaterials.set(key, m);
  return m;
}
export const StoneEdge = 0xa3a4a0;
export function thicken(mesh, { depth = Thick, rgb = StoneEdge, layers = 7, repeat = false } = {}) {
  const tex = mesh.userData.tex;
  if (!tex || mesh.userData.thick) return;
  mesh.userData.thick = true;
  const mat = edgeMaterial(tex, rgb, repeat);
  for (let k = 1; k <= layers; k++) {
    // the last layer is the picture again: a card seen from behind shows it too
    const l = new THREE.Mesh(mesh.geometry, k === layers ? mesh.material : mat);
    l.name = 'Edge';
    l.position.z = -depth * k / layers / (mesh.scale.z || 1);   // behind the picture
    l.receiveShadow = true;
    mesh.add(l);
  }
}

// Builds the object for a node tree. `glow`: light it up (units, buildings).
export function build(node, { glow = false } = {}) {
  const o = makeNode(node, glow);
  o.userData.teamCards = node.team || null;
  return o;
}

function makeNode(n, glow) {
  let o;
  if (n.mesh === 'PaperQuad' || n.mesh === 'FlatQuad') {
    const geo = n.mesh === 'FlatQuad' ? flatQuad : quad;
    const mat = cardMaterial(n.tex, { glow: glow && !n.blend, blend: !!n.blend, color: n.blend ? n.color : null });
    o = new THREE.Mesh(geo, mat);
    o.castShadow = !!n.shadow && !n.blend;
    o.receiveShadow = true;
    if (o.castShadow) o.customDepthMaterial = depthMaterial(n.tex);
    o.userData.tex = n.tex;
  } else o = new THREE.Object3D();
  o.name = n.n;
  if (n.p) o.position.fromArray(n.p);
  if (n.q) o.quaternion.fromArray(n.q);
  if (n.s) o.scale.fromArray(n.s);
  if (n.off) o.visible = false;
  if (n.face) o.userData.face = n.face;
  if (n.spin) o.userData.spin = n.spin;
  for (const k of n.k || []) o.add(makeNode(k, glow));
  return o;
}

// The picture plane faces the camera and leans back 22°, whichever way the
// thing it belongs to is turned (Unity's PaperFacing): call after turning `root`.
export const Facing = new THREE.Quaternion(-0.1908, 0, 0, 0.9816).normalize();
const pq = new THREE.Quaternion();
export function face(root) {
  root.updateMatrixWorld(true);
  root.traverse((o) => {
    if (!o.userData.face || !o.parent) return;
    o.parent.getWorldQuaternion(pq);
    o.quaternion.copy(pq.invert().multiply(Facing));
  });
}

// finds a node by its path from the root ("Paper/Body/EarL")
export function find(root, path) {
  let o = root;
  for (const part of path.split('/')) {
    if (!o) return null;
    o = o.children.find((c) => c.name === part) || null;
  }
  return o;
}

// shows the team's own pictures on the team-coloured cards
export function setTeam(root, team) {
  const cards = root.userData.teamCards;
  if (!cards) return;
  for (const [path, ally, enemy] of cards) {
    const m = find(root, path);
    if (!m || !m.isMesh) continue;
    const tex = team === 0 ? ally : enemy;
    const old = m.material;
    m.material = cardMaterial(tex, { glow: old.emissiveIntensity > 0 && old.emissiveMap != null });
    if (m.castShadow) m.customDepthMaterial = depthMaterial(tex);
    m.userData.tex = tex;
  }
}

// Many still cut-outs (the forest) merged into one mesh per picture: few draw calls.
export function mergeStatic(roots) {
  const groups = new Map();
  const tmp = new THREE.Group();
  for (const r of roots) tmp.add(r);
  tmp.updateMatrixWorld(true);
  tmp.traverse((o) => {
    if (!o.isMesh) return;
    const key = o.userData.tex + '|' + o.castShadow;
    let g = groups.get(key);
    if (!g) groups.set(key, g = { mat: o.material, depth: o.customDepthMaterial, shadow: o.castShadow, geos: [] });
    const geo = o.geometry.clone();
    geo.applyMatrix4(o.matrixWorld);
    g.geos.push(geo);
  });
  const out = new THREE.Group();
  for (const g of groups.values()) {
    const merged = mergeGeometries(g.geos);
    const m = new THREE.Mesh(merged, g.mat);
    m.castShadow = g.shadow;
    m.receiveShadow = true;
    if (g.depth) m.customDepthMaterial = g.depth;
    out.add(m);
  }
  return out;
}

function mergeGeometries(geos) {
  let nv = 0, ni = 0;
  for (const g of geos) { nv += g.attributes.position.count; ni += g.index.count; }
  const pos = new Float32Array(nv * 3), nor = new Float32Array(nv * 3), uv = new Float32Array(nv * 2);
  const idx = new Uint32Array(ni);
  let v = 0, i = 0;
  for (const g of geos) {
    pos.set(g.attributes.position.array, v * 3);
    nor.set(g.attributes.normal.array, v * 3);
    uv.set(g.attributes.uv.array, v * 2);
    const gi = g.index.array;
    for (let k = 0; k < gi.length; k++) idx[i + k] = gi[k] + v;
    v += g.attributes.position.count;
    i += gi.length;
  }
  const out = new THREE.BufferGeometry();
  out.setAttribute('position', new THREE.BufferAttribute(pos, 3));
  out.setAttribute('normal', new THREE.BufferAttribute(nor, 3));
  out.setAttribute('uv', new THREE.BufferAttribute(uv, 2));
  out.setIndex(new THREE.BufferAttribute(idx, 1));
  out.computeBoundingSphere();
  return out;
}
