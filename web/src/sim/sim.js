// The battle: both sides' gold, castles, buildings, units, gold veins,
// bolts and thrown things, run in fixed steps. No browser and no drawing in
// here (it could run on a server): what the view, HUD and sound need to know
// goes out as events (sim.events, emptied by whoever reads them each frame).
//
// Coordinates: x to the right, z away from the camera (north), in metres.
// Teams: 0 = Engländer (left, blue), 1 = Franzosen (right, red).

import { Economy, Units, Buildings, Castle as CastleDef, Map as MapDef, TowerTaunts, opponent, teamName, counter } from '../content.js';
import { Grid, Cell, W, H } from './grid.js';
import { Nav } from './nav.js';
import { Unit, dist, edge } from './units.js';
import { Army } from './army.js';

const rand = Math.random;

export class Sim {
  constructor() {
    this.nextId = 1;
    this.time = 0;
    this.over = false;
    this.winner = -1;
    this.gold = [Economy.startGold, Economy.startGold];
    this.kills = [0, 0];   // enemy units each side has killed
    this.built = [0, 0];
    this.units = [];
    this.buildings = [];
    this.castles = [];
    this.deposits = [];
    this.bolts = [];
    this.lobs = [];
    this.events = [];
    this.grid = new Grid(this);
    this.nav = new Nav();
    this.army = new Army(this);
    this.incomeTimer = 0;
    this.navDirty = true;
    this.puppet = false; // online guest: only shows what the host sends

    const cx = MapDef.castleX;
    for (const team of [0, 1]) {
      this.castles.push({
        id: this.nextId++, type: 'castle', team, x: team === 0 ? -cx : cx, z: 0,
        hp: CastleDef.hp, max: CastleDef.hp, radius: CastleDef.radius, structure: true, siegeOnly: 1, dead: false,
        guardCooldown: 0, nextPost: 0, lastShake: -9,
      });
    }
    for (const [x, z, amount] of MapDef.veins)
      for (const s of [1, -1])
        this.deposits.push({ id: this.nextId++, type: 'deposit', x: x * s, z: z * s, amount, max: amount, mine: null });
  }

  // ------------------------------------------------------------------ events
  // (an online guest's Sim only mirrors the host's and makes no events of its own)
  emit(e) { if (!this.puppet) this.events.push(e); }
  sfx(name, x, z, vol = 1, jitter = 0.08) { this.emit({ t: 'sfx', name, x, z, vol, jitter }); }
  fx(kind, x, z, o = {}) { this.emit({ t: 'fx', kind, x, z, ...o }); }
  notice(text, color, team = null) { this.emit({ t: 'notice', text, color, team }); }

  get all() { return [...this.units, ...this.buildings, ...this.castles]; }

  // ------------------------------------------------------------------ step
  step(dt) {
    if (this.over) return;
    this.time += dt;
    if (this.navDirty) this.rebuildNav();
    this.incomeTimer += dt;
    if (this.incomeTimer >= Economy.incomeInterval) {
      this.incomeTimer -= Economy.incomeInterval;
      this.payOut(0); this.payOut(1);
    }
    this.army.update(dt);
    for (const b of this.buildings) this.updateBuilding(b, dt);
    for (const c of this.castles) this.guard(c, dt);
    for (const u of this.units) u.update(dt);
    this.separate();
    this.updateGates();
    this.updateBolts(dt);
    this.updateLobs(dt);
    this.units = this.units.filter((u) => !u.dead);
  }

  rebuildNav() {
    this.navDirty = false;
    const obs = [];
    for (const c of this.castles) if (!c.dead) obs.push({ x: c.x, z: c.z, half: CastleDef.footprint / 2, team: c.team });
    // Buildings block their whole squares, not just what their picture covers:
    // else a wall line that runs into a building (or a gold vein) leaves a slit
    // beside it, which units try to squeeze through (and get stuck in).
    for (const b of this.buildings)
      if (b.def.footprint > 0) obs.push({ x: b.x, z: b.z, half: b.half, team: b.team });
      else if (b.def.kind === 'Gate') obs.push({ x: b.x, z: b.z, half: Cell / 2, team: b.team, gate: true });
    for (const d of this.deposits) if (!d.mine) obs.push({ x: d.x, z: d.z, half: Cell });
    this.nav.rebuild(obs);
  }

