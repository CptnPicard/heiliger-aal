// index.html?play&scene=select&skip=25&at=-30,0,30 — RTS control test: our units
// (3 of each kind) are selected and sent to (-30, 0) in the Speerspitze;
// the knights alone then attack-order the nearest enemy building (if any).
import { Unit } from '../../src/sim/units.js';
import { Units } from '../../src/content.js';
export default function (game) {
  const sim = game.sim, me = game.me, c = sim.castles[me];
  const side = -Math.sign(c.x);
  Units.forEach((def, k) => {
    for (let i = 0; i < 3; i++) {
      const u = new Unit(sim, def, me, c.x + side * (12 + i * 2), -6 + k * 2.2);
      sim.units.push(u);
      sim.army.enlist(u);
    }
  });
  const inp = game.input;
  inp.selectKind(-1, false);
  inp.groupForm = 'spearhead';
  game.command({ c: 'move', ids: inp.selection.map((u) => u.id), x: -30, z: 0, f: 'spearhead' });
  console.log('SELECT', inp.selection.length, 'manual', sim.units.filter((u) => u.manual).length);
  inp.selectKind(2, false);
  console.log('KNIGHTS', inp.selection.length);
}
