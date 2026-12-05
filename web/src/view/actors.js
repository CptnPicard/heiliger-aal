// Units and buildings on screen: one paper puppet per thing in the game,
// made from its template, moved to where the game has it and animated the
// way each kind moves (hares hop, riders gallop, the knight loses limbs,
// catapults fling, monks raise the grenade, prophets pray).

import * as THREE from 'three';
import { build, find, setTeam, face, cardMaterial, quad } from './paper.js';
import { Units, Buildings } from '../content.js';
import { Grid, Cell } from '../sim/grid.js';

const D = Math.PI / 180;
const ease = { outCubic: (t) => 1 - (1 - t) ** 3 };

export class Actors {
  constructor(stage, scene, fx, sfx) {
    this.stage = stage;
    this.fx = fx;
    this.sfx = sfx;
    this.root = new THREE.Group();
    stage.scene.add(this.root);
    this.templates = {};
    for (const [name, t] of Object.entries(scene.templates)) this.templates[name] = t.root;
    this.objs = new Map();   // game id -> object
    this.dying = [];         // collapsing buildings, falling limbs
    this.flipFrom = new Map();
  }

  makeUnit(u) {
    const o = build(this.templates[u.def.template], { glow: true });
    setTeam(o, u.team);
    o.userData.kind = u.kind;
    o.userData.team = u.team;
    o.userData.paper = find(o, 'Paper');
    o.userData.body = find(o, 'Paper/Body');
    o.userData.phase = Math.random() * 10;
    o.userData.side = 1;
    o.userData.anims = [];
    const ud = o.userData, j = (p) => find(o, p);
    ud.joints = {
      earL: j('Paper/Body/EarL'), earR: j('Paper/Body/EarR'),
      horse: j('Paper/Body/HorseHead'),
      shield: j('Paper/Body/ShieldArm'), sword: j('Paper/Body/SwordArm'), legL: j('Paper/LegL'), legR: j('Paper/LegR'),
      throwArm: j('Paper/Body/ThrowArm'), grenade: j('Paper/Body/ThrowArm/Granate'),
      arm: j('Paper/Body/Arm'), rock: j('Paper/Body/Arm/Felsbrocken'),
      armL: j('Paper/Body/ArmL'), armR: j('Paper/Body/ArmR'), halo: j('Paper/Body/Halo'),
    };
    ud.wheels = o.userData.paper.children.filter((c) => c.name === 'Wheel');
    ud.rest = {};
    for (const [k, v] of Object.entries(ud.joints)) if (v) ud.rest[k] = v.rotation.z;
    ud.bodyBaseY = ud.body.position.y;
    ud.pupils = [];
    o.traverse((c) => { if (c.name === 'Pupil') ud.pupils.push({ o: c, x: 0, y: 0, vx: 0, vy: 0, bx: c.position.x, by: c.position.y }); });
    ud.last = null;
    this.root.add(o);
    return o;
  }

  makeBuilding(b) {
    const o = build(this.templates[b.def.template], { glow: true });
    setTeam(o, b.team);
    o.userData.visual = find(o, 'Visual');
    o.userData.flags = [];
    o.traverse((c) => { if (c.name === 'Flag') o.userData.flags.push(c); if (c.userData.spin) o.userData.spinner = c; });
    o.userData.chimney = find(o, 'Visual/Paper/ChimneyTop');
    if (b.def.kind === 'Gate') {
      o.userData.wings = [];
      o.traverse((c) => { if (c.name === 'WingL' || c.name === 'WingR') o.userData.wings.push(c); });
      o.userData.open = 0;
    }
    if (b.deposit) addVeinGold(o);
    o.position.set(b.x, 0, -b.z);
    // doors face the road (walls and gates line up by themselves)
    if (b.def.kind !== 'Wall' && b.def.kind !== 'Gate') {
      const [dx, dz] = Math.abs(b.z) > 3 ? [0, -Math.sign(b.z)] : [-Math.sign(b.x || 1), 0];
      o.rotation.y = -Math.atan2(dx, dz);
    }
    face(o);
    this.root.add(o);
    return o;
  }

