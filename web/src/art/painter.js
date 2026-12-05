// The painter: makes the paper cut-out pictures (assets/paper/*.png) in the
// manner of a hand-tinted Victorian engraving: ink outline, hatching whose
// density follows the shade, a pale wash of colour, and a white scissor-cut
// border. A straight port of PaperArt.Sheet from the old Unity project, so
// new pictures look exactly like the old ones.
//
// Painting happens in "cu" (1/100 of a metre, origin bottom left, y up); line
// widths and hatch spacing are in texture pixels. Shapes are signed distance
// functions: p => distance (negative inside), built from circ, ell, box, cap,
// poly and min/max. Points are [x, y].
//
//   const s = new Sheet(100, 82, 150 / 100);        // 100 x 82 cu at 150 px/m
//   s.fill((p) => circ(p, [40, 30], 25), Colors.White, () => 0.3, 40);
//   s.ink((p) => cap(p, [10, 10], [60, 12], 1));
//   const png = s.finish(4);                         // ImageData, see toCanvas/toPngBlob

export const hex = (h) => {
  h = h.replace('#', '');
  return [parseInt(h.slice(0, 2), 16) / 255, parseInt(h.slice(2, 4), 16) / 255, parseInt(h.slice(4, 6), 16) / 255];
};

// the palette of the art bible
export const Colors = {
  Ink: hex('#24190F'), Paper: hex('#F3EAD3'), TeamBlue: hex('#3F6FB0'), TeamRed: hex('#B8473B'),
  Skin: hex('#E6BE9B'), Rosy: hex('#D9897A'), Tunic: hex('#A0613A'), Hose: hex('#5C4A3C'),
  Straw: hex('#D7B862'), Shoe: hex('#3B2B20'), White: hex('#F7F2E4'), Wood: hex('#8A5E3A'),
  Timber: hex('#5A3E2B'), Bark: hex('#6E5136'), Steel: hex('#A9AFB3'), Iron: hex('#4A4D55'),
  Brass: hex('#C9A24B'), Gold: hex('#E8B847'), Plaster: hex('#EADBB6'), Brick: hex('#A6604A'),
  Leaf: hex('#7A9150'), LeafDark: hex('#5B7642'), FirGreen: hex('#4E6B4A'), Grass: hex('#97AE68'),
  Dirt: hex('#C8B083'), Hair: hex('#4A3426'), Robe: hex('#7E5A3C'), Cream: hex('#EEE3C8'),
  Glass: hex('#A9BDB9'), Shutter: hex('#5F7E58'), Hay: hex('#D9BC6A'), Pink: hex('#E2A3A0'),
  StoneBlue: hex('#A7A9A6'), StoneRed: hex('#B3A08E'), Dark: hex('#3A2E26'),
};

// pixels per metre for the kinds of pictures (units are scaled ~1.2 on the field)
export const Px = { Unit: 150, House: 92, Castle: 62, Tree: 72 };

const Block = 8;
const clamp01 = (v) => (v < 0 ? 0 : v > 1 ? 1 : v);
const frac = (x) => x - Math.floor(x);
const mix = (a, b, t) => { t = clamp01(t); return [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t]; };
const scale = (c, k) => [c[0] * k, c[1] * k, c[2] * k];

export class Sheet {
  constructor(wCu, hCu, pxPerCu) {
    this.k = pxPerCu;
    this.w = Math.max(4, Math.ceil(wCu * pxPerCu));
    this.h = Math.max(4, Math.ceil(hCu * pxPerCu));
    this.col = new Array(this.w * this.h);
    this.cov = new Float32Array(this.w * this.h);
  }

  // every pixel whose (pixel) distance to the shape is below `reach`
  each(sdf, reach, f) {
    const { w, h, k } = this, skip = Block * 0.7072 + reach + 1;
    for (let by = 0; by < h; by += Block)
      for (let bx = 0; bx < w; bx += Block) {
        if (sdf([(bx + Block * 0.5) / k, (by + Block * 0.5) / k]) * k > skip) continue;
        const ex = Math.min(bx + Block, w), ey = Math.min(by + Block, h);
        for (let y = by; y < ey; y++)
          for (let x = bx; x < ex; x++) {
            const p = [(x + 0.5) / k, (y + 0.5) / k];
            const d = sdf(p) * k;
            if (d > reach) continue;
            f(x, y, p, d);
          }
      }
  }

