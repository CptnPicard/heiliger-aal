// Units. Nobody steers them one by one: their side's Army either stands them
// in formation on the Sammelplatz (rally) or sends them on the enemy
// Haupthaus (march), where they fight everything on the way. When walls leave
// no way through, a marcher breaks down the nearest enemy structure.
// Each kind attacks in its own way (attack generators below); the view
// animates them from the events they send ('anim').
//
// Scripted attacks are generators: `yield 0.4` waits 0.4 s of game time.

import { opponent, counter, unitWorth } from '../content.js';
import { Grid } from './grid.js';
import { Inflate } from './nav.js';

const rand = Math.random;
const pick = (a) => a[Math.floor(rand() * a.length)];

export class Unit {
  constructor(sim, def, team, x, z) {
    this.sim = sim;
    this.id = sim.nextId++;
    this.type = 'unit';
    this.def = def;
    this.kind = def.kind;
    this.team = team;
    this.x = x; this.z = z;
    this.vx = 0; this.vz = 0;
    this.yaw = 0;             // where it looks (radians, 0 = +x)
    this.hp = this.max = def.hp;
    this.radius = def.radius * def.scale;
    this.structure = false;
    this.siegeOnly = 1;
    this.dead = false;
    this.damage = def.damage;
    this.speed = def.speed;
    this.order = 'idle';
    this.orderPoint = [x, z];
    this.orderTarget = null;
    this.target = null;
    this.anchor = [x, z];
    this.marching = false;
    this.manual = false;   // led by the player's own hand (see army.js)
    this.defending = false; // the bot sent it after intruders in its half (bot.js guard)
    this.cooldown = rand() * def.interval;
    this.retarget = 0;
    this.repath = 0;
    this.path = null;
    this.pathFor = null;
    this.stopped = true;
    this.co = null;           // a running scripted attack
    this.coWait = 0;
    this.busy = false;
    this.blockedFor = 0;
    this.lastSpoke = -99;
    this.stage = 0;           // Schwarzer Ritter: limbs lost
  }

  get speedNow() { return Math.hypot(this.vx, this.vz); }
  get fraction() { return this.hp / this.max; }

  // ------------------------------------------------------------------ orders
  commandMove(x, z) {
    if (this.dead) return;
    this.order = 'move';
    this.orderPoint = [x, z];
    this.target = null;
    this.setDestination(x, z, true);
  }

  commandAttackMove(x, z) {
    if (this.dead) return;
    this.order = 'attackMove';
    this.orderPoint = [x, z];
    this.target = null;
    this.retarget = 0;
    this.setDestination(x, z, true);
  }

  commandAttack(t) {
    if (this.dead || !t || t.dead || t.team === this.team) return;
    this.order = 'attack';
    this.orderTarget = t;
    this.target = t;
    this.repath = 0;
  }

  // off to the enemy Haupthaus, for good
  march() {
    this.marching = true;
    this.defending = false;
    const foe = this.sim.castles[opponent(this.team)];
    if (foe) this.commandAttackMove(foe.x, foe.z);
  }

  // on the march, but first after an enemy in our own half
  hunt(x, z) {
    this.marching = true;
    this.commandAttackMove(x, z);
  }

  // to its place in the formation on the Sammelplatz, and stay there
  rally(x, z) {
    this.marching = false;
    this.defending = false;
    this.commandMove(x, z);
  }

  faceTo(dx, dz) { if (dx * dx + dz * dz > 0.0001) this.yaw = Math.atan2(dz, dx); }

  stop() {
    this.goIdle();
  }

  goIdle() {
    this.order = 'idle';
    this.orderTarget = null;
    this.target = null;
    this.anchor = [this.x, this.z];
    this.path = null;
    this.stopped = true;
  }

  // ------------------------------------------------------------------ update
  update(dt) {
    if (this.dead) return;
    if (this.co) this.runScript(dt);
    if (this.busy) { this.stopped = true; this.move(dt); return; }
    this.cooldown -= dt;
    const army = this.sim.army;
    const inStep = this.marching && this.order === 'attackMove' && !this.target;
    this.walkSpeed = inStep ? Math.min(this.speed, army.pace[this.team]) : this.speed;
    this.updateOrder(dt);
    this.move(dt);
  }

