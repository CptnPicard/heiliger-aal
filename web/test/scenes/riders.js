// index.html?play&scene=riders&skip=3&at=-20,0,10 — our riders fight enemy hares (attack animation)
import { Unit } from '../../src/sim/units.js';
import { Units } from '../../src/content.js';
export default function (game) {
  const sim = game.sim, rider = Units.find((d) => d.id === 'rider'), rabbit = Units.find((d) => d.id === 'rabbit');
  const ids = [];
  for (let i = 0; i < 4; i++) {
    const u = new Unit(sim, rider, game.me, -22, -3 + i * 2); sim.units.push(u); sim.army.enlist(u); ids.push(u.id);
    const e = new Unit(sim, { ...rabbit, hp: 400, speed: 0.01 }, 1 - game.me, -18, -3 + i * 2); sim.units.push(e); sim.army.enlist(e);
  }
  game.command({ c: 'move', ids, x: -21, z: 0, f: 'rows' });
  watch(game);
}

// (for testing) counts the riders' charges, also during &skip
export function watch(game) {
  const sim = game.sim, emit = sim.emit.bind(sim);
  let n = 0;
  sim.emit = (e) => { if (e.t === 'anim' && e.a === 'charge') n++; emit(e); };
  setTimeout(() => console.log('CHARGES', n, 'time', sim.time.toFixed(1)), 500);
}
