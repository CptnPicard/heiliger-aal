using System.Collections.Generic;
using UnityEngine;

// Synthesized placeholder audio (no asset files) plus a static gain layer.
// Music/SFX volumes multiply through MusicGain / SfxGain, which the pause menu's
// sliders set. An AudioMixer is the planned upgrade (mixer authoring needs the Editor UI).
public class Sfx : MonoBehaviour
{
    public static Sfx Instance { get; private set; }
    public static float MusicGain = 0.8f;
    public static float SfxGain = 0.9f;

    const int Rate = 44100;
    readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
    readonly List<AudioSource> voices = new List<AudioSource>();
    AudioSource ambient;
    int nextVoice;

    public AudioSource AmbientSource => ambient;

    void Awake()
    {
        Instance = this;
        clips["blip"]   = Synth(0.09f, (t, d) => Sine(Mathf.Lerp(880, 1320, t / d), t) * Decay(t, d, 3f));
        clips["build"]  = Synth(0.28f, (t, d) => (Sine(Mathf.Lerp(220, 110, t / d), t) * 0.8f + Noise() * 0.25f) * Decay(t, d, 4f));
        clips["shoot"]  = Synth(0.12f, (t, d) => Square(Mathf.Lerp(900, 500, t / d), t) * 0.35f * Decay(t, d, 5f));
        clips["hit"]    = Synth(0.08f, (t, d) => Noise() * 0.6f * Decay(t, d, 6f));
        clips["pop"]    = Synth(0.16f, (t, d) => Sine(Mathf.Lerp(420, 160, t / d), t) * Decay(t, d, 4f));
        clips["click"]  = Synth(0.02f, (t, d) => Noise() * 0.5f);
        clips["deny"]   = Synth(0.18f, (t, d) => Square(140, t) * 0.3f * Decay(t, d, 2f));
        clips["wave"]   = Notes(new[] { 392f, 330f, 262f }, 0.13f, square: true);   // descending warning
        clips["win"]    = Notes(new[] { 523f, 659f, 784f, 1046f }, 0.14f, square: false);
        clips["lose"]   = Notes(new[] { 392f, 349f, 311f, 262f }, 0.2f, square: true);
        clips["basehit"]= Synth(0.25f, (t, d) => (Sine(70, t) + Noise() * 0.3f) * Decay(t, d, 3f));
        clips["ambient"]= Ambient(6f);

        for (int i = 0; i < 10; i++)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            voices.Add(s);
        }
        ambient = gameObject.AddComponent<AudioSource>();
        ambient.clip = clips["ambient"];
        ambient.loop = true;
        ambient.volume = 0.35f * MusicGain;
        ambient.Play();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        if (ambient) ambient.volume = 0.35f * MusicGain;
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

    // ---- synthesis helpers ----
    static float Sine(float f, float t) => Mathf.Sin(2f * Mathf.PI * f * t);
    static float Square(float f, float t) => Mathf.Sign(Mathf.Sin(2f * Mathf.PI * f * t)) * 0.5f;
    static float Noise() => Random.value * 2f - 1f;
    static float Decay(float t, float d, float k) => Mathf.Exp(-k * t / d);

    static AudioClip Synth(float duration, System.Func<float, float, float> f)
    {
        int n = Mathf.CeilToInt(duration * Rate);
        var data = new float[n];
        for (int i = 0; i < n; i++) data[i] = f(i / (float)Rate, duration) * 0.5f;
        Envelope(data);
        var c = AudioClip.Create("sfx", n, 1, Rate, false);
        c.SetData(data, 0);
        return c;
    }

    static AudioClip Notes(float[] freqs, float noteLen, bool square)
    {
        float overlap = noteLen * 0.25f;
        float total = freqs.Length * noteLen + overlap;
        int n = Mathf.CeilToInt(total * Rate);
        var data = new float[n];
        for (int k = 0; k < freqs.Length; k++)
        {
            int start = Mathf.FloorToInt(k * noteLen * Rate);
            int len = Mathf.FloorToInt((noteLen + overlap) * Rate);
            for (int i = 0; i < len && start + i < n; i++)
            {
                float t = i / (float)Rate;
                float s = square ? Square(freqs[k], t) * 0.6f : Sine(freqs[k], t);
                data[start + i] += s * Decay(t, noteLen + overlap, 2.5f) * 0.4f;
            }
        }
        Envelope(data);
        var c = AudioClip.Create("sting", n, 1, Rate, false);
        c.SetData(data, 0);
        return c;
    }

    // Low-passed brown noise "outdoor bed" with a slow wind swell.
    static AudioClip Ambient(float seconds)
    {
        int n = Mathf.CeilToInt(seconds * Rate);
        var data = new float[n];
        float brown = 0f, lp = 0f;
        for (int i = 0; i < n; i++)
        {
            brown = Mathf.Clamp(brown + Noise() * 0.02f, -1f, 1f);
            lp += (brown - lp) * 0.05f;
            float t = i / (float)Rate;
            float swell = 0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * t / seconds);
            data[i] = lp * swell * 0.8f;
        }
        // crossfade the loop seam
        int fade = Rate / 4;
        for (int i = 0; i < fade; i++)
        {
            float a = i / (float)fade;
            data[i] = data[i] * a + data[n - fade + i] * (1f - a);
        }
        var c = AudioClip.Create("ambient", n - fade, 1, Rate, false);
        var trimmed = new float[n - fade];
        System.Array.Copy(data, trimmed, n - fade);
        c.SetData(trimmed, 0);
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
