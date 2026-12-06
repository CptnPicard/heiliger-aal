// The army of each side, on one of two orders (the player's toggles
// "Sammeln" and "Angriff!"; the bot decides for itself):
//   gather: every unit takes its place in a formation on the Sammelplatz in
//     front of its Haupthaus, faces the enemy and defends the spot. Knights
//     and riders in front, hares and prophets in the middle, monks and
//     catapults at the back. Formations: spearhead (a wedge), rows, chaos.
//   attack: first the army clears its own half (everybody goes for the
//     nearest intruder, at full speed), then it sets off on the enemy
//     Haupthaus together, at the pace of the slowest.
// New units join whatever their side is doing. Units once sent off stay on
// the attack when the order goes back to gather: only those still at home
// (and new ones) gather.
// The player can also lead units by hand (RTS style: select, right click):
// those are `manual` and the army leaves them alone until the next
// Sammeln/Angriff, which takes everybody back.

import { opponent } from '../content.js';
import { Grid, RallyNear, RallyFar, RallyHalf } from './grid.js';
import { dist } from './units.js';

export const Formations = ['spearhead', 'rows', 'chaos'];

export class Army {
  constructor(sim) {
    this.sim = sim;
    this.stance = ['gather', 'gather'];
    this.formation = ['rows', 'rows'];
    this.pace = [Infinity, Infinity];
    this.order = new Map(); // unit -> when it joined
    this.joined = 0;
    this.tick = 0;
    this.spacing = 2.6; this.columns = 7; this.rowGap = 2.2;
  }

  setFormation(t, f) {
    if (this.formation[t] === f) return;
    this.formation[t] = f;
    if (this.stance[t] === 'gather') this.muster(t, false);
  }

  set(t, s) {
    // everybody led by hand comes back to the army
    const back = this.sim.units.filter((u) => u.team === t && u.manual && !u.dead);
    for (const u of back) u.manual = false;
    if (this.stance[t] === s) {
      if (s === 'attack') for (const u of back) u.march();
      else this.muster(t, false);
      return;
    }
    this.stance[t] = s;
    if (s === 'attack') {
      for (const u of this.sim.units) if (u.team === t && !u.dead) u.march();
      this.advance(t);
    } else this.muster(t, true);
  }

  // a new unit, just out of its building
  enlist(u) {
    this.order.set(u, this.joined++);
    if (this.stance[u.team] === 'attack') u.march();
    else this.muster(u.team, false);
  }

  forget(u) { this.order.delete(u); }

  update(dt) {
    this.tick -= dt;
    if (this.tick > 0) return;
    this.tick = 0.4;
    for (let t = 0; t < 2; t++) {
      if (this.stance[t] === 'gather') { this.muster(t, false); this.updatePace(t); }
      else this.advance(t);
    }
  }

  // attack: clear our own half first, then on to the enemy Haupthaus
  advance(t) {
    const foe = opponent(t);
    const units = this.sim.units;
    const intruders = units.filter((u) => u.team === foe && !u.dead && Grid.inHalf(t, Grid.cellOf(u.x, u.z)[0]));
    if (!intruders.length) {
      const castle = this.sim.castles[foe];
      if (castle)
        for (const u of units)
          if (u.team === t && u.marching && !u.dead && u.order === 'attackMove'
              && dist(u.orderPoint[0], u.orderPoint[1], castle.x, castle.z) > 1) u.march();
      this.updatePace(t);
      return;
    }
    this.pace[t] = Infinity; // to the rescue at full speed
    for (const u of units) {
      if (u.team !== t || u.dead || !u.marching || u.target || u.order === 'attack') continue;
      let near = null, best = Infinity;
      for (const e of intruders) {
        const d = (e.x - u.x) ** 2 + (e.z - u.z) ** 2;
        if (d < best) { best = d; near = e; }
      }
      if (u.order !== 'attackMove' || dist(u.orderPoint[0], u.orderPoint[1], near.x, near.z) > 2) u.hunt(near.x, near.z);
    }
  }

  updatePace(t) {
    let slowest = Infinity;
    for (const u of this.sim.units) if (u.team === t && u.marching && !u.dead) slowest = Math.min(slowest, u.speed);
    this.pace[t] = slowest;
  }

  joinedAt(u) { return this.order.has(u) ? this.order.get(u) : 1e9; }

  // sends everyone to their place on the Sammelplatz; `recall`: also those
  // out fighting (the order has just changed)
  muster(t, recall) {
    const castle = this.sim.castles[t];
    if (!castle) return;
    const ranks = this.sim.units.filter((u) => u.team === t && !u.dead && !u.marching && !u.manual && !u.defending);
    ranks.sort((a, b) => (a.def.rank - b.def.rank) || (this.joinedAt(a) - this.joinedAt(b)));
    const ahead = Grid.ahead(castle.x);
    const f = this.formation[t];
    const slots = this.layout(f, ranks);
    for (let k = 0; k < ranks.length; k++) {
      const u = ranks[k];
      const sx = castle.x + ahead * slots[k][0], sz = castle.z + slots[k][1];
      if (u.order === 'move' && dist(u.orderPoint[0], u.orderPoint[1], sx, sz) < 0.6) continue; // on its way
      const there = dist(u.x, u.z, sx, sz) < 1.2;
      const free = u.order === 'idle' && !u.target;
      if (recall || (free && !there) || u.order === 'attackMove' || u.order === 'move') u.rally(sx, sz);
      else if (free && there && u.speedNow < 0.25) {
        if (f === 'chaos') {
          const a = (noise(this.joinedAt(u), 3) - 0.5) * 220 * Math.PI / 180;
          u.faceTo(Math.cos(a) * ahead, Math.sin(a));
        } else u.faceTo(ahead, 0);
      }
    }
  }

