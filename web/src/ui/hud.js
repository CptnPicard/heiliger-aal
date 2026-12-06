// The HUD in HTML (see index.html and style.css): gold and units on top, the
// troop count and time, notices, the minimap, the army toggles, the info panel
// for what is selected, the command card with its tooltip, health bars,
// speech bubbles and floating numbers over the battlefield, and the title,
// pause and end screens.

import * as THREE from 'three';
import { Economy, Units, Buildings, teamName, opponent } from '../content.js';
import { Formations } from '../sim/army.js';

const $ = (id) => document.getElementById(id);
const Ink = { gold: 'var(--ochre)', enemy: 'var(--red)', ally: 'var(--blue)', tower: 'var(--rubric)', snow: 'var(--ink)' };
const inked = (c) => Ink[c] || c;
const TeamColor = ['#3E7CC9', '#C8463D'];
const TeamInk = ['var(--blue)', 'var(--red)'];
const BarShowFor = 2.5, BarFade = 0.6, HpPerTick = 25;

export class Hud {
  constructor(game) {
    this.game = game;
    this.goldShown = 0;
    this.noticeUntil = 0;
    this.floaters = [];
    this.bars = new Map();   // id -> { el, fill, trail, t01, seenHp, changed, height, measured }
    this.world = $('world');
    this.mini = $('minimap').querySelector('canvas');
    this.miniCtx = this.mini.getContext('2d');
    this.mapRect = game.scene.mapRect;
    this.buildCard();
    this.buildArmy();
    this.resize();
    window.addEventListener('resize', () => this.resize());

    $('volMusic').value = game.sfx.musicGain;
    $('volSfx').value = game.sfx.sfxGain;
    $('volMusic').oninput = (e) => game.sfx.setVolumes(+e.target.value, game.sfx.sfxGain);
    $('brightness').value = game.stage.brightness;
    $('brightness').oninput = (e) => game.stage.setBrightness(+e.target.value);
    $('volSfx').oninput = (e) => { game.sfx.setVolumes(game.sfx.musicGain, +e.target.value); game.sfx.play('blip', 0.6); };
    $('resumeBtn').onclick = () => game.togglePause();
    $('restartBtn').onclick = () => game.restart();
    $('quitBtn').onclick = () => game.toTitle();
    $('againBtn').onclick = () => game.restart();

    // minimap: click or drag moves the camera there
    const mm = $('minimap');
    const jump = (e) => {
      const r = mm.getBoundingClientRect();
      const u = Math.max(0, Math.min(1, (e.clientX - r.left) / r.width)), v = Math.max(0, Math.min(1, (e.clientY - r.top) / r.height));
      const [x0, z0, x1, z1] = this.mapRect;
      game.camera.jumpTo(x0 + u * (x1 - x0), z1 - v * (z1 - z0) + 2);
    };
    mm.addEventListener('pointerdown', (e) => { if (e.button !== 0) { game.input.cancel(); return; } mm.setPointerCapture(e.pointerId); jump(e); });
    mm.addEventListener('pointermove', (e) => { if (e.buttons & 1) jump(e); });
  }

  resize() {
    const s = Math.sqrt((window.innerWidth / 1920) * (window.innerHeight / 1080));
    this.scale = s;
    document.documentElement.style.setProperty('--s', s);
  }

  // ------------------------------------------------------------------ building the panels
  buildCard() {
    const card = $('card');
    this.slots = [];
    for (let i = 0; i < 12; i++) {
      const el = document.createElement('div');
      el.className = 'cslot slot empty';
      el.innerHTML = '<img class="icon" alt=""><div class="cost"></div><div class="prog"></div><div class="dim"></div><div class="frame"></div><span class="badge"></span>';
      el.addEventListener('pointerdown', (e) => { e.stopPropagation(); if (e.button === 0) this.game.input.run(i); });
      el.addEventListener('pointerenter', () => { this.hoverSlot = i; });
      el.addEventListener('pointerleave', () => { if (this.hoverSlot === i) this.hoverSlot = -1; });
      card.appendChild(el);
      this.slots.push({ el, icon: el.querySelector('.icon'), cost: el.querySelector('.cost'), dim: el.querySelector('.dim'),
        badge: el.querySelector('.badge'), prog: el.querySelector('.prog'), last: null });
    }
    this.hoverSlot = -1;
  }

