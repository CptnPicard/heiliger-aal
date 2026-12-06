// Controls: build, and lead the army as a whole or units by hand (RTS style).
//   The command card offers every building, a row per kind (see BuildCard):
//   defence Q W E (R: demolish), production A S D F Z X, economy V.
//   Choosing one shows the chessboard of our half; left click places it (Shift:
//   more of the same, drag with a Mauer: a whole row of wall). Right click,
//   Ctrl/Cmd+click or Esc cancel. Left click on anything shows it in the info
//   panel; on one of our buildings the card offers "Abreißen". Space: camera to
//   the Haupthaus.
//   Units: left click selects one of ours (Shift: add/remove, double click: all
//   of that kind on screen), dragging a frame selects all of ours inside.
//   1–6 select all our units of one kind (Hase, Reiter, Ritter, Mönch,
//   Katapult, Prophet; Shift adds; twice: camera there), 0 all of them.
//   Right click with units selected: walk there in formation, or attack what
//   is under the pointer. 7 / 8 / 9: formation Speerspitze, Reihen, Chaos —
//   of the selected units where they stand, or of the army if none.
//   G / T (or the toggles): the whole army gathers / attacks; this also takes
//   back the units led by hand. Esc: clear the selection, else pause.

import * as THREE from 'three';
import { Buildings, Units } from '../content.js';
import { Grid, Cell, W, H } from '../sim/grid.js';
import { Formations } from '../sim/army.js';
import { build, face } from '../view/paper.js';

// The build menu, a row per kind: defence (Q W E, R: demolish the selected
// building), production (A S D F, Z X), economy (V). Building ids from content.js.
const BuildCard = [
  ['wall', 'Verteidigung'], ['gate', 'Verteidigung'], ['tower', 'Verteidigung'], null,
  ['warren', 'Produktion'], ['stable', 'Produktion'], ['hall', 'Produktion'], ['chapel', 'Produktion'],
  ['workshop', 'Produktion'], ['starstable', 'Produktion'], null, ['mine', 'Wirtschaft'],
];
const DemolishSlot = 3;
const SlotCodes = ['KeyQ', 'KeyW', 'KeyE', 'KeyR', 'KeyA', 'KeyS', 'KeyD', 'KeyF', 'KeyZ', 'KeyX', 'KeyC', 'KeyV'];

export class Input {
  constructor(game) {
    this.game = game;
    this.card = new Array(12).fill(null);
    this.focus = null;     // what the info panel shows (unit, building, castle)
    this.deposit = null;
    this.placing = null;   // building def being placed
    this.painting = false;
    this.lastPainted = null;
    this.hint = null;
    this.mouse = [0, 0];
    this.shift = false;
    this.labels = SlotCodes.map((c) => c.slice(3));
    navigator.keyboard?.getLayoutMap?.().then((m) => { this.labels = SlotCodes.map((c) => (m.get(c) || c.slice(3)).toUpperCase()); }).catch(() => {});

    this.root = new THREE.Group();
    game.stage.scene.add(this.root);
    this.makeBoard();
    this.ghosts = new Map();
    this.ghost = null;
    this.ring = new THREE.Mesh(new THREE.RingGeometry(0.955, 1, 48), new THREE.MeshBasicMaterial({ color: 0x73ff73, transparent: true, opacity: 0.95, depthWrite: false }));
    this.ring.rotation.x = -Math.PI / 2;
    this.ring.renderOrder = 3;
    this.root.add(this.ring);
    this.hovered = null;
    this.bright = new WeakMap();

    // units led by hand
    this.selection = [];
    this.groupForm = 'rows';
    this.press = null;      // left button down: where, to tell a click from a frame
    this.boxEl = document.createElement('div');
    this.boxEl.id = 'selbox';
    document.body.appendChild(this.boxEl);
    this.selRings = [];
    this.selMat = new THREE.MeshBasicMaterial({ color: 0x73ff73, transparent: true, opacity: 0.9, depthWrite: false });
    this.selGeo = new THREE.RingGeometry(0.9, 1, 32);
    this.lastKind = { key: -1, at: 0 };

    const canvas = game.stage.renderer.domElement;
    canvas.addEventListener('pointerdown', (e) => this.down(e));
    window.addEventListener('pointermove', (e) => this.move(e));
    window.addEventListener('pointerup', (e) => this.up(e));
    canvas.addEventListener('contextmenu', (e) => e.preventDefault());
    canvas.addEventListener('wheel', (e) => { e.preventDefault(); game.camera.zoom(e.deltaY); }, { passive: false });
    window.addEventListener('keydown', (e) => this.key(e, true));
    window.addEventListener('keyup', (e) => this.key(e, false));
    window.addEventListener('blur', () => game.camera.keys.clear());
    document.addEventListener('mouseleave', () => { game.camera.mouse = null; });
  }

