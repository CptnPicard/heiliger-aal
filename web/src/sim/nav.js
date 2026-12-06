// Walking: a fine grid (half-metre squares) over the meadow, with the
// footprints of castles, buildings, walls and gold veins blocked. Each team
// has its own: a team's gates are open to it and closed to the other. Paths
// are A* over 8 neighbours, straightened where the line of sight is free.
// When the goal can't be reached, the path leads as close as it gets and says
// so (`complete: false`): marchers then break down what is in the way.

export const Res = 0.5;
export const MinX = -78, MaxX = 78, MinZ = -22.5, MaxZ = 22.5;
export const NX = Math.round((MaxX - MinX) / Res), NZ = Math.round((MaxZ - MinZ) / Res);
export const Inflate = 0.35; // keeps bodies off the walls

export class Nav {
  constructor() {
    this.blocked = [new Uint8Array(NX * NZ), new Uint8Array(NX * NZ)];
    this.version = 0;
    // A* scratch
    this.g = new Float32Array(NX * NZ);
    this.seen = new Uint32Array(NX * NZ);
    this.closed = new Uint32Array(NX * NZ);
    this.from = new Int32Array(NX * NZ);
    this.stamp = 0;
    this.heap = new Int32Array(NX * NZ * 2);
    this.heapF = new Float32Array(NX * NZ * 2);
  }

  static idx(ix, iz) { return iz * NX + ix; }
  static cellOf(x, z) { return [Math.floor((x - MinX) / Res), Math.floor((z - MinZ) / Res)]; }
  static centerOf(ix, iz) { return [MinX + (ix + 0.5) * Res, MinZ + (iz + 0.5) * Res]; }
  static inside(ix, iz) { return ix >= 0 && iz >= 0 && ix < NX && iz < NZ; }

  // Rebuilds both teams' grids from the obstacles: [{x, z, half, team, gate}]
  // (half: half the side of the square footprint; a gate blocks only the other team).
  rebuild(obstacles) {
    for (const b of this.blocked) b.fill(0);
    for (const o of obstacles) {
      const h = o.half + Inflate;
      const [x0, z0] = Nav.cellOf(o.x - h, o.z - h);
      const [x1, z1] = Nav.cellOf(o.x + h, o.z + h);
      for (let iz = Math.max(0, z0); iz <= Math.min(NZ - 1, z1); iz++)
        for (let ix = Math.max(0, x0); ix <= Math.min(NX - 1, x1); ix++) {
          const [cx, cz] = Nav.centerOf(ix, iz);
          if (Math.abs(cx - o.x) > h || Math.abs(cz - o.z) > h) continue;
          if (o.round && Math.hypot(cx - o.x, cz - o.z) > h) continue;
          const i = Nav.idx(ix, iz);
          if (o.gate) this.blocked[1 - o.team][i] = 1;
          else { this.blocked[0][i] = 1; this.blocked[1][i] = 1; }
        }
    }
    this.version++;
  }

  free(team, x, z) {
    const [ix, iz] = Nav.cellOf(x, z);
    return Nav.inside(ix, iz) && !this.blocked[team][Nav.idx(ix, iz)];
  }

  // the nearest walkable point to (x, z) within `reach` m, or null
  nearestFree(team, x, z, reach = 4) {
    const [cx, cz] = Nav.cellOf(x, z);
    const b = this.blocked[team];
    if (Nav.inside(cx, cz) && !b[Nav.idx(cx, cz)]) return [x, z];
    const r = Math.ceil(reach / Res);
    let best = null, bestD = Infinity;
    for (let dz = -r; dz <= r; dz++)
      for (let dx = -r; dx <= r; dx++) {
        const ix = cx + dx, iz = cz + dz;
        if (!Nav.inside(ix, iz) || b[Nav.idx(ix, iz)]) continue;
        const [px, pz] = Nav.centerOf(ix, iz);
        const d = (px - x) ** 2 + (pz - z) ** 2;
        if (d < bestD) { bestD = d; best = [px, pz]; }
      }
    return best && bestD <= reach * reach ? best : null;
  }

  // free line of walkable squares from a to b?
  clear(team, ax, az, bx, bz) {
    const b = this.blocked[team];
    const d = Math.hypot(bx - ax, bz - az);
    const n = Math.ceil(d / (Res * 0.5));
    for (let i = 1; i <= n; i++) {
      const t = i / n;
      const [ix, iz] = Nav.cellOf(ax + (bx - ax) * t, az + (bz - az) * t);
      if (!Nav.inside(ix, iz) || b[Nav.idx(ix, iz)]) return false;
    }
    return true;
  }

