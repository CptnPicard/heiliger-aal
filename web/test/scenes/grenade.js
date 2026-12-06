// index.html?play&scene=grenade&at=-30,0,30 — the Holy Hand Grenade.
//   default: a Granatenmönch faces a crowd of enemies (knights, riders, hares, a monk)
//   standing still, throws (the wind-up takes ~2 s) and they fly. &again: a new crowd
//   every 6 s. &fast: the hares and riders may move and run at him (who is quicker?).
//   &no: just the effect, 1.5 s after loading (&in=ms), nobody around.
//   &drive: the scene runs the game itself (headless Chrome, where frames are rare)
import { Unit } from '../../src/sim/units.js';
import { Units } from '../../src/content.js';
export default function (game) {
  const q = new URLSearchParams(location.search), sim = game.sim, me = game.me, foe = 1 - me;
  const def = (id) => Units.find((u) => u.id === id);
  if (q.has('no')) {
    setTimeout(() => game.fx.onEvent({ t: 'fx', kind: 'holy', x: -30, z: 0, r: def('monk').blastRadius }), +(q.get('in') || 1500));
    return;
  }
  const add = (id, team, x, z, still) => {
    const u = new Unit(sim, still ? { ...def(id), aggro: 0 } : def(id), team, x, z);
    u.manual = true;
    u.faceTo(team === me ? 1 : -1, 0);
    sim.units.push(u);
    return u;
  };
  const crowd = () => {
    const mix = ['knight', 'rider', 'rabbit', 'rabbit', 'knight', 'rider', 'rabbit', 'monk', 'rabbit', 'rider'];
    mix.forEach((id, i) => add(id, foe, -27 + (i % 4) * 1.4, -2.5 + Math.floor(i / 4) * 2.2, !(q.has('fast') && (id === 'rabbit' || id === 'rider'))));
  };
  const monk = () => sim.units.find((u) => u.team === me && u.def.id === 'monk' && !u.dead) || add('monk', me, -34, 0, false);
  monk(); crowd();
  if (q.has('drive')) setInterval(() => {
    for (let i = 0; i < 3; i++) {
      sim.step(1 / 30);
      for (const e of sim.events) {
        if (e.t === 'die' || (e.t === 'anim' && e.a === 'throw')) { const u = sim.units.find((x) => x.id === e.id); console.log(`EV ${sim.time.toFixed(2)} ${e.t} ${e.a || ''} id ${e.id} ${u ? u.def.id + ' team ' + u.team : ''} ${e.fling ? 'fliegt' : ''}`); }
        game.handle(e);
      }
      sim.events = [];
    }
  }, 50);
  if (q.has('again')) setInterval(() => { monk(); if (!sim.units.some((u) => u.team === foe && !u.dead)) crowd(); }, 6000);
}