  get running() { return this.game.state === 'running'; }

  // ------------------------------------------------------------------ keys
  key(e, down) {
    const g = this.game;
    if (e.target && e.target.tagName === 'INPUT') return;
    this.shift = e.shiftKey;
    if (e.key.startsWith('Arrow')) { if (down) g.camera.keys.add(e.key); else g.camera.keys.delete(e.key); e.preventDefault(); return; }
    if (!down) return;
    g.sfx.unlock();
    if (g.state === 'over' && (e.code === 'KeyR' || e.code === 'Enter')) { g.restart(); return; }
    if (e.code === 'Escape') {
      if (g.state === 'paused') { g.sfx.play('click', 0.6, 0); g.togglePause(); return; }
      if (!this.running) return;
      g.sfx.play('click', 0.6, 0);
      if (this.placing) this.cancel();
      else if (this.selection.length) this.selection = [];
      else g.togglePause();
      return;
    }
    if (!this.running || e.repeat) return;
    if (e.code === 'Space') {
      const c = g.sim.castles[g.me];
      g.camera.jumpTo(c.x + Grid.ahead(c.x) * 10, c.z);
      e.preventDefault();
      return;
    }
    if (e.ctrlKey || e.metaKey || e.altKey) return;
    const digit = ['Digit0', 'Digit1', 'Digit2', 'Digit3', 'Digit4', 'Digit5', 'Digit6', 'Digit7', 'Digit8', 'Digit9'].indexOf(e.code);
    if (digit === 0) return this.selectKind(-1, e.shiftKey);
    if (digit >= 1 && digit <= 6) return this.selectKind(digit - 1, e.shiftKey);
    if (digit >= 7) return this.orderFormation(Formations[digit - 7]);
    if (e.code === 'KeyG') return this.orderArmy('gather');
    if (e.code === 'KeyT') return this.orderArmy('attack');
    const s = SlotCodes.indexOf(e.code);
    if (s >= 0) this.run(s);
  }

  orderArmy(stance) {
    const g = this.game;
    if (!this.running) return;
    const byHand = g.sim.units.some((u) => u.team === g.me && u.manual && !u.dead);
    if (g.sim.army.stance[g.me] === stance && !byHand) { g.sfx.play('click', 0.4, 0.05); return; }
    g.command({ c: 'stance', s: stance });
    this.selection = [];
    g.sfx.play(stance === 'attack' ? 'horn' : 'click', 0.7, 0);
    g.hud.notice(stance === 'attack' ? `Angriff! Auf die Burg ${g.foeNameOf()}!` : 'Sammeln vor der Burg!', stance === 'attack' ? 'enemy' : 'ally');
  }

  // with units selected: those form up where they stand; else the army's formation
  orderFormation(f) {
    if (!this.running) return;
    this.game.sfx.play('click', 0.6, 0.05);
    if (this.selection.length) {
      this.groupForm = f;
      this.game.command({ c: 'form', ids: this.selection.map((u) => u.id), f });
    } else this.game.command({ c: 'formation', f });
  }

  // ------------------------------------------------------------------ selecting units
  mine(u) { return u && u.type === 'unit' && !u.dead && u.team === this.game.me; }

  // k: index in Units (-1: all of ours); pressed twice quickly: camera there
  selectKind(k, add) {
    const g = this.game, now = performance.now();
    const units = g.sim.units.filter((u) => this.mine(u) && (k < 0 || u.def === Units[k]));
    if (!units.length) { g.sfx.play('deny', 0.4, 0); g.hud.notice(k < 0 ? 'Keine Truppen' : `Keine ${Units[k].name}`, 'enemy'); return; }
    if (this.lastKind.key === k && now - this.lastKind.at < 400) {
      const x = units.reduce((s, u) => s + u.x, 0) / units.length, z = units.reduce((s, u) => s + u.z, 0) / units.length;
      g.camera.jumpTo(x, z);
    }
    this.lastKind = { key: k, at: now };
    this.select(units, add);
  }

