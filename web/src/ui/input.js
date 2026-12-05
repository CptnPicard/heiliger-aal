// Controls of a building game: the units fight on their own, the player builds.
//   The command card offers every building (keys Q W E R / A S D F / Y X C V).
//   Choosing one shows the chessboard of our half; left click places it (Shift:
//   more of the same, drag with a Mauer: a whole row of wall). Right click,
//   Ctrl/Cmd+click or Esc cancel. Left click on anything shows it in the info
//   panel; on one of our buildings the card offers "Abreißen". Space: camera to
//   the Haupthaus. 1 / 2 (or the toggles): the army gathers / attacks;
//   3 / 4 / 5: formation Speerspitze, Reihen, Chaos. Esc pauses.

import * as THREE from 'three';
import { Buildings } from '../content.js';
import { Grid, Cell, W, H } from '../sim/grid.js';
import { Formations } from '../sim/army.js';
import { build, face } from '../view/paper.js';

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
      if (this.placing) this.cancel(); else g.togglePause();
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
    const digit = ['Digit1', 'Digit2', 'Digit3', 'Digit4', 'Digit5'].indexOf(e.code);
    if (digit === 0) return this.orderArmy('gather');
    if (digit === 1) return this.orderArmy('attack');
    if (digit >= 2) return this.orderFormation(Formations[digit - 2]);
    const s = SlotCodes.indexOf(e.code);
    if (s >= 0) this.run(s);
  }

  orderArmy(stance) {
    const g = this.game;
    if (!this.running) return;
    if (g.sim.army.stance[g.me] === stance) { g.sfx.play('click', 0.4, 0.05); return; }
    g.command({ c: 'stance', s: stance });
    g.sfx.play(stance === 'attack' ? 'horn' : 'click', 0.7, 0);
    g.hud.notice(stance === 'attack' ? `Angriff! Auf die Burg ${g.foeNameOf()}!` : 'Sammeln vor der Burg!', stance === 'attack' ? 'enemy' : 'ally');
  }

  orderFormation(f) {
    if (!this.running) return;
    this.game.sfx.play('click', 0.6, 0.05);
    this.game.command({ c: 'formation', f });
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
    Buildings.forEach((def, i) => {
      if (i >= 11) return;
      this.card[i] = { name: def.name, blurb: def.blurb, icon: def.icon, gold: def.gold, key: this.labels[i],
        reason: sim.shortfall(me, def.gold), active: this.placing === def, run: () => this.beginPlace(def) };
    });
    const b = this.focus;
    if (b && b.type === 'building' && b.team === me && !b.dead) {
      const back = Math.round(b.def.gold * (b.building ? 0.75 : 0.5));
      this.card[11] = { name: b.building ? 'Bau abbrechen' : 'Abreißen', blurb: `${b.def.name} abreißen. ${back} Gold kommen zurück.`,
        icon: 'Cmd_Cancel', gold: 0, key: this.labels[11], reason: null,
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
    g.visible = true;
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
      if (this.placing) this.cancel(); else { this.focus = null; this.deposit = null; }
      return;
    }
    if (e.button !== 0) return;
    if (this.placing) {
      this.updateGhost();
      this.painting = this.placing.kind === 'Wall';
      this.lastPainted = null;
      this.tryPlace(e.shiftKey || this.painting, false);
      return;
    }
    this.clickSelect();
  }

  move(e) {
    this.mouse = [e.clientX, e.clientY];
    this.shift = e.shiftKey;
    const t = e.target;
    this.overUI = !(t === this.game.stage.renderer.domElement);
    this.game.camera.mouse = this.overUI ? null : this.mouse;
    if (this.middle) { this.game.camera.dragTo(e.clientX, e.clientY); return; }
    if (this.painting && this.placing && (e.buttons & 1)) {
      this.updateGhost();
      if (this.spot && this.spot.min.join(',') !== this.lastPainted) this.tryPlace(true, true);
    }
  }

  up(e) {
    if (e.button === 1) { this.middle = false; this.game.camera.dragAnchor = null; }
    if (e.button === 0 && this.painting) {
      this.painting = false;
      if (!e.shiftKey) this.cancel();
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

  pick() {
    const sim = this.game.sim, gp = this.game.camera.groundAt(...this.mouse) || [1e9, 1e9];
    let unit = null, bu = 1, struct = null, bs = 1;
    for (const u of sim.units) {
      if (u.dead) continue;
      const s = this.screenScore(u.x, 0.8, u.z, u.radius + 0.55, 22);
      if (s < bu) { bu = s; unit = u; }
    }
    for (const h of [...sim.buildings, ...sim.castles]) {
      if (h.dead) continue;
      const s = Math.min(this.screenScore(h.x, 1.6, h.z, h.radius * 0.9, 30), Math.hypot(gp[0] - h.x, gp[1] - h.z) / (h.radius * 0.95));
      if (s < bs) { bs = s; struct = h; }
    }
    return unit || struct;
  }

  pickDeposit() {
    const gp = this.game.camera.groundAt(...this.mouse) || [1e9, 1e9];
    for (const d of this.game.sim.deposits)
      if (Math.hypot(gp[0] - d.x, gp[1] - d.z) < 2.4 || this.screenScore(d.x, 0.6, d.z, 1.8, 20) < 1) return d;
    return null;
  }

  clickSelect() {
    const h = this.pick();
    this.focus = null; this.deposit = null;
    if (h) { this.focus = h; this.game.sfx.play('click', 0.4, 0.1); return; }
    this.deposit = this.pickDeposit();
  }

  // ------------------------------------------------------------------ per frame
  update(dt, time) {
    const g = this.game;
    if (this.focus && this.focus.dead) this.focus = null;
    if (this.running) {
      this.updateCard();
      this.updateGhost();
    } else if (this.placing) this.cancel();
    this.updateHover(time);
    this.updateRing();
    this.drawBoard(g.state === 'running' || g.state === 'paused', this.running && !!this.placing);
  }

  updateRing() {
    const h = this.focus, d = this.deposit, me = this.game.me;
    const show = (this.running || this.game.state === 'paused') && (h || d);
    this.ring.visible = !!show;
    if (!show) return;
    const [x, z, r] = h ? [h.x, h.z, h.radius + (h.structure ? 0.4 : 0.3)] : [d.x, d.z, 2.2];
    this.ring.position.set(x, 0.07, -z);
    this.ring.scale.setScalar(r);
    this.ring.material.color.set(h ? (h.team === me ? 0x73ff73 : 0xC8463D) : 0xF2B634);
  }

  // Warcraft-style: whatever the pointer is over lights up a little
  updateHover(time) {
    let obj = null;
    if (this.running && !this.overUI && !this.placing) {
      const h = this.pick();
      const g = this.game;
      if (h) obj = h.type === 'castle' ? g.world.castles[h.team] : g.actors.objs.get(h.id);
      else {
        const d = this.pickDeposit();
        if (d) obj = d.mine ? g.actors.objs.get(d.mine.id) : g.world.depositAt(d.x, d.z);
      }
    }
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
      }
      for (let k = 0; k < 4; k++) C.set(c, (i * 4 + k) * 4);
    });
    this.board.geometry.attributes.color.needsUpdate = true;
  }
}
