// index.html?play&scene=blow&skip=1&at=-20,0,9 — knights frozen in their blow (&k=0.25 wind-up,
// &k=0.7 chop; without k: they swing at a hut, as in the game)
import { Unit } from '../../src/sim/units.js';
import { Units, Buildings } from '../../src/content.js';
export default function (game) {
  const sim = game.sim, me = game.me, q = new URLSearchParams(location.search);
  const b = sim.spawnBuilding(Buildings.find((d) => d.id === 'warren'), 1 - me, { min: [-18, -1.5], cells: 1, x: -16.5, z: 0, deposit: null, replaces: null });
  b.progress = 1;
  for (let i = 0; i < 3; i++) {
    const u = new Unit(sim, Units.find((d) => d.id === 'knight'), me, -23, -2 + i * 2);
    sim.units.push(u);
    if (q.has('k')) u.manual = true;
  }
  if (!q.has('k')) return;
  const k = +q.get('k');
  setTimeout(() => {
    for (const u of sim.units) {
      const o = game.actors.objs.get(u.id);
      if (!o || u.kind !== 'BlackKnight') continue;
      game.actors.startAnim(o, { a: 'lunge' }, sim);
      const a = o.userData.anims.at(-1);
      a.d = 1e9; const f = a.f; a.f = () => f(k);
    }
  }, 600);
}