  // bodies don't overlap: each pair pushed apart a little
  separate() {
    const us = this.units;
    for (let i = 0; i < us.length; i++) {
      const a = us[i];
      if (a.dead) continue;
      for (let j = i + 1; j < us.length; j++) {
        const b = us[j];
        if (b.dead) continue;
        const dx = b.x - a.x, dz = b.z - a.z;
        // the pictures are wider than the bodies: keep a little room between them;
        // friends on the move squeeze closer (through gates and other narrows)
        const flowing = a.team === b.team && !a.stopped && !b.stopped;
        const r = (a.def.radius + b.def.radius) * (flowing ? 1 : 1.4);
        const d2 = dx * dx + dz * dz;
        if (d2 >= r * r) continue;
        const d = Math.sqrt(d2) || 0.01;
        const push = (r - d) * 0.5;
        const nx = d > 0.01 ? dx / d : 1, nz = d > 0.01 ? dz / d : 0;
        // whoever stands still gives way less
        const wa = a.stopped && !b.stopped ? 0.3 : 1, wb = b.stopped && !a.stopped ? 0.3 : 1;
        const s = wa + wb;
        this.nudge(a, -nx * push * 2 * wa / s, -nz * push * 2 * wa / s);
        this.nudge(b, nx * push * 2 * wb / s, nz * push * 2 * wb / s);
      }
    }
  }

  nudge(u, dx, dz) {
    if (this.nav.free(u.team, u.x + dx, u.z + dz)) { u.x += dx; u.z += dz; }
  }

  // ------------------------------------------------------------------ economy
  payOut(t) {
    const castle = this.castles[t];
    if (castle.dead) return;
    let sum = Economy.castleIncome;
    for (const m of this.buildings) {
      if (m.def.kind !== 'Mine' || m.team !== t || !m.ready) continue;
      const d = m.deposit;
      const got = d && d.amount > 0 ? this.take(d, Economy.mineIncome * 2) : Economy.mineIncome;
      sum += got;
      if (got > 0) this.emit({ t: 'float', x: m.x, z: m.z, y: 2.5, text: '+' + got, color: 'gold', team: t });
    }
    this.gold[t] += sum;
  }

  take(d, want) {
    const got = Math.min(want, d.amount);
    d.amount -= got;
    if (d.amount <= 0 && got > 0) {
      this.notice('Die Goldmine ist erschöpft', 'gold', d.mine ? d.mine.team : null);
      this.fx('dust', d.x, d.z, { scale: 1.5 });
    }
    return got;
  }

  // gold per second right now: Haupthaus plus working mines
  income(t) {
    let sum = Economy.castleIncome;
    for (const m of this.buildings)
      if (m.def.kind === 'Mine' && m.team === t && m.ready)
        sum += m.deposit && m.deposit.amount > 0 ? Economy.mineIncome * 2 : Economy.mineIncome;
    return sum / Economy.incomeInterval;
  }

  unitCount(t) { let n = 0; for (const u of this.units) if (u.team === t && !u.dead) n++; return n; }

  shortfall(t, gold) { return this.gold[t] < gold ? 'Zu wenig Gold' : null; }

  // ------------------------------------------------------------------ damage
  // Nearest living target of `team` within range (measured to its edge).
  // structures: undefined = any, true/false = only that; barriers: false = no
  // walls or gates, true = only walls and gates.
  nearest(x, z, team, range, { structures, barriers, exclude } = {}) {
    let best = null, bestD = range;
    const consider = (h) => {
      if (h.team !== team || h.dead || h === exclude) return;
      if (structures !== undefined && h.structure !== structures) return;
      if (barriers !== undefined && h.structure && isBarrier(h) !== barriers) return;
      const d = edge(h, x, z);
      if (d <= bestD) { bestD = d; best = h; }
    };
    if (structures !== true) for (const u of this.units) consider(u);
    if (structures !== false) { for (const b of this.buildings) consider(b); for (const c of this.castles) consider(c); }
    return best;
  }

