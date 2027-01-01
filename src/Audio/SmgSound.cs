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
    float _tail;
    /// <summary>On: the burst starts on a round. Off: the last round still rings out. (It used to play all the time from the track's load: a player paused before it has begun starts anyway.)</summary>
    public bool Firing
    {
        get => _firing;
        set
        {
            if (_firing == value) return;
            _firing = value;
            if (!IsInsideTree()) return;
            if (value) { _tail = 0; Play(); } else _tail = Interval * 0.95f;
        }
    }
    public override void _Process(double delta)
    {
        if (_tail > 0 && (_tail -= (float)delta) <= 0) Stop();
    }
    public override void _Ready()
    {
        _players++;
        Stream = _loop ??= MakeLoop();
        Bus = AudioMix.BusFor(AudioMix.Boom);
        UnitSize = 30; MaxDistance = 400; MaxDb = 6; VolumeDb = 5;      // (over the car's own engine and the Kozlik's: it was 10 dB under them, owner 2027-01-01)
        if (_firing) Play();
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
            float thump = MathF.Sin(age * MathF.Tau * (190f - age * 1300f)) * 1.3f * MathF.Exp(-age * 60f);
            float tail = low * 1.6f * MathF.Exp(-age * 26f);
            float value = MathF.Tanh((crack + thump + tail) * 1.5f) * .8f;
            short sample = (short)(Math.Clamp(value, -1, 1) * 28000);
            bytes[i * 2] = (byte)(sample & 255); bytes[i * 2 + 1] = (byte)((sample >> 8) & 255);
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = rate, Data = bytes, LoopMode = AudioStreamWav.LoopModeEnum.Forward, LoopBegin = 0, LoopEnd = count };
    }
}

/// <summary>A round of the bear's gun strikes the car: a hard knock on thin steel with a short ring, or a crack of glass. One shared sample per kind, a little different each time.</summary>
public partial class BulletHitSound : AudioStreamPlayer3D
{
    static AudioStreamWav _tin, _glassHit;
    static int _players;
    public bool Glass;
    public override void _Ready()
    {
        _players++;
        Stream = Glass ? _glassHit ??= Make(true) : _tin ??= Make(false);
        Bus = AudioMix.BusFor(AudioMix.Boom);
        UnitSize = 20; MaxDistance = 150; MaxDb = 6; VolumeDb = 5;
        PitchScale = 0.85f + 0.3f * GD.Randf();
        Finished += QueueFree;
        Play();
    }
    public override void _ExitTree()
    {
        Stop(); Stream = null;
        if (--_players == 0) { _tin?.Dispose(); _glassHit?.Dispose(); _tin = _glassHit = null; }
    }
    static AudioStreamWav Make(bool glass)
    {
        const int rate = 22050;
        int count = (int)(rate * (glass ? 0.35f : 0.28f));
        var bytes = new byte[count * 2];
        var rng = new Random(glass ? 1954 : 1955);
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)rate, n = (float)rng.NextDouble() * 2 - 1, v;
            float Ring(float hz, float decay) => MathF.Sin(MathF.Tau * hz * t) * MathF.Exp(-t * decay);
            if (glass) v = n * 1.3f * MathF.Exp(-t * 160f) + n * 0.35f * MathF.Exp(-t * 16f) + 0.35f * Ring(4300f, 30f) + 0.3f * Ring(6100f, 24f);
            else v = n * 1.2f * MathF.Exp(-t * 420f) + 0.9f * Ring(310f, 45f) + 0.6f * Ring(870f, 30f) + 0.45f * Ring(2350f, 20f) + 0.25f * Ring(3720f, 26f);
            short s = (short)(MathF.Tanh(v * 1.3f) * 28000);
            bytes[i * 2] = (byte)(s & 255); bytes[i * 2 + 1] = (byte)((s >> 8) & 255);
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = rate, Data = bytes };
    }
}
