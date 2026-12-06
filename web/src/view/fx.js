// Visual effects: particle bursts, dust, blood, golden rays, blood stains on
// the grass, the flash of the Holy Grenade, screen shake, bolts and thrown
// things (grenade, boulder, cow), the prophet's beam, smoke from hurt
// buildings. Particles are one THREE.Points cloud of soft dots.

import * as THREE from 'three';
import { build, texture } from './paper.js';

export const Palette = {
  ally: '#3E7CC9', enemy: '#C8463D', allyLight: '#E9E1CF', gold: '#F2B634', sunWarm: '#FFF0D6',
  stone: '#7A7468', snow: '#F7F5F0', blood: '#9E1B1B', lane: '#C9A66B', smoke: '#6B6258',
};
const col = (c) => new THREE.Color(Palette[c] || c);
const rnd = (a, b) => a + Math.random() * (b - a);
function onSphere() {
  const z = rnd(-1, 1), a = rnd(0, Math.PI * 2), r = Math.sqrt(1 - z * z);
  return [r * Math.cos(a), r * Math.sin(a), z];
}

const Max = 3000;

export class Fx {
  constructor(stage, scene) {
    this.stage = stage;
    this.hud = null;      // set by main: speech bubbles and floating text
    this.sfx = null;
    this.trauma = 0;      // camera shake, read by the camera
    this.root = new THREE.Group();
    stage.scene.add(this.root);

    // particles: position, velocity, colour, size, life
    this.p = [];
    const g = this.geo = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.BufferAttribute(new Float32Array(Max * 3), 3));
    g.setAttribute('color', new THREE.BufferAttribute(new Float32Array(Max * 4), 4));
    g.setAttribute('size', new THREE.BufferAttribute(new Float32Array(Max), 1));
    g.setDrawRange(0, 0);
    const mat = new THREE.ShaderMaterial({
      uniforms: { map: { value: texture('SoftCircle') }, scale: { value: 600 } },
      vertexShader: `
        attribute float size; attribute vec4 color; varying vec4 vColor;
        uniform float scale;
        void main() {
          vColor = color;
          vec4 mv = modelViewMatrix * vec4(position, 1.0);
          gl_PointSize = size * scale / -mv.z;
          gl_Position = projectionMatrix * mv;
        }`,
      fragmentShader: `
        uniform sampler2D map; varying vec4 vColor;
        void main() {
          float a = texture2D(map, gl_PointCoord).a * vColor.a;
          if (a < 0.02) discard;
          gl_FragColor = vec4(vColor.rgb, a);
        }`,
      transparent: true, depthWrite: false,
    });
    this.points = new THREE.Points(g, mat);
    this.points.frustumCulled = false;
    this.points.renderOrder = 5;
    this.root.add(this.points);