  buildArmy() {
    const forms = $('forms');
    const names = { spearhead: 'Speerspitze', rows: 'Reihen', chaos: 'Chaos' };
    Formations.forEach((f, i) => {
      const b = document.createElement('button');
      b.className = 'btn toggle form gold';
      b.dataset.form = f;
      b.title = names[f];
      b.innerHTML = `<span class="badge">${i + 7}</span>${formationDots(f)}`;
      forms.appendChild(b);
    });
    for (const b of document.querySelectorAll('#army .toggle'))
      b.addEventListener('pointerdown', (e) => {
        e.stopPropagation();
        if (b.dataset.stance) this.game.input.orderArmy(b.dataset.stance);
        else this.game.input.orderFormation(b.dataset.form);
      });
  }

  // ------------------------------------------------------------------ screens
  show(state) {
    $('title').classList.toggle('hidden', state !== 'title');
    $('hud').classList.toggle('hidden', state !== 'running' && state !== 'paused');
    $('pause').classList.toggle('hidden', state !== 'paused');
    $('endScreen').classList.toggle('hidden', state !== 'over');
    this.world.classList.toggle('hidden', state !== 'running' && state !== 'paused');
    if (state === 'title') this.clearWorld();
  }

  clearWorld() {
    for (const f of this.floaters) f.el.remove();
    this.floaters = [];
    for (const b of this.bars.values()) b.el.remove();
    this.bars.clear();
  }

  showEnd(won, sim, me) {
    const t = $('endTitle');
    t.textContent = won ? 'DER AAL IST UNSER!' : 'SIE IST EINE EX-BURG.';
    t.style.color = won ? 'var(--ochre)' : 'var(--rubric)';
    t.style.fontSize = won ? '' : '100px'; // the longer defeat line fits on one line
    $('endSub').textContent = won ? `Das Haupthaus der ${this.game.foeName()} liegt in Trümmern. Halleluja!`
      : 'Hinüber. Ganz und gar. Da hilft auch kein Rütteln mehr.';
    $('endStats').textContent = `Zeit ${clock(sim.time)}   ·   Besiegte Feinde: ${sim.kills[me]}   ·   Gebäude gebaut: ${sim.built[me]}`;
    t.animate([{ transform: 'scale(0)' }, { transform: 'scale(1.1)', offset: 0.7 }, { transform: 'scale(1)' }], { duration: 350, easing: 'ease-out' });
    const eel = $('endEel');
    eel.classList.toggle('hidden', !won);
    if (won) eel.animate([{ opacity: 0, translate: '0 120px' }, { opacity: 1, translate: '0 0' }], { duration: 600, easing: 'ease-out' });
    this.flash(won ? '#f3ead3' : '#C8463D', 0.45, 120);
  }

  flash(color, alpha, ms) {
    const f = $('flash');
    f.style.background = color;
    f.animate([{ opacity: alpha }, { opacity: 0 }], { duration: ms });
  }

  // two lines when the battle starts
  async opening() {
    const d = $('dialog');
    const line = async (text, color, s) => {
      d.textContent = text; d.style.color = color; d.style.opacity = 1;
      await wait(s * 1000); d.style.opacity = 0; await wait(250);
    };
    await wait(600);
    const sfx = this.game.sfx;
    sfx.duck(true);   // the music steps back for both lines
    sfx.speak('en_start');
    await line('Engländer:  „Gebt uns den Heiligen Gral!“', 'var(--blue)', 2.4);
    sfx.speak('fr_start');
    await line('Franzosen:  „Die wollen einen Aaal … Ihr Scheiß Engländer!“', 'var(--red)', 5.9);
    sfx.duck(false);
  }