  select(units, add) {
    const set = new Set(add ? this.selection : []);
    for (const u of units) if (this.mine(u)) set.add(u);
    this.selection = [...set];
    this.focus = this.selection[0] || null;
    this.deposit = null;
    if (units.length) this.game.sfx.play('click', 0.45, 0.1);
  }

  // all of ours whose feet are inside the frame on screen
  boxSelect(x0, y0, x1, y1, add) {
    const [ax, bx] = [Math.min(x0, x1), Math.max(x0, x1)], [ay, by] = [Math.min(y0, y1), Math.max(y0, y1)];
    const cam = this.game.camera;
    const inside = this.game.sim.units.filter((u) => {
      if (!this.mine(u)) return false;
      const p = cam.toScreen(u.x, 0.6, u.z);
      return p && p[0] >= ax - 8 && p[0] <= bx + 8 && p[1] >= ay - 8 && p[1] <= by + 8;
    });
    if (!inside.length && !add) { this.selection = []; return; }
    this.select(inside, add);
  }

  // right click with units selected: attack what is under the pointer, or walk there
  orderSelected() {
    const g = this.game, ids = this.selection.map((u) => u.id);
    const h = this.pick(true);
    if (h && !h.dead && h.team !== g.me) {
      g.command({ c: 'attack', ids, t: h.id });
      g.fx.mark(h.x, h.z);
      g.sfx.play('horn', 0.35, 0.1);
      return;
    }
    const p = g.camera.groundAt(...this.mouse);
    if (!p) return;
    g.command({ c: 'move', ids, x: p[0], z: p[1], f: this.groupForm });
    g.fx.mark(p[0], p[1]);
    g.sfx.play('click', 0.5, 0.1);
  }

  run(i) {
    const c = this.card[i], g = this.game;
    if (!c || !this.running) return;
    if (c.reason) { g.sfx.play('deny', 0.6, 0); g.hud.notice(c.reason, 'enemy'); return; }
    g.sfx.play('click', 0.6, 0);
    c.run();
  }

  // ------------------------------------------------------------------ card
  updateCard() {
    const g = this.game, sim = g.sim, me = g.me;
    this.card.fill(null);
    BuildCard.forEach((entry, i) => {
      if (!entry) return;
      const def = Buildings.find((d) => d.id === entry[0]);
      if (!def) return;
      this.card[i] = { name: def.name, blurb: `${entry[1]}. ${def.blurb}`, icon: def.icon, gold: def.gold, key: this.labels[i],
        reason: sim.shortfall(me, def.gold), active: this.placing === def, run: () => this.beginPlace(def) };
    });
    const b = this.focus;
    if (b && b.type === 'building' && b.team === me && !b.dead) {
      const back = Math.round(b.def.gold * (b.building ? 0.75 : 0.5));
      this.card[DemolishSlot] = { name: b.building ? 'Bau abbrechen' : 'Abreißen', blurb: `${b.def.name} abreißen. ${back} Gold kommen zurück.`,
        icon: 'Cmd_Cancel', gold: 0, key: this.labels[DemolishSlot], reason: null,
        run: () => { g.command({ c: 'demolish', id: b.id }); this.focus = null; } };
    }
  }

  // ------------------------------------------------------------------ placing
  beginPlace(def) {
    this.placing = def;
    this.painting = false;
    if (this.ghost) this.ghost.visible = false;
    this.ghost = this.ghostOf(def);
    this.hint = def.kind === 'Wall' ? 'MAUER: KLICKEN ODER ZIEHEN FÜR EINE REIHE · RECHTSKLICK/ESC: ABBRECHEN'
      : def.kind === 'Gate' ? 'TOR: IN EINE EIGENE MAUER SETZEN · SHIFT: MEHRERE · RECHTSKLICK/ESC: ABBRECHEN'
        : 'BAUEN: KLICK AUFS BRETT · SHIFT: MEHRERE · RECHTSKLICK/ESC: ABBRECHEN';
  }

