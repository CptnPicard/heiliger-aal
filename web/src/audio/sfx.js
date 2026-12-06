// Everything you hear is synthesized here (no audio files): all sound effects,
// and the music from mittelalter.js ('reise' while gathering, 'kampf' on Angriff!,
// switched by setMood).
// World sounds get quieter the farther they are from what the camera looks at.
// Browsers only allow sound after the first click or key: unlock() then.

import { MittelalterMusik } from './mittelalter.js';

const Rate = 44100;

export class Sfx {
  constructor() {
    this.ctx = null;
    this.clips = {};
    this.musicGain = load('music', 0.7);
    this.sfxGain = load('sfx', 0.9);
    this.musicVolume = 0.8;
    this.voiceVolume = 0.9;   // the recordings are loud already (Piper speaks near full scale)
    this.hearingRange = 42;
    this.listener = [0, 0]; // camera focus, game x/z
    this.voices = 0;
    this.mood = 'calm';
  }

  unlock() {
    if (this.ctx) { if (this.ctx.state === 'suspended') this.ctx.resume(); return; }
    const Ctx = window.AudioContext || window.webkitAudioContext;
    if (!Ctx) return;
    this.ctx = new Ctx();
    this.master = this.ctx.createGain(); this.master.connect(this.ctx.destination);
    this.sfxBus = this.ctx.createGain(); this.sfxBus.connect(this.master);
    this.musicBus = this.ctx.createGain(); this.musicBus.connect(this.master);
    this.setVolumes(this.musicGain, this.sfxGain);
    this.build();
    this.music = new MittelalterMusik(this.ctx, this.musicBus);
    this.music.spiele(this.mood === 'attack' ? 'kampf' : 'reise');
    this.preloadVoices();
  }

  // fetched and decoded ahead, so a line starts with its text
  async preloadVoices() {
    await this.loadVoices();
    for (const f of new Set([...Object.values(this.voiceIndex), 'en_start', 'fr_start', 'monk_count'])) this.voiceClip(f);
  }

  // 'calm' (Sammeln, title) or 'attack' (Angriff!)
  setMood(mood) {
    if (mood === this.mood) return;
    this.mood = mood;
    if (this.music) this.music.spiele(mood === 'attack' ? 'kampf' : 'reise');
  }

  setVolumes(music, sfx) {
    this.musicGain = music; this.sfxGain = sfx;
    localStorage.setItem('vol.music', music); localStorage.setItem('vol.sfx', sfx);
    if (!this.ctx) return;
    this.musicBus.gain.value = this.musicVolume * music;
    this.sfxBus.gain.value = sfx;
  }

  play(name, volume = 1, jitter = 0.08) {
    const c = this.ctx, clip = this.clips[name];
    if (!c || !clip || this.voices > 14) return;
    const s = c.createBufferSource();
    s.buffer = clip;
    s.playbackRate.value = 1 + (Math.random() * 2 - 1) * jitter;
    const g = c.createGain(); g.gain.value = volume;
    s.connect(g); g.connect(this.sfxBus);
    this.voices++;
    s.onended = () => { this.voices--; };
    s.start();
  }

  // ------------------------------------------------------------------ spoken lines
  // Recorded with Piper (tools/voice): assets/voice/<file>.m4a; index.json says
  // which shown text has a recording. One voice speaks at a time.
  loadVoices() {
    this.voicesLoaded ??= (async () => {
      this.voiceClips = new Map();
      let index = {};
      try { index = await (await fetch(new URL('../../assets/voice/index.json', import.meta.url))).json(); } catch { /* no voices */ }
      this.voiceIndex = index;
    })();
    return this.voicesLoaded;
  }

  async voiceClip(file) {
    let p = this.voiceClips.get(file);
    if (!p) {
      p = fetch(new URL(`../../assets/voice/${file}.m4a`, import.meta.url)).then((r) => r.arrayBuffer()).then((b) => this.ctx.decodeAudioData(b)).catch(() => null);
      this.voiceClips.set(file, p);
    }
    return p;
  }

  // the music steps back while someone speaks (duck: to this share of its volume)
  duck(on, share = 0.25) {
    if (!this.ctx) return;
    const g = this.musicBus.gain, now = this.ctx.currentTime, full = this.musicVolume * this.musicGain;
    g.cancelScheduledValues(now);
    g.setValueAtTime(g.value, now);
    g.setTargetAtTime(on ? full * share : full, now, on ? 0.12 : 0.5);
  }

