// The fortification kit: wall strip, corner post, gatehouse and tower, all
// painted to one set of measures so that a whole fortification looks cast in
// one piece. Everything here is painted at 1 cu = 1 cm on the field (the
// cards are shown at exactly their painted size), so stones, battlements and
// the ledge line up from piece to piece:
//   stones 22 cm high, 50 cm long · the wall's ledge at 158 cm · battlements
//   36 cm wide, 52 cm high, every 60 cm, the first 30 cm from a square's edge.
// Pieces that meet a wall run past their sheet's edge at wall height, so no
// paper edge shows where they meet.

import { Colors as C, Px, box, circ, ell, poly, bricks, tiles, clamp01, dist } from './painter.js';

export const Fort = { ledge: 158, wallTop: 162, merlonW: 36, merlonH: 52, step: 60, stoneH: 22, stoneW: 50 };
const F = Fort, Stone = C.StoneBlue, Flat = () => 0.14, Ledge = () => 0.45;
const minOf = (...ds) => Math.min(...ds);
const merlon = (p, x, y0) => box(p, [x, y0 + F.merlonH / 2], [F.merlonW / 2, F.merlonH / 2]);
// stones everywhere in `mask` except on the ledges (bands) given as [y, half]
const stones = (s, mask, bands = []) => s.inkWhere(mask, (p) => (bands.some(([y, h]) => Math.abs(p[1] - y) < h + 1) ? 0 : bricks(p, F.stoneH, F.stoneW)));
const ledge = (s, sdf) => s.fill(sdf, Stone, Ledge, 0, 4.5, 2.2, 2);
const tufts = (s, xs) => { for (const x of xs) s.fill((p) => ell(p, [x, 8], [16, 7]), C.Leaf, () => 0.3, 60, 3, 2, 2); };

// a wall square, 3 m: repeats along the wall (the texture tiles every 300 cu)
function strip(s) {
  const wall = (p) => box(p, [150, F.wallTop / 2], [170, F.wallTop / 2]);   // runs past both ends
  const body = (p) => minOf(wall(p), ...[0, 1, 2, 3, 4].map((k) => merlon(p, 30 + k * F.step, F.wallTop)));
  s.fill(body, Stone, Flat, 90, 4.5);
  stones(s, (p) => box(p, [150, 76], [170, 76]));
  ledge(s, (p) => box(p, [150, F.ledge], [170, 5]));
  tufts(s, [40, 140, 250]);
}

// a square post where the wall turns or ends: 1.2 m wide, a storey above the wall
const PostTop = 220;
function post(s) {
  const c = 62.5;
  const body = (p) => minOf(box(p, [c, PostTop / 2], [52, PostTop / 2]), merlon(p, c - 30, PostTop), merlon(p, c + 30, PostTop));
  s.fill(body, Stone, Flat, 90, 4.5);
  stones(s, (p) => box(p, [c, PostTop / 2], [52, PostTop / 2]), [[F.ledge, 5], [PostTop - 5, 5]]);
  ledge(s, (p) => box(p, [c, F.ledge], [52, 5]));
  ledge(s, (p) => box(p, [c, PostTop - 5], [52, 5]));
  tufts(s, [c - 36, c + 36]);
}

// the gatehouse in a wall square: wall shoulders at both sides, the arch
// (the wings are their own cards: TorFluegel, 89.4 cm wide, 205.9 cm high)
export const Gate = { archY: 116.5, archR: 89.4, half: 89.4, top: 240 };
function gatehouse(s) {
  const G = Gate, c = [150, G.archY];
  const opening = (p) => Math.min(box(p, [150, G.archY / 2 - 1], [G.half, G.archY / 2 + 1]), circ(p, c, G.archR));
  const shoulders = (p) => box(p, [150, F.wallTop / 2], [170, F.wallTop / 2]);
  const house = (p) => box(p, [150, G.top / 2], [128, G.top / 2]);
  const merlons = (p) => minOf(...[60, 120, 180, 240].map((x) => merlon(p, x, G.top)));
  const body = (p) => Math.max(minOf(shoulders(p), house(p), merlons(p)), -opening(p));
  s.fill(body, Stone, Flat, 90, 4.5);
  stones(s, (p) => Math.max(body(p), p[1] - (G.top - 1)), [[F.ledge, 5], [G.top - 5, 5]]);
  // the gatehouse stands out of the wall: its sides drawn down to the ground
  s.inkWhere((p) => box(p, [150, F.wallTop / 2], [130, F.wallTop / 2]), (p) => (Math.abs(Math.abs(p[0] - 150) - 128) < 1.3 ? 1 : 0));
  ledge(s, (p) => Math.max(box(p, [150, F.ledge], [170, 5]), -circ(p, c, G.archR + 22)));
  ledge(s, (p) => box(p, [150, G.top - 5], [128, 5]));
  s.fill((p) => Math.max(Math.abs(circ(p, c, G.archR + 11)) - 11, G.archY - 4 - p[1]), Stone, () => 0.3, 0, 4.5, 2.6, 3);
  for (let i = 0; i <= 8; i++) {
    const a = Math.PI * i / 8, d = [Math.cos(a), Math.sin(a)];
    s.inkWhere((p) => Math.abs(circ(p, c, G.archR + 11)) - 11,
      (p) => { const q = [p[0] - c[0], p[1] - c[1]]; return Math.abs(q[0] * -d[1] + q[1] * d[0]) < 1.6 && q[0] * d[0] + q[1] * d[1] > 0 ? 1 : 0; });
  }
}