  // ------------------------------------------------------------------ per frame
  sync(sim, dt, time, between = 1) {
    this.between = between;
    const seen = new Set();
    for (const u of sim.units) {
      if (u.dead) continue;
      seen.add(u.id);
      let o = this.objs.get(u.id);
      if (!o) { o = this.makeUnit(u); this.objs.set(u.id, o); o.position.set(u.x, 0, -u.z); }
      if (o.userData.team !== u.team) { setTeam(o, u.team); o.userData.team = u.team; }
      this.animateUnit(o, u, dt, time);
    }
    let wallsChanged = false;
    for (const b of sim.buildings) {
      seen.add(b.id);
      let o = this.objs.get(b.id);
      if (!o) { o = this.makeBuilding(b); this.objs.set(b.id, o); wallsChanged = true; }
      this.animateBuilding(o, b, sim, dt, time);
    }
    for (const c of sim.castles) seen.add(c.id);
    for (const [id, o] of this.objs)
      if (!seen.has(id)) {
        this.objs.delete(id);
        if (o.userData.visual && o.userData.collapse) this.dying.push({ o, t: 0, kind: 'collapse', p0: o.userData.visual.position.clone(), r: (Math.random() - 0.5) * 16 * D });
        else this.root.remove(o);
        if (o.userData.visual) wallsChanged = true;
      }
    if (wallsChanged || sim.grid.version !== this.gridVersion) {
      this.gridVersion = sim.grid.version;
      for (const b of sim.buildings) {
        const k = b.def.kind;
        if (k === 'Wall' || k === 'Gate') joinWall(this.objs.get(b.id), b, sim.grid);
      }
    }
    this.updateDying(dt);
  }

  // the game says what happened (attacks, wounds, buildings done or gone)
  onEvent(e, sim) {
    const o = this.objs.get(e.id);
    switch (e.t) {
      case 'anim': if (o) this.startAnim(o, e, sim); break;
      case 'limb': if (o) this.loseLimb(o, e.stage); break;
      case 'hit': if (o) o.userData.punch = 0; break;
      case 'done': if (o) o.userData.pop = 0; break;
      case 'spawn': { const b = this.objs.get(e.from); if (b) b.userData.pop = 0; break; }
      case 'gone': if (o) o.userData.collapse = e.collapse; break;
      case 'die': if (o && o.userData.kind === 'BlackKnight') { this.loseLimb(o, 3, true); } break;
    }
  }

