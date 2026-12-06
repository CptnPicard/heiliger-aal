// The game: loads the art (data/scene.json), builds the stage, and runs the
// states title -> running (paused) -> over. The battle itself is a Sim stepped
// 30 times a second; the bot plays the other side, or online the other
// player (see net/net.js: the host runs the Sim, the guest only shows it).
// Everything the Sim reports goes out as events to view, HUD and sound.

import { Stage } from './view/stage.js';
import { World } from './view/world.js';
import { Actors } from './view/actors.js';
import { Fx } from './view/fx.js';
import { RtsCamera } from './view/camera.js';
import { Sfx } from './audio/sfx.js';
import { Hud } from './ui/hud.js';
import { Input } from './ui/input.js';
import { Lobby } from './ui/lobby.js';
import { Sim } from './sim/sim.js';
import { Bot } from './sim/bot.js';
import { Buildings, teamName, opponent } from './content.js';
import { Grid } from './sim/grid.js';
import { Templates } from './templates.js';

const Step = 1 / 30;

class Game {
  async start() {
    this.scene = await (await fetch('data/scene.json')).json();
    for (const [name, root] of Object.entries(Templates)) this.scene.templates[name] = { root };
    this.stage = new Stage(document.getElementById('view'));
    this.world = new World(this.stage, this.scene);
    this.sfx = new Sfx();
    this.fx = new Fx(this.stage, this.scene);
    this.actors = new Actors(this.stage, this.scene, this.fx, this.sfx);
    this.camera = new RtsCamera(this.stage);
    this.me = 0;
    this.names = ['', ''];   // online: the players' names
    this.online = null;      // the net session while playing online
    this.sim = new Sim();    // an empty board behind the title
    this.input = new Input(this);
    this.hud = new Hud(this);
    this.fx.hud = this.hud;
    this.fx.sfx = this.sfx;
    this.lobby = new Lobby(this);
    this.setState('title');
    document.getElementById('loading').remove();
    this.last = performance.now();
    this.acc = 0;
    requestAnimationFrame((t) => this.frame(t));
    window.game = this; // for poking around in the browser console
    // index.html?play: straight into a battle against the bot (?play=1: as the French)
    // &auto: a bot plays our side too; &scene=name: see test/scenes; &skip=120: the first 120 s in a flash
    const q = new URLSearchParams(location.search), play = q.get('play');
    if (play !== null) {
      this.newBattle(play === '1' ? 1 : 0);
      if (q.has('auto')) this.bots.push(new Bot(this.sim, this.me));
      // &scene=walls: test/scenes/walls.js sets something up first (e.g. buildings to look at)
      if (q.get('scene')) (await import(`../test/scenes/${q.get('scene')}.js`)).default(this);
      for (let t = 0; t < +(q.get('skip') || 0); t += Step) {
        for (const b of this.bots) b.update(Step);
        this.sim.step(Step);
        this.sim.events = []; // nobody needs to see or hear what happened meanwhile
      }
      // &at=x,z,distance: where the camera looks
      if (q.get('at')) { const [x, z, d] = q.get('at').split(',').map(Number); this.camera.jumpTo(x, z + 2); if (d) this.camera.want = this.camera.distance = d; }
    }
  }

  // ------------------------------------------------------------------ states
  setState(s) {
    this.state = s;
    this.hud.show(s);
    this.camera.title = s === 'title';
  }

  // a new battle. me: our side (0 English, 1 French); online: the net session or null
  newBattle(me, online = null) {
    this.clearBoard();
    this.sim = new Sim();
    for (const c of this.world.castles) c.visible = true;
    this.me = me;
    this.online = online;
    this.bots = online ? [] : [new Bot(this.sim, opponent(me))];
    if (online) online.attach(this);
    const c = this.sim.castles[me];
    this.camera.jumpTo(c.x + Grid.ahead(c.x) * 10, c.z);
    this.camera.want = this.camera.distance = 60;
    this.setState('running');
    this.hud.opening();
  }

  clearBoard() {
    for (const o of this.actors.objs.values()) this.actors.root.remove(o);
    this.actors.objs.clear();
    this.input.focus = null; this.input.deposit = null; this.input.cancel();
    this.hud.clearWorld();
  }

  restart() {
    if (this.online) { this.toTitle(); return; }
    this.newBattle(Math.random() < 0.5 ? 0 : 1);
  }

  toTitle() {
    if (this.online) { this.online.leave(); this.online = null; }
    this.clearBoard();
    this.sim = new Sim();
    this.setState('title');
  }

