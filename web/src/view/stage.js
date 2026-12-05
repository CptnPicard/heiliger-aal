// The 3D stage: renderer, camera, warm sun with soft shadows, paper-coloured
// fog, and the printed look (neutral tone mapping, a little contrast, warm
// filter, vignette and film grain) as one last pass.
//
// Coordinates: the game's (x right, z north) become Three.js (x, y up, -z).

import * as THREE from 'three';
import { EffectComposer } from 'three/addons/postprocessing/EffectComposer.js';
import { RenderPass } from 'three/addons/postprocessing/RenderPass.js';
import { ShaderPass } from 'three/addons/postprocessing/ShaderPass.js';
import { OutputPass } from 'three/addons/postprocessing/OutputPass.js';

export const PaperColor = new THREE.Color('#F3EAD3');

export class Stage {
  constructor(canvas) {
    const r = this.renderer = new THREE.WebGLRenderer({ canvas, antialias: true, powerPreference: 'high-performance' });
    r.setPixelRatio(Math.min(window.devicePixelRatio, 2));
    r.shadowMap.enabled = true;
    r.shadowMap.type = THREE.PCFSoftShadowMap;
    r.toneMapping = THREE.NeutralToneMapping;
    // brighter than the Unity version's 2^0.35; the player can turn it up or
    // down in the pause menu (-1..1 stops, kept in localStorage)
    this.brightness = +(localStorage.getItem('brightness') || 0);
    this.setBrightness(this.brightness);
    r.outputColorSpace = THREE.SRGBColorSpace;

    const s = this.scene = new THREE.Scene();
    s.background = PaperColor.clone();
    s.fog = new THREE.Fog(PaperColor.clone(), 130, 260);

    this.camera = new THREE.PerspectiveCamera(38, 1, 0.5, 400);

    // soft warm sun from the front left: the cut-outs cast their shadows behind them
    const sun = this.sun = new THREE.DirectionalLight(new THREE.Color(1, 0.95, 0.86), 1.15);
    this.sunDir = new THREE.Vector3(-0.326, 0.719, 0.613).normalize();
    sun.castShadow = true;
    sun.shadow.mapSize.set(4096, 4096);
    sun.shadow.intensity = 0.45;
    sun.shadow.bias = -0.0004;
    sun.shadow.normalBias = 0.02;
    sun.shadow.radius = 3;
    s.add(sun, sun.target);
    s.add(new THREE.AmbientLight(new THREE.Color(0.8, 0.76, 0.68), 1.4));

    // a flash of light for explosions
    this.flash = new THREE.PointLight(new THREE.Color('#F2B634'), 0, 30, 1.2);
    s.add(this.flash);

    const comp = this.composer = new EffectComposer(r);
    comp.addPass(new RenderPass(s, this.camera));
    comp.addPass(new OutputPass());
    this.look = new ShaderPass(LookShader);
    comp.addPass(this.look);

    this.resize();
    window.addEventListener('resize', () => this.resize());
  }

  resize() {
    const w = window.innerWidth, h = window.innerHeight;
    this.renderer.setSize(w, h, false);
    this.composer.setSize(w, h);
    this.camera.aspect = w / h;
    this.camera.updateProjectionMatrix();
    this.look.uniforms.aspect.value = w / h;
  }

  // the shadow box follows what the camera looks at
  followSun(focus, size) {
    const sun = this.sun, d = this.sunDir;
    sun.target.position.copy(focus);
    sun.position.copy(focus).addScaledVector(d, 120);
    const c = sun.shadow.camera;
    const half = Math.min(110, Math.max(30, size));
    if (c.right !== half) {
      c.left = -half; c.right = half; c.top = half; c.bottom = -half;
      c.near = 1; c.far = 300;
      c.updateProjectionMatrix();
    }
  }

  setBrightness(stops) {
    this.brightness = stops;
    localStorage.setItem('brightness', stops);
    this.renderer.toneMappingExposure = Math.pow(2, 0.95 + stops);
  }

  render(time) {
    this.look.uniforms.time.value = time;
    this.composer.render();
  }
}

// after tone mapping: warm filter, contrast, a little less saturation,
// vignette in sepia, film grain
const LookShader = {
  uniforms: { tDiffuse: { value: null }, time: { value: 0 }, aspect: { value: 1.7 } },
  vertexShader: /* glsl */`
    varying vec2 vUv;
    void main() { vUv = uv; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }`,
  fragmentShader: /* glsl */`
    uniform sampler2D tDiffuse; uniform float time; uniform float aspect;
    varying vec2 vUv;
    float hash(vec2 p) { return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }
    void main() {
      vec3 c = texture2D(tDiffuse, vUv).rgb;
      c *= vec3(1.0, 0.97, 0.9);
      c = (c - 0.5) * 1.03 + 0.5;
      c = c * 0.9 + 0.08; // a pale, printed paper look: no deep blacks
      float l = dot(c, vec3(0.2126, 0.7152, 0.0722));
      c = mix(vec3(l), c, 0.94);
      vec2 q = (vUv - 0.5) * vec2(aspect, 1.0);
      float v = smoothstep(0.45, 1.25, length(q) * 1.15);
      c = mix(c, vec3(0.227, 0.149, 0.078), v * 0.12);
      float g = hash(vUv * 1000.0 + fract(time * 7.0) * 100.0) - 0.5;
      c += g * 0.035;
      gl_FragColor = vec4(clamp(c, 0.0, 1.0), 1.0);
    }`,
};

// game (x, z) to Three.js
export const toV3 = (x, y, z, out = new THREE.Vector3()) => out.set(x, y, -z);