  updateOrder(dt) {
    switch (this.order) {
      case 'move':
        this.stopped = false;
        if (this.arrived(this.orderPoint)) this.goIdle();
        break;
      case 'attack': {
        const t = this.orderTarget;
        if (!t || t.dead || t.team === this.team) { this.goIdle(); break; }
        this.engage(t, dt);
        break;
      }
      case 'attackMove':
        this.acquire(dt);
        if (this.target) this.engage(this.target, dt);
        else {
          this.stopped = false;
          this.setDestination(this.orderPoint[0], this.orderPoint[1]);
          if (this.marching && this.blocked(dt)) {
            const wall = this.blockingStructure();
            if (wall) { this.commandAttack(wall); break; }
          }
          if (this.arrived(this.orderPoint)) this.goIdle();
        }
        break;
      default: // idle: defend the spot (marching units march on)
        if (this.marching) { this.march(); break; }
        this.acquire(dt);
        if (this.target && dist(this.x, this.z, this.anchor[0], this.anchor[1]) > 9) this.target = null; // gave up the chase
        if (this.target) this.engage(this.target, dt);
        else if (dist(this.x, this.z, this.anchor[0], this.anchor[1]) > 0.8) {
          this.stopped = false;
          this.setDestination(this.anchor[0], this.anchor[1]);
        } else this.stopped = true;
    }
  }

  // no way through to the target (walls): the path ends short of it
  blocked(dt) {
    const p = this.path;
    if (!p) return false;
    const end = p.points[p.points.length - 1];
    const partial = !p.complete && (!end || dist(end[0], end[1], this.orderPoint[0], this.orderPoint[1]) > 9);
    const stuck = this.speedNow < 0.2 && this.remaining() < 1.5 && dist(this.x, this.z, this.orderPoint[0], this.orderPoint[1]) > 4;
    this.blockedFor = partial || stuck ? this.blockedFor + dt : 0;
    return this.blockedFor > 0.6;
  }

  blockingStructure() {
    this.blockedFor = 0;
    const foe = opponent(this.team);
    return this.sim.nearest(this.x, this.z, foe, 14, { structures: true, barriers: true })
      || this.sim.nearest(this.x, this.z, foe, 14, { structures: true });
  }

  acquire(dt) {
    this.retarget -= dt;
    const t = this.target;
    if (this.retarget > 0 && t && !t.dead && t.team !== this.team) return;
    this.retarget = 0.35;
    this.target = this.pickTarget();
  }

  // nearest enemy unit in aggro range, else a building in range (walls and
  // gates only when they block the way)
  pickTarget() {
    const foe = opponent(this.team);
    if (this.kind === 'Prophet') {
      // an enemy unit that can be converted: the dearest in reach, of those the nearest
      let best = null, bestW = -1, bestD = Infinity;
      for (const u of this.sim.units) {
        if (u.team !== foe || u.dead || u.kind === 'Prophet') continue;
        const d = edge(u, this.x, this.z);
        if (d > this.def.aggro) continue;
        const w = unitWorth(u.def);
        if (w > bestW || (w === bestW && d < bestD)) { best = u; bestW = w; bestD = d; }
      }
      if (best) return best;
    }
    return this.sim.nearest(this.x, this.z, foe, this.def.aggro, { structures: false })
      || this.sim.nearest(this.x, this.z, foe, this.def.aggro, { structures: true, barriers: false });
  }

  engage(t, dt) {
    const d = edge(t, this.x, this.z);
    if (d <= this.def.range) {
      this.stopped = true;
      this.faceTo(t.x - this.x, t.z - this.z);
      if (this.cooldown <= 0) {
        this.cooldown = this.def.interval;
        this.attack(t);
      }
    } else {
      this.stopped = false;
      this.repath -= dt;
      if (this.repath <= 0 || !this.path) {
        this.repath = 0.3;
        // walk to just outside its footprint, on the side facing us
        let dx = this.x - t.x, dz = this.z - t.z;
        const l = Math.hypot(dx, dz) || 1;
        if (l < 0.1) { dx = 1; dz = 0; }
        if (t.half) {
          // a building: the nearest point of its square, a step out
          const px = t.x + Math.max(-t.half, Math.min(t.half, dx)), pz = t.z + Math.max(-t.half, Math.min(t.half, dz));
          let ox = this.x - px, oz = this.z - pz;
          const ol = Math.hypot(ox, oz);
          if (ol < 0.05) { ox = dx / l; oz = dz / l; } else { ox /= ol; oz /= ol; }
          const out = Inflate + Math.min(0.3, this.def.range * 0.4);
          this.setDestination(px + ox * out, pz + oz * out, true);
        } else {
          const r = t.radius + this.def.range * 0.6;
          this.setDestination(t.x + dx / l * r, t.z + dz / l * r, true);
        }
      }
    }
  }

