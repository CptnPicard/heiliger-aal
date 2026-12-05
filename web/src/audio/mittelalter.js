/* ==========================================================================
   MittelalterMusik – prozedurale Ritter-Musik mit Web Audio
   Kein Download, keine Audiodateien. Stücke: 'reise' und 'kampf'.
   Notation in den Stücken:  "D4:0.5"  = Note D4, eine halbe Schlagzeit
                             "D3+A3:2" = Akkord, 2 Schläge
                             "-:1"     = Pause
                             "x" / "X" = Schlag / betonter Schlag (Percussion)
   Im Spiel: Sfx (sfx.js) gibt ihr seinen AudioContext und den Musik-Bus
   (Lautstärkeregler); 'reise' läuft beim Sammeln, 'kampf' bei Angriff!
   ========================================================================== */
const HALBTON = { C: 0, D: 2, E: 4, F: 5, G: 7, A: 9, B: 11 };

function frequenz(name) {
  const m = /^([A-G])(#|b)?(-?\d)$/.exec(name);
  if (!m) throw new Error('Unbekannte Note: ' + name);
  const s = HALBTON[m[1]] + (m[2] === '#' ? 1 : m[2] === 'b' ? -1 : 0);
  const midi = 12 * (+m[3] + 1) + s;
  return 440 * Math.pow(2, (midi - 69) / 12);
}

function parse(str) {
  return str.trim().split(/\s+/).map((tok) => {
    let wackel = false;
    if (tok.endsWith('~')) { wackel = true; tok = tok.slice(0, -1); }
    const [kopf, dauer] = tok.split(':');
    const beats = dauer ? parseFloat(dauer) : 1;
    if (kopf === '-') return { beats, pause: true };
    if (kopf === 'x' || kopf === 'X') return { beats, schlag: true, akzent: kopf === 'X' };
    return { beats, freqs: kopf.split('+').map(frequenz), wackel };
  });
}

// Lauten-Arpeggio: Bass, Quinte, Oktave, Quinte, Terz, Quinte, Oktave, Quinte
const arp = ([b, q, o, t]) => `${b}:0.5 ${q}:0.5 ${o}:0.5 ${q}:0.5 ${t}:0.5 ${q}:0.5 ${o}:0.5 ${q}:0.5`;
// Treibender Bass für den Kampf
const treiben = ([b, q]) => `${b}:0.5 ${b}:0.5 ${q}:0.5 ${b}:0.5 ${b}:0.5 ${b}:0.5 ${q}:0.5 ${b}:0.5`;

const AKK = {
  Dm: ['D3', 'A3', 'D4', 'F4'], Am: ['A2', 'E3', 'A3', 'C4'],
  F: ['F2', 'C3', 'F3', 'A3'], C: ['C3', 'G3', 'C4', 'E4'],
};
const begleit = (muster, folge) => folge.map((c) => muster(AKK[c])).join(' ');

// ---------------------------------------------------------------- Stücke
export const TRACKS = {
  // Unterwegs durchs Land – mit Kokosnuss-Hufgetrappel
  reise: { tempo: 116, stimmen: [
    { inst: 'floete', vol: 0.34, noten:
      'D4:0.5 E4:0.5 F4:0.5 G4:0.5 A4:1 A4:1 ' +
      'C5:0.5 B4:0.5 A4:0.5 G4:0.5 A4:2 ' +
      'F4:0.5 G4:0.5 A4:0.5 F4:0.5 G4:1 E4:1 ' +
      'F4:0.5 E4:0.5 D4:0.5 C4:0.5 D4:2 ' +
      'A4:0.5 B4:0.5 C5:1 B4:0.5 A4:0.5 G4:1 ' +
      'A4:0.5 G4:0.5 F4:0.5 E4:0.5 F4:1 D4:1 ' +
      'C4:0.5 D4:0.5 E4:0.5 F4:0.5 G4:1 E4:1 ' +
      'D4:3 -:1' },
    { inst: 'laute', vol: 0.20, noten: begleit(arp, ['Dm', 'Am', 'F', 'Dm', 'C', 'Dm', 'C', 'Dm']) },
    { inst: 'bordun', vol: 0.07, noten: 'D3+A3:32' },
    { inst: 'kokosnuss', vol: 0.45, noten: 'x:0.75 x:0.25 x:0.75 x:0.25' },
    { inst: 'tamburin', vol: 0.12, noten: '-:0.5 x:0.5' },
  ] },

  // Kampf – schneller Galopp in D-Dorisch
  kampf: { tempo: 144, stimmen: [
    { inst: 'floete', vol: 0.34, noten:
      'D5:0.5 C5:0.5 A4:0.5 C5:0.5 D5:0.5 C5:0.5 A4:1 ' +
      'G4:0.5 A4:0.5 C5:0.5 A4:0.5 G4:0.5 F4:0.5 E4:1 ' +
      'F4:0.5 G4:0.5 A4:0.5 F4:0.5 G4:0.5 A4:0.5 C5:1 ' +
      'D5:0.5 C5:0.5 A4:0.5 G4:0.5 A4:2 ' +
      'D5:0.5 C5:0.5 A4:0.5 C5:0.5 D5:0.5 C5:0.5 A4:1 ' +
      'G4:0.5 A4:0.5 C5:0.5 A4:0.5 G4:0.5 F4:0.5 E4:1 ' +
      'F4:0.5 G4:0.5 A4:0.5 C5:0.5 B4:0.5 A4:0.5 G4:0.5 E4:0.5 ' +
      'D4:2 D4:0.5 E4:0.5 F4:0.5 E4:0.5' },
    { inst: 'laute', vol: 0.28, noten: begleit(treiben, ['Dm', 'C', 'F', 'Am', 'Dm', 'C', 'C', 'Dm']) },
    { inst: 'bordun', vol: 0.06, noten: 'D3+A3:32' },
    { inst: 'kokosnuss', vol: 0.38, noten: 'x:0.5 x:0.25 x:0.25' },
    { inst: 'trommel', vol: 0.50, noten: 'X:0.5 x:0.5 x:0.5 x:0.5 X:0.5 x:0.25 x:0.25 x:0.5 x:0.5' },
    { inst: 'tamburin', vol: 0.16, noten: '-:0.5 x:0.5' },
  ] },
};

// ---------------------------------------------------------------- Engine
export class MittelalterMusik {
  // ctx: AudioContext; ziel: wohin die Musik geht (der Musik-Bus des Spiels).
  // Ohne beides baut sie sich ihren eigenen Kontext (z.B. für test/music.html).
  constructor(ctx = null, ziel = null) {
    this.ctx = ctx;
    this.ziel = ziel;
    this.aktiv = null;
    this.volume = 0.7;
    this._kokosWechsel = false;
    this._bereit = false;
  }

  get aktuell() { return this.aktiv ? this.aktiv.name : null; }

  _init() {
    if (this._bereit) {
      if (this.ctx.state === 'suspended') this.ctx.resume();
      return;
    }
    this._bereit = true;
    if (!this.ctx) { const AC = window.AudioContext || window.webkitAudioContext; this.ctx = new AC(); }
    const c = this.ctx;

    this.master = c.createGain();
    this.master.gain.value = this.ziel ? 1 : this.volume;
    const komp = c.createDynamicsCompressor();
    komp.threshold.value = -14; komp.ratio.value = 4;
    this.master.connect(komp); komp.connect(this.ziel || c.destination);

    // Burghallen-Nachhall
    this.hall = c.createConvolver();
    this.hall.buffer = this._impuls(2.4, 2.6);
    const hallPegel = c.createGain(); hallPegel.gain.value = 0.3;
    this.hall.connect(hallPegel); hallPegel.connect(this.master);

    this.bus = c.createGain();
    this.bus.connect(this.master);
    this.bus.connect(this.hall);

    // Weißes Rauschen für Trommeln & Atem
    const n = c.sampleRate;
    this.rauschen = c.createBuffer(1, n, c.sampleRate);
    const d = this.rauschen.getChannelData(0);
    for (let i = 0; i < n; i++) d[i] = Math.random() * 2 - 1;

    this._timer = setInterval(() => this._tick(), 40);
  }

  _impuls(sek, abfall) {
    const c = this.ctx, n = Math.floor(c.sampleRate * sek);
    const b = c.createBuffer(2, n, c.sampleRate);
    for (let k = 0; k < 2; k++) {
      const d = b.getChannelData(k);
      for (let i = 0; i < n; i++) d[i] = (Math.random() * 2 - 1) * Math.pow(1 - i / n, abfall);
    }
    return b;
  }

  // -------- Öffentliche Befehle --------
  spiele(name) {
    if (!TRACKS[name]) throw new Error('Unbekanntes Stück: ' + name);
    this._init();
    if (this.aktuell === name) return;
    this.stopp(0.6);
    const t = this.ctx.currentTime;
    const g = this.ctx.createGain();
    g.gain.setValueAtTime(0, t);
    g.gain.linearRampToValueAtTime(1, t + 0.4);
    g.connect(this.bus);
    this.aktiv = this._vorbereiten(name, TRACKS[name], g, t + 0.12);
  }

  stopp(ausblenden = 0.8) {
    if (!this.aktiv) return;
    const a = this.aktiv; this.aktiv = null;
    const t = this.ctx.currentTime;
    a.gain.gain.cancelScheduledValues(t);
    a.gain.gain.setValueAtTime(a.gain.gain.value, t);
    a.gain.gain.linearRampToValueAtTime(0, t + ausblenden);
    setTimeout(() => a.gain.disconnect(), (ausblenden + 3) * 1000);
  }

  lautstaerke(v) {
    this.volume = Math.max(0, Math.min(1, v));
    if (this.ctx && this.master) this.master.gain.setTargetAtTime(this.volume, this.ctx.currentTime, 0.05);
  }

  // -------- Ablaufplanung --------
  _vorbereiten(name, track, gain, start) {
    return {
      name, gain, spb: 60 / track.tempo,
      stimmen: track.stimmen.map((s) => ({ ...s, events: parse(s.noten), idx: 0, zeit: start })),
    };
  }

  _tick() {
    const a = this.aktiv;
    if (!a) return;
    const jetzt = this.ctx.currentTime, horizont = jetzt + 0.25;
    for (const s of a.stimmen) {
      // war der Tab im Hintergrund (Timer gedrosselt): nicht alles Verpasste auf einmal nachspielen
      if (s.zeit < jetzt - 0.5) s.zeit = jetzt;
      while (s.zeit < horizont) {
        const ev = s.events[s.idx];
        this._ereignis(s, ev, s.zeit, a.spb, a.gain);
        s.zeit += ev.beats * a.spb;
        s.idx = (s.idx + 1) % s.events.length;
      }
    }
  }

  _ereignis(stimme, ev, t, spb, out) {
    if (ev.pause) return;
    const inst = this['_' + stimme.inst];
    const vel = stimme.vol * (ev.akzent ? 1.3 : 1) * (0.9 + Math.random() * 0.2);
    const tt = t + Math.random() * 0.006; // etwas menschliche Ungenauigkeit
    if (ev.schlag) { inst.call(this, tt, 0, 0, vel, out, ev); return; }
    const dauer = ev.beats * spb * (stimme.legato ?? 0.92);
    const v = vel / Math.sqrt(ev.freqs.length);
    ev.freqs.forEach((f, i) => {
      const strum = stimme.inst === 'laute' ? i * 0.014 : 0; // Akkorde „gezupft“
      inst.call(this, tt + strum, dauer, f, v, out, ev);
    });
  }

  // -------- Bausteine --------
  _osc(typ, f, t) {
    const o = this.ctx.createOscillator();
    o.type = typ; o.frequency.setValueAtTime(f, t);
    return o;
  }
  _huelle(t, attack, halten, release, vel) {
    const g = this.ctx.createGain(), h = Math.max(attack, halten);
    g.gain.setValueAtTime(0.0001, t);
    g.gain.linearRampToValueAtTime(vel, t + attack);
    g.gain.setValueAtTime(vel, t + h);
    g.gain.exponentialRampToValueAtTime(0.0001, t + h + release);
    return g;
  }
  _vibrato(oszis, f, t, rate, tiefe, verz = 0.12) {
    const lfo = this.ctx.createOscillator(); lfo.frequency.value = rate;
    const lg = this.ctx.createGain();
    lg.gain.setValueAtTime(0, t);
    lg.gain.linearRampToValueAtTime(f * tiefe, t + verz + 0.2);
    lfo.connect(lg);
    oszis.forEach((o) => lg.connect(o.frequency));
    return lfo;
  }
  _filter(typ, f, q) {
    const b = this.ctx.createBiquadFilter();
    b.type = typ; b.frequency.value = f; b.Q.value = q;
    return b;
  }
  _starte(knoten, t, ende) { knoten.forEach((k) => { k.start(t); k.stop(ende); }); }

  // -------- Instrumente --------
  _laute(t, d, f, vel, out) {
    const c = this.ctx, ende = t + Math.min(d * 1.8, 2.2) + 0.1;
    const o1 = this._osc('triangle', f, t), o2 = this._osc('sawtooth', f * 1.003, t);
    const lp = c.createBiquadFilter(); lp.type = 'lowpass'; lp.Q.value = 1;
    lp.frequency.setValueAtTime(Math.min(f * 8, 6000), t);
    lp.frequency.exponentialRampToValueAtTime(Math.max(f * 1.5, 300), t + 0.4);
    const g = c.createGain();
    g.gain.setValueAtTime(0.0001, t);
    g.gain.linearRampToValueAtTime(vel, t + 0.004);
    g.gain.exponentialRampToValueAtTime(0.0001, ende);
    const m = c.createGain(); m.gain.value = 0.45;
    o1.connect(lp); o2.connect(m); m.connect(lp); lp.connect(g); g.connect(out);
    this._starte([o1, o2], t, ende + 0.05);
  }

  _floete(t, d, f, vel, out) {
    const c = this.ctx;
    const o = this._osc('sine', f, t), o2 = this._osc('triangle', f * 2, t);
    const lfo = this._vibrato([o, o2], f, t, 5.2, 0.008);
    const g = this._huelle(t, 0.05, d, 0.09, vel);
    const m = c.createGain(); m.gain.value = 0.12;
    o.connect(g); o2.connect(m); m.connect(g); g.connect(out);
    // Atemgeräusch beim Anblasen
    const n = c.createBufferSource(); n.buffer = this.rauschen;
    const bp = this._filter('bandpass', Math.min(f * 2, 8000), 2);
    const ng = this._huelle(t, 0.02, 0.04, 0.08, vel * 0.18);
    n.connect(bp); bp.connect(ng); ng.connect(out);
    this._starte([o, o2, lfo], t, t + d + 0.25);
    n.start(t, Math.random() * 0.5); n.stop(t + 0.2);
  }

  _bordun(t, d, f, vel, out) {
    const o = this._osc('sawtooth', f, t), o2 = this._osc('sawtooth', f * 1.002, t);
    const lp = this._filter('lowpass', 650, 1);
    const g = this._huelle(t, 0.4, d, 0.5, vel);
    o.connect(lp); o2.connect(lp); lp.connect(g); g.connect(out);
    this._starte([o, o2], t, t + d + 0.6);
  }

  _trommel(t, d, f, vel, out) {
    const c = this.ctx;
    const o = this._osc('sine', 150, t);
    o.frequency.exponentialRampToValueAtTime(55, t + 0.18);
    const g = this._huelle(t, 0.003, 0.01, 0.25, vel);
    o.connect(g); g.connect(out);
    const n = c.createBufferSource(); n.buffer = this.rauschen;
    const lp = this._filter('lowpass', 900, 1);
    const ng = this._huelle(t, 0.002, 0.005, 0.08, vel * 0.5);
    n.connect(lp); lp.connect(ng); ng.connect(out);
    o.start(t); o.stop(t + 0.35);
    n.start(t, Math.random() * 0.5); n.stop(t + 0.12);
  }

  _tamburin(t, d, f, vel, out) {
    const n = this.ctx.createBufferSource(); n.buffer = this.rauschen;
    const hp = this._filter('highpass', 6500, 0.7);
    const bp = this._filter('peaking', 9500, 3); bp.gain.value = 8;
    const g = this._huelle(t, 0.002, 0.01, 0.13, vel * 0.45);
    n.connect(hp); hp.connect(bp); bp.connect(g); g.connect(out);
    n.start(t, Math.random() * 0.5); n.stop(t + 0.2);
  }

  _kokosnuss(t, d, f, vel, out) {
    const c = this.ctx;
    this._kokosWechsel = !this._kokosWechsel;
    const ton = (this._kokosWechsel ? 820 : 620) * (0.97 + Math.random() * 0.06);
    const o = this._osc('sine', ton, t);
    o.frequency.exponentialRampToValueAtTime(ton * 0.82, t + 0.05);
    const g = this._huelle(t, 0.001, 0.004, 0.07, vel);
    o.connect(g); g.connect(out);
    const n = c.createBufferSource(); n.buffer = this.rauschen;
    const bp = this._filter('bandpass', 2200, 3);
    const ng = this._huelle(t, 0.001, 0.002, 0.025, vel * 0.7);
    n.connect(bp); bp.connect(ng); ng.connect(out);
    o.start(t); o.stop(t + 0.12);
    n.start(t, Math.random() * 0.5); n.stop(t + 0.05);
  }
}
