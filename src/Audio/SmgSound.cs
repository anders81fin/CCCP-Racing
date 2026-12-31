using System;
using Godot;

namespace CCCPRacing.Audio;

/// <summary>The duty officer's submachine gun: a looping synthesized burst, one dry report per round (11 a second), on while he fires.</summary>
public partial class SmgSound : AudioStreamPlayer3D
{
    public const float Interval = 0.09f;
    static AudioStreamWav _loop;
    static int _players;
    bool _firing;
    public bool Firing { get => _firing; set { if (_firing == value) return; _firing = value; StreamPaused = !value; } }
    public override void _Ready()
    {
        _players++;
        Stream = _loop ??= MakeLoop();
        Bus = AudioMix.BusFor(AudioMix.Boom);
        UnitSize = 25; MaxDistance = 400; MaxDb = 0; VolumeDb = -4;
        Play(); StreamPaused = true;
    }
    public override void _ExitTree()
    {
        Stop(); Stream = null;
        if (--_players == 0) { _loop?.Dispose(); _loop = null; }
    }
    static AudioStreamWav MakeLoop()
    {
        const int rate = 22050;
        int per = (int)(Interval * rate), count = per * 11;
        var bytes = new byte[count * 2];
        var rng = new Random(1953); float low = 0;
        for (int i = 0; i < count; i++)
        {
            float age = i % per / (float)rate;
            float noise = (float)rng.NextDouble() * 2 - 1;
            low += (noise - low) * .22f;
            // A pistol-calibre round: a sharp crack, a short thump under it, a little room tail.
            float crack = noise * 1.2f * MathF.Exp(-age * 700f);
            float thump = MathF.Sin(age * MathF.Tau * (190f - age * 1300f)) * .8f * MathF.Exp(-age * 120f);
            float tail = low * 0.9f * MathF.Exp(-age * 38f);
            float value = MathF.Tanh((crack + thump + tail) * 1.5f) * .8f;
            short sample = (short)(Math.Clamp(value, -1, 1) * 28000);
            bytes[i * 2] = (byte)(sample & 255); bytes[i * 2 + 1] = (byte)((sample >> 8) & 255);
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = rate, Data = bytes, LoopMode = AudioStreamWav.LoopModeEnum.Forward, LoopBegin = 0, LoopEnd = count };
    }
}
