// The chessboard everything is built on: square cells of `Cell` m over the
// whole meadow. Each side builds on its own half, never in the yard of a
// Haupthaus or on its Sammelplatz; the cells round a gold vein are kept for its
// Goldmine. Coordinates are the game's: x to the right, z away from the
// camera (north), y up.

export const Cell = 3;
export const W = 50, H = 15;
export const OriginX = -75, OriginZ = -22.5; // world x, z of cell (0, 0)'s corner

// the Sammelplatz in front of each Haupthaus (towards the middle of the board)
export const RallyNear = 10, RallyFar = 22, RallyHalf = 10.5;

export class Grid {
  constructor(sim) {
    this.sim = sim;
    this.cells = new Array(W * H).fill(null); // the building on each square
    this.version = 0;                         // bumped whenever a square is taken or freed
  }

  static inBounds(cx, cz) { return cx >= 0 && cz >= 0 && cx < W && cz < H; }
  static cellOf(x, z) { return [Math.floor((x - OriginX) / Cell), Math.floor((z - OriginZ) / Cell)]; }
  static center(cx, cz) { return [OriginX + (cx + 0.5) * Cell, OriginZ + (cz + 0.5) * Cell]; }
  static blockCenter(mx, mz, n) { return [OriginX + (mx + n * 0.5) * Cell, OriginZ + (mz + n * 0.5) * Cell]; }

  // the n x n block nearest to (x, z): its lowest cell
  static snap(x, z, n) {
    return [Math.round((x - OriginX) / Cell - n * 0.5), Math.round((z - OriginZ) / Cell - n * 0.5)];
  }

  static inHalf(team, cx) { return team === 0 ? cx < W / 2 : cx >= W / 2; }

  // +1 or -1: which way along x is "in front of" a castle at x (towards the middle)
  static ahead(x) { return x > 0 ? -1 : 1; }

  at(cx, cz) { return Grid.inBounds(cx, cz) ? this.cells[cz * W + cx] : null; }

  occupy(b, mx, mz, n) {
    for (let x = 0; x < n; x++)
      for (let z = 0; z < n; z++)
        if (Grid.inBounds(mx + x, mz + z)) this.cells[(mz + z) * W + mx + x] = b;
    this.version++;
  }

  release(b) {
    for (let i = 0; i < this.cells.length; i++) if (this.cells[i] === b) this.cells[i] = null;
    this.version++;
  }

  // the yard round each Haupthaus stays free
  castleYard(cx, cz) {
    const [x, z] = Grid.center(cx, cz);
    for (const c of this.sim.castles) if (Math.abs(x - c.x) < 10.5 && Math.abs(z - c.z) < 10.5) return true;
    return false;
  }

  rallyYardOf(cx, cz) {
    const [x, z] = Grid.center(cx, cz);
    for (const c of this.sim.castles) {
      const ahead = (x - c.x) * Grid.ahead(c.x);
      if (ahead > RallyNear && ahead < RallyFar && Math.abs(z - c.z) < RallyHalf) return c;
    }
    return null;
  }

  rallyYard(cx, cz) { return this.rallyYardOf(cx, cz) !== null; }

  // the 2 x 2 cells round a vein belong to its mine
  veinAt(cx, cz) {
    const [x, z] = Grid.center(cx, cz);
    for (const d of this.sim.deposits) if (Math.abs(x - d.x) < Cell && Math.abs(z - d.z) < Cell) return d;
    return null;
  }
}