  // Ink outline, hatching whose density follows shade (0 light .. 1 dark, plus
  // darker towards the edge) over a pale wash of `tint`.
  fill(sdf, tint, shade, angle = 45, spacing = 4.5, outline = 2.6, edge = 8) {
    const r = angle * Math.PI / 180, r2 = (angle + 72) * Math.PI / 180;
    const d1 = [Math.cos(r), Math.sin(r)], d2 = [Math.cos(r2), Math.sin(r2)];
    this.each(sdf, 1, (x, y, p, d) => {
      const qx = x + 0.5, qy = y + 0.5;
      const a = clamp01(0.5 - d);
      const s = clamp01(shade(p) + (edge > 0 ? clamp01(1 + d / edge) * 0.3 : 0));
      const wob = Math.sin(qx * 0.09 + qy * 0.06) * 1.1 + Math.sin(qy * 0.21) * 0.3;
      let ink = line(frac((qx * d1[0] + qy * d1[1] + wob) / spacing), s * 0.6, spacing);
      if (s > 0.5) ink = Math.max(ink, line(frac((qx * d2[0] + qy * d2[1] + wob) / spacing), (s - 0.5) * 0.85, spacing));
      if (outline > 0 && -d < outline + 0.5) ink = Math.max(ink, clamp01(outline + 0.5 + d));
      let c = scale(tint, 0.93 + 0.07 * noise([qx * 0.35, qy * 0.35]));
      c = mix(c, Colors.Ink, ink * 0.88);
      this.put(y * this.w + x, c, a);
    });
  }

  put(i, c, a) {
    this.col[i] = this.cov[i] > 0 ? mix(this.col[i], c, a) : c;
    this.cov[i] = Math.max(this.cov[i], a);
  }

  // solid ink (pupils, strokes, exclamation marks)
  ink(sdf) {
    this.each(sdf, 1, (x, y, p, d) => this.put(y * this.w + x, Colors.Ink, clamp01(0.5 - d)));
  }

  // extra ink lines (joints, planks, tiles) inside a shape
  inkWhere(mask, amount) {
    this.each(mask, 0, (x, y, p) => {
      const v = amount(p);
      if (v <= 0) return;
      const i = y * this.w + x;
      this.col[i] = mix(this.col[i] || Colors.Paper, Colors.Ink, v * 0.85);
    });
  }

  // White scissor-cut border of `border` px with a ragged edge. Returns
  // ImageData-like { width, height, data } with row 0 at the top.
  finish(border = 4) {
    const { w, h, cov, col } = this, D = 1.4142;
    const dist = new Float32Array(w * h);
    for (let i = 0; i < dist.length; i++) dist[i] = cov[i] > 0.5 ? 0 : 1e6;
    for (let y = 0; y < h; y++)
      for (let x = 0; x < w; x++) {
        const i = y * w + x; let v = dist[i];
        if (x > 0) v = Math.min(v, dist[i - 1] + 1);
        if (y > 0) { v = Math.min(v, dist[i - w] + 1); if (x > 0) v = Math.min(v, dist[i - w - 1] + D); if (x < w - 1) v = Math.min(v, dist[i - w + 1] + D); }
        dist[i] = v;
      }
    for (let y = h - 1; y >= 0; y--)
      for (let x = w - 1; x >= 0; x--) {
        const i = y * w + x; let v = dist[i];
        if (x < w - 1) v = Math.min(v, dist[i + 1] + 1);
        if (y < h - 1) { v = Math.min(v, dist[i + w] + 1); if (x < w - 1) v = Math.min(v, dist[i + w + 1] + D); if (x > 0) v = Math.min(v, dist[i + w - 1] + D); }
        dist[i] = v;
      }
    const data = new Uint8ClampedArray(w * h * 4);
    const rim = hex('#B9AC8E'), P = Colors.Paper;
    for (let y = 0; y < h; y++)
      for (let x = 0; x < w; x++) {
        const i = y * w + x;
        const edgeAt = border + (noise([x * 0.15, y * 0.15]) - 0.5) * border * 0.7;
        const inPaper = border > 0 && dist[i] <= edgeAt;
        let paper = scale(P, 0.95 + 0.05 * noise([x * 0.4, y * 0.4]));
        if (border > 0 && dist[i] > edgeAt - 1.2 && dist[i] <= edgeAt) paper = mix(paper, rim, 0.7);
        let c = cov[i] > 0 ? mix(paper, col[i], cov[i]) : paper;
        const opaque = cov[i] > 0.5 || inPaper;
        if (!opaque) c = P; // the transparent rim takes paper colour, so mipmaps don't bleed dark
        const o = ((h - 1 - y) * w + x) * 4; // PNG rows run top down
        data[o] = Math.round(clamp01(c[0]) * 255);
        data[o + 1] = Math.round(clamp01(c[1]) * 255);
        data[o + 2] = Math.round(clamp01(c[2]) * 255);
        data[o + 3] = opaque ? 255 : 0;
      }
    return { width: w, height: h, data };
  }
}

// paints a picture: `paint(sheet)` on a w x h cu sheet at pxPerMetre
export function paint(wCu, hCu, pxPerMetre, fn, border = 4) {
  const s = new Sheet(wCu, hCu, pxPerMetre / 100);
  fn(s);
  return s.finish(border);
}

// the same picture with blue and with red team parts: { Blue, Red }
export function paintTeam(wCu, hCu, pxPerMetre, fn, border = 4) {
  return { Blue: paint(wCu, hCu, pxPerMetre, (s) => fn(s, Colors.TeamBlue), border),
    Red: paint(wCu, hCu, pxPerMetre, (s) => fn(s, Colors.TeamRed), border) };
}

