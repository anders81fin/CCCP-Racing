using System;
using Godot;

namespace CCCPRacing.Audio;

/// <summary>
/// A cold diesel's starter motor while <see cref="Cranking"/> is set (the Kolkhoz opening, the officer's car: RaceScene.LiaisonSpeech.cs): the heavy, uneven chug of an engine turned over by a tired
/// battery, each compression a low thump over the starter's whine, a little faster as it goes; the engine's own voice takes over when the scene lets it catch. No samples: synthesised into an
/// AudioStreamGenerator.
/// </summary>
public partial class StarterSound : Node
{
    const float MixRate = 22050f;

    public bool Cranking;
    public float Volume = 0.7f;
    /// <summary>Seconds of cranking so far (the chug quickens with it); restarts from 0 when the cranking begins again.</summary>
    public float Age { get; private set; }

    AudioStreamPlayer _player;
    AudioStreamGeneratorPlayback _pb;
    readonly Random _rng = new(1971);
    float _env, _lp, _chug, _chugAge = 9f;
    double _whinePhase, _thumpPhase;
    bool _was;

    public override void _ExitTree()
    {
        using var driverLock = AudioMix.LockDriver();
        using var generator = GodotObject.IsInstanceValid(_player) ? _player.Stream as AudioStreamGenerator : null;
        if (GodotObject.IsInstanceValid(_player))
        {
            _player.StreamPaused = false; _player.Stop();
            _player.Stream = null;
        }
        if (GodotObject.IsInstanceValid(_pb)) _pb.Stop(); _pb?.Dispose();
        _pb = null;
    }

    public override void _Ready()
    {
        var gen = new AudioStreamGenerator { MixRate = MixRate, BufferLength = 0.08f };
        _player = new AudioStreamPlayer { Stream = gen, VolumeDb = EngineSound.GainDb, Bus = AudioMix.BusFor(AudioMix.Engine) };
        AddChild(_player);
        _player.Play();
        _pb = GeneratorOwnership.Playback(_player);
    }

    public override void _Process(double delta)
    {
        if (_pb == null) return;
        int frames = _pb.GetFramesAvailable();
        for (int i = 0; i < frames; i++)
            _pb.PushFrame(Vector2.One * Sample());
    }

    /// <summary>The synthesis (one sample).</summary>
    internal float Sample()
    {
        if (Cranking && !_was) { Age = 0; _chugAge = 9f; }
        _was = Cranking;
        _env += ((Cranking ? 1f : 0f) - _env) * (Cranking ? 0.002f : 0.006f);
        if (_env < 0.0005f && !Cranking) return 0;
        if (Cranking) Age += 1f / MixRate;
        // A compression stroke: the chugs come about every 0.27 s and quicken to 0.2 s, never quite even.
        float period = Mathf.Lerp(0.27f, 0.2f, Math.Clamp(Age / 1.8f, 0f, 1f));
        _chug -= 1f / MixRate;
        if (_chug <= 0f) { _chug = period; _chugAge = 0f; }
        _chugAge += 1f / MixRate;
        float thumpF = 52f + 16f * MathF.Exp(-_chugAge * 18f);
        _thumpPhase = (_thumpPhase + thumpF / MixRate) % 1.0;
        float thump = MathF.Sin((float)(_thumpPhase * Math.Tau)) * MathF.Exp(-_chugAge * 11f) * 1.1f;
        // the motor's whine under it: a buzzing tone that rises a little with each chug's relief and dips on the compression
        float whineF = 210f + 70f * Math.Clamp(Age / 1.8f, 0f, 1f) - 55f * MathF.Exp(-_chugAge * 14f);
        _whinePhase = (_whinePhase + whineF / MixRate) % 1.0;
        float saw = (float)(_whinePhase * 2.0 - 1.0);
        float whine = saw * 0.12f + MathF.Sin((float)(_whinePhase * Math.Tau)) * 0.06f;
        // the gears and the valves: noise, low-passed
        float n = (float)_rng.NextDouble() * 2f - 1f;
        _lp += (n - _lp) * 0.25f;
        float rattle = _lp * 0.18f * (0.4f + MathF.Exp(-_chugAge * 8f));
        return Math.Clamp((thump + whine + rattle) * _env * Volume, -1f, 1f);
    }
}