  // ------------------------------------------------------------------ units
  animateUnit(o, u, dt, time) {
    const ud = o.userData;
    const px = o.position.x, pz = o.position.z;
    const k = this.between;
    o.position.set(u.px === undefined ? u.x : u.px + (u.x - u.px) * k, 0, -(u.pz === undefined ? u.z : u.pz + (u.z - u.pz) * k));
    // speed, smoothed: steps and frames don't line up exactly
    const v0 = dt > 0 ? Math.hypot(o.position.x - px, o.position.z - pz) / dt : 0;
    ud.v = ud.v === undefined ? v0 : ud.v + (Math.min(v0, 2 * u.speed + 1) - ud.v) * (1 - Math.exp(-12 * dt));
    const v = dt > 0 ? ud.v : 0;
    const speedN = Math.min(1, v / Math.max(0.5, u.speed));
    // the picture looks where the unit goes
    const fx = Math.cos(u.yaw);
    if (fx > 0.3) ud.side = 1; else if (fx < -0.3) ud.side = -1;
    const s = ud.paper.scale;
    if (Math.sign(s.x) !== ud.side) s.x = Math.abs(s.x) * ud.side;

    const body = ud.body, J = ud.joints;
    let anims = ud.anims;
    for (const a of anims) { a.t += dt; a.f(Math.min(1, a.t / a.d)); }
    ud.anims = anims = anims.filter((a) => a.t < a.d);
    const busy = anims.some((a) => a.hold);
    if (!busy) switch (u.kind) {
      case 'Rabbit': {
        ud.phase += dt * lerp(1.1, 3.4, speedN);
        const hop = Math.max(0, Math.sin(ud.phase * 2 * Math.PI));
        body.position.set(0, ud.bodyBaseY + hop * lerp(0.06, 0.32, speedN), 0);
        body.rotation.set(0, 0, hop * 12 * speedN * D);
        const sway = Math.sin(time * 3 + ud.phase) * 6;
        if (J.earL) J.earL.rotation.z = (8 + hop * 25 + sway) * D;
        if (J.earR) J.earR.rotation.z = (-4 + hop * 18 - sway) * D;
        break;
      }
      case 'Rider': {
        ud.phase += dt * lerp(0.9, 3.1, speedN);
        const gallop = Math.abs(Math.sin(ud.phase * Math.PI));
        body.position.set(0, ud.bodyBaseY + gallop * lerp(0.04, 0.3, speedN), 0);
        body.rotation.set(0, 0, -Math.sin(ud.phase * Math.PI * 2) * 9 * speedN * D);
        if (J.horse) J.horse.rotation.z = Math.sin(ud.phase * Math.PI * 2 + 0.8) * 14 * speedN * D;
        const hop = Math.floor(ud.phase);
        if (hop !== ud.lastHop) {
          ud.lastHop = hop;
          if (speedN > 0.3 && Math.random() < 0.45) this.sfx.playAt('clop', u.x, u.z, 0.32);
          if (speedN > 0.3 && Math.random() < 0.04) this.fx.say(o, pick(u.def.rideLines), u.team);
        }
        break;
      }
      case 'Catapult': {
        ud.phase += dt * speedN * 1.5;
        body.position.set(0, ud.bodyBaseY + Math.abs(Math.sin(ud.phase * Math.PI * 2)) * 0.03 * speedN, 0);
        body.rotation.set(0, 0, Math.sin(ud.phase * Math.PI * 2) * 1.5 * speedN * D);
        for (const w of ud.wheels) w.rotation.z = -ud.phase * 2 * Math.PI;
        break;
      }
      case 'BlackKnight':
        if (ud.legless) {
          ud.phase += dt * 2.4;
          const hop = Math.abs(Math.sin(ud.phase * Math.PI));
          body.position.set(0, ud.bodyBaseY + hop * 0.35 * Math.max(speedN, 0.3), 0);
          body.rotation.set(0, 0, Math.sin(ud.phase * Math.PI) * 6 * D);
          break;
        }
        walk(ud, body, dt, time, speedN);
        {
          const swing = Math.sin(ud.phase * 2 * Math.PI) * 28 * speedN * D;
          if (J.legL && J.legL.parent === ud.paper) J.legL.rotation.z = swing;
          if (J.legR && J.legR.parent === ud.paper) J.legR.rotation.z = -swing;
        }
        break;
      default:
        walk(ud, body, dt, time, speedN);
    }
    // hit: a little punch
    if (ud.punch !== undefined) {
      ud.punch += dt;
      const k = Math.min(1, ud.punch / 0.14);
      body.scale.setScalar(1 + 0.16 * Math.sin(ease.outCubic(k) * Math.PI));
      if (k >= 1) { body.scale.setScalar(1); ud.punch = undefined; }
    }
    if (u.kind === 'Prophet' && J.halo && ud.praying) J.halo.scale.setScalar(1.3 + 0.2 * Math.sin(time * 10));
    googly(ud, o, dt);
  }