  // ------------------------------------------------------------------ by hand
  // the player's own units among `ids`; they now follow only the player
  take(t, ids) {
    const want = new Set(ids);
    const units = this.sim.units.filter((u) => u.team === t && !u.dead && want.has(u.id));
    for (const u of units) { u.manual = true; u.marching = false; }
    return units;
  }

  // walk there, in formation `f`, facing the way they go
  moveGroup(t, ids, x, z, f) {
    const units = this.take(t, ids);
    if (!units.length) return;
    const [cx, cz] = centre(units);
    let dx = x - cx, dz = z - cz, l = Math.hypot(dx, dz);
    if (l < 1) { dx = -Math.sign(this.sim.castles[t].x) || 1; dz = 0; l = 1; }
    this.formUp(units, f || this.formation[t], x, z, dx / l, dz / l);
  }

  // stand in formation `f` where they are, facing the enemy
  formGroup(t, ids, f) {
    const units = this.take(t, ids);
    if (!units.length) return;
    const [cx, cz] = centre(units);
    this.formUp(units, f, cx, cz, Grid.ahead(this.sim.castles[t].x), 0);
  }

  // all of them at one enemy (unit, building or Haupthaus)
  attackWith(t, ids, targetId) {
    const target = this.sim.all.find((h) => h.id === targetId && !h.dead && h.team !== t);
    if (!target) return;
    for (const u of this.take(t, ids)) u.commandAttack(target);
  }

  formUp(units, f, x, z, dx, dz) {
    const ranks = [...units].sort((a, b) => (a.def.rank - b.def.rank) || (this.joinedAt(a) - this.joinedAt(b)));
    let slots;
    if (f === 'chaos') {
      const r = 1.4 * Math.sqrt(ranks.length) + 0.8;
      slots = ranks.map((u) => [(noise(this.joinedAt(u), 1) - 0.5) * 2 * r, (noise(this.joinedAt(u), 2) - 0.5) * 2 * r]);
    } else slots = this.layout(f, ranks);
    // around the middle of the formation
    const ma = slots.reduce((s, p) => s + p[0], 0) / slots.length, ms = slots.reduce((s, p) => s + p[1], 0) / slots.length;
    ranks.forEach((u, k) => {
      const a = slots[k][0] - ma, s = slots[k][1] - ms;
      u.commandMove(x + dx * a - dz * s, z + dz * a + dx * s);
    });
  }

  // each unit's place, in the order of `ranks` (front to back):
  // [how far in front of the castle, to the side]
  layout(f, ranks) {
    const n = ranks.length;
    const mid = (RallyNear + RallyFar) * 0.5, depth = RallyFar - RallyNear - 2;
    if (f === 'chaos') {
      return ranks.map((u) => {
        const id = this.joinedAt(u);
        return [mid + (noise(id, 1) - 0.5) * depth, (noise(id, 2) - 0.5) * (2 * RallyHalf - 2.5)];
      });
    }
    const rowOf = new Array(n), colOf = new Array(n), rowSize = [];
    if (f === 'spearhead') {
      for (let k = 0; k < n; k++) {
        if (!rowSize.length || rowSize[rowSize.length - 1] === rowSize.length) rowSize.push(0);
        rowOf[k] = rowSize.length - 1;
        colOf[k] = rowSize[rowOf[k]]++;
      }
    } else {
      const cols = Math.max(1, Math.min(this.columns, Math.floor((2 * RallyHalf - 1.5) / this.spacing) + 1));
      const group = (u) => Math.floor(u.def.rank / 2);
      for (let k = 0, start = 0; k < n; k++) {
        if (k > 0 && group(ranks[k]) !== group(ranks[k - 1])) start = k;
        const i = k - start;
        if (i % cols === 0) rowSize.push(0);
        rowOf[k] = rowSize.length - 1;
        colOf[k] = i % cols;
        rowSize[rowOf[k]]++;
      }
    }
    const rows = rowSize.length;
    const gap = Math.min(this.rowGap, rows > 1 ? depth / (rows - 1) : this.rowGap);
    const side = f === 'spearhead' ? this.spacing * 0.75 : this.spacing;
    const firstRow = mid + (rows - 1) * 0.5 * gap;
    const out = [];
    for (let k = 0; k < n; k++)
      out.push([firstRow - rowOf[k] * gap, (colOf[k] - (rowSize[rowOf[k]] - 1) * 0.5) * side * (f === 'spearhead' ? 2 : 1)]);
    return out;
  }
}

function centre(units) {
  let x = 0, z = 0;
  for (const u of units) { x += u.x; z += u.z; }
  return [x / units.length, z / units.length];
}

// a steady pseudo-random 0..1 per unit and purpose
function noise(id, salt) {
  const v = Math.sin(id * 12.9898 + salt * 78.233) * 43758.5453;
  return v - Math.floor(v);
}