// (sheet sizes give whole pixels at 92 px/m, so a card shown at w x h cm matches its picture exactly)
// the watchtower, in the same stones: its ledge at wall height, battlements
// like the wall's. Laid out as the old Wachturm (painted 300 x 800 at 0.85).
const T = 0.85, Dx = 10;                                 // the sheet is 20 cm wider than the old one: room at the sides
const sc = (f) => (p) => f([(p[0] - Dx) / T, p[1] / T]) * T;   // a shape of the old layout, at true size
const sp = (f) => (p) => f([(p[0] - Dx) / T, p[1] / T]);       // a shade of the old layout
const TC = 150 * T + Dx;                                 // the tower's middle (cm from the sheet's left)
export const TowerFoot = 85;                             // half the shaft (cm): walls run up to it
function tower(s, team) {
  const cyl = (cx, r) => sp((p) => 0.12 + Math.pow(Math.abs((p[0] - cx) / r + 0.35) / 1.35, 1.6) * 0.35);
  const plinth = sc((p) => box(p, [150, 30], [130, 30])), shaft = sc((p) => box(p, [150, 300], [100, 250]));
  s.fill(plinth, Stone, cyl(150, 130), 90, 4.5);
  stones(s, plinth);
  s.fill(shaft, Stone, cyl(150, 100), 90, 4.5);
  stones(s, shaft, [[F.ledge, 5]]);
  ledge(s, (p) => box(p, [TC, F.ledge], [TowerFoot, 5]));
  s.fill(sc((p) => Math.min(box(p, [150, 90], [26, 30]), circ(p, [150, 120], 26))), C.Wood, () => 0.4, 90);
  for (const y of [250, 380]) s.fill(sc((p) => box(p, [150, y], [7, 26])), C.Ink, () => 0, 0, 3, 2, 1);
  for (const x of [90, 210])
    s.fill(sc((p) => poly(p, [[x - 22, 420], [x + 22, 420], [x + 22, 300], [x, 318], [x - 22, 300]])), team, sp((p) => 0.2 + (p[0] - x + 22) / 44 * 0.35), 70);
  // gallery, the crossbowman, battlements, posts and the roof
  s.fill(sc((p) => box(p, [150, 560], [124, 14])), Stone, cyl(150, 124), 90);
  s.fill(sc((p) => Math.min(ell(p, [150, 620], [28, 30]), box(p, [150, 590], [26, 20]))), team, () => 0.3, 60);
  s.fill(sc((p) => circ(p, [150, 660], 20)), C.Skin, sp((p) => clamp01(dist(p, [144, 666]) / 20) * 0.6), 35);
  s.fill(sc((p) => Math.max(ell(p, [150, 672], [26, 14]), 668 - p[1])), C.Steel, () => 0.3, 0, 3.5, 2, 2);
  s.fill(sc((p) => circ(p, [156, 660], 5)), C.White, () => 0, 0, 3, 1.6, 1);
  s.ink(sc((p) => circ(p, [158, 659], 2.2)));
  s.fill(sc((p) => box(p, [186, 616], [34, 3.5])), C.Wood, () => 0.35, 0, 3.5, 2, 1);
  s.fill(sc((p) => Math.abs(ell(p, [214, 616], [6, 22])) - 2.5 + Math.max(0, 214 - p[0])), C.Wood, () => 0.4, 0, 3, 1.8, 1);
  const galleryTop = 574 * T;
  for (const dx of [-90, -30, 30, 90]) s.fill((p) => merlon(p, TC + dx, galleryTop), Stone, cyl(150, 130), 90, 4.5);
  for (const x of [60, 240]) s.fill(sc((p) => box(p, [x, 650], [5, 60])), C.Wood, () => 0.4, 90, 3.5, 2, 1);
  const roof = [[20, 706], [280, 706], [150, 798]].map(([x, y]) => [x * T + Dx, y * T]);
  s.fill((p) => poly(p, roof), team, (p) => 0.15 + 0.4 * clamp01((p[0] - roof[0][0]) / (roof[1][0] - roof[0][0])), 70, 4.5);
  s.inkWhere((p) => poly(p, roof) + 3, (p) => tiles(p, roof[0][1], 18, 24));
}

export const FortRecipes = {
  Mauerstrecke: { w: 300, h: 225, px: Px.House, paint: strip },
  Mauereck: { w: 125, h: 275, px: Px.House, paint: post },
  Torhaus: { w: 300, h: 300, px: Px.House, paint: gatehouse },
  Wehrturm: { w: 275, h: 700, px: Px.House, team: true, paint: tower },
};