  startAnim(o, e, sim) {
    const ud = o.userData, J = ud.joints, body = ud.body;
    const add = (d, f, hold = false) => ud.anims.push({ t: 0, d, f, hold });
    switch (e.a) {
      case 'lunge':
        add(0.2, (k) => { body.position.x = Math.sin(k * Math.PI) * 0.08; });
        break;
      case 'leap':
        add(0.24, (k) => body.position.set(Math.sin(k * Math.PI) * 0.55, ud.bodyBaseY + Math.sin(k * Math.PI) * 0.7, 0), true);
        break;
      case 'raise':
        if (J.throwArm) { const r0 = J.throwArm.rotation.z; add(0.3, (k) => { J.throwArm.rotation.z = lerp(r0, 160 * D, ease.outCubic(k)); }); }
        break;
      case 'throw':
        if (J.throwArm) add(0.12, (k) => { J.throwArm.rotation.z = lerp(160 * D, -30 * D, k); });
        if (J.grenade) J.grenade.visible = false;
        break;
      case 'rest':
        if (J.throwArm) add(0.3, (k) => { J.throwArm.rotation.z = lerp(-30 * D, ud.rest.throwArm, ease.outCubic(k)); if (k >= 1 && J.grenade) J.grenade.visible = true; });
        break;
      case 'fling':
        if (J.arm) {
          add(0.14, (k) => { J.arm.rotation.z = -lerp(-15, 105, k * k) * D; });
          ud.anims.push({ t: -0.39, d: 1.2, f: (k) => { if (k > 0) J.arm.rotation.z = -lerp(105, -15, ease.outCubic(k)) * D; if (k >= 1 && J.rock) J.rock.visible = true; } });
        }
        if (J.rock) setTimeout(() => { J.rock.visible = false; }, 140);
        break;
      case 'pray': {
        ud.praying = true;
        const target = sim.units.find((x) => x.id === e.target) || sim.buildings.find((x) => x.id === e.target);
        add(e.s, (k) => {
          const a = Math.min(1, k * e.s / 0.25);
          if (J.armL) J.armL.rotation.z = -150 * a * D;
          if (J.armR) J.armR.rotation.z = 150 * a * D;
        });
        if (target) this.fx.beam(o, target, e.s);
        break;
      }
      case 'amen':
        ud.praying = false;
        if (J.armL) J.armL.rotation.z = 0;
        if (J.armR) J.armR.rotation.z = 0;
        if (J.halo) J.halo.scale.setScalar(1);
        break;
    }
  }

  // Schwarzer Ritter: shield arm, sword arm, then both legs fall off
  loseLimb(o, stage, all = false) {
    const J = o.userData.joints;
    const parts = stage === 1 ? [J.shield] : stage === 2 ? [J.sword] : [J.legL, J.legR];
    if (all) parts.push(J.shield, J.sword);
    if (stage === 3 && !all) { o.userData.legless = true; o.userData.bodyBaseY -= 0.5; }
    for (const p of parts) {
      if (!p || p.userData.dropped) continue;
      p.userData.dropped = true;
      // keep it where it is, in the world
      p.updateWorldMatrix(true, false);
      const m = p.matrixWorld.clone();
      this.root.attach(p);
      p.matrix.copy(m);
      const p0 = p.position.clone();
      const p1 = new THREE.Vector3(p0.x + (Math.random() - 0.5) * 1.6, 0.15, p0.z + (Math.random() - 0.5) * 1.6);
      this.dying.push({ o: p, t: 0, kind: 'limb', p0, p1, r0: p.rotation.z, r1: (Math.random() - 0.5) * 120 * D, s0: p.scale.clone() });
    }
  }

  updateDying(dt) {
    for (const d of this.dying) {
      d.t += dt;
      if (d.kind === 'limb') {
        const k = Math.min(1, d.t / 0.35);
        d.o.position.lerpVectors(d.p0, d.p1, k);
        d.o.position.y += Math.sin(k * Math.PI) * 0.4;
        d.o.rotation.z = lerp(d.r0, d.r1, k);
        d.o.rotation.x = -80 * D * k;
        if (d.t > 6.35) { const f = Math.max(0, 1 - (d.t - 6.35) / 0.5); d.o.scale.copy(d.s0).multiplyScalar(f); }
        if (d.t > 6.9) d.done = true;
      } else {
        const v = d.o.userData.visual;
        const k = Math.min(1, d.t / 0.9);
        v.position.set(d.p0.x, d.p0.y - 3.2 * k * k, d.p0.z);
        v.rotation.set(d.r * k * k, 0, d.r * 0.6 * k * k);
        if (d.t > 0.9) d.done = true;
      }
      if (d.done) d.o.parent?.remove(d.o);
    }
    this.dying = this.dying.filter((d) => !d.done);
  }