  arrived([px, pz]) {
    const d = dist(this.x, this.z, px, pz);
    const rem = this.remaining();
    return d < 0.5 || rem <= 0.45 || (d < 2.5 && this.speedNow < 0.1 && rem < 2.5);
  }

  remaining() {
    if (!this.path || !this.path.points.length) return dist(this.x, this.z, this.orderPoint[0], this.orderPoint[1]);
    let r = 0, x = this.x, z = this.z;
    for (let i = this.path.i; i < this.path.points.length; i++) {
      const p = this.path.points[i];
      r += dist(x, z, p[0], p[1]);
      x = p[0]; z = p[1];
    }
    return r;
  }

  setDestination(x, z, force = false) {
    const nav = this.sim.nav;
    const p = this.path;
    const same = p && Math.abs(p.gx - x) < 0.2 && Math.abs(p.gz - z) < 0.2 && p.version === nav.version;
    if (same && !force) return;
    if (same && force && p.made > this.sim.time - 0.25) return;
    const r = nav.path(this.team, this.x, this.z, x, z);
    this.path = { points: r.points, complete: r.complete, i: 0, gx: x, gz: z, version: nav.version, made: this.sim.time };
    this.stopped = false;
  }

  // follows the path (or stands), accelerating like a walker
  move(dt) {
    let wantX = 0, wantZ = 0;
    const p = this.path;
    if (!this.stopped && p && p.i < p.points.length) {
      let [tx, tz] = p.points[p.i];
      let d = dist(this.x, this.z, tx, tz);
      // on to the next point once this one is reached, or once it is near and
      // the next one is in plain sight: in a crowd (at a gate) several units
      // can't all stand on the same point, and would push each other forever
      const nav = this.sim.nav;
      const onward = () => d < 0.25 || (d < 1.2 && nav.clear(this.team, this.x, this.z, p.points[p.i + 1][0], p.points[p.i + 1][1]));
      while (p.i < p.points.length - 1 && onward()) {
        p.i++;
        [tx, tz] = p.points[p.i];
        d = dist(this.x, this.z, tx, tz);
      }
      const last = p.i === p.points.length - 1;
      if (last && d < 0.15) p.i++;
      else if (d > 0.0001) {
        const v = this.walkSpeed ?? this.speed;
        const s = last ? Math.min(v, d * 3) : v;
        wantX = (tx - this.x) / d * s;
        wantZ = (tz - this.z) / d * s;
      }
    }
    const acc = 14 * dt;
    let dvx = wantX - this.vx, dvz = wantZ - this.vz;
    const dl = Math.hypot(dvx, dvz);
    if (dl > acc) { dvx *= acc / dl; dvz *= acc / dl; }
    this.vx += dvx; this.vz += dvz;
    const nx = this.x + this.vx * dt, nz = this.z + this.vz * dt;
    const nav = this.sim.nav;
    if (nav.free(this.team, nx, nz) || !nav.free(this.team, this.x, this.z)) { this.x = nx; this.z = nz; }
    else if (nav.free(this.team, nx, this.z)) { this.x = nx; this.vz = 0; }
    else if (nav.free(this.team, this.x, nz)) { this.z = nz; this.vx = 0; }
    else { this.vx = 0; this.vz = 0; }
    if (Math.abs(this.vx) > 0.3) this.yaw = Math.atan2(this.vz, this.vx);
  }

  damageAgainst(t) { return t.structure ? this.damage * this.def.structMult : this.damage * counter(this.def, t.def); }