  // siege: catapult damage, which ignores siegeOnly
  hurt(h, amount, { siege = false } = {}) {
    if (h.dead || amount <= 0) return;
    if (!siege) amount *= h.siegeOnly;
    h.hp = Math.max(0, h.hp - amount);
    this.emit({ t: 'hit', id: h.id });
    if (h.type === 'unit') h.onDamaged();
    if (h.type === 'castle' && this.time - h.lastShake > 0.4) {
      h.lastShake = this.time;
      this.emit({ t: 'castleHit', team: h.team });
      this.sfx('stonehit', h.x, h.z, 0.5);
    }
    if (h.type === 'building' && h.def.kind === 'Tower' && this.time - (h.lastHitFx || -9) > 0.35) {
      h.lastHitFx = this.time;
      this.sfx('stonehit', h.x, h.z, 0.45);
      this.fx('dust', h.x, h.z, { y: 1.5, scale: 0.8 });
    }
    if (h.hp <= 0) this.kill(h);
  }

  heal(h, amount) { if (!h.dead && amount > 0) h.hp = Math.min(h.max, h.hp + amount); }

  // by: the attacker's unit def (for the rock-paper-scissors factor)
  // oneHit: every unit in the blast dies at once and is flung away from it (Holy Hand Grenade)
  areaDamage(x, z, radius, victims, damage, structMult, siege, by = null, oneHit = false) {
    const hits = this.all.filter((h) => h.team === victims && !h.dead && edge(h, x, z) <= radius);
    for (const h of hits) {
      if (oneHit && h.type === 'unit') {
        let dx = h.x - x, dz = h.z - z;
        const l = Math.hypot(dx, dz);
        if (l < 0.2) { const a = Math.random() * Math.PI * 2; dx = Math.cos(a); dz = Math.sin(a); } else { dx /= l; dz /= l; }
        h.hp = 0;
        this.kill(h, { fling: [dx, dz, 1 - 0.6 * Math.min(1, l / radius)] });
        continue;
      }
      const falloff = 1 - 0.5 * edge(h, x, z) / Math.max(0.01, radius);
      const vs = h.structure ? structMult : by && h.type === 'unit' ? counter(by, h.def) : 1;
      this.hurt(h, damage * falloff * vs, { siege });
    }
  }

  kill(h, { fling = null } = {}) {
    if (h.dead) return;
    h.dead = true;
    if (h.type === 'unit') {
      this.kills[opponent(h.team)]++;
      this.army.forget(h);
      this.emit({ t: 'die', id: h.id, x: h.x, z: h.z, team: h.team, fling });
      this.fx('burst', h.x, h.z, { y: 0.6, color: h.team === 0 ? 'ally' : 'enemy', n: 12, speed: 3.5 });
      this.fx('dust', h.x, h.z, { scale: 0.6 });
      this.sfx('pop', h.x, h.z, 0.5);
    } else if (h.type === 'building') {
      this.removeBuilding(h, true);
    } else if (h.type === 'castle') {
      this.emit({ t: 'castleFall', team: h.team });
      this.fx('dust', h.x, h.z, { scale: 6 });
      this.fx('burst', h.x, h.z, { y: 4, color: 'stone', n: 60, speed: 7, size: 0.5 });
      this.fx('shake', h.x, h.z, { k: 2.5 });
      this.sfx('collapse', h.x, h.z, 1, 0);
      this.navDirty = true;
      this.over = true;
      this.winner = opponent(h.team);
    }
  }

  // ------------------------------------------------------------------ bolts and lobs
  fire(fx, fy, fz, target, damage, team) {
    this.bolts.push({ id: this.nextId++, x: fx, y: fy, z: fz, target, damage, team, life: 0 });
  }