  cancel() {
    this.placing = null;
    this.painting = false;
    this.clearPlan();
    this.hint = null;
    if (this.ghost) this.ghost.visible = false;
    this.ghost = null;
  }

  // a see-through copy of the building, green where it fits, red where not
  ghostOf(def) {
    let g = this.ghosts.get(def);
    if (g) return g;
    g = build(this.game.scene.templates[def.template].root);
    g.userData.mats = [];
    g.traverse((o) => {
      if (!o.isMesh) return;
      // unlit and not tone-mapped: the bright exposure would wash it out
      const m = new THREE.MeshBasicMaterial({ map: o.material.map, alphaTest: 0.3, transparent: true, opacity: 0.85, depthWrite: false, side: THREE.DoubleSide, toneMapped: false });
      o.material = m;
      o.renderOrder = 5; // over the chessboard
      o.castShadow = false;
      g.userData.mats.push(m);
    });
    g.visible = false;
    this.root.add(g);
    this.ghosts.set(def, g);
    return g;
  }

  updateGhost() {
    const def = this.placing, g = this.ghost;
    this.spot = null;
    if (!def || !g) return;
    const p = this.overUI ? null : this.game.camera.groundAt(...this.mouse);
    if (!p) { g.visible = false; return; }
    const spot = this.game.sim.check(def, this.game.me, p[0], p[1]);
    this.spot = spot;
    g.visible = !this.painting;   // while a wall is dragged out, its blocks show instead
    g.position.set(spot.x, 0, -spot.z);
    if (def.kind !== 'Wall' && def.kind !== 'Gate') {
      const [dx, dz] = Math.abs(spot.z) > 3 ? [0, -Math.sign(spot.z)] : [-Math.sign(spot.x || 1), 0];
      g.rotation.y = -Math.atan2(dx, dz);
      face(g);
    }
    for (const m of g.userData.mats) m.color.setRGB(...(spot.ok ? [0.8, 1, 0.8] : [1, 0.55, 0.5]));
  }

  tryPlace(keepGoing, quiet) {
    const g = this.game, def = this.placing, spot = this.spot;
    if (!def || !spot) return;
    if (!spot.ok) {
      if (quiet) return;
      g.sfx.play('deny', 0.6, 0);
      g.hud.notice(spot.reason, 'enemy');
      return;
    }
    if (g.sim.gold[g.me] < def.gold) {
      g.sfx.play('deny', 0.6, 0);
      g.hud.notice('Zu wenig Gold', 'enemy');
      this.cancel();
      return;
    }
    g.command({ c: 'build', d: Buildings.indexOf(def), x: spot.x, z: spot.z });
    this.lastPainted = spot.min.join(',');
    if (!quiet) g.fx.mark(spot.x, spot.z);
    g.sfx.play('build', quiet ? 0.25 : 0.4, 0.05);
    if (!keepGoing) this.cancel();
  }

  // ------------------------------------------------------------------ dragging out a wall
  // The row runs from where the button went down along the longer side towards
  // the pointer; each square shows as a see-through block, green where it can be
  // built (in order, as long as the gold lasts), red where not.
  updatePlan() {
    const g = this.game, from = this.planFrom, spot = this.spot;
    if (!from || !spot) return;
    const to = spot.min, key = from.join(',') + '>' + to.join(',');
    if (key === this.planKey) return;
    this.planKey = key;
    const dx = to[0] - from[0], dz = to[1] - from[1], cells = [];
    const n = Math.max(Math.abs(dx), Math.abs(dz)), alongX = Math.abs(dx) >= Math.abs(dz);
    for (let k = 0; k <= n; k++)
      cells.push(alongX ? [from[0] + Math.sign(dx) * k, from[1]] : [from[0], from[1] + Math.sign(dz) * k]);
    this.plan = g.sim.planWall(g.me, cells);
    this.plan.alongX = alongX || n === 0;
    this.showPlan();
  }

