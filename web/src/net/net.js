// Online play through server/server.py.
//
// NetClient: the WebSocket to the server the page came from. Lobby messages
// are JSON (see the protocol at the top of server.py); everything else is
// game traffic the server passes unchanged to the other player.
//
// Match: one online battle. The player who opened the game (host) runs the
// Sim; ten times a second it sends a snapshot of everything and the events
// since the last one ("S" + JSON). The guest's Sim is a puppet: it takes on
// the snapshot, plays the events (sounds, effects, speech) and sends its
// player's commands to the host ("C" + JSON), who applies them for the
// guest's side.

import { Sim } from '../sim/sim.js';
import { Unit } from '../sim/units.js';
import { Units, Buildings, opponent } from '../content.js';

export class NetClient {
  constructor() {
    this.ws = null;
    this.state = 'closed';   // connecting, open, closed
    this.games = [];
    this.myId = 0;
    this.hosting = false;
    this.error = null;
    this.onLobby = () => {};
    this.onStart = () => {};
    this.onGone = () => {};
    this.onGame = () => {};
    this.retry = 0;
  }

  get name() { return this._name ?? (localStorage.getItem('playerName') || ''); }
  set name(v) {
    v = (v || '').trim().slice(0, 20);
    this._name = v;
    localStorage.setItem('playerName', v);
    if (v) this.sendJson({ t: 'name', name: v });
  }

  connect() {
    if (this.state !== 'closed') return;
    this.state = 'connecting';
    this.error = null;
    const url = `${location.protocol === 'https:' ? 'wss' : 'ws'}://${location.host}/ws`;
    let ws;
    try { ws = new WebSocket(url); } catch { this.state = 'closed'; return; }
    this.ws = ws;
    ws.onopen = () => {
      this.state = 'open';
      if (this.name) this.sendJson({ t: 'name', name: this.name });
      this.onLobby();
    };
    ws.onclose = () => {
      const was = this.state;
      this.state = 'closed';
      this.hosting = false;
      this.games = [];
      this.ws = null;
      if (was === 'open') this.onGone(true);
      this.onLobby();
    };
    ws.onmessage = (m) => this.dispatch(m.data);
  }

  // keeps trying while someone sits in the lobby
  update(dt, inLobby) {
    if (this.state !== 'closed' || !inLobby) return;
    this.retry -= dt;
    if (this.retry <= 0) { this.retry = 4; this.connect(); }
  }

  dispatch(text) {
    if (!text) return;
    if (text[0] !== '{') { this.onGame(text); return; }
    let m;
    try { m = JSON.parse(text); } catch { return; }
    switch (m.t) {
      case 'lobby': this.games = m.games || []; this.myId = m.me; this.onLobby(); break;
      case 'start': this.hosting = false; this.onStart(m.role, m.side === 'fr' ? 1 : 0, m.foe || 'Gegner'); break;
      case 'gone': this.onGone(false); break;
      case 'err': this.error = m.msg; this.onLobby(); break;
    }
  }

  send(text) { if (this.ws && this.state === 'open') this.ws.send(text); }
  sendJson(o) { this.send(JSON.stringify(o)); }
  host() { this.hosting = true; this.sendJson({ t: 'host' }); this.onLobby(); }
  unhost() { this.hosting = false; this.sendJson({ t: 'unhost' }); this.onLobby(); }
  join(id) { this.sendJson({ t: 'join', id }); }
  leave() { this.sendJson({ t: 'leave' }); }
}

const SnapEvery = 0.1;
const r2 = (v) => Math.round(v * 100) / 100;

export class Match {
  constructor(client, role, me, myName, foeName) {
    this.client = client;
    this.role = role;
    this.puppet = role === 'guest';
    this.me = me;
    this.names = [];
    this.names[me] = myName || 'Du';
    this.names[opponent(me)] = foeName;
    this.timer = 0;
    this.outbox = [];
    this.inbox = [];
    client.onGame = (text) => this.inbox.push(text);
  }

  attach(game) {
    this.game = game;
    game.names = this.names;
    if (this.puppet) game.sim.puppet = true;
    this.units = new Map();
  }

  leave() { this.client.onGame = () => {}; this.client.leave(); }

  // the guest's commands go to the host
  send(cmd) { this.client.send('C' + JSON.stringify(cmd)); }

  // host: the Sim's events since the last snapshot travel with it
  relay(events) {
    if (this.puppet) return;
    for (const e of events) this.outbox.push(e);
  }

  // host: after each Sim step
  tick(dt) {
    this.timer -= dt;
    if (this.timer > 0) return;
    this.timer = SnapEvery;
    this.client.send('S' + JSON.stringify({ s: snapshot(this.game.sim), e: this.outbox }));
    this.outbox = [];
  }