  // A path for `team` from (ax, az) to (bx, bz): { points: [[x, z], ...], complete }
  path(team, ax, az, bx, bz) {
    const b = this.blocked[team];
    let start = this.nearestFree(team, ax, az, 3) || [ax, az];
    let goal = this.nearestFree(team, bx, bz, 5);
    const goalExact = !!goal;
    if (!goal) goal = [bx, bz];
    if (goalExact && this.clear(team, start[0], start[1], goal[0], goal[1]))
      return { points: [goal], complete: true };

    const [sx, sz] = Nav.cellOf(start[0], start[1]);
    const [gx, gz] = Nav.cellOf(goal[0], goal[1]);
    const s = Nav.idx(Math.min(NX - 1, Math.max(0, sx)), Math.min(NZ - 1, Math.max(0, sz)));
    const gIdx = Nav.inside(gx, gz) ? Nav.idx(gx, gz) : -1;
    const stamp = ++this.stamp;
    const { g, seen, closed, from, heap, heapF } = this;
    let size = 0;
    const push = (i, f) => {
      let k = size++;
      while (k > 0) {
        const p = (k - 1) >> 1;
        if (heapF[p] <= f) break;
        heap[k] = heap[p]; heapF[k] = heapF[p]; k = p;
      }
      heap[k] = i; heapF[k] = f;
    };
    const pop = () => {
      const top = heap[0];
      const li = heap[--size], lf = heapF[size];
      let k = 0;
      for (;;) {
        let c = 2 * k + 1;
        if (c >= size) break;
        if (c + 1 < size && heapF[c + 1] < heapF[c]) c++;
        if (heapF[c] >= lf) break;
        heap[k] = heap[c]; heapF[k] = heapF[c]; k = c;
      }
      heap[k] = li; heapF[k] = lf;
      return top;
    };
    const h = (i) => {
      const dx = Math.abs((i % NX) - gx), dz = Math.abs(((i / NX) | 0) - gz);
      return (dx + dz + (Math.SQRT2 - 2) * Math.min(dx, dz));
    };
    g[s] = 0; seen[s] = stamp; from[s] = -1;
    push(s, h(s));
    let best = s, bestH = h(s), found = false;
    let expanded = 0;
    while (size > 0) {
      const cur = pop();
      if (closed[cur] === stamp) continue;
      closed[cur] = stamp;
      if (cur === gIdx) { found = true; best = cur; break; }
      const hc = h(cur);
      if (hc < bestH) { bestH = hc; best = cur; }
      if (++expanded > 40000) break;
      const cx = cur % NX, cz = (cur / NX) | 0;
      for (let dz = -1; dz <= 1; dz++)
        for (let dx = -1; dx <= 1; dx++) {
          if (!dx && !dz) continue;
          const nx = cx + dx, nz = cz + dz;
          if (nx < 0 || nz < 0 || nx >= NX || nz >= NZ) continue;
          const ni = nz * NX + nx;
          if (b[ni] || closed[ni] === stamp) continue;
          if (dx && dz && (b[cz * NX + nx] || b[nz * NX + cx])) continue; // no corner cutting
          const ng = g[cur] + (dx && dz ? Math.SQRT2 : 1);
          if (seen[ni] === stamp && ng >= g[ni]) continue;
          seen[ni] = stamp; g[ni] = ng; from[ni] = cur;
          push(ni, ng + h(ni));
        }
    }
    // back from the end, then straighten
    const cells = [];
    for (let i = best; i !== -1; i = from[i]) cells.push(i);
    cells.reverse();
    const raw = cells.map((i) => Nav.centerOf(i % NX, (i / NX) | 0));
    if (found && goalExact) raw[raw.length - 1] = goal;
    const points = [];
    let ax2 = start[0], az2 = start[1], k = 0;
    while (k < raw.length) {
      let far = k;
      for (let j = raw.length - 1; j > k; j--)
        if (this.clear(team, ax2, az2, raw[j][0], raw[j][1])) { far = j; break; }
      points.push(raw[far]);
      ax2 = raw[far][0]; az2 = raw[far][1];
      k = far + 1;
    }
    return { points, complete: found && goalExact };
  }
}