  updateBolts(dt) {
    for (const b of this.bolts) {
      b.life += dt;
      const t = b.target;
      if (t && !t.dead) { b.tx = t.x; b.ty = 0.8; b.tz = t.z; }
      const dx = b.tx - b.x, dy = b.ty - b.y, dz = b.tz - b.z;
      const d = Math.hypot(dx, dy, dz), step = 22 * dt;
      if (d <= step || b.life > 3) {
        if (t && !t.dead) {
          this.hurt(t, b.damage);
          this.fx('burst', b.x, b.z, { y: b.y, color: 'gold', n: 4, speed: 2, size: 0.15 });
          this.sfx('hit', b.x, b.z, 0.35);
        }
        b.done = true;
        continue;
      }
      b.x += dx / d * step; b.y += dy / d * step; b.z += dz / d * step;
    }
    this.bolts = this.bolts.filter((b) => !b.done);
  }

  lob(fx, fy, fz, tx, tz, flight, arc, kind, onLand) {
    this.lobs.push({ id: this.nextId++, fx, fy, fz, tx, tz, dur: Math.max(0.2, flight), arc, kind, t: 0, onLand });
  }

  updateLobs(dt) {
    for (const l of this.lobs) {
      l.t += dt / l.dur;
      if (l.t >= 1) { l.done = true; l.onLand(l.tx, l.tz); }
    }
    this.lobs = this.lobs.filter((l) => !l.done);
  }

  // ------------------------------------------------------------------ castles
  // archers on the walls shoot the nearest enemy unit
  guard(c, dt) {
    if (c.dead) return;
    c.guardCooldown -= dt;
    if (c.guardCooldown > 0) return;
    const target = this.nearest(c.x, c.z, opponent(c.team), c.radius + CastleDef.guardRange, { structures: false });
    if (!target) return;
    c.guardCooldown = CastleDef.guardInterval;
    const side = (c.nextPost++ % 2) ? 1.3 : -1.3;
    this.fire(c.x + side, 5.2, c.z - 3.6 * 0, target, CastleDef.guardDamage, c.team);
    this.sfx('whiz', c.x, c.z, 0.45);
  }

  // ------------------------------------------------------------------ buildings
  // Where a building may go: whole cells on its own half. Goldminen snap onto
  // a free vein. A Tor or a Wachturm can be set into one of our walls.
  // Returns { ok, reason, min: [cx, cz], cells, x, z, deposit, replaces }.
  check(def, team, x, z) {
    const g = this.grid;
    let n = Math.max(1, def.cells);
    const spot = { ok: false, reason: null, cells: n, deposit: null, replaces: null };
    let dep = null;
    if (def.kind === 'Mine') {
      let bestD = 4.5;
      for (const d of this.deposits) { const dd = dist(d.x, d.z, x, z); if (dd < bestD) { bestD = dd; dep = d; } }
    }
    if (dep && !dep.mine && dep.amount > 0) {
      spot.deposit = dep;
      spot.min = Grid.snap(dep.x, dep.z, 2);
      spot.cells = n = 2;
      spot.x = dep.x; spot.z = dep.z;
    } else {
      spot.min = Grid.snap(x, z, n);
      [spot.x, spot.z] = Grid.blockCenter(spot.min[0], spot.min[1], n);
    }
    const fail = (r) => { spot.reason = r; return spot; };
    if (def.kind === 'Mine' && !spot.deposit)
      return fail(dep ? (dep.mine ? 'Hier steht schon eine Mine' : 'Diese Ader ist leer') : 'Minen nur auf ein Goldvorkommen');
    for (let ix = 0; ix < n; ix++)
      for (let iz = 0; iz < n; iz++) {
        const cx = spot.min[0] + ix, cz = spot.min[1] + iz;
        if (!Grid.inBounds(cx, cz)) return fail('Außerhalb des Bretts');
        if (!Grid.inHalf(team, cx)) return fail('Nur auf der eigenen Hälfte');
        if (g.castleYard(cx, cz)) return fail('Der Burghof bleibt frei');
        if (g.rallyYard(cx, cz)) return fail('Der Sammelplatz bleibt frei');
        if (!spot.deposit && g.veinAt(cx, cz)) return fail('Hier ist ein Goldvorkommen');
        const occ = g.at(cx, cz);
        if (!occ) {
          if (def.kind === 'Gate') return fail('Tore nur in eine eigene Mauer setzen');
          continue;
        }
        const intoWall = (def.kind === 'Gate' || def.kind === 'Tower') && n === 1
          && occ.def.kind === 'Wall' && occ.team === team && occ.ready;
        if (!intoWall) return fail(def.kind === 'Gate' ? 'Tore nur in eine fertige eigene Mauer' : 'Besetzt');
        spot.replaces = occ;
      }
    if (def.kind === 'Wall' && !this.wallFits(team, spot.min[0], spot.min[1]))
      return fail('Mauern nur am Ende anbauen oder ein Feld Abstand lassen');
    spot.ok = true;
    return spot;
  }