    // thrown things and bolts
    const t = scene.templates;
    this.lobTemplate = t.Lobbed.root;
    this.splatTemplate = t.BloodSplat.root;
    this.boltGeo = new THREE.SphereGeometry(0.5, 10, 8);
    this.boltMat = new THREE.MeshBasicMaterial({ color: new THREE.Color(Palette.gold).multiplyScalar(1.6) });
    this.bolts = new Map();
    this.lobs = new Map();
    this.splats = [];
    this.beams = [];
    this.marker = null;
    this.flashT = 1;
    this.glows = [];
    this.rings = [];
  }

  // ------------------------------------------------------------------ particles
  emit(x, y, z, vx, vy, vz, color, size, life, { gravity = -6, drag = 0.5, grow = 0, alpha = 1 } = {}) {
    if (this.p.length >= Max) return;
    this.p.push({ x, y, z, vx, vy, vz, c: color, size, life, age: 0, gravity, drag, grow, alpha });
  }

  burst(x, y, z, color, n, speed = 3, size = 0.25) {
    const c = col(color), light = col('allyLight');
    for (let i = 0; i < n; i++) {
      const [a, b, d] = onSphere();
      this.emit(x, y, z, a * speed, b * speed + speed * 0.6, d * speed, c.clone().lerp(light, Math.random() * 0.2),
        size * rnd(0.7, 1.3), rnd(0.35, 0.7));
    }
  }

  dust(x, z, scale) {
    const n = Math.round(6 + 8 * scale), c0 = col('lane'), c1 = col('allyLight');
    for (let i = 0; i < n; i++) {
      const a = rnd(0, Math.PI * 2), r = Math.sqrt(Math.random()), cx = Math.cos(a) * r, cz = Math.sin(a) * r;
      const v = 1.2 + scale * 0.6;
      this.emit(x + cx * scale * 0.6, 0.2, z + cz * scale * 0.6, cx * v, 0.4 * v, cz * v,
        c0.clone().lerp(c1, Math.random() * 0.4), rnd(0.6, 1.1) * (0.6 + scale * 0.35), rnd(0.6, 1.2),
        { gravity: 0, drag: 2, grow: 0.8, alpha: 0.55 });
    }
  }

  rays(x, y, z, n, speed, size, up) {
    const c = col('gold');
    for (let i = 0; i < n; i++) {
      const a = i * Math.PI * 2 / n;
      this.emit(x, y + 0.3, z, Math.cos(a) * speed, up * speed, Math.sin(a) * speed, c, size, 0.55, { gravity: 0, drag: 1.5 });
    }
  }

  // the Holy Hand Grenade: a fat bang (white flash, shock ring, dust, stones),
  // then heavenly light: a cross of light rising out of a pillar of light,
  // the ground glowing gold, sparks drifting up, and the choir
  holy(x, z, r) {
    this.burst(x, 0.6, z, 'snow', 40, 9, 0.45);
    this.burst(x, 0.6, z, 'gold', 60, 7, 0.35);
    this.burst(x, 0.4, z, 'stone', 24, 6, 0.22);
    this.rays(x, 0, z, 36, r * 3.4, 0.4, 0.12);
    this.dust(x, z, r * 1.3);
    this.ring(x, z, r * 1.5);
    this.flash(x, z, 45);
    this.shake(2.4);
    this.glows.push({ x, z, r, t: 0, d: 3, cross: this.sprite('cross', x, z), beam: this.sprite('beam', x, z) });
    this.glowLight = { x, z, t: 0, d: 3 };
    this.sfx?.playAt('holyboom', x, z, 1, 0.03);
    setTimeout(() => this.sfx?.playAt('heaven', x, z, 0.9, 0), 350);
  }

  // a shock ring on the ground
  ring(x, z, r) {
    const m = new THREE.Mesh(new THREE.RingGeometry(0.8, 1, 48), new THREE.MeshBasicMaterial({ color: Palette.sunWarm, transparent: true, depthWrite: false, blending: THREE.AdditiveBlending }));
    m.rotation.x = -Math.PI / 2;
    m.position.set(x, 0.12, z);
    this.root.add(m);
    this.rings.push({ o: m, t: 0, r });
  }

  // glowing light pictures (drawn once on a canvas): a cross, a pillar
  sprite(kind, x, z) {
    if (!this.lightTex) this.lightTex = { cross: lightCross(), beam: lightBeam() };
    const s = new THREE.Sprite(new THREE.SpriteMaterial({ map: this.lightTex[kind], transparent: true, depthWrite: false, blending: THREE.AdditiveBlending, opacity: 0 }));
    s.position.set(x, 0, z);
    s.renderOrder = 6;
    this.root.add(s);
    return s;
  }

  impact(x, z, r, cow) {
    this.dust(x, z, r * 1.2);
    this.burst(x, 0.3, z, cow ? 'snow' : 'stone', 16, 4.5, 0.3);
    this.shake(0.6);
    this.sfx?.playAt(cow ? 'moo' : 'thud', x, z, 0.8);
    if (cow) this.hud?.floatText(x, -z, 'MUH!', 'snow', 1.5);
  }

  goldring(x, z) {
    this.rays(x, 0.5, z, 20, 3.5, 0.18, 0.6);
    this.burst(x, 1.2, z, 'gold', 12, 2, 0.2);
  }

  splat(x, z) {
    const o = build(this.splatTemplate);
    o.material = o.material.clone();
    const s = rnd(0.6, 1.1);
    o.position.set(x + rnd(-0.3, 0.3), 0.03, -(z + rnd(-0.3, 0.3)));
    o.rotation.y = rnd(0, Math.PI * 2);
    o.scale.set(s, 1, s * rnd(0.6, 1));
    this.root.add(o);
    this.splats.push({ o, t: 0 });
  }

  flash(x, z, intensity) {
    const f = this.stage.flash;
    f.position.set(x, 2, -z);
    this.flashI = intensity;
    this.flashT = 0;
  }

  shake(k = 1) { this.trauma = Math.min(2.5, this.trauma + 0.35 * k); }

  // a little ring where the player clicked
  mark(x, z) {
    if (!this.marker) {
      this.marker = new THREE.Mesh(new THREE.RingGeometry(0.42, 0.5, 32), new THREE.MeshBasicMaterial({ color: Palette.gold, transparent: true, depthWrite: false }));
      this.marker.rotation.x = -Math.PI / 2;
      this.root.add(this.marker);
    }
    this.marker.position.set(x, 0.06, -z);
    this.markerT = 0;
  }

  // prophet: a golden line from the praying man to his target for `s` seconds
  beam(from, target, s) {
    const geo = new THREE.BufferGeometry().setFromPoints([new THREE.Vector3(), new THREE.Vector3()]);
    const line = new THREE.Line(geo, new THREE.LineBasicMaterial({ color: Palette.gold, transparent: true }));
    line.frustumCulled = false;
    this.root.add(line);
    this.beams.push({ line, from, target, t: 0, s });
  }

  // chimney puffs; smoke and embers from a building that is badly hurt
  smoulder(o, b, f, chimney, dt) {
    const ud = o.userData;
    ud.smoke = (ud.smoke || 0) - dt;
    if (ud.smoke > 0) return;
    if (chimney && !b.building) {
      ud.smoke = rnd(0.5, 0.9);
      chimney.getWorldPosition(tmp);
      this.emit(tmp.x, tmp.y + 0.3, tmp.z, rnd(-0.1, 0.1), 0.6, rnd(-0.1, 0.1), col('allyLight'), 0.45, 2.2, { gravity: 0.15, drag: 0.4, grow: 0.5, alpha: 0.45 });
    } else ud.smoke = 0.6;
    if (f < 0.5 && !b.building) {
      ud.smoke = Math.min(ud.smoke, lerp(0.15, 0.5, f * 2));
      const r = b.radius * 0.5;
      this.emit(b.x + rnd(-r, r), rnd(1.5, 3), -(b.z + rnd(-r, r)), 0, 1.1, 0, col('smoke'), 0.8, 2, { gravity: 0.1, drag: 0.4, grow: 0.7, alpha: 0.5 });
      if (f < 0.25) this.emit(b.x + rnd(-r, r), rnd(1, 2.5), -(b.z + rnd(-r, r)), rnd(-0.3, 0.3), 2.2, 0, col('#E8742A'), 0.2, 0.7, { gravity: 0.5, drag: 0.3 });
    }
  }

  // ------------------------------------------------------------------ game events
  onEvent(e) {
    if (e.t !== 'fx') return;
    const X = e.x, Z = -e.z; // three.js z
    switch (e.kind) {
      case 'burst': this.burst(X, e.y ?? 0.5, Z, e.color || 'gold', e.n || 10, e.speed ?? 3, e.size ?? 0.25); break;
      case 'blood': this.burst(X, e.y ?? 0.6, Z, 'blood', e.n || 12, 3.2, 0.18); break;
      case 'dust': this.dust(X, Z, e.scale ?? 1); break;
      case 'splat': this.splat(e.x, e.z); break;
      case 'holy': this.holy(X, Z, e.r); break;
      case 'impact': this.impact(X, Z, e.r, e.cow); break;
      case 'goldring': this.goldring(X, Z); break;
      case 'shake': this.shake(e.k ?? 1); break;
    }
  }

  // ------------------------------------------------------------------ per frame
  update(dt, sim, camera) {
    // particles
    const pos = this.geo.attributes.position.array, cols = this.geo.attributes.color.array, sizes = this.geo.attributes.size.array;
    let n = 0;
    for (const p of this.p) {
      p.age += dt;
      if (p.age >= p.life) continue;
      p.vy += p.gravity * dt;
      const d = Math.exp(-p.drag * dt);
      p.vx *= d; p.vy *= d; p.vz *= d;
      p.x += p.vx * dt; p.y += p.vy * dt; p.z += p.vz * dt;
      if (p.y < 0.05) { p.y = 0.05; p.vy = 0; }
      const k = p.age / p.life;
      pos[n * 3] = p.x; pos[n * 3 + 1] = p.y; pos[n * 3 + 2] = p.z;
      cols[n * 4] = p.c.r; cols[n * 4 + 1] = p.c.g; cols[n * 4 + 2] = p.c.b;
      cols[n * 4 + 3] = p.alpha * (k < 0.8 ? 1 : (1 - k) / 0.2);
      sizes[n] = p.size * (1 + p.grow * k) * (p.grow ? 1 : 1 - 0.5 * k);
      this.p[n++] = p;
    }
    this.p.length = n;
    this.geo.setDrawRange(0, n);
    this.geo.attributes.position.needsUpdate = this.geo.attributes.color.needsUpdate = this.geo.attributes.size.needsUpdate = true;
    this.points.material.uniforms.scale.value = window.innerHeight / (2 * Math.tan(camera.fov * Math.PI / 360));

    // flash
    if (this.flashT < 1) {
      this.flashT = Math.min(1, this.flashT + dt / 0.35);
      this.stage.flash.intensity = this.flashI * 20 * (1 - (1 - (1 - this.flashT) ** 3));
    } else this.stage.flash.intensity = 0;
    // after the Holy Hand Grenade: the warm glow lingers on the ground
    const gl = this.glowLight;
    if (gl && gl.t < gl.d) {
      gl.t += dt;
      const k = Math.sin(Math.min(1, gl.t / 0.5) * Math.PI / 2) * (1 - gl.t / gl.d) ** 1.5;
      if (this.flashT >= 1) { this.stage.flash.position.set(gl.x, 2.5, gl.z); this.stage.flash.intensity = Math.max(this.stage.flash.intensity, 220 * k); }
    }
    for (const g of this.glows) {
      g.t += dt;
      const u = g.t / g.d, fade = u < 0.15 ? u / 0.15 : (1 - u) / 0.85;
      // the cross rises out of the light, a little bigger as it goes
      const cs = g.r * (0.9 + 0.5 * Math.min(1, u * 2));
      g.cross.scale.set(cs, cs * 1.35, 1);
      g.cross.position.y = 2 + g.r * 0.5 + u * 3;
      g.cross.material.opacity = Math.max(0, fade);
      g.beam.scale.set(g.r * 1.1, 16, 1);
      g.beam.position.y = 8;
      g.beam.material.opacity = Math.max(0, fade) * 0.7;
      // gold sparks drift up from the glowing ground
      if (u < 0.8) for (let i = 0; i < 3; i++) {
        const a = rnd(0, Math.PI * 2), d = Math.sqrt(Math.random()) * g.r;
        this.emit(g.x + Math.cos(a) * d, 0.2, g.z + Math.sin(a) * d, 0, rnd(1.2, 2.6), 0, col(Math.random() < 0.3 ? 'snow' : 'gold'), rnd(0.12, 0.25), rnd(1, 1.8), { gravity: 0.4, drag: 0.2 });
      }
      if (u >= 1) { for (const s of [g.cross, g.beam]) { this.root.remove(s); s.material.dispose(); } g.done = true; }
    }
    this.glows = this.glows.filter((g) => !g.done);
    for (const rg of this.rings) {
      rg.t += dt;
      const u = Math.min(1, rg.t / 0.55);
      rg.o.scale.setScalar(0.5 + rg.r * (1 - (1 - u) ** 3));
      rg.o.material.opacity = 0.9 * (1 - u);
      if (u >= 1) { this.root.remove(rg.o); rg.o.geometry.dispose(); rg.o.material.dispose(); rg.done = true; }
    }
    this.rings = this.rings.filter((rg) => !rg.done);

    // blood stains fade after 3 s, gone at 5 s
    for (const s of this.splats) {
      s.t += dt;
      s.o.material.opacity = 0.85 * (1 - Math.min(1, Math.max(0, (s.t - 3) / 2)));
      if (s.t >= 5) { this.root.remove(s.o); s.o.material.dispose(); s.done = true; }
    }
    this.splats = this.splats.filter((s) => !s.done);

    if (this.marker) {
      this.markerT += dt;
      const k = Math.min(1, this.markerT / 0.45);
      this.marker.visible = k < 1;
      this.marker.scale.setScalar(0.6 * lerp(1.4, 0.4, 1 - (1 - k) ** 3));
    }

    for (const b of this.beams) {
      b.t += dt;
      const p = b.line.geometry.attributes.position.array;
      b.from.getWorldPosition(tmp);
      p[0] = tmp.x; p[1] = 1.8; p[2] = tmp.z;
      p[3] = b.target.x; p[4] = 1; p[5] = -b.target.z;
      b.line.geometry.attributes.position.needsUpdate = true;
      b.line.material.opacity = 0.5 + 0.5 * Math.sin(b.t * 20);
      if (b.t >= b.s || b.target.dead) { this.root.remove(b.line); b.line.geometry.dispose(); b.done = true; }
    }
    this.beams = this.beams.filter((b) => !b.done);

    this.syncBolts(sim);
    this.syncLobs(sim, dt);
  }

  syncBolts(sim) {
    const seen = new Set();
    for (const b of sim.bolts) {
      seen.add(b.id);
      let m = this.bolts.get(b.id);
      if (!m) { m = new THREE.Mesh(this.boltGeo, this.boltMat); m.scale.setScalar(0.32); this.root.add(m); this.bolts.set(b.id, m); }
      const k = this.between ?? 1, l = (a, p) => (p === undefined ? a : p + (a - p) * k);
      m.position.set(l(b.x, b.px), l(b.y, b.py), -l(b.z, b.pz));
    }
    for (const [id, m] of this.bolts) if (!seen.has(id)) { this.root.remove(m); this.bolts.delete(id); }
  }

  // thrown things fly in a parabola and tumble in the picture plane
  syncLobs(sim, dt) {
    const seen = new Set();
    for (const l of sim.lobs) {
      seen.add(l.id);
      let o = this.lobs.get(l.id);
      if (!o) {
        o = build(this.lobTemplate);
        const show = l.kind === 'grenade' ? 'Granate' : l.kind === 'cow' ? 'Kuh' : 'Felsbrocken';
        const paper = o.children[0];
        for (const c of paper.children) c.visible = c.name === show;
        o.userData.card = paper.children.find((c) => c.name === show);
        o.userData.spin = l.kind === 'cow' ? 260 : -360;
        this.root.add(o);
        this.lobs.set(l.id, o);
      }
      const t = Math.min(1, l.t);
      const x = lerp(l.fx, l.tx, t), z = lerp(l.fz, l.tz, t);
      const y = lerp(l.fy, 0.2, t) + l.arc * 4 * t * (1 - t);
      o.position.set(x, y, -z);
      o.userData.card.rotation.z += o.userData.spin * Math.PI / 180 * dt;
    }
    for (const [id, o] of this.lobs) if (!seen.has(id)) { this.root.remove(o); this.lobs.delete(id); }
  }

  // passes a speech bubble on to the HUD
  say(o, text, team) { this.hud?.bubble(o, text, team); }
}