  // ------------------------------------------------------------------ buildings
  animateBuilding(o, b, sim, dt, time) {
    // a mine on a vein: its gold crystals twinkle while there is gold left
    if (o.userData.veinGold) {
      const left = b.deposit && b.deposit.amount > 0;
      o.userData.veinGold.forEach((c, i) => {
        c.visible = left;
        const k = 1 + 0.07 * Math.max(0, Math.sin(time * 3.1 + i * 1.7)) ** 6;
        c.scale.set(c.userData.base[0] * k, c.userData.base[1] * k, 1);
      });
    }
    const ud = o.userData, v = ud.visual;
    if (b.building) {
      const k = lerp(0.12, 0.95, b.progress), w = lerp(0.8, 0.97, b.progress);
      v.scale.set(w, k, w);
    } else if (ud.pop !== undefined) {
      ud.pop += dt;
      const k = Math.min(1, ud.pop / 0.25), s = Math.sin(k * Math.PI);
      v.scale.set(1 + 0.05 * s, 1 - 0.06 * s, 1 + 0.05 * s);
      if (k >= 1) ud.pop = undefined;
    } else if (ud.punch !== undefined) {
      ud.punch += dt;
      const k = Math.min(1, ud.punch / 0.14), s = 1 + 0.04 * Math.sin(ease.outCubic(k) * Math.PI);
      v.scale.setScalar(s);
      if (k >= 1) { ud.punch = undefined; v.scale.setScalar(1); }
    } else v.scale.setScalar(1);
    ud.flags.forEach((f, i) => {
      const w = Math.sin(time * 2.6 + i * 1.7 + b.x);
      f.rotation.set(0, -w * 14 * D, w * 3 * D, 'YXZ');
    });
    if (ud.spinner) {
      const [deg, amp, speed] = ud.spinner.userData.spin;
      ud.spinner.userData.base ??= ud.spinner.position.y;
      ud.spinner.rotation.z += deg * D * dt;
      ud.spinner.position.y = ud.spinner.userData.base + Math.sin(time * speed) * amp;
    }
    // smoke and fire as it gets hurt; chimneys always smoke a little
    const f = b.hp / b.max;
    this.fx.smoulder(o, b, f, ud.chimney, dt);
    if (ud.wings) {
      let friend = false;
      for (const u of sim.units) if (u.team === b.team && Math.hypot(u.x - b.x, u.z - b.z) < 3.2) { friend = true; break; }
      ud.open = moveTowards(ud.open, friend && !b.building ? 1 : 0, dt * 3);
      const s = lerp(1, 0.15, smooth(ud.open));
      for (const w of ud.wings) w.scale.x = s;
    }
  }
}

function walk(ud, body, dt, time, speedN) {
  ud.phase += dt * lerp(1.2, 3, speedN);
  const s = Math.sin(ud.phase * 2 * Math.PI);
  body.position.set(0, ud.bodyBaseY + Math.abs(s) * 0.08 * speedN + Math.sin(time * 2.6 + ud.phase) * 0.012, 0);
  body.rotation.set(-5 * speedN * D, 0, s * 5 * speedN * D, 'YXZ');
}