  // a wall line: walls, gates and towers
  // A row of wall the player drags out, checked square by square in order as if
  // the ones before were already built (walls may only continue an end), and
  // what it costs. cells: [[cx, cz], ...] → [{ cx, cz, x, z, ok, reason }, ...]
  planWall(team, cells) {
    const def = Buildings.find((d) => d.kind === 'Wall'), g = this.grid, placed = [], out = [];
    let gold = this.gold[team];
    for (const [cx, cz] of cells) {
      const [x, z] = Grid.center(cx, cz);
      const spot = this.check(def, team, x, z);
      let ok = spot.ok, reason = spot.reason;
      if (ok && gold < def.gold) { ok = false; reason = 'Zu wenig Gold'; }
      if (ok) {
        gold -= def.gold;
        const i = cz * W + cx;
        placed.push([i, g.cells[i]]);
        g.cells[i] = { def, team, ready: true, planned: true };   // only for the checks that follow
      }
      out.push({ cx, cz, x, z, ok, reason });
    }
    for (const [i, was] of placed.reverse()) g.cells[i] = was;
    return out;
  }

  isWallish(b, team) { return b && b.team === team && (b.def.kind === 'Wall' || b.def.kind === 'Gate' || b.def.kind === 'Tower'); }

  // A new piece of wall stands free or continues the end of a wall: walls
  // never run side by side or branch off midway.
  wallFits(team, cx, cz) {
    const g = this.grid;
    const orth = [[1, 0], [0, 1], [-1, 0], [0, -1]];
    const neighbours = (ax, az) => orth.filter(([dx, dz]) => this.isWallish(g.at(ax + dx, az + dz), team)).length;
    const ends = [];
    for (const [dx, dz] of orth) {
      const ax = cx + dx, az = cz + dz;
      if (!this.isWallish(g.at(ax, az), team)) continue;
      if (neighbours(ax, az) > 1) return false;
      ends.push([ax, az]);
    }
    for (const dx of [-1, 1])
      for (const dz of [-1, 1]) {
        const qx = cx + dx, qz = cz + dz;
        if (!this.isWallish(g.at(qx, qz), team)) continue;
        if (!ends.some(([ex, ez]) => Math.abs(ex - qx) + Math.abs(ez - qz) === 1)) return false;
      }
    return true;
  }

  // Pays and puts up the site. Returns the building or a reason (string).
  build(team, defIndex, x, z) {
    if (this.over) return 'Vorbei';
    const def = Buildings[defIndex];
    if (!def) return 'Unbekannt';
    const spot = this.check(def, team, x, z);
    if (!spot.ok) return spot.reason;
    if (this.gold[team] < def.gold) return 'Zu wenig Gold';
    this.gold[team] -= def.gold;
    return this.spawnBuilding(def, team, spot);
  }