  // ------------------------------------------------------------------ talking
  // Units say something only seldom: each at most every 60 s, and on the whole
  // field one bubble every 12 s at most, however many units there are (a forced
  // line skips the dice and the unit's own pause, not the field's).
  say(lines, chance = 0.15, force = false) {
    if (!lines || !lines.length) return;
    const now = this.sim.time;
    if (now < (this.sim.nextSay || 0)) return;
    if (!force && (now - this.lastSpoke < 60 || rand() > chance * 0.25)) return;
    this.lastSpoke = now;
    this.sim.nextSay = now + 12;
    this.sim.emit({ t: 'say', id: this.id, text: pick(lines), team: this.team });
  }

  sayLine(text) {
    this.lastSpoke = this.sim.time;
    this.sim.emit({ t: 'say', id: this.id, text, team: this.team });
  }

  // ------------------------------------------------------------------ attacks
  attack(t) {
    const k = this.kind;
    if (k === 'Rabbit') return this.start(this.leap(t));
    if (k === 'Monk') return this.start(this.ritual(t));
    if (k === 'Catapult') return this.start(this.fling(t));
    if (k === 'Prophet') return this.start(this.pray(t));
    // a plain blow: knights and riders
    this.sim.hurt(t, this.damageAgainst(t), { by: this });
    this.sim.sfx('clank', this.x, this.z, 0.45);
    this.say(this.def.attackLines);
    this.sim.emit({ t: 'anim', id: this.id, a: k === 'Rider' ? 'charge' : 'lunge' });
    if (k === 'Rider') this.sim.sfx('clop', this.x, this.z, 0.4, 0.1);
    if (k === 'BlackKnight' && t.dead && !t.structure) this.say(this.def.tauntLines, 0.5);
  }

  start(gen) { this.co = gen; this.coWait = 0; }

  runScript(dt) {
    if (this.coWait > 0) { this.coWait -= dt; if (this.coWait > 0) return; }
    const r = this.co.next();
    if (r.done) { this.co = null; return; }
    this.coWait = r.value || 0;
  }

  // Weißer Hase: hops harmlessly, then suddenly leaps at its victim
  *leap(t) {
    this.sim.emit({ t: 'anim', id: this.id, a: 'leap' });
    yield 0.24;
    if (t && !t.dead) {
      this.sim.hurt(t, this.damageAgainst(t), { by: this });
      if (!t.structure) {
        this.sim.fx('blood', t.x, t.z, { y: 0.6, n: 14 });
        this.sim.fx('splat', t.x, t.z);
      }
      this.sim.sfx('bite', this.x, this.z, 0.6);
      this.say(this.def.attackLines);
    }
  }

  // Granatenmönch: raises the Holy Grenade, counts wrong, lobs it
  *ritual(t) {
    this.busy = true;
    let aim = [t.x, t.z];
    this.sim.emit({ t: 'anim', id: this.id, a: 'raise' });
    yield 0.3;
    this.sim.sfx('choir', this.x, this.z, 0.55, 0);
    // the counting bit only now and then, and only when the field is quiet
    const recite = rand() < 0.15 && this.sim.time >= (this.sim.nextSay || 0);
    if (recite) this.sim.nextSay = this.sim.time + 12;
    if (recite) {
      // spoken (assets/voice/monk_count): the bubbles follow the words of the recording
      this.sim.emit({ t: 'voice', name: 'monk_count', x: this.x, z: this.z });
      for (const [line, wait] of [[null, 0.12], ['Eins!', 0.48], ['Zwei!', 0.34], ['Fünf!', 0.64], ['…äh, drei!', 0.5]]) {
        if (this.dead) return;
        if (line) this.sayLine(line);
        yield wait;
      }
    } else yield 1.9;   // a long wind-up: quick units can get him first
    if (this.dead) return;
    if (t && !t.dead) aim = [t.x, t.z];
    this.sim.emit({ t: 'anim', id: this.id, a: 'throw' });
    yield 0.12;
    const team = this.team, dmg = this.damage, mult = this.def.structMult, radius = this.def.blastRadius;
    const me = this;
    this.sim.lob(this.x + 0.3, 2.4, this.z, aim[0], aim[1], this.def.flightTime, 4.5, 'grenade', (x, z) => {
      this.sim.fx('holy', x, z, { r: radius });
      this.sim.areaDamage(x, z, radius, opponent(team), dmg, mult, false, this.def, true);
      if (recite && !me.dead) me.sayLine('Halleluja!');
    });
    yield 0.4;
    this.sim.emit({ t: 'anim', id: this.id, a: 'rest' });
    yield 0.3;
    this.busy = false;
  }