  togglePause() {
    if (this.online) { this.hud.notice('Online gibt es keine Pause', 'enemy'); return; }
    if (this.state === 'running') this.setState('paused');
    else if (this.state === 'paused') this.setState('running');
  }

  // a player's command, applied to the Sim here or sent to the host
  command(cmd) {
    if (this.online && this.online.puppet) { this.online.send(cmd); return; }
    this.apply(this.me, cmd);
  }

  apply(team, cmd) {
    const sim = this.sim;
    switch (cmd.c) {
      case 'build': sim.build(team, cmd.d, cmd.x, cmd.z); break;
      case 'demolish': sim.demolish(team, cmd.id); break;
      case 'stance': sim.army.set(team, cmd.s); break;
      case 'formation': sim.army.setFormation(team, cmd.f); break;
      // units led by hand (ids: the selected units)
      case 'move': sim.army.moveGroup(team, cmd.ids, cmd.x, cmd.z, cmd.f); break;
      case 'form': sim.army.formGroup(team, cmd.ids, cmd.f); break;
      case 'attack': sim.army.attackWith(team, cmd.ids, cmd.t); break;
    }
  }

  sideName(t) { return this.online && this.names[t] ? this.names[t] : teamName(t); }
  foeName() { return this.sideName(opponent(this.me)); }
  foeNameOf() { return this.online ? 'von ' + this.foeName() : 'der ' + this.foeName(); }

  // ------------------------------------------------------------------ frame
  frame(now) {
    requestAnimationFrame((t) => this.frame(t));
    const dt = Math.max(0, Math.min(0.1, (now - this.last) / 1000)); // (rAF's clock can lag a moment behind)
    this.last = now;
    const time = now / 1000;

    if (this.state === 'running' && !(this.online && this.online.puppet)) {
      this.acc += dt;
      while (this.acc >= Step) {
        this.acc -= Step;
        for (const b of this.bots) b.update(Step);
        for (const u of this.sim.units) { u.px = u.x; u.pz = u.z; } // for drawing in between
        for (const b of this.sim.bolts) { b.px = b.x; b.py = b.y; b.pz = b.z; }
        this.sim.step(Step);
        if (this.online) this.online.tick(Step);
      }
    } else this.acc = 0;
    if (this.online) this.online.update(dt);

    this.dispatch();
    if (this.state === 'running' && this.sim.over) this.end();

    const live = this.state !== 'title';
    this.input.update(dt, time);
    this.camera.update(dt, time, this.fx.trauma, this.input.painting);
    this.fx.trauma = Math.max(0, this.fx.trauma - dt * 1.6);
    this.sfx.listener = [this.camera.focus.x, this.camera.focus.z];
    // the music follows our army: a trot while gathering, a gallop on Angriff!
    this.sfx.setMood(this.state !== 'title' && this.sim && this.sim.army.stance[this.me] === 'attack' ? 'attack' : 'calm');
    const simDt = this.state === 'running' ? dt : 0;
    this.world.update(dt, time, live ? this.sim : null);
    // the Sim moves in steps of 1/30 s; the screen shows its units part way
    // between the last two steps, so they glide instead of judder
    const between = this.state === 'running' && !(this.online && this.online.puppet) ? this.acc / Step : 1;
    if (live) this.actors.sync(this.sim, simDt, time, between);
    this.fx.between = between;
    this.fx.update(simDt, this.sim, this.stage.camera);
    this.hud.update(dt);
    this.stage.render(time);
  }

  // hands the Sim's events to whoever wants them
  dispatch() {
    const ev = this.sim.events;
    if (!ev.length) return;
    this.sim.events = [];
    if (this.online) this.online.relay(ev);
    for (const e of ev) this.handle(e);
  }

  handle(e) {
    this.actors.onEvent(e, this.sim);
    this.fx.onEvent(e);
    this.sfx.onEvent(e, this.me);
    this.hud.onEvent(e);
    if (e.t === 'castleFall') this.world.castles[e.team].visible = false;
  }

  end() {
    const won = this.sim.winner === this.me;
    this.setState('over');
    this.hud.showEnd(won, this.sim, this.me);
    this.sfx.play(won ? 'fanfare' : 'horn', 0.9, 0);
    if (this.online) { this.online.leave(); this.online = null; }
  }
}

new Game().start().catch((e) => {
  document.getElementById('loading').textContent = 'Fehler: ' + e.message;
  console.error(e);
});
export { Buildings };