  // every frame: what arrived from the other player
  update(dt) {
    const g = this.game;
    for (const text of this.inbox) {
      if (text[0] === 'C' && !this.puppet) {
        try { g.apply(opponent(this.me), JSON.parse(text.slice(1))); } catch (err) { console.warn(err); }
      } else if (text[0] === 'S' && this.puppet) {
        let m;
        try { m = JSON.parse(text.slice(1)); } catch { continue; }
        restore(g.sim, m.s, this.units);
        for (const e of m.e) g.sim.events.push(e);
      }
    }
    this.inbox = [];
    if (!this.puppet) return;
    // between snapshots the guest's units glide to where the host has them
    const k = 1 - Math.exp(-12 * dt);
    for (const u of g.sim.units) {
      if (u.nx === undefined) continue;
      u.x += (u.nx - u.x) * k;
      u.z += (u.nz - u.z) * k;
    }
    for (const l of g.sim.lobs) l.t = Math.min(1, l.t + dt / l.dur);
  }
}

// ------------------------------------------------------------------ snapshots
function snapshot(sim) {
  return {
    t: r2(sim.time), g: sim.gold.map(Math.floor), k: sim.kills, b: sim.built, o: sim.over ? sim.winner : -2,
    a: [sim.army.stance, sim.army.formation],
    c: sim.castles.map((c) => [r2(c.hp), c.dead ? 1 : 0]),
    d: sim.deposits.map((d) => d.amount),
    u: sim.units.filter((u) => !u.dead).map((u) => [u.id, Units.indexOf(u.def), u.team, r2(u.x), r2(u.z), r2(u.yaw), Math.ceil(u.hp),
      (u.marching ? 1 : 0) | (u.target ? 2 : 0) | (u.order === 'attack' ? 4 : 0) | (u.manual ? 8 : 0), r2(u.speed), r2(u.damage), r2(u.max)]),
    B: sim.buildings.map((b) => [b.id, b.defIndex, b.team, b.min[0], b.min[1], b.cells, Math.ceil(b.hp), r2(b.progress), b.building ? 1 : 0,
      r2(b.trainTime), b.trainBlocked ? 1 : 0, b.deposit ? sim.deposits.indexOf(b.deposit) : -1, r2(b.x), r2(b.z)]),
    p: sim.bolts.map((b) => [b.id, r2(b.x), r2(b.y), r2(b.z)]),
    l: sim.lobs.map((l) => [l.id, r2(l.fx), r2(l.fy), r2(l.fz), r2(l.tx), r2(l.tz), r2(l.dur), l.arc, l.kind, r2(l.t)]),
  };
}

function restore(sim, s, units) {
  sim.time = s.t; sim.gold = s.g; sim.kills = s.k; sim.built = s.b;
  if (s.o !== -2) { sim.over = true; sim.winner = s.o; }
  [sim.army.stance, sim.army.formation] = s.a;
  s.c.forEach(([hp, dead], i) => { sim.castles[i].hp = hp; sim.castles[i].dead = !!dead; });
  s.d.forEach((a, i) => { sim.deposits[i].amount = a; });

  // units
  const live = new Set();
  for (const [id, di, team, x, z, yaw, hp, flags, speed, damage, max] of s.u) {
    live.add(id);
    let u = units.get(id);
    if (!u) {
      u = new Unit(sim, Units[di], team, x, z);
      u.id = id;
      units.set(id, u);
      sim.units.push(u);
    }
    u.team = team; u.nx = x; u.nz = z; u.yaw = yaw; u.hp = hp; u.max = max;
    u.marching = !!(flags & 1); u.target = flags & 2 ? true : null; u.order = flags & 4 ? 'attack' : 'idle'; u.manual = !!(flags & 8);
    u.speed = speed; u.damage = damage;
  }
  for (const [id, u] of units) if (!live.has(id)) { u.dead = true; units.delete(id); }
  sim.units = sim.units.filter((u) => !u.dead);

  // buildings
  const seen = new Set(s.B.map((b) => b[0]));
  for (const b of [...sim.buildings]) if (!seen.has(b.id)) sim.removeBuilding(b, false);
  const byId = new Map(sim.buildings.map((b) => [b.id, b]));
  for (const [id, di, team, mx, mz, cells, hp, progress, building, trainTime, blocked, dep, x, z] of s.B) {
    let b = byId.get(id);
    if (!b) {
      b = sim.spawnBuilding(Buildings[di], team, { min: [mx, mz], cells, x, z, deposit: dep >= 0 ? sim.deposits[dep] : null, replaces: null });
      b.id = id;
    }
    b.hp = hp; b.progress = progress; b.building = !!building; b.trainTime = trainTime; b.trainBlocked = !!blocked;
  }

  sim.bolts = s.p.map(([id, x, y, z]) => ({ id, x, y, z }));
  const old = new Map(sim.lobs.map((l) => [l.id, l]));
  sim.lobs = s.l.map(([id, fx, fy, fz, tx, tz, dur, arc, kind, t]) => {
    const l = old.get(id);
    if (l) { l.t = Math.max(l.t, t); return l; }
    return { id, fx, fy, fz, tx, tz, dur, arc, kind, t };
  });
}

export { Sim };