const tmp = new THREE.Vector3();
const lerp = (a, b, t) => a + (b - a) * t;

// a cross of light: white at the heart, a golden halo round it
function lightCross() {
  const c = document.createElement('canvas'); c.width = 256; c.height = 320;
  const g = c.getContext('2d');
  const halo = g.createRadialGradient(128, 130, 10, 128, 130, 150);
  halo.addColorStop(0, 'rgba(255,236,170,0.55)'); halo.addColorStop(1, 'rgba(255,200,90,0)');
  g.fillStyle = halo; g.fillRect(0, 0, 256, 320);
  g.shadowColor = 'rgba(255,205,90,1)';
  for (const [blur, fill] of [[40, 'rgba(255,214,120,0.9)'], [14, 'rgba(255,250,230,1)']]) {
    g.shadowBlur = blur; g.fillStyle = fill;
    g.fillRect(112, 40, 32, 250);   // upright
    g.fillRect(58, 100, 140, 32);   // crossbar
  }
  const t = new THREE.CanvasTexture(c); t.colorSpace = THREE.SRGBColorSpace;
  return t;
}
// a pillar of light, soft at the sides and fading upwards
function lightBeam() {
  const c = document.createElement('canvas'); c.width = 64; c.height = 256;
  const g = c.getContext('2d');
  for (let y = 0; y < 256; y++) {
    const up = 1 - y / 256, a = (y / 256) ** 0.6;   // y=0 is the top
    const h = g.createLinearGradient(0, 0, 64, 0);
    h.addColorStop(0, 'rgba(255,220,140,0)'); h.addColorStop(0.5, `rgba(255,246,215,${0.85 * a * (0.3 + 0.7 * (1 - up))})`); h.addColorStop(1, 'rgba(255,220,140,0)');
    g.fillStyle = h; g.fillRect(0, y, 64, 1);
  }
  const t = new THREE.CanvasTexture(c); t.colorSpace = THREE.SRGBColorSpace;
  return t;
}