  // speaks `key`: a shown text with a recording, or a file name; false if there is none.
  // duck: the music goes quiet meanwhile (the opening lines)
  async speak(key, volume = 1, { duck = false } = {}) {
    if (!this.ctx) return false;
    await this.loadVoices();
    const file = this.voiceIndex[key] || (/^[a-z_0-9]+$/.test(key) ? key : null);
    if (!file || this.speaking) return false;
    this.speaking = true;
    const clip = await this.voiceClip(file);
    if (!clip) { this.speaking = false; return false; }
    const s = this.ctx.createBufferSource(), g = this.ctx.createGain();
    s.buffer = clip;
    g.gain.value = volume * this.voiceVolume;
    s.connect(g); g.connect(this.sfxBus);
    s.onended = () => { this.speaking = false; if (duck) this.duck(false); };
    if (duck) this.duck(true);
    s.start();
    return true;
  }

  speakAt(key, x, z, volume = 1) {
    const d = Math.hypot(x - this.listener[0], z - this.listener[1]);
    const atten = Math.max(0, Math.min(1, 1 - d / this.hearingRange));
    if (atten > 0.05) this.speak(key, volume * (0.4 + 0.6 * atten));
  }

  playAt(name, x, z, volume = 1, jitter = 0.08) {
    const d = Math.hypot(x - this.listener[0], z - this.listener[1]);
    const atten = Math.max(0, Math.min(1, 1 - d / this.hearingRange));
    if (atten <= 0.02) return;
    this.play(name, volume * atten, jitter);
  }

  // a game event: { t: 'sfx', name, x, z, vol, jitter, team? } (team: only for that side's player)
  onEvent(e, myTeam) {
    if (e.t === 'voice') { this.speakAt(e.name, e.x, e.z); return; }
    if (e.t !== 'sfx') return;
    if (e.team !== undefined && e.team !== myTeam) return;
    if (e.x === undefined) this.play(e.name, e.vol, e.jitter);
    else this.playAt(e.name, e.x, e.z, e.vol, e.jitter);
  }

  // ------------------------------------------------------------------ synthesis
  build() {
    const c = this.clips;
    c.blip = synth(0.09, (t, d) => sine(lerp(880, 1320, t / d), t) * decay(t, d, 3));
    c.click = synth(0.03, (t, d) => noise() * 0.5 * decay(t, d, 4));
    c.deny = synth(0.18, (t, d) => square(140, t) * 0.3 * decay(t, d, 2));
    c.build = synth(0.45, (t, d) => (sine(lerp(200, 90, t / d), t) * 0.8 + noise() * 0.3 * decay(t, d, 8)) * decay(t, d, 3));
    c.whiz = synth(0.32, (t, d) => { const f = lerp(2600, 900, t / d), s = Math.sin(Math.PI * t / d); return (sine(f, t) * 0.25 + noise() * 0.35) * s * s; });
    c.shoot = synth(0.12, (t, d) => square(lerp(900, 500, t / d), t) * 0.3 * decay(t, d, 5));
    c.hit = synth(0.08, (t, d) => noise() * 0.5 * decay(t, d, 6));
    c.pop = synth(0.16, (t, d) => sine(lerp(420, 160, t / d), t) * decay(t, d, 4));
    c.clank = synth(0.3, (t, d) => (sine(1250, t) * 0.5 + sine(2380, t) * 0.35 + sine(3620, t) * 0.25 + sine(5100, t) * 0.15) * decay(t, d, 7) + noise() * 0.4 * decay(t, 0.02, 1));
    c.bite = synth(0.16, (t) => noise() * (pulse(t, 0) + pulse(t, 0.05) + pulse(t, 0.1)) * 0.7);
    c.clop = synth(0.22, (t) => clop(t, 0, 720) + clop(t, 0.1, 610));
    c.thunk = synth(0.3, (t, d) => (sine(lerp(170, 90, t / d), t) + noise() * 0.25) * decay(t, d, 4));
    c.thud = synth(0.45, (t, d) => (sine(58, t) * 0.8 + lowNoise(0.08) * 0.8) * decay(t, d, 3));
    c.boom = synth(1.2, (t, d) => sine(48, t) * 0.7 * decay(t, d, 3) + lowNoise(0.12) * 1.1 * decay(t, d, 2.5) + noise() * 0.6 * decay(t, 0.06, 1));
    c.stonehit = synth(0.15, (t, d) => (sine(220, t) * 0.5 + noise() * 0.4) * decay(t, d, 5));
    c.collapse = synth(1.6, (t, d) => (lowNoise(0.05) * 1.2 + (Math.random() < 0.0015 ? 1 : 0)) * decay(t, d, 2));
    c.moo = synth(0.9, moo);
    // the Holy Hand Grenade: a crack, a deep thump and a long rumble; then the choir of heaven
    c.holyboom = synth(2.6, (t, d) => noise() * 1.2 * decay(t, 0.05, 1) + sine(lerp(70, 32, t / 0.6), t) * 1.1 * decay(t, 1.2, 2.2)
      + lowNoise(0.06) * 1.3 * decay(t, d, 2.2) + (Math.random() < 0.002 * decay(t, d, 3) ? noise() * 0.8 : 0));
    c.heaven = heaven(3.2);
    // blown away by it: a falling "Aaaaah!", the rush of the flight, a wet smack on landing
    c.yell = yell(1.1);
    c.flyby = synth(0.7, (t, d) => { const s = Math.sin(Math.PI * t / d); return (lowNoise(0.25) * 0.5 + noise() * 0.12) * s * s; });
    c.squish = synth(0.4, (t, d) => sine(lerp(170, 55, t / 0.18), t) * 0.7 * decay(t, 0.25, 2) + lowNoise(0.35) * 1.1 * decay(t, d, 4)
      + noise() * 0.35 * decay(t, 0.06, 1) + noise() * 0.25 * (pulse(t, 0.07) + pulse(t, 0.13)));
    c.choir = choir(1.7);
    c.convert = notes([1046, 1318, 1568, 2093], 0.07);
    c.fanfare = fanfare();
    c.horn = synth(2.2, (t, d) => brass(lerp(110, 73.4, smooth(t / d)), t) * env(t, d, 0.15, 0.6) * 0.6);
    for (const k of Object.keys(c)) c[k] = this.toBuffer(c[k]);
  }

