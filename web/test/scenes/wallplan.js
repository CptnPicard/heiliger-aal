// index.html?play&scene=wallplan&skip=1&at=-33,8,26 — a wall row being dragged out (as if the
// mouse were held down): from x=-42 to -18 at z=7.5, across a wall already standing at -30, 10.5..
// (&build: and let go, so the row is built)
import { Buildings } from '../../src/content.js';
import { Grid } from '../../src/sim/grid.js';
export default function (game) {
  const s = game.sim, inp = game.input, wall = Buildings.findIndex((d) => d.kind === 'Wall');
  s.gold[0] = 400;
  s.build(0, wall, -30, 10.5);          // its end touches the row from the side: that square is refused
  for (let i = 0; i < 30 * 5; i++) s.step(1 / 30);
  inp.beginPlace(Buildings[wall]);
  inp.painting = true;
  inp.planFrom = Grid.cellOf(-42, 7.5);
  inp.spot = { min: Grid.cellOf(-18, 7.5) };
  inp.updatePlan();
  console.log('plan', inp.plan.map((p) => (p.ok ? 'ok' : p.reason)).join(' | '));
  if (new URLSearchParams(location.search).has('build')) {
    inp.painting = false;
    inp.buildPlan();
    inp.clearPlan();
    console.log('built', s.buildings.filter((b) => b.def.kind === 'Wall').length, 'gold', s.gold[0]);
  }
}
