using System.Collections.Generic;
using UnityEngine;

// Everything you hear is synthesized here at startup (no audio files):
// a medieval tune in D Dorian (flute, lute, drone, frame drum, jingles) and all
// sound effects. Volumes multiply through MusicGain / SfxGain (pause sliders).
// An AudioMixer is the planned upgrade (mixer authoring needs the Editor UI).
public class Sfx : MonoBehaviour
{
    public static Sfx Instance { get; private set; }
    public static float MusicGain = 0.7f;
    public static float SfxGain = 0.9f;

    [Tooltip("World sounds fade out over this distance from the camera's focus.")]
    public float hearingRange = 42f;
    public float musicVolume = 0.42f;

    const int Rate = 44100;
    static System.Random rng = new System.Random(1);
    readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
    readonly List<AudioSource> voices = new List<AudioSource>();
    AudioSource music;
    int nextVoice;

    void Awake()
    {
        Instance = this;
        // UI / generic
        clips["blip"]     = Synth(0.09f, (t, d) => Sine(Mathf.Lerp(880, 1320, t / d), t) * Decay(t, d, 3f));
        clips["click"]    = Synth(0.03f, (t, d) => Noise() * 0.5f * Decay(t, d, 4f));
        clips["deny"]     = Synth(0.18f, (t, d) => Square(140, t) * 0.3f * Decay(t, d, 2f));
        clips["build"]    = Synth(0.45f, (t, d) => (Sine(Mathf.Lerp(200, 90, t / d), t) * 0.8f + Noise() * 0.3f * Decay(t, d, 8f)) * Decay(t, d, 3f));
        clips["whiz"]     = Synth(0.32f, (t, d) => { float f = Mathf.Lerp(2600, 900, t / d); return (Sine(f, t) * 0.25f + Noise() * 0.35f) * Mathf.Sin(Mathf.PI * t / d) * Mathf.Sin(Mathf.PI * t / d); });
        clips["shoot"]    = Synth(0.12f, (t, d) => Square(Mathf.Lerp(900, 500, t / d), t) * 0.3f * Decay(t, d, 5f));
        clips["hit"]      = Synth(0.08f, (t, d) => Noise() * 0.5f * Decay(t, d, 6f));
        clips["pop"]      = Synth(0.16f, (t, d) => Sine(Mathf.Lerp(420, 160, t / d), t) * Decay(t, d, 4f));
        // combat
        clips["clank"]    = Synth(0.3f, (t, d) => (Sine(1250, t) * 0.5f + Sine(2380, t) * 0.35f + Sine(3620, t) * 0.25f + Sine(5100, t) * 0.15f) * Decay(t, d, 7f) + Noise() * 0.4f * Decay(t, 0.02f, 1f));
        clips["bite"]     = Synth(0.16f, (t, d) => Noise() * (Pulse(t, 0f) + Pulse(t, 0.05f) + Pulse(t, 0.1f)) * 0.7f);
        clips["clop"]     = Synth(0.22f, (t, d) => Clop(t, 0f, 720f) + Clop(t, 0.1f, 610f));
        clips["thunk"]    = Synth(0.3f, (t, d) => (Sine(Mathf.Lerp(170, 90, t / d), t) + Noise() * 0.25f) * Decay(t, d, 4f));
        clips["thud"]     = Synth(0.45f, (t, d) => (Sine(58, t) * 0.8f + LowNoise(0.08f) * 0.8f) * Decay(t, d, 3f));
        clips["boom"]     = Synth(1.2f, (t, d) => (Sine(48, t) * 0.7f * Decay(t, d, 3f) + LowNoise(0.12f) * 1.1f * Decay(t, d, 2.5f) + Noise() * 0.6f * Decay(t, 0.06f, 1f)));
        clips["stonehit"] = Synth(0.15f, (t, d) => (Sine(220, t) * 0.5f + Noise() * 0.4f) * Decay(t, d, 5f));
        clips["collapse"] = Synth(1.6f, (t, d) => (LowNoise(0.05f) * 1.2f + (rng.NextDouble() < 0.0015 ? 1f : 0f)) * Decay(t, d, 2f));
        clips["moo"]      = Synth(0.9f, (t, d) => Moo(t, d));
        clips["choir"]    = Choir(1.7f);
        clips["convert"]  = Notes(new[] { 1046f, 1318f, 1568f, 2093f }, 0.07f, square: false);
        // moments
        clips["fanfare"]  = Fanfare();
        clips["horn"]     = Synth(2.2f, (t, d) => Brass(Mathf.Lerp(110f, 73.4f, Mathf.SmoothStep(0, 1, t / d)), t) * Env(t, d, 0.15f, 0.6f) * 0.6f);
        clips["music"]    = Music();

        for (int i = 0; i < 14; i++)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            voices.Add(s);
        }
        music = gameObject.AddComponent<AudioSource>();
        music.clip = clips["music"];
        music.loop = true;
        music.volume = musicVolume * MusicGain;
        music.Play();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        if (music) music.volume = musicVolume * MusicGain;
    }

    public static void Play(string name, float volume = 1f, float pitchJitter = 0.08f)
    {
        if (Instance == null || !Instance.clips.TryGetValue(name, out var clip)) return;
        var v = Instance.voices[Instance.nextVoice];
        Instance.nextVoice = (Instance.nextVoice + 1) % Instance.voices.Count;
        v.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
        v.volume = volume * SfxGain;
        v.clip = clip;
        v.Play();
    }

    // A world sound: quieter the farther it is from what the camera looks at.
    public static void PlayAt(string name, Vector3 pos, float volume = 1f, float pitchJitter = 0.08f)
    {
        if (Instance == null) return;
        var cam = Camera.main;
        float atten = 1f;
        if (cam != null)
        {
            Vector3 focus = cam.transform.position;
            if (Mathf.Abs(cam.transform.forward.y) > 0.01f)
                focus += cam.transform.forward * (-cam.transform.position.y / cam.transform.forward.y);
            float d = (pos - focus).Flat().magnitude;
            atten = Mathf.Clamp01(1f - d / Instance.hearingRange);
        }
        if (atten <= 0.02f) return;
        Play(name, volume * atten, pitchJitter);
    }

    // ---------------------------------------------------------------- synthesis
    static float Sine(float f, float t) => Mathf.Sin(2f * Mathf.PI * f * t);
    static float Square(float f, float t) => Mathf.Sign(Mathf.Sin(2f * Mathf.PI * f * t)) * 0.5f;
    static float Noise() => (float)(rng.NextDouble() * 2.0 - 1.0);
    static float Decay(float t, float d, float k) => Mathf.Exp(-k * t / d);
    static float Pulse(float t, float at) => t >= at ? Mathf.Exp(-(t - at) * 60f) : 0f;
    static float Env(float t, float d, float attack, float release) => Mathf.Clamp01(t / attack) * Mathf.Clamp01((d - t) / release);

    static float lowState;
    static float LowNoise(float k)
    {
        lowState += (Noise() - lowState) * k;
        return lowState * 3f;
    }

    static float Clop(float t, float at, float f)
    {
        if (t < at) return 0f;
        float u = t - at;
        return (Sine(f * (1f - u * 3f), u) * 0.8f + Noise() * 0.3f) * Mathf.Exp(-u * 55f);
    }

    static float Brass(float f, float t)
    {
        float s = 0f;
        for (int h = 1; h <= 6; h++) s += Sine(f * h, t) * (1f / h) * (h == 2 || h == 3 ? 1.3f : 1f);
        return s * 0.5f;
    }

    static float Moo(float t, float d)
    {
        float f = Mathf.Lerp(150f, 112f, t / d) * (1f + 0.02f * Sine(5f, t));
        float s = 0f;
        for (int h = 1; h <= 8; h++)
        {
            float fh = f * h;
            float formant = Mathf.Exp(-Mathf.Pow((fh - 500f) / 260f, 2f)) + 0.4f;
            s += Sine(fh, t) * formant / h;
        }
        return s * 0.5f * Env(t, d, 0.12f, 0.3f);
    }

    static AudioClip Choir(float d)
    {
        float[] chord = { 293.66f, 369.99f, 440f, 587.33f };
        return Synth(d, (t, dur) =>
        {
            float s = 0f;
            for (int v = 0; v < chord.Length; v++)
            {
                float f = chord[v] * (1f + 0.006f * Sine(5f + v * 0.4f, t + v));
                for (int h = 1; h <= 7; h++)
                {
                    float fh = f * h;
                    float ah = Mathf.Exp(-Mathf.Pow((fh - 800f) / 380f, 2f)) + 0.6f * Mathf.Exp(-Mathf.Pow((fh - 1200f) / 300f, 2f)) + (h == 1 ? 0.35f : 0f);
                    s += Sine(fh, t) * ah / h;
                }
            }
            return s * 0.16f * Env(t, dur, 0.35f, 0.5f);
        });
    }

    static AudioClip Fanfare()
    {
        float[] notes = { 293.66f, 369.99f, 440f, 587.33f };
        float d = 2.2f;
        return Synth(d, (t, dur) =>
        {
            float s = 0f;
            for (int i = 0; i < notes.Length; i++)
            {
                float start = i * 0.18f;
                if (t < start) continue;
                float len = i == notes.Length - 1 ? dur - start : 0.22f;
                float u = t - start;
                if (u > len + 0.6f) continue;
                s += Brass(notes[i], u) * Env(u, len + 0.6f, 0.03f, 0.5f);
            }
            s += Brass(293.66f, t) * 0.5f * Env(t - 0.72f, dur - 0.72f, 0.05f, 0.6f) * (t > 0.72f ? 1f : 0f);
            return s * 0.45f;
        });
    }

    // D Dorian tune: flute melody, lute arpeggios (Karplus-Strong), drone, frame drum, jingles.
    static AudioClip Music()
    {
        const float bpm = 96f, beat = 60f / bpm;
        const float length = 16f * beat; // 10 s loop
        int n = Mathf.CeilToInt(length * Rate);
        var data = new float[n];

        // drone D2 + A2 with a few harmonics, frequencies chosen to loop seamlessly
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float dr = 0f;
            for (int h = 1; h <= 4; h++) dr += (Sine(73.4f * h, t) + 0.6f * Sine(110f * h, t)) / (h * h);
            data[i] += dr * 0.05f;
        }

        // flute melody (note, beats)
        (float f, float b)[] melody =
        {
            (440f, 1), (392f, .5f), (349.23f, .5f), (329.63f, 1), (293.66f, 1),
            (349.23f, 1), (392f, .5f), (440f, .5f), (493.88f, 1), (440f, 1),
            (523.25f, 1), (493.88f, .5f), (440f, .5f), (392f, 1), (329.63f, 1),
            (349.23f, .5f), (329.63f, .5f), (293.66f, 1), (293.66f, 2),
        };
        float at = 0f;
        foreach (var (f, b) in melody)
        {
            float dur = b * beat;
            int s0 = Mathf.FloorToInt(at * Rate), len = Mathf.FloorToInt(dur * Rate);
            for (int i = 0; i < len && s0 + i < n; i++)
            {
                float t = i / (float)Rate;
                float vib = 1f + 0.008f * Sine(5.2f, t) * Mathf.Clamp01(t / 0.15f);
                float tone = Sine(f * vib, t) + 0.18f * Sine(2f * f * vib, t) + 0.04f * Noise();
                data[s0 + i] += tone * Env(t, dur, 0.04f, 0.08f) * 0.16f;
            }
            at += dur;
        }

        // lute: plucked arpeggio, eighth notes
        float[][] chords =
        {
            new[] { 146.83f, 220f, 293.66f, 349.23f },
            new[] { 146.83f, 220f, 293.66f, 349.23f },
            new[] { 130.81f, 196f, 261.63f, 329.63f },
            new[] { 146.83f, 220f, 293.66f, 349.23f },
        };
        for (int bar = 0; bar < 4; bar++)
            for (int e = 0; e < 8; e++)
            {
                float f = chords[bar][e % 4];
                int s0 = Mathf.FloorToInt((bar * 4 + e * 0.5f) * beat * Rate);
                Pluck(data, s0, f, 0.9f, 0.11f);
            }

        // frame drum on 1 and 3, jingles on the offbeats of 2 and 4
        for (int b = 0; b < 16; b++)
        {
            int s0 = Mathf.FloorToInt(b * beat * Rate);
            if (b % 2 == 0)
                for (int i = 0; i < Rate / 3 && s0 + i < n; i++)
                {
                    float t = i / (float)Rate;
                    data[s0 + i] += (Sine(Mathf.Lerp(95f, 60f, t * 3f), t) + Noise() * 0.15f) * Mathf.Exp(-t * 14f) * 0.22f;
                }
            else
            {
                int j0 = s0 + Mathf.FloorToInt(0.5f * beat * Rate);
                float prev = 0f;
                for (int i = 0; i < Rate / 8 && j0 + i < n; i++)
                {
                    float t = i / (float)Rate;
                    float w = Noise();
                    float hp = w - prev; // crude high-pass
                    prev = w;
                    data[j0 + i] += hp * (Mathf.Exp(-t * 30f) + 0.5f * Mathf.Exp(-Mathf.Abs(t - 0.04f) * 60f)) * 0.05f;
                }
            }
        }

        Normalize(data, 0.8f);
        var c = AudioClip.Create("music", n, 1, Rate, false);
        c.SetData(data, 0);
        return c;
    }

    static void Pluck(float[] data, int start, float f, float decaySeconds, float gain)
    {
        int period = Mathf.Max(2, Mathf.RoundToInt(Rate / f));
        var buf = new float[period];
        for (int i = 0; i < period; i++) buf[i] = Noise();
        int len = Mathf.FloorToInt(decaySeconds * Rate);
        int idx = 0;
        for (int i = 0; i < len; i++)
        {
            int p = (start + i) % data.Length; // wraps into the loop's start: seamless
            float cur = buf[idx];
            int next = (idx + 1) % period;
            buf[idx] = 0.497f * (cur + buf[next]);
            idx = next;
            data[p] += cur * gain * Mathf.Exp(-i / (float)len * 3f);
        }
    }

    static void Normalize(float[] d, float peak)
    {
        float max = 0f;
        foreach (var v in d) max = Mathf.Max(max, Mathf.Abs(v));
        if (max <= 0f) return;
        float k = peak / max;
        for (int i = 0; i < d.Length; i++) d[i] *= k;
    }

    static AudioClip Synth(float duration, System.Func<float, float, float> f)
    {
        int n = Mathf.CeilToInt(duration * Rate);
        var data = new float[n];
        lowState = 0f;
        for (int i = 0; i < n; i++) data[i] = f(i / (float)Rate, duration) * 0.5f;
        Envelope(data);
        float max = 0f;
        foreach (var v in data) max = Mathf.Max(max, Mathf.Abs(v));
        if (max > 0.95f) Normalize(data, 0.95f);
        var c = AudioClip.Create("sfx", n, 1, Rate, false);
        c.SetData(data, 0);
        return c;
    }

    static AudioClip Notes(float[] freqs, float noteLen, bool square)
    {
        float overlap = noteLen * 0.5f;
        float total = freqs.Length * noteLen + overlap * 2f;
        int n = Mathf.CeilToInt(total * Rate);
        var data = new float[n];
        for (int k = 0; k < freqs.Length; k++)
        {
            int start = Mathf.FloorToInt(k * noteLen * Rate);
            int len = Mathf.FloorToInt((noteLen + overlap * 2f) * Rate);
            for (int i = 0; i < len && start + i < n; i++)
            {
                float t = i / (float)Rate;
                float s = square ? Square(freqs[k], t) * 0.6f : Sine(freqs[k], t);
                data[start + i] += s * Decay(t, noteLen + overlap, 2.5f) * 0.35f;
            }
        }
        Envelope(data);
        var c = AudioClip.Create("notes", n, 1, Rate, false);
        c.SetData(data, 0);
        return c;
    }

    // 5 ms fade in/out so edges never click.
    static void Envelope(float[] d)
    {
        int f = Mathf.Min(Rate / 200, d.Length / 2);
        for (int i = 0; i < f; i++)
        {
            float a = i / (float)f;
            d[i] *= a;
            d[d.Length - 1 - i] *= a;
        }
    }
}