  showPlan() {
    const plan = this.plan || [];
    if (!this.planBlocks) {
      this.planBlocks = [];
      this.planGeo = new THREE.BoxGeometry(Cell * 0.98, 2.2, 0.35).translate(0, 1.1, 0);
      this.planMats = [true, false].map((ok) => new THREE.MeshBasicMaterial({ color: ok ? 0x6fcf5f : 0xe0503c, transparent: true, opacity: 0.45, depthWrite: false, toneMapped: false }));
    }
    while (this.planBlocks.length < plan.length) {
      const m = new THREE.Mesh(this.planGeo, this.planMats[0]);
      m.renderOrder = 6;
      this.root.add(m);
      this.planBlocks.push(m);
    }
    this.planBlocks.forEach((m, i) => {
      const p = plan[i];
      m.visible = !!p;
      if (!p) return;
      m.material = this.planMats[p.ok ? 0 : 1];
      m.position.set(p.x, 0, -p.z);
      m.rotation.y = plan.alongX ? 0 : Math.PI / 2;
    });
    if (this.ghost) this.ghost.visible = !plan.length && this.ghost.visible;
    const cost = plan.filter((p) => p.ok).length * (this.placing ? this.placing.gold : 0);
    this.hint = plan.length ? `MAUER: ${plan.filter((p) => p.ok).length} FELDER · ${cost} GOLD · LOSLASSEN: BAUEN · RECHTSKLICK/ESC: ABBRECHEN` : this.hint;
  }

  clearPlan() {
    this.plan = null;
    this.planFrom = null;
    this.planKey = null;
    if (this.planBlocks) for (const m of this.planBlocks) m.visible = false;
    if (this.placing && this.placing.kind === 'Wall')
      this.hint = 'MAUER: KLICKEN ODER ZIEHEN FÜR EINE REIHE · RECHTSKLICK/ESC: ABBRECHEN';
  }

  // builds the planned row; false if none of it could be built
  buildPlan() {
    const g = this.game, def = this.placing, plan = this.plan || [];
    const good = plan.filter((p) => p.ok);
    if (!good.length) {
      const bad = plan.find((p) => !p.ok);
      g.sfx.play('deny', 0.6, 0);
      if (bad) g.hud.notice(bad.reason, 'enemy');
      return false;
    }
    for (const p of good) {
      g.command({ c: 'build', d: Buildings.indexOf(def), x: p.x, z: p.z });
      g.fx.mark(p.x, p.z);
    }
    g.sfx.play('build', 0.45, 0.05);
    return true;
  }

  // ------------------------------------------------------------------ pointer
  down(e) {
    const g = this.game;
    g.sfx.unlock();
    if (!this.running) return;
    this.mouse = [e.clientX, e.clientY];
    if (e.button === 1) { e.preventDefault(); g.camera.dragAnchor = null; this.middle = true; return; }
    const right = e.button === 2 || (e.button === 0 && (e.ctrlKey || e.metaKey));
    if (right) {
      this.painting = false;
      this.press = null;
      if (this.placing) this.cancel();
      else if (this.selection.length) this.orderSelected();
      else { this.focus = null; this.deposit = null; }
      return;
    }
    if (e.button !== 0) return;
    if (this.placing) {
      this.updateGhost();
      if (this.placing.kind === 'Wall') {
        // walls: drag out a row; it is shown first and built when the button is let go
        if (!this.spot) return;
        this.painting = true;
        this.planFrom = [...this.spot.min];
        this.updatePlan();
        return;
      }
      this.tryPlace(e.shiftKey, false);
      return;
    }
    this.press = { x: e.clientX, y: e.clientY, box: false };
  }

  move(e) {
    this.mouse = [e.clientX, e.clientY];
    this.shift = e.shiftKey;
    const t = e.target;
    this.overUI = !(t === this.game.stage.renderer.domElement);
    this.game.camera.mouse = this.overUI ? null : this.mouse;
    if (this.middle) { this.game.camera.dragTo(e.clientX, e.clientY); return; }
    const p = this.press;
    if (p && (e.buttons & 1)) {
      if (!p.box && Math.hypot(e.clientX - p.x, e.clientY - p.y) > 8) p.box = true;
      if (p.box) {
        const s = this.boxEl.style;
        s.display = 'block';
        s.left = Math.min(p.x, e.clientX) + 'px'; s.top = Math.min(p.y, e.clientY) + 'px';
        s.width = Math.abs(e.clientX - p.x) + 'px'; s.height = Math.abs(e.clientY - p.y) + 'px';
      }
    }
    if (this.painting && this.placing && (e.buttons & 1)) {
      this.updateGhost();
      this.updatePlan();
    }
  }

