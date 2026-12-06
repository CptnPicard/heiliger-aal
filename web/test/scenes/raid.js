// index.html?play&scene=raid&skip=40 — our knights raid the bot's base (behind its castle yard,
// where its army doesn't see them); the bot's army is gathering. Logs whether it comes to help.
import { Unit } from '../../src/sim/units.js';
import { Units } from '../../src/content.js';
export default function (game) {
  const sim = game.sim, me = game.me, foe = 1 - me, c = sim.castles[foe], side = Math.sign(c.x);
  const add = (id, team, x, z) => { const u = new Unit(sim, Units.find((d) => d.id === id), team, x, z); sim.units.push(u); return u; };
  // the bot's army at home
  for (let i = 0; i < 5; i++) { const u = add(i % 2 ? 'rider' : 'knight', foe, c.x - side * 14, -4 + i * 2); sim.army.enlist(u); }
  // its buildings get raided
  sim.gold[foe] = 2000;
  const raiders = [];
  setTimeout(() => {
    // the bot is gathering and won't attack on its own (&wave: as it would)
    if (!new URLSearchParams(location.search).has('wave')) { for (const b of game.bots) b.firstWave = 99; sim.army.set(foe, 'gather'); }
    const hut = sim.buildings.find((b) => b.team === foe && b.def.kind !== 'Wall');
    const at = hut ? [hut.x, hut.z] : [c.x - side * 30, 12];
    console.log(`RAID auf ${hut ? hut.def.name : 'Feld'} bei ${at.map(Math.round)}`);
    for (let i = 0; i < 4; i++) { const u = add('knight', me, at[0] - side * 3, at[1] + i - 1.5); u.manual = true; raiders.push(u); if (hut) sim.army.attackWith(me, [u.id], hut.id); }
    const t0 = sim.time;
    for (let k = 0; k < 12; k++) {
      for (let t = 0; t < 4; t += 1 / 30) { for (const b of game.bots) b.update(1 / 30); sim.step(1 / 30); sim.events = []; }
      const def = sim.units.filter((u) => u.team === foe && !u.dead);
      console.log(`T+${(sim.time - t0).toFixed(0)} Verteidiger ${def.filter((u) => u.defending).length}/${def.length}, nächster ${def.length ? Math.min(...def.map((u) => Math.hypot(u.x - at[0], u.z - at[1]))).toFixed(1) : '-'} m vom Überfall, Räuber lebend ${raiders.filter((u) => !u.dead).length}, eigene am Sammelplatz ${def.filter((u) => !u.defending && !u.marching).length}`);
    }
  }, 300);
}