  spawnBuilding(def, team, spot) {
    if (spot.replaces) this.removeBuilding(spot.replaces, false);
    const b = {
      id: this.nextId++, type: 'building', def, defIndex: Buildings.indexOf(def), team,
      x: spot.x, z: spot.z, min: spot.min, cells: spot.cells,
      hp: def.hp * 0.1, max: def.hp, radius: def.radius, structure: true, siegeOnly: def.siegeOnly ?? 1, dead: false,
      progress: 0, building: true, deposit: spot.deposit, lastWork: -9,
      trainTime: 0, trainBlocked: false, cooldown: 0, lastTaunt: -99,
    };
    Object.defineProperty(b, 'ready', { get() { return !this.building && !this.dead; } });
    // the square it blocks for walking (see rebuildNav); distances to it are measured to this square
    b.half = Math.max(def.footprint, spot.cells * Cell) / 2;
    // doors face the road
    const dir = Math.abs(b.z) > 3 ? [0, -Math.sign(b.z)] : [-Math.sign(b.x || 1), 0];
    const foot = def.kind === 'Mine' ? 4.0 : def.cells === 1 ? 3.0 : 4.4;
    b.door = [b.x + dir[0] * (foot * 0.5 + 0.9), b.z + dir[1] * (foot * 0.5 + 0.9)];
    if (spot.deposit) spot.deposit.mine = b;
    this.buildings.push(b);
    this.grid.occupy(b, spot.min[0], spot.min[1], spot.cells);
    this.navDirty = true;
    this.pushUnitsOut(b);
    this.emit({ t: 'site', id: b.id });
    this.fx('dust', b.x, b.z, { scale: 2 });
    this.sfx('build', b.x, b.z, 0.6);
    return b;
  }

  // units standing where the walls go are moved out
  pushUnitsOut(b) {
    if (this.puppet) return;
    const r = b.radius + 0.6;
    if (this.navDirty) this.rebuildNav();
    for (const u of this.units) {
      let dx = u.x - b.x, dz = u.z - b.z;
      const d = Math.hypot(dx, dz);
      if (d >= r && this.nav.free(u.team, u.x, u.z)) continue;
      if (d < 0.1) { dx = 0; dz = 1; }
      const l = Math.hypot(dx, dz);
      const p = this.nav.nearestFree(u.team, b.x + dx / l * (r + 0.4), b.z + dz / l * (r + 0.4), 3);
      if (p) { u.x = p[0]; u.z = p[1]; u.path = null; }
    }
  }

  // torn down by its owner: half the price back (three quarters while still a site)
  demolish(team, id) {
    const b = this.buildings.find((x) => x.id === id);
    if (!b || b.team !== team || b.dead) return;
    this.gold[team] += Math.round(b.def.gold * (b.building ? 0.75 : 0.5));
    this.hurt(b, b.hp + 1, { siege: true });
  }

  removeBuilding(b, collapse) {
    b.dead = true;
    if (b.deposit) b.deposit.mine = null;
    this.grid.release(b);
    this.buildings = this.buildings.filter((x) => x !== b);
    this.navDirty = true;
    this.emit({ t: 'gone', id: b.id, collapse });
    if (!collapse) return;
    this.fx('dust', b.x, b.z, { scale: 3 });
    this.fx('burst', b.x, b.z, { y: 2, color: 'stone', n: 30, speed: 5, size: 0.4 });
    this.fx('shake', b.x, b.z, { k: b.building ? 0.4 : 1.2 });
    this.sfx('collapse', b.x, b.z, 0.9);
    if (b.def.kind === 'Tower')
      this.notice(`Ein Turm der ${teamName(b.team)} ist gefallen!`, 'tower', null);
  }

