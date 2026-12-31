using System;
using CCCPRacing.Race;
using Godot;

namespace CCCPRacing.UI;

/// <summary>
/// The fanfares of the full-screen endings that carry a medal: PLAN FULFILLED (gold) and the medal memo (silver, bronze). Three tiers, all synthesised here (no recordings, no borrowed tune):
/// bronze is the brass call and a soft chord, silver adds a drum hit and a little applause, gold is the call, a drum roll, three chords, bells and a crowd that cheers and fades.
/// </summary>
public partial class Hud
{
    AudioStreamPlayer _celebration;
    static readonly AudioStreamWav[] CelebrationSounds = new AudioStreamWav[3];

    /// <summary>The ending screen has come up: its fanfare plays once (a new call restarts it).</summary>
    public void Celebrate(NormPlan.Medal medal)
    {
        if (medal < NormPlan.Medal.Bronze) return;
        int tier = medal >= NormPlan.Medal.Gold ? 2 : medal == NormPlan.Medal.Silver ? 1 : 0;
        CelebrationSounds[tier] ??= MakeCelebration(tier);
        if (_celebration == null) AddChild(_celebration = new AudioStreamPlayer { VolumeDb = -4 });
        _celebration.Stop();
        _celebration.Stream = CelebrationSounds[tier];
        _celebration.Play();
    }

    /// <summary>The screen is left: the fanfare stops with it.</summary>
    public void StopCelebration() => _celebration?.Stop();

    const int CelebrationRate = 22050;

    /// <summary>A brass note: harmonics with a vibrato, a quick attack and a release.</summary>
    static void Brass(float[] buf, float start, float length, float freq, float gain, int harmonics = 7)
    {
        int from = (int)(start * CelebrationRate), count = (int)(length * CelebrationRate);
        for (int i = 0; i < count && from + i < buf.Length; i++)
        {
            float local = (float)i / CelebrationRate;
            float envelope = Math.Min(1f, local / 0.03f) * Math.Clamp((length - local) / Math.Min(0.4f, length * 0.4f), 0f, 1f);
            float swell = 0.85f + 0.15f * Math.Min(1f, local / 0.6f);
            float vibrato = 0.003f * MathF.Sin(local * MathF.Tau * 5f);
            float s = 0;
            for (int h = 1; h <= harmonics; h++) s += MathF.Sin(MathF.Tau * freq * local * h + vibrato * h) / MathF.Pow(h, 1.25f);
            buf[from + i] += s * envelope * swell * gain;
        }
    }

    /// <summary>A kettledrum: a low sine that falls a little in pitch; a roll is hits close together.</summary>
    static void Drum(float[] buf, float start, float gain, float freq = 92f)
    {
        int from = (int)(start * CelebrationRate);
        for (int i = 0; i < CelebrationRate * 0.6f && from + i < buf.Length; i++)
        {
            float t = (float)i / CelebrationRate;
            buf[from + i] += MathF.Sin(MathF.Tau * (freq + 30f * MathF.Exp(-t * 18f)) * t) * MathF.Exp(-t * 9f) * Math.Min(1f, t * 1000f) * gain;
        }
    }

    /// <summary>A bell: a few inharmonic partials with a long ring.</summary>
    static void Bell(float[] buf, float start, float freq, float gain)
    {
        int from = (int)(start * CelebrationRate);
        float[] ratios = { 1f, 2.76f, 5.4f, 8.9f }, weights = { 1f, 0.5f, 0.25f, 0.12f };
        for (int i = 0; i < CelebrationRate * 1.6f && from + i < buf.Length; i++)
        {
            float t = (float)i / CelebrationRate, s = 0;
            for (int k = 0; k < ratios.Length; k++) s += MathF.Sin(MathF.Tau * freq * ratios[k] * t) * weights[k] * MathF.Exp(-t * (2.2f + k * 1.8f));
            buf[from + i] += s * Math.Min(1f, t * 600f) * gain;
        }
    }

