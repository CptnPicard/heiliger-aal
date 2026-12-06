// Recipes for the pictures, ported from the Unity project's PaperArt.cs. Each
// recipe paints one PNG (or two for team pictures: name_Blue and name_Red)
// with the painter; the Malwerkstatt (art.html) shows them and saves PNGs
// for web/assets/paper/. New units and buildings get their recipe here.
//
// A recipe: { w, h, px, team?, border?, paint(s, team) } — w x h in cu (1/100 m),
// px pixels per metre (Px.Unit for units, Px.House for buildings, ...).
// The buildings' and the castle's recipes are still only in the old
// PaperArt.cs (Assets/Editor) and can be ported the same way when needed.

import { Colors as C, Px, hex, circ, ell, box, cap, poly, dist, clamp01, cracks } from './painter.js';
import { FortRecipes } from './fort.js';

const frac = (x) => x - Math.floor(x);
const add = (a, b) => [a[0] + b[0], a[1] + b[1]];

// ------------------------------------------------------------------ helpers
// a round face with rosy cheeks, eye whites (the pupils are separate cards),
// nose and mouth
export function head(s, c, r, moustache = true, skin = C.Skin) {
  s.fill((p) => circ(p, c, r), skin, (p) => clamp01(dist(p, add(c, [-0.35 * r, 0.3 * r])) / r - 0.4) * 0.85, 35, 4, 2.6, 6);
  for (const dx of [-0.45, 0.45])
    s.fill((p) => ell(p, add(c, [dx * r, -0.28 * r]), [0.2 * r, 0.13 * r]), C.Rosy, () => 0.05, 0, 4, 0, 2);
  for (const dx of [-0.27, 0.33]) {
    s.fill((p) => circ(p, add(c, [dx * r, 0.2 * r]), 0.27 * r), C.White, () => 0.05, 0, 4, 2.2, 3);
    s.ink((p) => cap(p, add(c, [dx * r - 0.25 * r, 0.55 * r]), add(c, [dx * r + 0.22 * r, 0.5 * r + (dx < 0 ? 0.08 : -0.05) * r]), 0.07 * r));
  }
  s.fill((p) => ell(p, add(c, [0.28 * r, -0.12 * r]), [0.26 * r, 0.3 * r]), hex('#D99A82'), (p) => clamp01(dist(p, c) / r) * 0.6, 35, 3.5, 2.4, 4);
  if (moustache)
    for (const sx of [-1, 1])
      s.fill((p) => ell(p, add(c, [0.22 * r + sx * 0.26 * r, -0.44 * r]), [0.3 * r, 0.1 * r]), C.Hair, () => 0.6, sx * 20, 3, 2);
  s.ink((p) => cap(p, add(c, [0.05 * r, -0.62 * r]), add(c, [0.38 * r, -0.6 * r]), 0.035 * r + 0.6));
}

// the brass pin a limb turns on
export function pin(s, c) {
  s.fill((p) => circ(p, c, 3.4), C.Brass, (p) => clamp01(dist(p, add(c, [-1, 1])) / 3.4) * 0.5, 45, 3, 1.6, 2);
}

const armor = hex('#4B4F58'), helmet = hex('#5A5F69');