  updateBuilding(b, dt) {
    if (b.dead) return;
    if (b.building) {
      // construction goes on by itself
      const step = dt / Math.max(1, b.def.buildTime);
      b.progress = Math.min(1, b.progress + step);
      this.heal(b, b.max * 0.9 * step);
      if (this.time - b.lastWork > 0.9 && b.def.kind !== 'Wall') {
        b.lastWork = this.time;
        this.sfx('thunk', b.x, b.z, 0.25, 0.2);
        this.fx('dust', b.x + (rand() - 0.5) * b.radius, b.z + (rand() - 0.5) * b.radius, { scale: 0.4 });
      }
      if (b.progress >= 1) {
        b.building = false;
        this.built[b.team]++;
        this.emit({ t: 'done', id: b.id });
        this.fx('burst', b.x, b.z, { y: 2, color: b.team === 0 ? 'ally' : 'enemy', n: 18, speed: 4 });
        this.fx('goldring', b.x, b.z);
        this.emit({ t: 'sfx', name: 'fanfare', x: b.x, z: b.z, vol: 0.35, jitter: 0, team: b.team });
        if (b.def.kind !== 'Wall') this.notice(`${b.def.name} ist fertig`, 'gold', b.team);
      }
      return;
    }
    const kind = b.def.kind;
    if (kind === 'Production') this.train(b, dt);
    else if (kind === 'Tower') this.shoot(b, dt);
  }

  // sends out a unit every trainTime s while the side is under its cap
  train(b, dt) {
    const ud = Units[b.def.trains];
    b.trainBlocked = this.unitCount(b.team) >= Economy.maxUnitsPerTeam;
    if (b.trainBlocked) return;
    b.trainTime += dt;
    if (b.trainTime < ud.trainTime) return;
    b.trainTime = 0;
    const p = this.nav.nearestFree(b.team, b.door[0], b.door[1], 4);
    if (!p) return;
    const u = new Unit(this, ud, b.team, p[0], p[1]);
    const foe = this.castles[opponent(b.team)];
    u.faceTo(foe.x - u.x, foe.z - u.z);
    this.units.push(u);
    this.emit({ t: 'spawn', id: u.id, from: b.id });
    this.army.enlist(u);
    this.fx('dust', u.x, u.z, { scale: 0.5 });
    this.emit({ t: 'sfx', name: 'blip', x: u.x, z: u.z, vol: 0.4, jitter: 0.05, team: b.team });
  }

  // Wachturm: shoots the nearest enemy unit
  shoot(b, dt) {
    b.cooldown -= dt;
    if (b.cooldown > 0) return;
    const target = this.nearest(b.x, b.z, opponent(b.team), b.def.range + b.radius, { structures: false });
    if (!target) return;
    b.cooldown = b.def.interval;
    // arrows do little against a catapult's timber: towers alone can't stop a siege
    const dmg = b.def.damage * (target.kind === 'Catapult' ? b.def.vsCatapult ?? 1 : 1);
    this.fire(b.x + 0.4, 5.3, b.z, target, dmg, b.team);
    this.sfx('thunk', b.x, b.z, 0.5, 0.05);
    if (b.team === 1 && this.time - b.lastTaunt > 60 && this.time >= (this.nextSay || 0) && rand() < 0.2) {
      b.lastTaunt = this.time;
      this.nextSay = this.time + 12;
      this.emit({ t: 'say', id: b.id, text: TowerTaunts[Math.floor(rand() * TowerTaunts.length)], team: 1 });
    }
  }

  // gates: enemies at the threshold are pushed back and attack the gate
  updateGates() {
    for (const g of this.buildings) {
      if (g.def.kind !== 'Gate' || g.dead) continue;
      for (const u of this.units) {
        if (u.dead || u.team === g.team) continue;
        let dx = u.x - g.x, dz = u.z - g.z;
        const d = Math.hypot(dx, dz);
        if (d >= g.def.holdRadius) continue;
        if (d < 0.1) { dx = 0; dz = -1; }
        const l = Math.hypot(dx, dz);
        this.nudge(u, dx / l * (g.def.holdRadius - d), dz / l * (g.def.holdRadius - d));
        if (u.order !== 'attack') u.commandAttack(g);
      }
    }
  }
}

export function isBarrier(h) { return h.type === 'building' && (h.def.kind === 'Wall' || h.def.kind === 'Gate'); }

export { Grid, Cell, W, H };