// Googly eyes: each pupil hangs in its eye like a marble, droops, swings
// against the movement and rattles when hit.
function googly(ud, o, dt) {
  if (!ud.pupils.length || dt <= 0) return;
  const p = o.position;
  const vx = ud.last ? (p.x - ud.last.x) / dt : 0, vy = 0;
  const ax = ud.lastV !== undefined ? Math.max(-120, Math.min(120, (vx - ud.lastV) / dt)) : 0;
  ud.last = p.clone(); ud.lastV = vx;
  const side = ud.side;
  if (ud.punch !== undefined && ud.punch < dt * 1.5)
    for (const e of ud.pupils) { e.vx += (Math.random() - 0.5) * 10; e.vy += (Math.random() - 0.5) * 10; }
  for (const e of ud.pupils) {
    const tx = Math.max(-1, Math.min(1, -ax * 0.05 * side)) * 0.24, ty = -0.55 * 0.24 / 0.55 * Math.min(1, 1);
    e.vx += (tx - e.x) * 70 * dt; e.vy += (ty - e.y) * 70 * dt;
    const damp = Math.exp(-7 * dt);
    e.vx *= damp; e.vy *= damp;
    e.x += e.vx * dt; e.y += e.vy * dt;
    const l = Math.hypot(e.x, e.y);
    if (l > 0.24) { e.x *= 0.24 / l; e.y *= 0.24 / l; }
    e.o.position.x = e.bx + e.x;
    e.o.position.y = e.by + 0.2 + e.y; // the rest position hangs 0.2 low already
  }
  void vy;
}

// ------------------------------------------------------------------ gold mines
// A Goldmine on a gold vein: big gold crystals break out of its hill on both
// sides of the entrance and over it, so one sees from afar that it is special.
const VeinGold = [ // x, y (m in the picture plane), size, tilt (degrees)
  [-1.95, 0.25, 1.25, 24], [-1.45, 0.75, 1.0, 12], [-2.25, 0.15, 0.8, 40],
  [1.55, 0.7, 1.1, -14], [2.05, 0.2, 1.3, -28], [1.2, 0.2, 0.75, -4],
  [-0.8, 1.8, 0.85, 18], [0.9, 1.75, 0.95, -20], [0.05, 1.95, 0.75, 4],
];
function addVeinGold(o) {
  const paper = find(o, 'Visual/Paper');
  if (!paper) return;
  const mat = cardMaterial('Goldkristall', { glow: true });
  o.userData.veinGold = VeinGold.map(([x, y, size, tilt]) => {
    const c = new THREE.Mesh(quad, mat);
    const w = 0.4 * size, h = 0.7 * size;
    c.userData.base = [w, h];
    c.scale.set(w, h, 1);
    c.rotation.z = tilt * D;
    // the card's foot sits at (x, y); a little in front of the hill picture
    c.position.set(x - Math.sin(-tilt * D) * h / 2, y + Math.cos(tilt * D) * h / 2, -0.12);
    paper.add(c);
    return c;
  });
}

// ------------------------------------------------------------------ walls
// A wall square joins its neighbours: strips across the screen, a zigzag of
// folds into it, a little flat tower where the wall turns, branches or ends.
// Gates show the arch that fits the wall's direction.
const Dirs = [[1, 0], [0, 1], [-1, 0], [0, -1]];
const FoldX = 0.9, GateWidth = 2.92 * 1.04, PostFoot = -0.12, TowerFoot = 0.28, Gap = 0.1;
const LeanBack = 2.1 * Math.tan(22 * D);