export function toCanvas(img) {
  const c = document.createElement('canvas');
  c.width = img.width; c.height = img.height;
  c.getContext('2d').putImageData(new ImageData(img.data, img.width, img.height), 0, 0);
  return c;
}
export const toPngBlob = (img) => new Promise((r) => toCanvas(img).toBlob(r, 'image/png'));

// ------------------------------------------------------------------ line work
export function line(t, width, spacing) {
  const d = Math.min(t, 1 - t) * spacing;
  return clamp01(width * spacing * 0.5 - d + 0.5);
}
export function bricks(p, rowH, brickW) {
  const row = Math.floor(p[1] / rowH), yy = p[1] - row * rowH;
  const xx = repeat(p[0] + (row % 2) * brickW * 0.5, brickW);
  return yy < 1.6 || xx < 1.6 ? 1 : 0;
}
export function tiles(p, y0, rowH, tileW) {
  const row = Math.floor((p[1] - y0) / rowH), yy = p[1] - y0 - row * rowH;
  const xx = repeat(p[0] + (row % 2) * tileW * 0.5, tileW) - tileW * 0.5;
  const arc = Math.abs(Math.hypot(xx, (yy - rowH * 0.15) * 1.7) - tileW * 0.5);
  return (arc < 1.3 && yy < rowH * 0.6) || yy < 1.2 ? 1 : 0;
}
export function cracks(p) {
  const n = noise([p[0] * 0.035, p[1] * 0.035]) + 0.5 * noise([p[0] * 0.08 + 5, p[1] * 0.08 + 3]);
  return Math.abs(frac(n * 3) - 0.5) < 0.018 ? 1 : 0;
}
export function stipple(p, k) {
  return hash(Math.floor(p[0] / 5), Math.floor(p[1] / 5)) > 0.94 && circ([frac(p[0] / 5), frac(p[1] / 5)], [0.5, 0.5], 0.3) < 0 ? k : 0;
}
const repeat = (t, l) => t - Math.floor(t / l) * l;

// ------------------------------------------------------------------ shapes (cu)
export const len = (x, y) => Math.hypot(x, y);
export const dist = (p, c) => Math.hypot(p[0] - c[0], p[1] - c[1]);
export const circ = (p, c, r) => dist(p, c) - r;
export function ell(p, c, r) {
  const qx = (p[0] - c[0]) / r[0], qy = (p[1] - c[1]) / r[1];
  return (Math.hypot(qx, qy) - 1) * Math.min(r[0], r[1]);
}
export function box(p, c, half) {
  const qx = Math.abs(p[0] - c[0]) - half[0], qy = Math.abs(p[1] - c[1]) - half[1];
  return Math.hypot(Math.max(qx, 0), Math.max(qy, 0)) + Math.min(Math.max(qx, qy), 0);
}
export function cap(p, a, b, r) {
  const pax = p[0] - a[0], pay = p[1] - a[1], bax = b[0] - a[0], bay = b[1] - a[1];
  const t = clamp01((pax * bax + pay * bay) / Math.max(1e-5, bax * bax + bay * bay));
  return Math.hypot(pax - bax * t, pay - bay * t) - r;
}
export function poly(p, v) {
  let d = (p[0] - v[0][0]) ** 2 + (p[1] - v[0][1]) ** 2, s = 1;
  for (let i = 0, j = v.length - 1; i < v.length; j = i, i++) {
    const ex = v[j][0] - v[i][0], ey = v[j][1] - v[i][1], wx = p[0] - v[i][0], wy = p[1] - v[i][1];
    const t = clamp01((wx * ex + wy * ey) / (ex * ex + ey * ey));
    const bx = wx - ex * t, by = wy - ey * t;
    d = Math.min(d, bx * bx + by * by);
    const c1 = p[1] >= v[i][1], c2 = p[1] < v[j][1], c3 = ex * wy > ey * wx;
    if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) s = -s;
  }
  return s * Math.sqrt(d);
}

// ------------------------------------------------------------------ noise (same numbers as Unity's)
export function hash(x, y) {
  let h = (Math.imul(x, 374761393) + Math.imul(y, 668265263)) >>> 0;
  h = Math.imul(h ^ (h >>> 13), 1274126177) >>> 0;
  return ((h ^ (h >>> 16)) >>> 0) / 4294967295;
}
export function noise(p) {
  const x = Math.floor(p[0]), y = Math.floor(p[1]);
  let fx = p[0] - x, fy = p[1] - y;
  fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
  const a = hash(x, y) + (hash(x + 1, y) - hash(x, y)) * fx;
  const b = hash(x, y + 1) + (hash(x + 1, y + 1) - hash(x, y + 1)) * fx;
  return a + (b - a) * fy;
}
export { clamp01, mix };