  toBuffer(data) {
    const b = this.ctx.createBuffer(1, data.length, Rate);
    b.copyToChannel(data, 0);
    return b;
  }
}

function load(k, d) { const v = parseFloat(localStorage.getItem('vol.' + k)); return Number.isFinite(v) ? v : d; }

const TAU = Math.PI * 2;
const sine = (f, t) => Math.sin(TAU * f * t);
const square = (f, t) => Math.sign(Math.sin(TAU * f * t)) * 0.5;
const noise = () => Math.random() * 2 - 1;
const decay = (t, d, k) => Math.exp(-k * t / d);
const pulse = (t, at) => (t >= at ? Math.exp(-(t - at) * 60) : 0);
const clamp01 = (v) => Math.max(0, Math.min(1, v));
const env = (t, d, a, r) => clamp01(t / a) * clamp01((d - t) / r);
const lerp = (a, b, t) => a + (b - a) * clamp01(t);
const smooth = (t) => { t = clamp01(t); return t * t * (3 - 2 * t); };
let lowState = 0;
const lowNoise = (k) => { lowState += (noise() - lowState) * k; return lowState * 3; };

function clop(t, at, f) {
  if (t < at) return 0;
  const u = t - at;
  return (sine(f * (1 - u * 3), u) * 0.8 + noise() * 0.3) * Math.exp(-u * 55);
}
function brass(f, t) {
  let s = 0;
  for (let h = 1; h <= 6; h++) s += sine(f * h, t) * (1 / h) * (h === 2 || h === 3 ? 1.3 : 1);
  return s * 0.5;
}
function moo(t, d) {
  const f = lerp(150, 112, t / d) * (1 + 0.02 * sine(5, t));
  let s = 0;
  for (let h = 1; h <= 8; h++) {
    const fh = f * h;
    s += sine(fh, t) * (Math.exp(-(((fh - 500) / 260) ** 2)) + 0.4) / h;
  }
  return s * 0.5 * env(t, d, 0.12, 0.3);
}
function choir(d) {
  const chord = [293.66, 369.99, 440, 587.33];
  return synth(d, (t, dur) => {
    let s = 0;
    for (let v = 0; v < chord.length; v++) {
      const f = chord[v] * (1 + 0.006 * sine(5 + v * 0.4, t + v));
      for (let h = 1; h <= 7; h++) {
        const fh = f * h;
        const ah = Math.exp(-(((fh - 800) / 380) ** 2)) + 0.6 * Math.exp(-(((fh - 1200) / 300) ** 2)) + (h === 1 ? 0.35 : 0);
        s += sine(fh, t) * ah / h;
      }
    }
    return s * 0.16 * env(t, dur, 0.35, 0.5);
  });
}
// a little paper man screaming as he flies: a voice ("a" formants) sliding down
function yell(d) {
  return synth(d, (t, dur) => {
    const f0 = lerp(620, 230, (t / dur) ** 1.3) * (1 + 0.04 * sine(7, t));
    let s = 0;
    for (let h = 1; h <= 14; h++) {
      const fh = f0 * h;
      s += sine(fh, t) * (Math.exp(-(((fh - 850) / 180) ** 2)) + 0.6 * Math.exp(-(((fh - 1250) / 220) ** 2)) + 0.25 * Math.exp(-(((fh - 2700) / 400) ** 2)) + (h === 1 ? 0.2 : 0));
    }
    return s * 0.8 * env(t, dur, 0.04, 0.35) + noise() * 0.06 * env(t, dur, 0.04, 0.35);
  });
}
// a bright major chord, swelling in like a choir, with a bell on top
function heaven(d) {
  const chord = [261.63, 329.63, 392, 523.25, 659.25];
  return synth(d, (t, dur) => {
    let s = 0;
    for (let v = 0; v < chord.length; v++) {
      const f = chord[v] * (1 + 0.005 * sine(4.6 + v * 0.5, t + v));
      for (let h = 1; h <= 6; h++) {
        const fh = f * h;
        s += sine(fh, t) * (Math.exp(-(((fh - 900) / 420) ** 2)) + (h === 1 ? 0.4 : 0)) / h;
      }
    }
    const bell = (sine(1046.5, t) + 0.5 * sine(2093, t) + 0.25 * sine(3140, t)) * decay(t, 2.2, 4);
    return s * 0.2 * env(t, dur, 0.6, 1.4) + bell * 0.3;
  });
}
function fanfare() {
  const ns = [293.66, 369.99, 440, 587.33];
  return synth(2.2, (t, dur) => {
    let s = 0;
    for (let i = 0; i < ns.length; i++) {
      const start = i * 0.18;
      if (t < start) continue;
      const len = i === ns.length - 1 ? dur - start : 0.22, u = t - start;
      if (u > len + 0.6) continue;
      s += brass(ns[i], u) * env(u, len + 0.6, 0.03, 0.5);
    }
    if (t > 0.72) s += brass(293.66, t) * 0.5 * env(t - 0.72, dur - 0.72, 0.05, 0.6);
    return s * 0.45;
  });
}