// (always a real boolean: three.js only hides an object whose visible is exactly false)
const joins = (me, n) => !!n && n !== me && n.team === me.team && ['Wall', 'Gate', 'Tower'].includes(n.def.kind);
function hasPost(g, b, cx, cz) {
  const j = Dirs.map(([dx, dz]) => joins(b, g.at(cx + dx, cz + dz)));
  const straight = (j[0] && j[2] && !j[1] && !j[3]) || (j[1] && j[3] && !j[0] && !j[2]);
  return !straight;
}
const crease = (k) => ((k & 1) === 0 ? -FoldX : FoldX);
const inRun = (me, n) => joins(me, n) && n.def.kind !== 'Tower';
function firstPoint(g, me, cx, cz) {
  let z0 = cz;
  while (inRun(me, g.at(cx, z0 - 1))) z0--;
  let next = 0, prevGate = false;
  for (let z = z0; ; z++) {
    const b = z === cz ? me : g.at(cx, z);
    const gate = b && b.def.kind === 'Gate';
    const first = gate && prevGate ? next - 1 : next;
    if (z >= cz) return first;
    next = first + (gate ? 2 : 1);
    prevGate = gate;
  }
}
function end(g, b, cx, cz, north) {
  switch (b.def.kind) {
    case 'Gate': { const k = firstPoint(g, b, cx, cz) + (north ? 1 : 0); return [crease(k), (north ? 0.5 : -0.5) * Cell]; }
    case 'Tower': return [0, north ? TowerFoot + LeanBack + Gap : TowerFoot - Gap];
    default:
      if (hasPost(g, b, cx, cz)) return [0, north ? PostFoot + LeanBack + Gap : PostFoot - Gap];
      return [crease(firstPoint(g, b, cx, cz)), 0];
  }
}
// stands the fold upright from a to b (game coordinates, from the square's middle)
function placeFold(parent, a, b, width) {
  const fold = parent && parent.children.find((c) => c.name === 'Fold');
  if (!fold || !fold.children.length) return;
  const ax = b[0] - a[0], az = b[1] - a[1];
  let fx = az, fz = -ax; // perpendicular (Unity: Cross(up, along))
  const l = Math.hypot(fx, fz) || 1; fx /= l; fz /= l;
  if (fz > 0) { fx = -fx; fz = -fz; }
  fold.position.set((a[0] + b[0]) / 2, 0, -(a[1] + b[1]) / 2);
  // LookRotation(-face): the fold's +z (game) points along -face
  const yaw = Math.atan2(-fx, -fz);
  fold.rotation.set(0, -yaw, 0);
  const len = Math.hypot(ax, az);
  if (width > 0) { fold.scale.set(len / width, 1, 1); return; }
  const card = fold.children[0];
  card.scale.x = len;
}

export function joinWall(o, b, g) {
  if (!o || b.dead) return;
  const [cx, cz] = Grid.cellOf(b.x, b.z);
  if (g.at(cx, cz) !== b) return;
  const v = o.userData.visual;
  const across = find(v, 'Across'), along = find(v, 'Along');
  if (across && along) {
    const alongZ = joins(b, g.at(cx, cz + 1)) || joins(b, g.at(cx, cz - 1));
    const alongX = joins(b, g.at(cx + 1, cz)) || joins(b, g.at(cx - 1, cz));
    const ns = alongZ && !alongX;
    across.visible = !ns;
    along.visible = ns;
    if (ns) {
      const k = firstPoint(g, b, cx, cz);
      placeFold(along, [crease(k), -0.5 * Cell], [crease(k + 1), 0.5 * Cell], GateWidth);
    }
  }
  const post = find(v, 'Post');
  if (post) post.visible = hasPost(g, b, cx, cz);
  for (let i = 0; i < 4; i++) {
    const arm = find(v, 'Arm' + i);
    if (!arm) continue;
    const n = g.at(cx + Dirs[i][0], cz + Dirs[i][1]);
    const join = joins(b, n) && (i < 2 || n.def.kind !== 'Wall');
    arm.visible = !!join;
    if (!join) continue;
    if (i % 2 === 0) { arm.scale.set(n.def.kind === 'Gate' ? 0.5 : 1, 1, 1); continue; }
    arm.scale.set(1, 1, 1);
    const dz = i === 1 ? Cell : -Cell;
    const from = end(g, b, cx, cz, i === 1);
    const to = end(g, n, cx + Dirs[i][0], cz + Dirs[i][1], i === 3);
    placeFold(arm, from, [to[0], to[1] + dz], 0);
  }
}

const lerp = (a, b, t) => a + (b - a) * t;
const smooth = (t) => t * t * (3 - 2 * t);
const moveTowards = (a, b, d) => (Math.abs(b - a) <= d ? b : a + Math.sign(b - a) * d);
const pick = (a) => a[Math.floor(Math.random() * a.length)];
export { Units, Buildings };
