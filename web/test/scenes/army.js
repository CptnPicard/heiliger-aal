// index.html?play&scene=army — a test start: we begin with 10 units already on
// the Sammelplatz (a mix of all kinds) and 5 finished buildings (Goldmine,
// Hasenbau, Stall, Ritterhalle, Werkstatt). &n=16 for another number of units,
// &foe=10 gives the enemy units too, &foeb gives it the same buildings.
import { Unit } from '../../src/sim/units.js';
import { Units, Buildings } from '../../src/content.js';
import { Bot } from '../../src/sim/bot.js';
const Houses = ['mine', 'warren', 'stable', 'hall', 'workshop'];
const Mix = ['knight', 'rider', 'rabbit', 'catapult', 'monk', 'knight', 'rider', 'rabbit', 'prophet', 'catapult'];
function muster(sim, team, n) {
  const c = sim.castles[team], ahead = -Math.sign(c.x);
  for (let i = 0; i < n; i++) {
    const def = Units.find((d) => d.id === Mix[i % Mix.length]);
    const u = new Unit(sim, def, team, c.x + ahead * (9 + (i % 4) * 1.5), -4 + Math.floor(i / 4) * 2.5);
    u.faceTo(ahead, 0);
    sim.units.push(u);
    sim.army.enlist(u);
  }
}
// placed where the bot would put them, and finished at once
function houses(sim, team) {
  const bot = new Bot(sim, team), gold = sim.gold[team];
  for (const id of Houses) {
    const def = Buildings.find((d) => d.id === id);
    sim.gold[team] = 1e6;
    if (!bot.tryBuild(def, sim.castles[team])) { console.log('scene army: no room for', id); continue; }
    const b = sim.buildings[sim.buildings.length - 1];
    b.progress = 0.9999; b.hp = b.max;
  }
  sim.gold[team] = gold;
}
export default function (game) {
  const q = new URLSearchParams(location.search);
  houses(game.sim, game.me);
  if (q.has('foeb')) houses(game.sim, 1 - game.me);
  muster(game.sim, game.me, +(q.get('n') || 10));
  if (q.get('foe')) muster(game.sim, 1 - game.me, +q.get('foe'));
  if (q.has('debug')) debug(game);
}
export function debug(game) {
  setTimeout(() => console.log('ARMY', game.sim.units.map((u) => `${u.def.id}@${u.x.toFixed(1)},${u.z.toFixed(1)} ${u.order} obj=${!!game.actors.objs.get(u.id)}`).join(' | ')), 300);
}