  up(e) {
    if (e.button === 1) { this.middle = false; this.game.camera.dragAnchor = null; }
    if (e.button === 0 && this.press) {
      const p = this.press;
      this.press = null;
      this.boxEl.style.display = 'none';
      if (this.running) {
        if (p.box) this.boxSelect(p.x, p.y, e.clientX, e.clientY, e.shiftKey);
        else this.clickSelect(e.shiftKey);
      }
    }
    if (e.button === 0 && this.painting) {
      this.painting = false;
      const built = this.buildPlan();
      this.clearPlan();
      if (!e.shiftKey && built) this.cancel();
    }
  }

  // ------------------------------------------------------------------ picking
  // how close the pointer is to a thing, in units of its size on screen (< 1: on it)
  screenScore(x, y, z, r, minPx) {
    const cam = this.game.camera, p = cam.toScreen(x, y, z);
    if (!p) return Infinity;
    const right = new THREE.Vector3().setFromMatrixColumn(cam.cam.matrixWorld, 0);
    const q = cam.toScreen(x + right.x * r, y + right.y * r, z - right.z * r);
    const pr = Math.max(minPx * window.innerHeight / 1080, q ? Math.hypot(q[0] - p[0], q[1] - p[1]) : 0);
    return Math.hypot(this.mouse[0] - p[0], this.mouse[1] - p[1]) / pr;
  }

  // strict: only what the pointer is really over on screen (for the attack
  // cursor and attack orders), not also the ground round a building
  pick(strict = false) {
    const sim = this.game.sim, gp = this.game.camera.groundAt(...this.mouse) || [1e9, 1e9];
    let unit = null, bu = 1, struct = null, bs = 1;
    for (const u of sim.units) {
      if (u.dead) continue;
      const s = this.screenScore(u.x, 0.8, u.z, u.radius + 0.55, 22);
      if (s < bu) { bu = s; unit = u; }
    }
    for (const h of [...sim.buildings, ...sim.castles]) {
      if (h.dead) continue;
      const pic = Math.min(this.screenScore(h.x, 1.6, h.z, h.radius * 0.9, 30), this.overPicture(h) ? 0.95 : Infinity);
      const s = strict ? pic : Math.min(pic, Math.hypot(gp[0] - h.x, gp[1] - h.z) / (h.radius * 0.95));
      if (s < bs) { bs = s; struct = h; }
    }
    return unit || struct;
  }

  // is the pointer over the picture of building/castle h (its box on screen)?
  overPicture(h) {
    const g = this.game, obj = h.type === 'castle' ? g.world.castles[h.team] : g.actors.objs.get(h.id);
    if (!obj) return false;
    const ud = obj.userData, now = g.time ?? performance.now() / 1000;
    if (!ud.box || now - ud.boxAt > 1) { ud.box = new THREE.Box3().setFromObject(obj); ud.boxAt = now; } // buildings stand still
    const b = ud.box, cam = this.game.camera;
    let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity;
    for (const x of [b.min.x, b.max.x]) for (const y of [b.min.y, b.max.y]) for (const z of [b.min.z, b.max.z]) {
      const p = cam.toScreen(x, y, -z);
      if (!p) return false;
      x0 = Math.min(x0, p[0]); x1 = Math.max(x1, p[0]); y0 = Math.min(y0, p[1]); y1 = Math.max(y1, p[1]);
    }
    // the box is a little generous round tilted pictures: shrink it a bit
    const sx = (x1 - x0) * 0.08, sy = (y1 - y0) * 0.06;
    const [mx, my] = this.mouse;
    return mx > x0 + sx && mx < x1 - sx && my > y0 + sy && my < y1 - sy;
  }

  pickDeposit() {
    const gp = this.game.camera.groundAt(...this.mouse) || [1e9, 1e9];
    for (const d of this.game.sim.deposits)
      if (Math.hypot(gp[0] - d.x, gp[1] - d.z) < 2.4 || this.screenScore(d.x, 0.6, d.z, 1.8, 20) < 1) return d;
    return null;
  }