// ------------------------------------------------------------------ recipes
export const Recipes = {
  Pupil: { w: 40, h: 40, px: 100, border: 0, paint: (s) => s.ink((p) => circ(p, [20, 20], 17)) },
  PupilRed: { w: 40, h: 40, px: 100, border: 0, paint: (s) => {
    s.fill((p) => circ(p, [20, 20], 17), hex('#C0362C'), () => 0.2, 0, 3.5, 2, 3);
    s.ink((p) => circ(p, [20, 20], 7));
  } },

  // Weißer Hase
  Hase: { w: 100, h: 82, px: Px.Unit, team: true, paint: (s, team) => {
    s.fill((p) => circ(p, [10, 36], 8), C.White, () => 0.2, 30);
    s.fill((p) => ell(p, [40, 32], [31, 27]), C.White, (p) => clamp01(dist(p, [32, 46]) / 36) * 0.7, 40);
    s.fill((p) => ell(p, [62, 8], [15, 6]), C.White, () => 0.35, 0);
    s.fill((p) => ell(p, [30, 7], [13, 6]), C.White, () => 0.45, 0);
    s.fill((p) => ell(p, [60, 37], [13, 5]), team, () => 0.3, 0, 3.5, 2.2, 3);
    s.fill((p) => circ(p, [70, 52], 21), C.White, (p) => clamp01(dist(p, [64, 62]) / 24) * 0.6, 35);
    s.fill((p) => ell(p, [80, 44], [12, 8]), C.White, () => 0.25, 35);
    // red, slightly mad eye whites (the pupils are cards)
    s.fill((p) => circ(p, [72, 58], 7.5), hex('#F2D9CF'), () => 0.05, 0, 4, 2.2, 3);
    s.fill((p) => circ(p, [86, 57], 6), hex('#F2D9CF'), () => 0.05, 0, 4, 2.2, 3);
    s.fill((p) => ell(p, [92, 47], [4, 3.5]), C.Pink, () => 0.2, 0, 3.5, 2, 2);
    for (const x of [83, 89]) s.fill((p) => box(p, [x, 35], [2.6, 4.5]), C.White, () => 0.05, 0, 4, 1.8, 1);
    s.ink((p) => cap(p, [80, 40], [92, 41], 0.9));
  } },
  HaseOhr: { w: 20, h: 50, px: Px.Unit, paint: (s) => {
    s.fill((p) => ell(p, [10, 26], [8, 23]), C.White, () => 0.15, 40);
    s.fill((p) => ell(p, [10.5, 27], [4, 16]), C.Pink, () => 0.25, 40, 3.5, 0, 3);
  } },

  // Schwarzer Ritter
  Ritter: { w: 100, h: 112, px: Px.Unit, team: true, paint: (s, team) => {
    const torso = [[26, 2], [76, 2], [82, 62], [20, 62]];
    s.fill((p) => poly(p, torso), armor, (p) => 0.35 + 0.4 * (p[0] - 20) / 62, 70, 4);
    s.inkWhere((p) => poly(p, torso) + 3, (p) => (Math.abs(frac((p[1] - 2) / 12) - 0.5) > 0.46 ? 0.8 : 0));
    s.fill((p) => box(p, [51, 8], [27, 4.5]), team, () => 0.3, 0, 3.5, 2.2, 3);
    s.fill((p) => box(p, [51, 8], [4, 4]), C.Brass, () => 0.2, 0, 3, 1.8, 2);
    for (const x of [22, 80]) s.fill((p) => ell(p, [x, 60], [14, 11]), armor, (p) => clamp01(dist(p, [x - 4, 64]) / 14) * 0.7, 30);
    // bucket helm with a visor slit full of eyes
    const helm = [[30, 62], [72, 62], [74, 98], [51, 108], [28, 98]];
    s.fill((p) => poly(p, helm), helmet, (p) => 0.2 + 0.5 * (p[0] - 28) / 46, 80, 4);
    s.fill((p) => box(p, [53, 84], [18, 7]), C.Ink, () => 0.6, 0, 3, 2, 1);
    for (const x of [45, 62]) s.fill((p) => circ(p, [x, 84], 6.5), C.White, () => 0.05, 0, 4, 2, 2);
    for (let i = 0; i < 4; i++) { const y = 70 - i * 2.2; s.ink((p) => circ(p, [60, y], 1.2)); }
    s.fill((p) => box(p, [51, 104], [3, 6]), C.Brass, () => 0.2, 0, 3, 1.6, 1);
  } },
  RitterFeder: { w: 40, h: 34, px: Px.Unit, team: true, paint: (s, team) =>
    s.fill((p) => Math.min(ell(p, [18, 16], [15, 9]), cap(p, [6, 16], [34, 28], 5)), team, (p) => 0.2 + (p[0] - 4) / 34 * 0.4, 120, 3.5) },
  RitterBein: { w: 34, h: 62, px: Px.Unit, paint: (s) => {
    s.fill((p) => cap(p, [14, 56], [14, 14], 8), armor, (p) => 0.3 + (p[0] - 6) / 16 * 0.45, 90, 4);
    s.fill((p) => circ(p, [14, 34], 7), helmet, () => 0.3, 45);
    s.fill((p) => ell(p, [20, 7], [13, 6.5]), C.Shoe, () => 0.6, 0);
    pin(s, [14, 56]);
  } },
  RitterSchild: { w: 64, h: 76, px: Px.Unit, team: true, paint: (s, team) => {
    s.fill((p) => cap(p, [20, 68], [22, 34], 7.5), armor, () => 0.45, 80, 4);
    const shield = [[8, 58], [56, 58], [54, 30], [32, 4], [10, 30]];
    s.fill((p) => poly(p, shield), team, (p) => 0.15 + 0.45 * (p[0] - 8) / 48, 60);
    s.fill((p) => box(p, [32, 34], [3.5, 20]), C.Gold, () => 0.2, 0, 3.5, 1.8, 2);
    s.fill((p) => box(p, [32, 44], [15, 3.5]), C.Gold, () => 0.2, 0, 3.5, 1.8, 2);
    pin(s, [20, 68]);
  } },
  RitterSchwert: { w: 120, h: 64, px: Px.Unit, paint: (s) => {
    s.fill((p) => cap(p, [14, 56], [14, 22], 7.5), armor, (p) => 0.3 + (p[0] - 6) / 16 * 0.4, 80, 4);
    const blade = [[26, 18], [104, 18], [116, 21.5], [104, 25], [26, 25]];
    s.fill((p) => poly(p, blade), C.Steel, (p) => 0.15 + (25 - p[1]) / 7 * 0.4, 0, 3.5, 2, 2);
    s.fill((p) => box(p, [24, 21.5], [2.6, 11]), C.Brass, () => 0.2, 90, 3, 1.8, 2);
    s.fill((p) => circ(p, [15, 21], 7), helmet, () => 0.4, 40);
    pin(s, [14, 56]);
  } },

  // Steckenpferd-Reiter
  Reiter: { w: 100, h: 180, px: Px.Unit, team: true, paint: (s, team) => {
    for (const x of [40, 60]) {
      s.fill((p) => box(p, [x, 30], [6, 22]), C.Hose, () => 0.5, 90);
      s.fill((p) => ell(p, [x + 5, 7], [11, 6]), C.Shoe, () => 0.55, 0);
    }
    const mail = [[24, 46], [78, 46], [72, 118], [30, 118]];
    s.fill((p) => poly(p, mail), C.Steel, (p) => 0.25 + 0.4 * (p[0] - 24) / 54, 30, 3.5);
    s.inkWhere((p) => poly(p, mail), (p) => (frac(p[0] / 4 + frac(p[1] / 8) * 0.5) < 0.12 && frac(p[1] / 4) < 0.5 ? 0.6 : 0));
    const tabard = [[34, 50], [68, 50], [65, 114], [37, 114]];
    s.fill((p) => poly(p, tabard), team, (p) => 0.12 + 0.4 * (p[0] - 34) / 34, 60);
    s.fill((p) => box(p, [51, 76], [18, 3]), C.Bark, () => 0.4, 0, 3.5, 2, 2);
    head(s, [52, 140], 24, false);
    s.fill((p) => Math.max(ell(p, [56, 124], [18, 14]), p[1] - 128), C.Hair, () => 0.55, 75, 3.5);
    s.fill((p) => Math.max(ell(p, [52, 158], [25, 15]), 154 - p[1]), C.Steel, (p) => 0.15 + (p[0] - 27) / 50 * 0.45, 80);
    s.fill((p) => box(p, [52, 155], [28, 3]), C.Steel, () => 0.35, 0, 3.5, 2, 2);
    s.fill((p) => ell(p, [42, 172], [12, 6]), team, () => 0.2, 120, 3.5, 2, 2);
    // both hands clap coconut halves in front of the chest
    for (const [x, a] of [[64, 1], [80, -1]]) {
      s.fill((p) => cap(p, [a > 0 ? 34 : 70, 108], [x, 96], 6.5), C.Steel, () => 0.4, 45);
      s.fill((p) => Math.max(circ(p, [x + a * 2, 96], 8), a * (x - p[0]) - 1), hex('#6B4A32'), () => 0.5, 45);
    }
  } },
  Steckenpferd: { w: 110, h: 80, px: Px.Unit, paint: (s) => {
    s.fill((p) => cap(p, [4, 6], [66, 42], 3), C.Wood, () => 0.35, 0, 3.5, 2, 2);
    const hd = [[58, 40], [76, 76], [92, 72], [106, 44], [96, 38], [84, 52], [70, 36]];
    s.fill((p) => poly(p, hd), C.Bark, (p) => 0.25 + (p[0] - 58) / 48 * 0.4, 60, 4);
    s.fill((p) => cap(p, [62, 46], [76, 76], 4.5), C.Dark, () => 0.6, 120, 3);
    s.fill((p) => circ(p, [86, 62], 6), C.White, () => 0.05, 0, 4, 2, 2);
    for (let i = 0; i < 3; i++) { const x = 98 + i * 2.6; s.fill((p) => box(p, [x, 42], [1.1, 2.5]), C.White, () => 0, 0, 4, 1, 1); }
    s.fill((p) => cap(p, [78, 50], [98, 48], 1.6), C.Brick, () => 0.3, 0, 3, 1.4, 1);
  } },

  // Granatenmönch
  Moench: { w: 92, h: 160, px: Px.Unit, team: true, paint: (s, team) => {
    const robe = [[10, 2], [82, 2], [66, 112], [26, 112]];
    s.fill((p) => poly(p, robe), C.Robe, (p) => 0.15 + 0.45 * (p[0] - 10) / 72, 70);
    s.inkWhere((p) => poly(p, robe) + 3, (p) => (Math.abs(frac((p[0] - p[1] * 0.15) / 14) - 0.5) > 0.47 && p[1] < 80 ? 0.8 : 0));
    s.fill((p) => box(p, [46, 74], [26, 3]), team, () => 0.3, 0, 3.5, 2, 2);
    s.fill((p) => cap(p, [56, 74], [60, 50], 2.2), team, () => 0.3, 0, 3.5, 1.8, 1);
    // book in the back hand
    s.fill((p) => box(p, [24, 86], [11, 13]), C.Bark, () => 0.45, 30);
    s.fill((p) => box(p, [24, 86], [1.5, 7]), C.Gold, () => 0.1, 0, 3, 1.4, 1);
    s.fill((p) => box(p, [24, 89], [5, 1.5]), C.Gold, () => 0.1, 0, 3, 1.4, 1);
    s.fill((p) => ell(p, [46, 132], [26, 28]), C.Robe, (p) => clamp01(dist(p, [36, 146]) / 32) * 0.8, 70);
    s.fill((p) => ell(p, [52, 128], [17, 19]), C.Skin, (p) => clamp01(dist(p, [46, 136]) / 20) * 0.6, 35);
    for (const x of [46, 60]) s.fill((p) => circ(p, [x, 132], 5.5), C.White, () => 0.05, 0, 4, 2, 2);
    s.fill((p) => ell(p, [60, 122], [6, 7]), hex('#D99A82'), () => 0.3, 35, 3.5, 2, 2);
    s.ink((p) => cap(p, [48, 113], [60, 114], 1));
    s.fill((p) => cap(p, [30, 150], [18, 128], 7), C.Robe, () => 0.6, 70);
  } },
  MoenchArm: { w: 34, h: 62, px: Px.Unit, paint: (s) => {
    s.fill((p) => cap(p, [17, 54], [17, 18], 8), C.Robe, (p) => 0.25 + (p[0] - 9) / 16 * 0.4, 70);
    s.fill((p) => circ(p, [17, 12], 6.5), C.Skin, () => 0.3, 40);
    pin(s, [17, 54]);
  } },
  Granate: { w: 36, h: 44, px: Px.Unit, paint: (s) => {
    s.fill((p) => circ(p, [18, 16], 14), C.Gold, (p) => clamp01(dist(p, [13, 21]) / 15) * 0.75, 40);
    s.fill((p) => box(p, [18, 16], [14, 2]), C.Brass, () => 0.4, 0, 3, 1.6, 1);
    s.fill((p) => box(p, [18, 35], [2.2, 7]), C.Gold, () => 0.2, 0, 3, 1.8, 1);
    s.fill((p) => box(p, [18, 37], [6, 2.2]), C.Gold, () => 0.2, 0, 3, 1.8, 1);
  } },

  // Prophet
  Prophet: { w: 92, h: 170, px: Px.Unit, team: true, paint: (s, team) => {
    const robe = [[12, 2], [80, 2], [64, 120], [28, 120]];
    s.fill((p) => poly(p, robe), C.Cream, (p) => 0.08 + 0.4 * (p[0] - 12) / 68, 75);
    s.inkWhere((p) => poly(p, robe) + 3, (p) => (Math.abs(frac((p[0] + p[1] * 0.12) / 12) - 0.5) > 0.47 && p[1] < 90 ? 0.7 : 0));
    s.fill((p) => box(p, [46, 84], [23, 3.5]), team, () => 0.3, 0, 3.5, 2, 2);
    s.fill((p) => box(p, [56, 60], [4, 24]), team, () => 0.3, 90, 3.5, 2, 2);
    head(s, [46, 140], 22, false);
    s.fill((p) => Math.max(circ(p, [44, 146], 25), -circ(p, [48, 139], 20)), C.White, () => 0.2, 60, 4);
    const beard = [[30, 130], [66, 130], [54, 94], [46, 86], [38, 96]];
    s.fill((p) => poly(p, beard), C.White, (p) => 0.15 + (p[0] - 30) / 36 * 0.3, 100, 4);
    s.inkWhere((p) => poly(p, beard) + 2, (p) => (Math.abs(frac((p[0] - (130 - p[1]) * 0.2) / 6) - 0.5) > 0.43 ? 0.7 : 0));
  } },
  ProphetArm: { w: 30, h: 62, px: Px.Unit, paint: (s) => prophetArm(s, false) },
  ProphetArmStab: { w: 44, h: 160, px: Px.Unit, paint: (s) => prophetArm(s, true) },
  Heiligenschein: { w: 70, h: 30, px: Px.Unit, paint: (s) =>
    s.fill((p) => Math.abs(ell(p, [35, 15], [30, 11])) - 3.5, C.Gold, () => 0.1, 0, 3.5, 2, 2) },
  Teamring: { w: 100, h: 100, px: 160, team: true, border: 0, paint: (s, team) =>
    s.fill((p) => Math.abs(circ(p, [50, 50], 44)) - 3.2, team, () => 0.1, 0, 3.5, 1.6, 1) },

  // Katapult
  Katapult: { w: 210, h: 130, px: Px.Unit, team: true, paint: (s, team) => {
    s.fill((p) => box(p, [102, 34], [92, 7]), C.Wood, (p) => 0.3 + (41 - p[1]) / 14 * 0.3, 0);
    s.inkWhere((p) => box(p, [102, 34], [92, 7]), (p) => (Math.abs(Math.sin(p[0] * 0.3 + Math.sin(p[1] * 0.4))) > 0.96 ? 0.6 : 0));
    s.fill((p) => cap(p, [84, 38], [110, 102], 5), C.Wood, () => 0.4, 80);
    s.fill((p) => cap(p, [140, 38], [112, 102], 5), C.Wood, () => 0.5, 80);
    s.fill((p) => box(p, [112, 100], [10, 4]), C.Iron, () => 0.5, 0);
    s.fill((p) => box(p, [150, 92], [18, 4]), C.Wood, () => 0.35, 0);
    s.fill((p) => cap(p, [140, 92], [160, 40], 4), C.Wood, () => 0.45, 80);
    // face plank with eyes, the front is to the right
    s.fill((p) => box(p, [190, 62], [15, 22]), hex('#9B6E45'), (p) => 0.2 + (p[0] - 175) / 30 * 0.3, 90);
    s.fill((p) => circ(p, [184, 70], 8), C.White, () => 0.05, 0, 4, 2, 2);
    s.fill((p) => circ(p, [198, 70], 7), C.White, () => 0.05, 0, 4, 2, 2);
    s.ink((p) => cap(p, [182, 52], [200, 50], 1.2));
    s.fill((p) => box(p, [190, 32], [15, 3]), team, () => 0.3, 0, 3.5, 2, 2);
    // pole with a team flag at the back
    s.fill((p) => cap(p, [22, 40], [22, 122], 2.2), C.Wood, () => 0.4, 0, 3, 1.8, 1);
    s.fill((p) => poly(p, [[24, 122], [54, 114], [24, 104]]), team, () => 0.2, 60);
  } },
  KatapultArm: { w: 140, h: 40, px: Px.Unit, paint: (s) => {
    s.fill((p) => cap(p, [24, 20], [130, 20], 4.5), C.Wood, (p) => 0.3 + (25 - p[1]) / 10 * 0.3, 0);
    s.fill((p) => Math.max(circ(p, [20, 26], 15), -circ(p, [20, 34], 12)), C.Bark, () => 0.5, 60);
    pin(s, [128, 20]);
  } },
  Felsbrocken: { w: 40, h: 34, px: Px.Unit, paint: (s) =>
    s.fill((p) => poly(p, [[4, 12], [14, 3], [30, 4], [37, 16], [30, 30], [12, 30]]), C.StoneBlue, (p) => clamp01(dist(p, [14, 24]) / 26) * 0.8, 50, 3.5) },
  Rad: { w: 64, h: 64, px: Px.Unit, paint: (s) => {
    const c = [32, 32];
    s.fill((p) => Math.abs(circ(p, c, 25)) - 4.5, C.Wood, () => 0.4, 0, 3.5);
    for (let i = 0; i < 4; i++) {
      const a = i * Math.PI / 4, d = [Math.cos(a) * 22, Math.sin(a) * 22];
      s.fill((p) => cap(p, [c[0] - d[0], c[1] - d[1]], [c[0] + d[0], c[1] + d[1]], 2.6), C.Wood, () => 0.45, 0, 3.5, 2, 1);
    }
    s.fill((p) => circ(p, c, 6), C.Iron, () => 0.4, 0, 3.5, 2, 2);
  } },
  Kuh: { w: 130, h: 90, px: Px.Unit, paint: (s) => {
    for (const x of [30, 46, 84, 98]) s.fill((p) => box(p, [x, 16], [5, 14]), C.White, () => 0.4, 90);
    s.fill((p) => ell(p, [64, 46], [46, 22]), C.White, (p) => clamp01(dist(p, [56, 60]) / 50) * 0.6, 30);
    for (const [c, r] of [[[50, 50], 12], [[80, 40], 9], [[36, 38], 7]])
      s.fill((p) => ell(p, c, [r * 1.3, r]), C.Dark, () => 0.5, 30, 3.5, 0, 2);
    s.fill((p) => ell(p, [110, 58], [16, 14]), C.White, () => 0.3, 30);
    s.fill((p) => ell(p, [122, 52], [8, 7]), C.Pink, () => 0.25, 0);
    s.fill((p) => circ(p, [108, 64], 5), C.White, () => 0, 0, 4, 2, 2);
    s.ink((p) => circ(p, [110, 63], 2.2));
    s.fill((p) => cap(p, [100, 70], [96, 82], 2.2), C.Hay, () => 0.2, 0, 3, 1.6, 1);
    s.fill((p) => cap(p, [16, 52], [8, 30], 1.8), C.White, () => 0.4, 0, 3, 1.6, 1);
  } },

  // gold
  Goldader: { w: 340, h: 170, px: Px.House, paint: (s) => {
    const rocks = [[[110, 60], [100, 58]], [[230, 50], [96, 48]], [[170, 90], [80, 70]]];
    const d = (p) => Math.min(...rocks.map(([c, r]) => ell(p, c, r)));
    s.fill((p) => Math.max(d(p), -p[1]), C.StoneBlue, (p) => clamp01(dist(p, [130, 150]) / 240) * 0.8 + noise005(p) * 0.15, 40, 4.5, 2.8, 8);
    s.inkWhere((p) => d(p) + 4, cracks);
  } },
  Goldkristall: { w: 40, h: 70, px: Px.House * 1.4, paint: (s) => {
    const shard = [[8, 2], [32, 2], [36, 44], [20, 68], [4, 44]];
    s.fill((p) => poly(p, shard), C.Gold, (p) => (p[0] > 20 ? 0.45 : 0.1), 60, 3.5);
    s.ink((p) => cap(p, [20, 4], [20, 66], 0.8));
  } },

  // the fortification kit (wall, corner post, gatehouse, tower): see fort.js
  ...FortRecipes,
};

function prophetArm(s, staff) {
  const x = staff ? 14 : 15, top = staff ? 114 : 54;
  if (staff) s.fill((p) => Math.min(cap(p, [30, 2], [30, 146], 2.8), Math.max(circ(p, [36, 146], 8), -circ(p, [36, 146], 4))), C.Wood, () => 0.35, 0, 3.5, 2, 2);
  s.fill((p) => cap(p, [x, top], [x + 2, top - 34], 7.5), C.Cream, (p) => 0.2 + (p[0] - x + 7) / 16 * 0.35, 75);
  s.fill((p) => circ(p, [staff ? 26 : 17, top - 40], 6.5), C.Skin, () => 0.3, 40);
  pin(s, [x, top]);
}

import { noise } from './painter.js';
const noise005 = (p) => noise([p[0] * 0.05, p[1] * 0.05]);