function synth(duration, f) {
  const n = Math.ceil(duration * Rate), data = new Float32Array(n);
  lowState = 0;
  for (let i = 0; i < n; i++) data[i] = f(i / Rate, duration) * 0.5;
  envelope(data);
  let max = 0;
  for (const v of data) max = Math.max(max, Math.abs(v));
  if (max > 0.95) normalize(data, 0.95);
  return data;
}
function notes(freqs, noteLen) {
  const overlap = noteLen * 0.5, total = freqs.length * noteLen + overlap * 2;
  const n = Math.ceil(total * Rate), data = new Float32Array(n);
  for (let k = 0; k < freqs.length; k++) {
    const start = Math.floor(k * noteLen * Rate), len = Math.floor((noteLen + overlap * 2) * Rate);
    for (let i = 0; i < len && start + i < n; i++) {
      const t = i / Rate;
      data[start + i] += sine(freqs[k], t) * decay(t, noteLen + overlap, 2.5) * 0.35;
    }
  }
  envelope(data);
  return data;
}
function envelope(d) {
  const f = Math.min(Rate / 200, d.length / 2);
  for (let i = 0; i < f; i++) { const a = i / f; d[i] *= a; d[d.length - 1 - i] *= a; }
}
function normalize(d, peak) {
  let max = 0;
  for (const v of d) max = Math.max(max, Math.abs(v));
  if (max <= 0) return;
  const k = peak / max;
  for (let i = 0; i < d.length; i++) d[i] *= k;
}
