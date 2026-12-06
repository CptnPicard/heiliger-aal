// index.html?play&scene=voices&skip=40 — monks face a crowd of hares, so one of
// them soon counts (spoken: assets/voice/monk_count). Logs every spoken line
// and speech bubble with its time, and the gap from the count to the throw.
import { Unit } from '../../src/sim/units.js';
import { Units } from '../../src/content.js';
export default function (game) {
  const sim = game.sim, me = game.me, foe = 1 - me, emit = sim.emit.bind(sim);
  const at = (id, team, x, z) => { const u = new Unit(sim, Units.find((d) => d.id === id), team, x, z); sim.units.push(u); return u; };
  for (let i = 0; i < 6; i++) at('monk', me, -6, -6 + i * 2.4).manual = true;
  for (let i = 0; i < 12; i++) at('rabbit', foe, 2 + (i % 3), -7 + Math.floor(i / 3) * 3.5).manual = true;
  for (let i = 0; i < 3; i++) at('knight', me, -4, 8 + i * 2);
  for (let i = 0; i < 6; i++) at('rabbit', foe, -1, 8 + i);
  let counted = null;
  sim.emit = (e) => {
    if (e.t === 'voice') { counted = sim.time; console.log(`VOICE ${sim.time.toFixed(2)} ${e.name}`); }
    if (e.t === 'say') console.log(`SAY ${sim.time.toFixed(2)} +${counted === null ? '-' : (sim.time - counted).toFixed(2)} ${e.text}`);
    if (e.t === 'anim' && e.a === 'throw' && counted !== null && sim.time - counted < 4) console.log(`THROW +${(sim.time - counted).toFixed(2)}`);
    emit(e);
  };
}