  notice(text, color = 'enemy') {
    const n = $('notice');
    n.textContent = text;
    n.style.color = inked(color);
    this.noticeUntil = performance.now() / 1000 + 2.4;
  }

  hitEdge() { $('hitEdge').animate([{ opacity: 0.18 }, { opacity: 0 }], { duration: 1200 }); }

  // ------------------------------------------------------------------ game events
  onEvent(e) {
    const g = this.game, me = g.me;
    switch (e.t) {
      case 'notice': if (e.team === null || e.team === undefined || e.team === me) this.notice(e.text, e.color); break;
      case 'float': if (e.team === undefined || e.team === me) this.floatText(e.x, e.z, e.text, e.color, e.y ?? 0.9); break;
      case 'say': {
        const o = g.actors.objs.get(e.id);
        if (o) {
          this.bubble(o, e.text, e.team);
          if (g.sfx.voiceIndex?.[e.text]) g.sfx.speakAt(e.text, o.position.x, -o.position.z);   // recorded (assets/voice)
        }
        break;
      }
      case 'castleHit': if (e.team === me) this.hitEdge(); break;
    }
  }

  // ------------------------------------------------------------------ floaters
  floatText(x, z, text, color, y = 0.9) {
    const el = document.createElement('div');
    el.className = 'float ink-outline';
    el.textContent = text;
    el.style.color = inked(color);
    this.world.appendChild(el);
    this.floaters.push({ el, x, y, z, age: 0, life: 0.9, rise: true });
  }

  // a speech bubble that follows `obj` (a three.js object) for a moment
  bubble(obj, text, team) {
    for (const f of this.floaters) if (f.follow === obj) f.age = Math.max(f.age, f.life);
    const el = document.createElement('div');
    el.className = 'say bubble';
    el.innerHTML = `<span></span><div class="edge"></div>`;
    el.firstChild.textContent = text;
    el.lastChild.style.background = TeamInk[team] || 'var(--ink)';
    this.world.appendChild(el);
    // the tip of the bubble's tail sits just above the picture
    box.setFromObject(obj);
    this.floaters.push({ el, follow: obj, age: 0, life: 1.9, rise: false, bubble: true, head: Math.max(1, box.max.y - obj.position.y) + 0.35 });
  }

  updateFloaters(dt) {
    const cam = this.game.camera;
    for (const f of this.floaters) {
      f.age += dt;
      const k = f.age / f.life;
      let x, y, z;
      if (f.follow) {
        if (!f.follow.parent) f.age = f.life;
        x = f.follow.position.x; z = -f.follow.position.z; y = f.head ?? 2.9;
      } else { x = f.x; z = f.z; y = f.y + 0.9 * (1 - (1 - Math.min(1, k)) ** 3); }
      if (k >= 1) { f.el.remove(); f.done = true; continue; }
      const p = cam.toScreen(x, y, z);
      if (!p) { f.el.style.display = 'none'; continue; }
      f.el.style.display = '';
      const a = f.rise ? 1 - k * k : Math.min(1, (1 - k) / 0.2);
      const pop = k < 0.12 ? outBack(k / 0.12) : 1;
      f.el.style.left = p[0] + 'px'; f.el.style.top = p[1] + 'px';
      f.el.style.opacity = a;
      // a bubble hangs from its tail's tip (7 px from the left, 5 px from the bottom of Bubble.png)
      f.el.style.transform = f.bubble ? `translate(-7px, -53px) scale(${pop * this.scale})` : `translate(-50%, -50%) scale(${pop * this.scale})`;
    }
    this.floaters = this.floaters.filter((f) => !f.done);
  }