  // Katapult: the arm snaps forward and flings a boulder, now and then a cow
  *fling(t) {
    this.busy = true;
    const aim = [t.x, t.z];
    const cow = rand() < this.def.cowChance;
    this.sim.emit({ t: 'anim', id: this.id, a: 'fling' });
    yield 0.14;
    this.sim.sfx('thunk', this.x, this.z, 0.6);
    if (cow) this.sim.sfx('moo', this.x, this.z, 0.7, 0.05);
    const team = this.team, dmg = this.damage, mult = this.def.structMult, radius = this.def.blastRadius;
    const fx = this.x, fz = this.z;
    const flight = Math.min(1.6, Math.max(0.8, dist(fx, fz, aim[0], aim[1]) / 9));
    this.sim.lob(fx, 2.2, fz, aim[0], aim[1], flight, 6, cow ? 'cow' : 'boulder', (x, z) => {
      this.sim.fx('impact', x, z, { r: radius, cow });
      this.sim.areaDamage(x, z, radius, opponent(team), dmg, mult, true, this.def);
    });
    yield 0.25;
    this.busy = false;
  }

  // Prophet: prays, a golden beam reaches an enemy unit, which changes sides
  *pray(t) {
    this.busy = true;
    this.say(this.def.sermonLines);
    this.sim.sfx('choir', this.x, this.z, 0.35, 0.1);
    this.sim.emit({ t: 'anim', id: this.id, a: 'pray', target: t.id, s: this.def.prayerSeconds });
    let time = 0;
    while (time < this.def.prayerSeconds) {
      if (this.dead || t.dead) break;
      yield 0.1;
      time += 0.1;
    }
    this.sim.emit({ t: 'anim', id: this.id, a: 'amen' });
    if (!this.dead && !t.dead && t.team !== this.team) {
      if (t.type === 'unit' && t.kind !== 'Prophet') {
        t.setTeam(this.team);
        this.sim.fx('goldring', t.x, t.z);
        this.sim.sfx('convert', t.x, t.z, 0.7, 0);
        t.say(['Halleluja!', 'Ich glaube!', 'Ein Zeichen!'], 1, true);
      } else {
        this.sim.hurt(t, this.damageAgainst(t), { by: this });
        this.sim.fx('burst', t.x, t.z, { y: 1, color: 'gold', n: 8, speed: 2, size: 0.2 });
      }
    }
    this.busy = false;
  }

  setTeam(team) {
    if (this.team === team) return;
    this.team = team;
    this.sim.emit({ t: 'team', id: this.id, team });
    this.stop();
    this.marching = false;
    this.manual = false;
    this.sim.army.enlist(this);
  }

  // Schwarzer Ritter: loses shield arm, sword arm, then legs; fights on as a hopping torso
  onDamaged() {
    if (this.kind !== 'BlackKnight') return;
    const th = [0.75, 0.5, 0.25];
    while (this.stage < 3 && this.fraction <= th[this.stage] && !this.dead) {
      const which = this.stage++;
      if (which === 1) this.damage *= 0.45;      // now it's kicks and headbutts
      if (which === 2) this.speed *= 0.5;
      this.sim.emit({ t: 'limb', id: this.id, stage: which + 1 });
      this.sim.fx('blood', this.x, this.z, { y: 1, n: 16 });
      this.sim.fx('splat', this.x + (rand() - 0.5), this.z + (rand() - 0.5));
      this.sim.sfx('bite', this.x, this.z, 0.5);
      this.say(this.def.woundLines, 0.75);
    }
  }
}

export function dist(ax, az, bx, bz) { return Math.hypot(ax - bx, az - bz); }

// distance from (x, z) to the edge of something's footprint
// how far (x, z) is from the outside of h: a building's blocked square, else its circle
export function edge(h, x, z) {
  if (h.half) return Math.hypot(Math.max(0, Math.abs(x - h.x) - h.half), Math.max(0, Math.abs(z - h.z) - h.half));
  return Math.max(0, Math.hypot(h.x - x, h.z - z) - h.radius);
}

export { Grid };
