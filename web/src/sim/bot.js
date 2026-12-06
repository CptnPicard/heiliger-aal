// The bot. Plays by the same rules as a player: builds on its own half of the
// chessboard, puts Goldminen on the veins there, adds production buildings and
// now and then a Wachturm. Keeps the road free and saves up for the next thing
// on its list. Its army gathers until it is big enough, then attacks; each
// wave a little bigger than the last.

import { Buildings, roadZ, teamName } from '../content.js';
import { Grid, W, H, Cell } from './grid.js';
import { Formations } from './army.js';

const Opening = ['Hasenbau', 'Goldmine', 'Stall', 'Hasenbau', 'Goldmine', 'Ritterhalle', 'Wachturm', 'Sternenstall', 'Werkstatt', 'Goldmine', 'Kapelle'];   // the Kapelle (Mönche) is the dear endgame
const Later = ['Hasenbau', 'Stall', 'Ritterhalle', 'Ritterhalle', 'Kapelle', 'Werkstatt', 'Sternenstall', 'Stall'];

export class Bot {
  constructor(sim, team) {
    this.sim = sim;
    this.team = team;
    this.timer = 15;     // seconds before it builds anything at all
    this.step = 0;
    this.wave = 0;
    this.firstWave = 6; this.waveGrowth = 2; this.maxWave = 16; this.regroupAt = 2;
    this.guardTimer = 0;
  }

  update(dt) {
    this.guardTimer -= dt;
    if (this.guardTimer <= 0) { this.guardTimer = 1; this.guard(); }
    this.timer -= dt;
    if (this.timer > 0) return;
    this.timer = 4;
    const sim = this.sim, castle = sim.castles[this.team];
    if (castle.dead || sim.over) return;
    this.command();
    const def = this.pick();
    if (!def || sim.gold[this.team] < def.gold) return;
    this.tryBuild(def, castle);
    this.step++; // built, or no room for it: on with the list
  }

  command() {
    const army = this.sim.army, n = this.sim.unitCount(this.team);
    if (army.stance[this.team] === 'gather') {
      if (n < Math.min(this.maxWave, this.firstWave + this.wave * this.waveGrowth)) return;
      this.wave++;
      army.set(this.team, 'attack');
      this.sim.notice(`Die ${teamName(this.team)} greifen an!`, 'enemy', null);
    } else if (n <= this.regroupAt) {
      army.set(this.team, 'gather');
      army.setFormation(this.team, Formations[Math.floor(Math.random() * 3)]); // a new idea for the next wave
    }
  }

  // enemies in our half (e.g. pulling down our buildings): those at home go
  // after them; once they are gone, back to the Sammelplatz (army.muster)
  guard() {
    const sim = this.sim, team = this.team;
    if (sim.castles[team].dead || sim.over) return;
    const intruders = sim.units.filter((u) => u.team !== team && !u.dead && Grid.inHalf(team, Grid.cellOf(u.x, u.z)[0]));
    for (const u of sim.units) {
      if (u.team !== team || u.dead || u.marching || u.manual) continue;
      if (!intruders.length) { u.defending = false; continue; }
      let near = null, best = Infinity;
      for (const e of intruders) {
        const d = (e.x - u.x) ** 2 + (e.z - u.z) ** 2;
        if (d < best) { best = d; near = e; }
      }
      const going = u.defending && u.order === 'attackMove' && Math.hypot(u.orderPoint[0] - near.x, u.orderPoint[1] - near.z) < 3;
      if (!going && !u.target) { u.defending = true; u.commandAttackMove(near.x, near.z); }
    }
  }

  pick() {
    const s = this.step;
    const name = s < Opening.length ? Opening[s] : s % 5 === 4 ? 'Wachturm' : s % 7 === 3 ? 'Goldmine' : Later[Math.floor(Math.random() * Later.length)];
    return Buildings.find((d) => d.name === name);
  }

  freeVein(castle) {
    let best = null, bestD = Infinity;
    for (const d of this.sim.deposits) {
      if (d.mine || d.amount <= 0 || !Grid.inHalf(this.team, Grid.cellOf(d.x, d.z)[0])) continue;
      const dd = (d.x - castle.x) ** 2 + (d.z - castle.z) ** 2;
      if (dd < bestD) { bestD = dd; best = d; }
    }
    return best;
  }

  tryBuild(def, castle) {
    if (def.kind === 'Mine') {
      const vein = this.freeVein(castle);
      return !!vein && this.place(def, vein.x, vein.z); // mines only go on veins
    }
    // production close behind the castle yard, towers further out by the road
    const side = Math.sign(castle.x);
    const aim = def.kind === 'Tower'
      ? [castle.x - side * (24 + Math.random() * 16), Math.random() < 0.5 ? 7 : -7]
      : [castle.x - side * 18, 0];
    const n = Math.max(1, def.cells), spots = [];
    for (let x = 0; x < W; x++)
      for (let z = 0; z < H; z++) {
        if (!Grid.inHalf(this.team, x)) continue;
        const [cx, cz] = Grid.blockCenter(x, z, n);
        if (Math.abs(cz - roadZ(cx)) < 4.2 + n * Cell * 0.5) continue; // keep the road open
        spots.push([Math.hypot(cx - aim[0], cz - aim[1]) + Math.random() * 6, cx, cz]);
      }
    spots.sort((a, b) => a[0] - b[0]);
    for (let i = 0; i < spots.length && i < 80; i++) if (this.place(def, spots[i][1], spots[i][2])) return true;
    return false;
  }

  place(def, x, z) {
    const sim = this.sim;
    const spot = sim.check(def, this.team, x, z);
    if (!spot.ok) return false;
    // a free square round production buildings, so the board doesn't seal up
    if (def.kind === 'Production')
      for (let ix = -1; ix <= spot.cells; ix++)
        for (let iz = -1; iz <= spot.cells; iz++)
          if (sim.grid.at(spot.min[0] + ix, spot.min[1] + iz)) return false;
    if (sim.gold[this.team] < def.gold) return false;
    sim.gold[this.team] -= def.gold;
    sim.spawnBuilding(def, this.team, spot);
    return true;
  }
}
