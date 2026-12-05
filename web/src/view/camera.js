// Free strategy camera: looks down at 50° from `distance` metres onto a
// focus point on the ground. Arrow keys or the screen edge pan, the mouse
// wheel (or two fingers on the touchpad) zooms, the middle mouse button drags
// the map. Explosions shake it a little.

import * as THREE from 'three';

export class RtsCamera {
  constructor(stage) {
    this.stage = stage;
    this.cam = stage.camera;
    this.focus = new THREE.Vector3(-44, 0, 0); // game x, 0, game z
    this.distance = 60;
    this.want = 60;
    this.min = 14; this.max = 100;
    this.pitch = 50 * Math.PI / 180;
    this.xRange = [-48, 48]; this.zRange = [-17, 15];
    this.panSpeed = 30; this.edge = 10;
    this.keys = new Set();
    this.mouse = null;   // last pointer position, for edge panning
    this.dragAnchor = null;
    this.enabled = true;
    this.title = false;  // slow sway over the field behind the title screen
    this.shakeT = 0;
    this.ray = new THREE.Raycaster();
    this.ground = new THREE.Plane(new THREE.Vector3(0, 1, 0), 0);
  }

  jumpTo(x, z) { this.focus.set(clamp(x, ...this.xRange), 0, clamp(z - 2, ...this.zRange)); }

  zoom(deltaY) {
    this.want = clamp(this.want * Math.exp(-Math.sign(-deltaY) * Math.min(Math.abs(deltaY), 120) * 0.0013), this.min, this.max);
  }

  // the point on the ground under a screen position (game x, z), or null
  groundAt(sx, sy) {
    const ndc = new THREE.Vector2(sx / window.innerWidth * 2 - 1, -(sy / window.innerHeight) * 2 + 1);
    this.ray.setFromCamera(ndc, this.cam);
    const p = new THREE.Vector3();
    if (!this.ray.ray.intersectPlane(this.ground, p)) return null;
    return [p.x, -p.z];
  }

  // game position to screen pixels (null when behind the camera)
  toScreen(x, y, z) {
    const v = new THREE.Vector3(x, y, -z).project(this.cam);
    if (v.z > 1) return null;
    return [(v.x + 1) / 2 * window.innerWidth, (1 - v.y) / 2 * window.innerHeight];
  }

  update(dt, time, trauma, dragging) {
    if (this.title) {
      const yaw = Math.sin(time * 0.05) * 0.25;
      this.cam.position.set(Math.sin(yaw) * 44, 52, Math.cos(yaw) * 44);
      this.cam.lookAt(0, 0, 0);
      this.stage.followSun(new THREE.Vector3(0, 0, 0), 90);
      return;
    }
    if (this.enabled) {
      let mx = 0, mz = 0;
      const k = this.keys;
      if (k.has('ArrowLeft')) mx -= 1;
      if (k.has('ArrowRight')) mx += 1;
      if (k.has('ArrowUp')) mz += 1;
      if (k.has('ArrowDown')) mz -= 1;
      const m = this.mouse;
      if (m && !dragging && document.hasFocus()) {
        if (m[0] <= this.edge) mx -= 1;
        if (m[0] >= window.innerWidth - this.edge) mx += 1;
        if (m[1] <= this.edge) mz += 1;
        if (m[1] >= window.innerHeight - this.edge) mz -= 1;
      }
      const speed = this.panSpeed * lerp(0.7, 1.3, (this.distance - this.min) / (this.max - this.min));
      const l = Math.hypot(mx, mz);
      if (l > 0) {
        this.focus.x = clamp(this.focus.x + mx / l * speed * dt, ...this.xRange);
        this.focus.z = clamp(this.focus.z + mz / l * speed * dt, ...this.zRange);
      }
    }
    this.distance = lerp(this.distance, this.want, 1 - Math.exp(-12 * dt));
    const f = this.focus, d = this.distance;
    this.cam.position.set(f.x, Math.sin(this.pitch) * d, -(f.z - Math.cos(this.pitch) * d));
    this.cam.lookAt(f.x, 0, -f.z);
    if (trauma > 0) {
      const s = trauma * trauma * 0.35;
      this.cam.position.x += (Math.random() - 0.5) * s;
      this.cam.position.y += (Math.random() - 0.5) * s;
    }
    this.stage.followSun(new THREE.Vector3(f.x, 0, -f.z), d * 0.9 + 10);
  }

  // middle mouse: grab the ground and drag it
  dragTo(sx, sy) {
    const hit = this.groundAt(sx, sy);
    if (!hit) return;
    if (!this.dragAnchor) { this.dragAnchor = hit; return; }
    this.focus.x = clamp(this.focus.x + this.dragAnchor[0] - hit[0], ...this.xRange);
    this.focus.z = clamp(this.focus.z + this.dragAnchor[1] - hit[1], ...this.zRange);
    this.update(0, 0, 0, true); // so the next ground hit is measured from the moved camera
  }
}

const clamp = (v, a, b) => Math.max(a, Math.min(b, v));
const lerp = (a, b, t) => a + (b - a) * t;
