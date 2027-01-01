using System;
using Godot;

namespace CCCPRacing.Audio;

/// <summary>The driver's heart on the last norm: two thumps, lub and dub, played by the scene at its own beat (the red edge of the picture pulses with the same one).
/// A real heart is mostly under 60 Hz, which a laptop, a phone or a Steam Deck does not play at all: the thump is pressed hard so that its overtones (to some 300 Hz) carry it there.</summary>
public partial class HeartSound : Node
{
    readonly AudioStreamPlayer[] _thump = new AudioStreamPlayer[2];
    readonly AudioStreamWav[] _wav = new AudioStreamWav[2];
    public int Beats { get; private set; }

    public override void _Ready()
    {
        for (int i = 0; i < 2; i++)
        {
            _wav[i] = Make(i == 1);
            AddChild(_thump[i] = new AudioStreamPlayer { Stream = _wav[i], Bus = AudioMix.BusFor(AudioMix.Heart) });
        }
    }

    public void Thump(bool second, float db)
    {
        if (!second) Beats++;
        var p = _thump[second ? 1 : 0];
        if (p == null) return;
        p.VolumeDb = db - (second ? 3f : 0f);
        p.Play();
    }

    public void Silence() { foreach (var p in _thump) p?.Stop(); }

    public override void _ExitTree()
    {
        for (int i = 0; i < 2; i++)
        {
            if (_thump[i] != null) { _thump[i].Stop(); _thump[i].Stream = null; }
            _wav[i]?.Dispose(); _wav[i] = null;
        }
    }

    /// <summary>The samples of one thump, -1..1 (the tests measure them).</summary>
    public static float[] Samples(bool second, int rate)
    {
        float length = second ? 0.17f : 0.22f, from = second ? 135f : 115f, to = second ? 62f : 48f;
        var s = new float[(int)(length * rate)];
        double phase = 0;
        for (int i = 0; i < s.Length; i++)
        {
            float t = (float)i / rate;
            phase += (to + (from - to) * MathF.Exp(-t / 0.035f)) / rate;
            float body = MathF.Sin((float)(phase * Math.Tau)) * MathF.Exp(-t / (second ? 0.045f : 0.06f));
            s[i] = MathF.Tanh(body * 3.2f) * Math.Min(1f, t / 0.004f) * Math.Min(1f, (length - t) / 0.03f) * 0.9f;
        }
        return s;
    }

    static AudioStreamWav Make(bool second)
    {
        const int rate = 22050;
        var s = Samples(second, rate);
        var data = new byte[s.Length * 2];
        for (int i = 0; i < s.Length; i++) { short v = (short)(s[i] * short.MaxValue); data[2 * i] = (byte)(v & 255); data[2 * i + 1] = (byte)((v >> 8) & 255); }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = rate, Data = data };
    }
}