  // ------------------------------------------------------------------ health bars
  // Shown while something is being hurt or healed, then they fade; the
  // selected thing's bar has a red-pencil frame.
  updateBars(dt, now) {
    const g = this.game, sim = g.sim, cam = g.camera, sel = g.input.focus;
    const seen = new Set();
    for (const h of [...sim.units, ...sim.buildings, ...sim.castles]) {
      if (h.dead) continue;
      if (h.type === 'building' && h.building) continue;
      const f = h.hp / h.max;
      let b = this.bars.get(h.id);
      if (!b) {
        const el = document.createElement('div');
        el.className = 'hp' + (h.structure ? ' struct' : '');
        el.innerHTML = '<b><u></u><i></i></b>';
        b = { el, trail: el.querySelector('u'), fill: el.querySelector('i'), t01: f, seenHp: f, changed: -99, height: 0, measured: -9 };
        b.fill.style.background = TeamColor[h.team];
        if (!h.structure) {
          const n = Math.min(8, Math.max(0, Math.ceil(h.max / HpPerTick) - 1));
          for (let i = 0; i < n; i++) {
            const s = document.createElement('s');
            s.style.left = `${((i + 1) * HpPerTick / h.max) * 100}%`;
            el.firstChild.appendChild(s);
          }
        }
        this.bars.set(h.id, b);
      }
      if (Math.abs(b.seenHp - f) > 0.0005) { b.seenHp = f; b.changed = now; }
      b.fill.style.background = TeamColor[h.team];
      const selected = sel === h;
      const age = now - b.changed;
      if (age > BarShowFor && !selected) { if (b.el.parentNode) b.el.remove(); seen.add(h.id); continue; }
      seen.add(h.id);
      if (!b.el.parentNode) this.world.appendChild(b.el);
      if (now - b.measured > (h.structure ? 0.5 : 5)) { b.height = this.barHeight(h); b.measured = now; }
      const p = cam.toScreen(h.x, b.height, h.z);
      if (!p) { b.el.style.display = 'none'; continue; }
      b.el.style.display = '';
      const isCastle = h.type === 'castle';
      const w = (isCastle ? 110 : h.structure ? 72 : 40) * this.scale;
      b.el.style.left = p[0] + 'px'; b.el.style.top = p[1] + 'px';
      b.el.style.width = w + 'px';
      b.el.style.opacity = selected ? 1 : Math.min(1, (BarShowFor - age) / BarFade);
      b.el.classList.toggle('sel', selected);
      b.t01 = f >= b.t01 ? f : Math.max(f, b.t01 - dt * 0.8);
      b.fill.style.width = f * 100 + '%';
      b.trail.style.width = b.t01 * 100 + '%';
    }
    for (const [id, b] of this.bars) if (!seen.has(id)) { b.el.remove(); this.bars.delete(id); }
  }

  // how high over the ground the bar sits: just above the picture
  barHeight(h) {
    const o = h.type === 'castle' ? this.game.world.castles[h.team] : this.game.actors.objs.get(h.id);
    if (!o) return 2;
    box.setFromObject(o);
    return Math.max(1.2, Math.min(13, box.max.y + 0.45));
  }