  clickSelect(add) {
    const h = this.pick(), now = performance.now();
    if (this.mine(h)) {
      // double click: all of that kind on screen
      if (this.lastClick && this.lastClick.u === h && now - this.lastClick.at < 350) {
        const cam = this.game.camera, w = window.innerWidth, hh = window.innerHeight;
        this.select(this.game.sim.units.filter((u) => {
          if (!this.mine(u) || u.def !== h.def) return false;
          const p = cam.toScreen(u.x, 0.6, u.z);
          return p && p[0] >= 0 && p[0] <= w && p[1] >= 0 && p[1] <= hh;
        }), add);
        this.focus = h;
      } else if (add && this.selection.includes(h)) {
        this.selection = this.selection.filter((u) => u !== h);
        this.focus = this.selection[0] || null;
      } else this.select([h], add);
      this.lastClick = { u: h, at: now };
      return;
    }
    this.lastClick = null;
    if (!add) this.selection = [];
    this.focus = null; this.deposit = null;
    if (h) { this.focus = h; this.game.sfx.play('click', 0.4, 0.1); return; }
    this.deposit = this.pickDeposit();
  }

  // ------------------------------------------------------------------ per frame
  update(dt, time) {
    const g = this.game;
    if (this.focus && this.focus.dead) this.focus = null;
    this.selection = this.selection.filter((u) => this.mine(u)); // dead, or preached over to the enemy
    if (this.focus && this.focus.type === 'unit' && this.selection.length && !this.selection.includes(this.focus)) this.focus = this.selection[0];
    if (!this.placing) this.hint = this.selection.length
      ? `${this.selection.length} AUSGEWÄHLT · RECHTSKLICK: HINGEHEN / ANGREIFEN · 7 8 9: FORMATION · G / T: ZURÜCK INS HEER` : null;
    if (this.running) {
      this.updateCard();
      this.updateGhost();
    } else if (this.placing) this.cancel();
    this.updateHover(time);
    this.updateRing();
    this.updateSelRings();
    this.drawBoard(g.state === 'running' || g.state === 'paused', this.running && !!this.placing);
  }

  updateRing() {
    const h = this.focus, d = this.deposit, me = this.game.me;
    const show = (this.running || this.game.state === 'paused') && (h || d) && !this.selection.includes(h);
    this.ring.visible = !!show;
    if (!show) return;
    const [x, z, r] = h ? [h.x, h.z, h.radius + (h.structure ? 0.4 : 0.3)] : [d.x, d.z, 2.2];
    this.ring.position.set(x, 0.07, -z);
    this.ring.scale.setScalar(r);
    this.ring.material.color.set(h ? (h.team === me ? 0x73ff73 : 0xC8463D) : 0xF2B634);
  }

  // a green ring under every selected unit
  updateSelRings() {
    const g = this.game, show = this.running || g.state === 'paused';
    const sel = show ? this.selection : [];
    while (this.selRings.length < sel.length) {
      const r = new THREE.Mesh(this.selGeo, this.selMat);
      r.rotation.x = -Math.PI / 2;
      r.renderOrder = 3;
      this.root.add(r);
      this.selRings.push(r);
    }
    this.selRings.forEach((r, i) => {
      const u = sel[i];
      r.visible = !!u;
      if (!u) return;
      const o = g.actors.objs.get(u.id);
      if (o) r.position.set(o.position.x, 0.07, o.position.z); else r.position.set(u.x, 0.07, -u.z);
      r.scale.setScalar(u.radius + 0.3);
    });
  }

  // Warcraft-style: whatever the pointer is over lights up a little; with
  // units selected, an enemy under the pointer gets the attack cursor
  updateHover(time) {
    let obj = null, foe = false;
    if (this.running && !this.overUI && !this.placing) {
      const h = this.pick();
      const g = this.game;
      const f = this.selection.length ? this.pick(true) : null;
      foe = !!(f && !f.dead && f.team !== g.me);
      if (h) obj = h.type === 'castle' ? g.world.castles[h.team] : g.actors.objs.get(h.id);
      else {
        const d = this.pickDeposit();
        if (d) obj = d.mine ? g.actors.objs.get(d.mine.id) : g.world.depositAt(d.x, d.z);
      }
    }
    if (foe !== this.attackCursor) { this.attackCursor = foe; document.body.classList.toggle('attack-cursor', foe); }
    if (obj !== this.hovered) {
      if (this.hovered) this.hovered.traverse((o) => { if (o.isMesh && o.userData.plain) { o.material = o.userData.plain; o.userData.plain = null; } });
      this.hovered = obj;
      if (obj) obj.traverse((o) => {
        if (!o.isMesh || !o.material.map || o.material.transparent) return;
        let b = this.bright.get(o.material);
        if (!b) { b = o.material.clone(); this.bright.set(o.material, b); }
        o.userData.plain = o.material;
        o.material = b;
      });
    }
    if (obj) {
      const k = 1.22 + 0.07 * Math.sin(time * 7);
      obj.traverse((o) => { if (o.isMesh && o.userData.plain) o.material.color.setRGB(k, k * 0.97, k * 0.86); });
    }
  }