    /// <summary>Applause: many short noise claps at random times; the density rises to a peak and falls away.</summary>
    static void Applause(float[] buf, float start, float end, float peakAt, float perSecond, float gain, int seed)
    {
        var rng = new Random(seed);
        int clapLen = (int)(CelebrationRate * 0.012f);
        for (float t = start; t < end; t += 1f / (perSecond * 4f))
        {
            float shape = t < peakAt ? (t - start) / Math.Max(0.01f, peakAt - start) : 1f - (t - peakAt) / Math.Max(0.01f, end - peakAt);
            if (rng.NextDouble() > Math.Clamp(shape, 0f, 1f) * 0.25f) continue;      // (four tries a clap: the rate is perSecond at the peak)
            int from = (int)(t * CelebrationRate);
            float amp = (0.4f + 0.6f * (float)rng.NextDouble()) * gain * Math.Clamp(shape, 0.1f, 1f);
            float prev = 0;
            for (int i = 0; i < clapLen && from + i < buf.Length; i++)
            {
                float n = (float)rng.NextDouble() * 2f - 1f;
                float hp = n - prev; prev = n;      // (a crude high-pass: claps are bright)
                buf[from + i] += hp * amp * MathF.Exp(-i * 5f / clapLen);
            }
        }
    }

    /// <summary>For tests: the synthesised fanfare of a tier (0 bronze, 1 silver, 2 gold).</summary>
    public static AudioStreamWav MakeCelebration(int tier)
    {
        float length = tier == 2 ? 8f : tier == 1 ? 3.6f : 2.4f;
        var buf = new float[(int)(CelebrationRate * length)];
        const float C4 = 261.63f, E4 = 329.63f, G4 = 392f, A4 = 440f, B4 = 493.88f, C5 = 523.25f, D5 = 587.33f, E5 = 659.25f, F4 = 349.23f, G5 = 783.99f, C3 = 130.81f;
        // the call: an ascending three-note figure, the same in every tier (it is the family sound)
        float callGain = tier == 0 ? 0.26f : 0.32f;
        Brass(buf, 0f, 0.25f, C4, callGain); Brass(buf, 0.28f, 0.25f, E4, callGain); Brass(buf, 0.56f, 0.7f, G4, callGain);
        if (tier == 0)
        {
            // bronze: a soft chord under the held note
            foreach (float f in new[] { C4, E4, G4, C5 }) Brass(buf, 0.95f, 1.35f, f, 0.1f, 5);
        }
        else if (tier == 1)
        {
            Drum(buf, 0.95f, 0.45f);
            foreach (float f in new[] { C3, C4, E4, G4, C5 }) Brass(buf, 1.0f, 2.4f, f, 0.12f);
            Applause(buf, 1.1f, 3.5f, 1.8f, 30f, 0.22f, 11);
        }
        else
        {
            // gold: a drum roll into the first chord, three chords, bells, and a crowd
            for (float t = 1.0f; t < 1.7f; t += 0.07f) Drum(buf, t, 0.14f + (t - 1f) * 0.35f, 78f);
            foreach (float f in new[] { C3, C4, E4, G4, C5 }) Brass(buf, 1.7f, 1.6f, f, 0.13f);
            Drum(buf, 1.7f, 0.55f);
            foreach (float f in new[] { F4 / 2, F4, A4, C5, F4 * 2 }) Brass(buf, 3.2f, 1.4f, f, 0.12f);
            foreach (float f in new[] { G4 / 2, G4, B4, D5, G5 }) Brass(buf, 4.5f, 1.2f, f, 0.12f);
            foreach (float f in new[] { C3, C4, E4, G4, C5, E5, G5 }) Brass(buf, 5.6f, 2.3f, f, 0.11f, 8);
            Drum(buf, 5.6f, 0.6f, 70f); Drum(buf, 5.6f, 0.4f, 110f);
            for (int k = 0; k < 6; k++) Bell(buf, 1.75f + k * 0.18f, new[] { C5 * 2, E5 * 2, G5 * 2, C5 * 4, G5 * 2, E5 * 2 }[k], 0.11f);
            for (int k = 0; k < 4; k++) Bell(buf, 5.65f + k * 0.12f, new[] { C5 * 2, G5 * 2, C5 * 4, E5 * 4 }[k], 0.1f);
            Applause(buf, 1.9f, 7.9f, 4.6f, 50f, 0.3f, 7);
        }
        // normalise to a safe peak, then 16 bit
        float peak = 0.001f;
        foreach (float v in buf) peak = Math.Max(peak, Math.Abs(v));
        float scale = Math.Min(1f, 0.9f / peak);
        var data = new byte[buf.Length * 2];
        for (int i = 0; i < buf.Length; i++)
        {
            short value = (short)(Math.Clamp(buf[i] * scale, -0.95f, 0.95f) * short.MaxValue);
            data[2 * i] = (byte)(value & 255); data[2 * i + 1] = (byte)((value >> 8) & 255);
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = CelebrationRate, Data = data };
    }
}