  // ------------------------------------------------------------------ per frame
  update(dt) {
    const g = this.game, sim = g.sim, me = g.me;
    const now = performance.now() / 1000;
    $('notice').style.opacity = Math.max(0, Math.min(1, (this.noticeUntil - now) / 0.4));
    // the eel wriggles (on the title, and over the banner when we have won)
    const wriggle = `translate(${Math.sin(now * 0.6) * 18}px, ${-Math.sin(now * 2.3) * 7}px) rotate(${-Math.sin(now * 1.7) * 2.5}deg) scale(${1 + Math.sin(now * 2.9) * 0.015}, ${1 - Math.sin(now * 2.9) * 0.02})`;
    if (g.state === 'over') $('endEel').style.transform = wriggle;
    if (g.state === 'title') {
      $('eel').style.transform = wriggle;
      return;
    }
    if (!sim) return;
    const gold = sim.gold[me];
    this.goldShown = moveTowards(this.goldShown, gold, Math.max(30, Math.abs(gold - this.goldShown) * 6) * dt);
    $('gold').textContent = Math.round(this.goldShown);
    $('income').textContent = `+${round1(sim.income(me))}/s`;
    const n = sim.unitCount(me);
    const food = $('food');
    food.textContent = `${n}/${Economy.maxUnitsPerTeam}`;
    food.style.color = n >= Economy.maxUnitsPerTeam || me === 1 ? 'var(--red)' : 'var(--blue)';
    $('troops').innerHTML = `<span style="color:var(--blue)">${this.game.sideName(0)} ${sim.unitCount(0)}</span>   ·   <span style="color:var(--red)">${this.game.sideName(1)} ${sim.unitCount(1)}</span>`;
    $('time').textContent = `Zeit ${clock(sim.time)}`;
    $('hint').textContent = g.input.hint || '';

    for (const b of document.querySelectorAll('#army .toggle')) {
      const sel = g.input.selection.length;
      const on = b.dataset.stance ? !sel && sim.army.stance[me] === b.dataset.stance
        : (sel ? g.input.groupForm : sim.army.formation[me]) === b.dataset.form;
      b.classList.toggle('on', on);
    }
    this.updateCard();
    this.updateInfo();
    this.updateMinimap();
    this.updateBars(dt, now);
    this.updateFloaters(dt);
  }

  updateCard() {
    const card = this.game.input.card;
    let hovered = null;
    for (let i = 0; i < 12; i++) {
      const s = this.slots[i], c = card[i];
      const key = c ? `${c.icon}|${!c.reason}|${c.active}|${c.gold}|${c.progress ?? -1}` : '';
      if (c && i === this.hoverSlot) hovered = c;
      if (key === s.last) continue;
      s.last = key;
      s.el.classList.toggle('empty', !c);
      s.icon.style.display = c ? '' : 'none';
      s.badge.style.display = c ? '' : 'none';
      s.cost.style.display = c && c.gold ? '' : 'none';
      s.dim.style.display = c && c.reason ? '' : 'none';
      s.prog.style.display = c && c.progress >= 0 ? '' : 'none';
      if (!c) continue;
      s.icon.src = `assets/icons/${c.icon}.png`;
      s.badge.textContent = c.key;
      s.cost.textContent = c.gold ? `${c.gold}G` : '';
      s.el.classList.toggle('active', !!c.active);
      if (c.progress >= 0) s.prog.style.width = Math.max(12, 88 * c.progress) + 'px';
    }
    const tip = $('tip');
    tip.classList.toggle('hidden', !hovered);
    if (hovered) {
      tip.querySelector('img').src = `assets/icons/${hovered.icon}.png`;
      $('tipName').textContent = hovered.name;
      $('tipCost').textContent = hovered.gold ? `${hovered.gold} Gold` : '';
      $('tipBlurb').textContent = hovered.blurb || '';
      $('tipReason').textContent = hovered.reason || '';
    }
  }