  // ------------------------------------------------------------------ the chessboard
  // The whole board in faint light and dark squares, always. While placing,
  // our half shows up stronger: taken squares red, the squares under the
  // building green or red, our Sammelplatz blue, walls a Tor can go into gold.
  makeBoard() {
    const n = W * H, pos = new Float32Array(n * 4 * 3), idx = new Uint32Array(n * 6);
    this.boardColors = new Float32Array(n * 4 * 4);
    const h = Cell * 0.5 - 0.08;
    this.cells = [];
    let i = 0;
    for (let x = 0; x < W; x++)
      for (let y = 0; y < H; y++, i++) {
        this.cells.push([x, y]);
        const [cx, cz] = Grid.center(x, y);
        const v = [[-h, -h], [-h, h], [h, h], [h, -h]];
        v.forEach(([a, b], k) => pos.set([cx + a, 0.06, -(cz + b)], (i * 4 + k) * 3));
        idx.set([i * 4, i * 4 + 2, i * 4 + 1, i * 4, i * 4 + 3, i * 4 + 2], i * 6);
      }
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.BufferAttribute(pos, 3));
    g.setAttribute('color', new THREE.BufferAttribute(this.boardColors, 4));
    g.setIndex(new THREE.BufferAttribute(idx, 1));
    this.board = new THREE.Mesh(g, new THREE.MeshBasicMaterial({ vertexColors: true, transparent: true, depthWrite: false, side: THREE.DoubleSide, toneMapped: false }));
    this.board.renderOrder = 2;
    this.board.frustumCulled = false;
    this.root.add(this.board);
  }

  drawBoard(show, placing) {
    this.board.visible = !!show;
    if (!show) return;
    const sim = this.game.sim, me = this.game.me, gr = sim.grid, def = this.placing, spot = this.spot;
    const n = spot ? spot.cells : 1;
    const C = this.boardColors;
    this.cells.forEach(([x, y], i) => {
      const dark = ((x + y) & 1) === 0;
      const ours = placing && Grid.inHalf(me, x);
      let c = ours ? (dark ? [0.24, 0.17, 0.1, 0.035] : [1, 0.97, 0.88, 0.07]) : (dark ? [0.24, 0.17, 0.1, 0.02] : [1, 0.97, 0.88, 0.02]);
      if (ours) {
        if (gr.rallyYard(x, y)) c = dark ? [0.243, 0.486, 0.788, 0.14] : [0.51, 0.67, 0.86, 0.14];
        const occ = gr.at(x, y);
        const wallSlot = occ && occ.def.kind === 'Wall' && occ.team === me && def && (def.kind === 'Gate' || def.kind === 'Tower') && def.cells === 1;
        if (gr.castleYard(x, y) || (occ && !wallSlot) || (def && def.kind !== 'Mine' && gr.veinAt(x, y))) c = [0.7, 0.22, 0.15, 0.07];
        else if (wallSlot) c = [0.95, 0.8, 0.3, 0.25];
        if (spot && this.ghost && this.ghost.visible && x >= spot.min[0] && x < spot.min[0] + n && y >= spot.min[1] && y < spot.min[1] + n)
          c = spot.ok ? [0.35, 0.85, 0.35, 0.25] : [0.9, 0.25, 0.2, 0.25];
        const planned = this.plan && this.plan.find((p) => p.cx === x && p.cz === y);
        if (planned) c = planned.ok ? [0.35, 0.85, 0.35, 0.3] : [0.9, 0.25, 0.2, 0.3];
      }
      for (let k = 0; k < 4; k++) C.set(c, (i * 4 + k) * 4);
    });
    this.board.geometry.attributes.color.needsUpdate = true;
  }
}
