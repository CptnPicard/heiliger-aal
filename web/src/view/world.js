// The still world: the engraved meadow, the winding road, the sand of both
// Sammelplätze, the forest round the field, rocks, drifting cloud shadows,
// the two castles and the gold veins.

import * as THREE from 'three';
import { build, cardMaterial, mergeStatic, texture, setTeam, find } from './paper.js';

export class World {
  constructor(stage, scene) {
    this.root = new THREE.Group();
    stage.scene.add(this.root);

    for (const n of scene.world.k) {
      if (n.n === 'Ground') this.root.add(ground(n));
      else if (n.n === 'Road') this.root.add(road(scene.roadMesh, n));
      else if (n.n === 'Sammelplatz') this.root.add(build(n));
      else if (n.n === 'Forest') this.root.add(mergeStatic(n.k.map((t) => build(t))));
    }
    const rocks = scene.world.k.filter((n) => n.n === 'Stein').map((n) => build(n));
    this.root.add(mergeStatic(rocks));

    this.clouds = build(scene.clouds);
    this.clouds.traverse((o) => { if (o.isMesh) o.renderOrder = 1; });
    this.root.add(this.clouds);

    // castles: index = team
    this.castles = scene.castles.map((n, team) => {
      const o = build(n, { glow: true });
      setTeam(o, team);
      this.root.add(o);
      o.userData.keep = find(o, 'Visual');
      o.userData.flags = [];
      o.traverse((c) => { if (c.name === 'Flag') o.userData.flags.push(c); });
      return o;
    });

    // gold veins, matched to the game's by position
    this.deposits = scene.deposits.map((d) => {
      const o = build(d.root, { glow: true });
      this.root.add(o);
      o.userData.shards = [];
      o.traverse((c) => { if (c.userData.tex === 'Goldkristall') o.userData.shards.push(c); });
      o.userData.shardScale = o.userData.shards.map((s) => s.scale.clone());
      return o;
    });
  }

  // the vein object nearest to a game position
  depositAt(x, z) {
    let best = null, bestD = Infinity;
    for (const o of this.deposits) {
      const d = (o.position.x - x) ** 2 + (-o.position.z - z) ** 2;
      if (d < bestD) { bestD = d; best = o; }
    }
    return best;
  }

  update(dt, time, sim) {
    // a vein with a mine on it is hidden under the mine (the mine has its own gold)
    if (sim) for (const d of sim.deposits) { const o = this.depositAt(d.x, d.z); if (o) o.visible = !d.mine; }
    // clouds drift and wrap round
    for (const c of this.clouds.children) {
      c.position.x += 1.4 * dt;
      c.position.z -= 0.35 * dt;
      if (c.position.x > 70) c.position.x -= 140;
      if (c.position.z < -35) c.position.z += 70;
    }
    for (const o of this.castles)
      o.userData.flags.forEach((f, i) => {
        const w = Math.sin(time * 2.4 + i * 1.3);
        f.rotation.set(0, -w * 14 * Math.PI / 180, w * 3 * Math.PI / 180, 'YXZ');
      });
  }
}

function ground(n) {
  const tex = texture(n.tex, true);
  tex.repeat.set(n.tile[0], n.tile[1]);
  const mat = new THREE.MeshLambertMaterial({ map: tex });
  const m = new THREE.Mesh(new THREE.PlaneGeometry(n.s[0], n.s[2]), mat);
  m.rotation.x = -Math.PI / 2;
  m.receiveShadow = true;
  return m;
}

function road(mesh, n) {
  const g = new THREE.BufferGeometry();
  g.setAttribute('position', new THREE.Float32BufferAttribute(mesh.pos, 3));
  g.setAttribute('uv', new THREE.Float32BufferAttribute(mesh.uv, 2));
  // the mirror turned the triangles over: wind them back
  const idx = mesh.index.slice();
  for (let i = 0; i < idx.length; i += 3) { const t = idx[i + 1]; idx[i + 1] = idx[i + 2]; idx[i + 2] = t; }
  g.setIndex(idx);
  g.computeVertexNormals();
  const tex = texture(n.tex, true);
  tex.wrapT = THREE.ClampToEdgeWrapping;
  const mat = new THREE.MeshLambertMaterial({ map: tex, alphaTest: 0.5, side: THREE.DoubleSide });
  const m = new THREE.Mesh(g, mat);
  m.receiveShadow = true;
  return m;
}

export { cardMaterial };