  // the info panel: the selected unit, building, Haupthaus or gold vein
  updateInfo() {
    const g = this.game, sim = g.sim, me = g.me, h = g.input.focus, dep = g.input.deposit;
    const info = $('info');
    if (!h && !dep) { info.classList.add('hidden'); return; }
    info.classList.remove('hidden');
    let name = '', sub = '', status = '', icon = null, progress = -1, queue = null;
    const sel = g.input.selection;
    info.classList.toggle('group', sel.length > 1);
    if (sel.length > 1) { this.updateGroup(sel); return; }
    if (h) {
      sub = g.sideName(h.team);
      if (h.type === 'castle') {
        name = 'Haupthaus'; icon = 'Building_Haupthaus';
        status = h.team === me ? `Bringt ${Economy.castleIncome} Gold alle ${Economy.incomeInterval} s. Fällt es, ist alles verloren.` : 'Fällt es, ist der Aal unser.';
      } else if (h.type === 'building') {
        const d = h.def;
        name = d.name; icon = d.icon;
        if (h.building) { status = `Im Bau: ${Math.round(h.progress * 100)} %`; progress = h.progress; }
        else if (d.kind === 'Mine') {
          const vein = h.deposit && h.deposit.amount > 0;
          status = `Gräbt ${vein ? Economy.mineIncome * 2 : Economy.mineIncome} Gold alle ${Economy.incomeInterval} s.` + (vein ? `\nGoldader, noch im Berg: ${h.deposit.amount}` : '');
        } else status = d.blurb;
        if (d.kind === 'Production' && !h.building && h.team === me) {
          const u = Units[d.trains];
          queue = u.icon;
          progress = Math.min(1, h.trainTime / u.trainTime);
          status = h.trainBlocked ? `Sammelplatz voll (${Economy.maxUnitsPerTeam} Einheiten). Wartet.`
            : `Schickt alle ${u.trainTime} s: ${u.name}\nNächster in ${Math.ceil(u.trainTime - h.trainTime)} s`;
        }
      } else {
        name = h.def.name; icon = h.def.icon;
        status = (h.order === 'attack' || h.target ? 'Kämpft' : h.manual ? (h.order === 'move' ? 'Unterwegs (dein Befehl)' : 'Hält die Stellung (dein Befehl)') : h.marching ? `Marschiert auf die ${g.sideName(opponent(h.team))}` : 'Bereit')
          + `\nSchaden ${Math.round(h.damage)} · Reichweite ${round1(h.def.range)}`;
      }
    } else {
      name = 'Goldvorkommen'; sub = 'Neutral'; icon = 'Res_Deposit';
      status = `Gold: ${dep.amount}\n` + (dep.mine ? (dep.mine.team === me ? 'Unsere Mine steht hier.' : `Die ${g.sideName(dep.mine.team)} schürfen hier.`) : 'Eine Goldmine hier gräbt doppelt so viel.');
    }
    $('infoName').textContent = name;
    $('infoSub').textContent = sub;
    $('infoStatus').textContent = status;
    const img = info.querySelector('.portrait img');
    const src = `assets/icons/${icon}.png`;
    if (img.getAttribute('src') !== src) img.setAttribute('src', src);
    const one = h && sel.length <= 1;
    $('infoHpBar').classList.toggle('hidden', !one);
    $('infoHp').classList.toggle('hidden', !one);
    if (one) {
      const fill = $('infoHpBar').firstChild;
      fill.style.width = `calc(${(h.hp / h.max) * 100}% + 8px)`;
      fill.style.filter = h.team === 0 ? 'hue-rotate(180deg) saturate(1.2)' : 'hue-rotate(-40deg) saturate(1.6)';
      $('infoHp').textContent = `${Math.ceil(h.hp)} / ${Math.ceil(h.max)}`;
    }
    $('infoProgress').classList.toggle('hidden', progress < 0);
    if (progress >= 0) $('infoProgress').firstChild.style.width = `calc(${progress * 100}% + 8px)`;
    $('infoQueue').classList.toggle('hidden', !queue);
    if (queue) $('infoQueue').firstChild.src = `assets/icons/${queue}.png`;
  }

  // several units selected: per kind its picture, how many are selected, and
  // the number key that selects all of that kind (kinds we have none of: faint)
  updateGroup(sel) {
    const g = this.game, me = g.me;
    if (!this.groupTiles) {
      this.groupTiles = Units.map((d, k) => {
        const t = document.createElement('div');
        t.className = 'gtile';
        t.title = d.name;
        t.innerHTML = `<div class="slot"><img alt="" src="assets/icons/${d.icon}.png"></div><span class="key">${k + 1}</span><span class="count"></span>`;
        t.addEventListener('pointerdown', (e) => { e.stopPropagation(); g.input.selectKind(k, e.shiftKey); });
        $('groupTiles').appendChild(t);
        return t;
      });
    }
    $('groupTitle').textContent = `${sel.length} Einheiten ausgewählt`;
    Units.forEach((d, k) => {
      const n = sel.filter((u) => u.def === d).length;
      const all = g.sim.units.filter((u) => u.team === me && !u.dead && u.def === d).length;
      const t = this.groupTiles[k];
      t.classList.toggle('none', n === 0);
      t.style.display = all ? '' : 'none';
      t.querySelector('.count').textContent = n < all ? `${n}/${all}` : `×${n}`;
    });
  }

  updateMinimap() {
    const g = this.game, sim = g.sim, c = this.miniCtx, W = this.mini.width, H = this.mini.height;
    const [x0, z0, x1, z1] = this.mapRect;
    const px = (x) => (x - x0) / (x1 - x0) * W, pz = (z) => (1 - (z - z0) / (z1 - z0)) * H;
    c.clearRect(0, 0, W, H);
    const dot = (x, z, s, color, diamond = false) => {
      c.fillStyle = color;
      if (diamond) { c.save(); c.translate(px(x), pz(z)); c.rotate(Math.PI / 4); c.fillRect(-s / 2, -s / 2, s, s); c.restore(); }
      else c.fillRect(px(x) - s / 2, pz(z) - s / 2, s, s);
    };
    for (const d of sim.deposits) if (d.amount > 0) dot(d.x, d.z, 20, '#8c6112', true);
    for (const h of [...sim.castles, ...sim.buildings]) {
      if (h.dead) continue;
      const s = h.type === 'castle' ? 36 : 20;
      dot(h.x, h.z, s + 6, '#24190f');
      dot(h.x, h.z, s, TeamColor[h.team]);
    }
    for (const u of sim.units) if (!u.dead) dot(u.x, u.z, 10, u.team === 0 ? '#2b4d8c' : '#9e2e21');
    // the camera's view as a paper-white outline
    const cam = g.camera, w = window.innerWidth, h = window.innerHeight;
    const corners = [[0, 0], [w, 0], [w, h], [0, h]].map(([sx, sy]) => cam.groundAt(sx, sy) || [cam.focus.x, cam.focus.z + 200 * (sy === 0 ? 1 : -1)]);
    c.strokeStyle = 'rgba(243,234,211,.95)';
    c.lineWidth = 4;
    c.beginPath();
    corners.forEach(([x, z], i) => { const X = Math.max(0, Math.min(W, px(x))), Z = Math.max(0, Math.min(H, pz(z))); if (i) c.lineTo(X, Z); else c.moveTo(X, Z); });
    c.closePath();
    c.stroke();
  }
}

// a formation as a little picture of dots seen from above, front to the right
function formationDots(f) {
  const d = [];
  if (f === 'spearhead') for (let r = 0; r < 4; r++) for (let i = 0; i <= r; i++) d.push([22 - r * 15, (i - r * 0.5) * 12]);
  else if (f === 'rows') for (let r = 0; r < 3; r++) for (let i = 0; i < 3; i++) d.push([18 - r * 18, (i - 1) * 13]);
  else d.push([-24, 11], [-6, 15], [13, 9], [27, 14], [-15, -2], [3, -1], [21, -6], [-27, -14], [-5, -15], [12, -17]);
  return `<svg viewBox="-35 -20 70 40">${d.map(([x, y]) => `<circle cx="${x + 4}" cy="${-y}" r="5"/>`).join('')}</svg>`;
}

const box = new THREE.Box3();
const wait = (ms) => new Promise((r) => setTimeout(r, ms));
const clock = (s) => `${Math.floor(s / 60)}:${String(Math.floor(s % 60)).padStart(2, '0')}`;
const round1 = (v) => (Math.round(v * 10) / 10).toString().replace('.', ',');
const moveTowards = (a, b, d) => (Math.abs(b - a) <= d ? b : a + Math.sign(b - a) * d);
const outBack = (t) => { const c1 = 1.70158, c3 = c1 + 1; return 1 + c3 * (t - 1) ** 3 + c1 * (t - 1) ** 2; };
export { Buildings, teamName };
