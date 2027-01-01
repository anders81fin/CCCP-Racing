using System;
using CCCPRacing.Audio;
using CCCPRacing.Track;
using Godot;

namespace CCCPRacing.Race;

/// <summary>
/// The pressure of the Socialist Rally's last norm (owner, 2027-01-01): the driver's heart beats faster the closer the lap is to the norm and the fewer laps are left, and a thin red edge pulses with it; on the
/// last lap the music is turned down and the gulag truck waits at the line with its door open; for the last 200 metres only the engine, the heart and that truck are heard (and the
/// warnings: a missile's tone is never silenced). The line lets it all go: the world and the cheer burst out, or the silence stays until the truck comes.
/// A medal earned in the run keeps the gulag away (MedalSaves, RaceScene.Fate.cs): then no truck waits or comes, and the silence ends with the medal memo.
/// The heart, the edge and the mix are the driver's own (like the radio and the HUD) and are not on the world tape; the waiting truck is (GulagTruck).
/// </summary>
public partial class RaceScene
{
    HeartSound _heart;
    float _pressLevel, _pressPhase, _quietDb, _radioDuck, _pressDbg;
    bool _quiet, _missHush;
    Ghost _paceGhost; float[] _pace;
    static readonly string[] WorldGroups = { AudioMix.Diesel, AudioMix.Jet, AudioMix.Boom };
    const float QuietWorldDb = -50f, LastLapRadioDb = -9f;

    /// <summary>The rally's last norm is being driven for (not a lab lap: no norm judges it).</summary>
    bool LastNormOn => _run == RunMode.Rally && !ViewerMode && !StakhanovRules && !InSchool && _norms.Enabled && !_norms.Finished && _norms.Step == NormPlan.Steps - 1 && !_labRun;

    float? NormGap(out float share)
    {
        int n = _track.Center.Length, metre = _timer.NextGate <= 2 && _timer.Progress > n / 2 ? 0 : _timer.Progress;      // (just over the line the progress may still be the old lap's)
        share = (float)metre / n;
        var g = _sessionGhost ?? _best;
        if (g != _paceGhost) { _paceGhost = g; _pace = g is { LapTime: > 0 } ? NormPressure.Pace(_track, g.Count, Ghost.SampleRate, g.PositionAt) : null; }
        return _pace == null ? null : NormPressure.Gap(_pace, g.LapTime, metre, _timer.LapTime, _norms.Norm);
    }

    /// <summary>Per frame: the heart, the edge, the music and the silence follow the race's state (nothing here waits for an event, so a wreck's or a restart's lap counts too).</summary>
    void PressureFrame(float dt)
    {
        if (ViewerMode) return;
        if (_missHush && OS.HasEnvironment("PRESSDBG") && (_pressDbg -= dt) <= 0) { _pressDbg = 0.5f; GD.Print($"pressure: hush {_state}, held {AudioMix.HeldDb(WorldGroups[0]):F0} dB, truck called {_truckCalled}"); }
        if (_missHush && _state == State.Paused) { PressureRest(); return; }      // (a pause or the NORM MISSED card: the silence goes on after it)
        if (_missHush && (_state is not (State.Racing or State.Failed) || _truckCalled)) _missHush = false;
        bool on = _state == State.Racing && LastNormOn;
        if (!on && !_missHush) { PressureRelease(); return; }
        bool beats = on && !FateHasCar && !_rescue.Active && !PlanHasCar;
        float level = 0f; _quiet = _missHush;
        if (beats)
        {
            float? gap = NormGap(out float share);
            bool counts = !_timer.LapVoid && _timer.LapTime < _norms.Norm;
            level = NormPressure.Level(gap, _norms.Left, share, counts);
            _quiet = NormPressure.Quiet(_track.Center.Length - _timer.Progress, _timer.NextGate > _timer.GateCount - 11, _norms.Left, gap, counts);
            _pressLevel = Mathf.MoveToward(_pressLevel, level, dt * 0.5f);
            float beat = 60f / NormPressure.Bpm(_pressLevel), before = _pressPhase;
            _pressPhase += dt / beat;
            float db = Mathf.Lerp(-15f, -3f, _pressLevel) + (_quiet ? 3f : 0f);
            if (_heart == null) AddChild(_heart = new HeartSound { Name = "Heart" });
            if (before < NormPressure.DubAt && _pressPhase >= NormPressure.DubAt) _heart.Thump(true, db);
            if (_pressPhase >= 1f) { _pressPhase %= 1f; _heart.Thump(false, db); }
            _hud.NormPulse = NormPressure.Pulse(_pressPhase, beat) * Mathf.Lerp(0.25f, 0.8f, _pressLevel);
            if (OS.HasEnvironment("PRESSDBG") && (_pressDbg -= dt) <= 0) { _pressDbg = 1f; GD.Print($"pressure: {_timer.LapTime:F0} s, metre {_timer.Progress}, gap {(gap is { } g ? g.ToString("F2") : "none")}, left {_norms.Left}, {NormPressure.Bpm(_pressLevel):F0} bpm, quiet {_quiet} {_quietDb:F0} dB, radio {_radioDuck:F0} dB, truck {(_truck.Waiting ? "waits" : "-")}"); }
        }
        else { _hud.NormPulse = 0f; _pressLevel = 0f; _pressPhase = 0f; }
        _quietDb = Mathf.MoveToward(_quietDb, _quiet ? QuietWorldDb : 0f, dt * 60f);
        _radioDuck = Mathf.MoveToward(_radioDuck, _quiet ? QuietWorldDb : _norms.Left <= 1 ? LastLapRadioDb : 0f, dt * (_quiet ? 50f : 12f));
        foreach (string g in WorldGroups) AudioMix.Hold(g, _quietDb);
        _carRadio.DuckDb = _radioDuck;
    }

    /// <summary>A pause in the silence after the missed last lap: the buses are free for the menu (or a viewer) meanwhile, and the next racing frame holds them down again at once, as deep as they were.</summary>
    void PressureRest()
    {
        if (!_missHush) { PressureRelease(); return; }
        foreach (string g in WorldGroups) AudioMix.Hold(g, 0f);
        if (_carRadio != null) _carRadio.DuckDb = 0f;
        _heart?.Silence();
    }

    /// <summary>Everything is let go at once: the line, a pause, a new run, the title, the end.</summary>
    void PressureRelease()
    {
        _quiet = _missHush = false;
        _pressLevel = _pressPhase = _quietDb = _radioDuck = 0f;
        foreach (string g in WorldGroups) AudioMix.Hold(g, 0f);
        if (_carRadio != null) _carRadio.DuckDb = 0f;
        if (_hud != null) _hud.NormPulse = 0f;
        _heart?.Silence();
    }

    /// <summary>The last norm's lap was judged: joy (the silence breaks, the cheer follows) or, when that was the last lap, more silence, until the truck is sent.</summary>
    void PressureVerdict(NormPlan.Outcome outcome, bool lastNorm)
    {
        float quiet = _quietDb, radio = _radioDuck;
        PressureRelease();
        _hud.NormMissSilent = lastNorm && outcome == NormPlan.Outcome.OutOfLaps;
        if (!_hud.NormMissSilent) return;
        _missHush = true; _quietDb = quiet; _radioDuck = radio;
        foreach (string g in WorldGroups) AudioMix.Hold(g, quiet);
        _carRadio.DuckDb = radio;
    }

    /// <summary>Per physics tick of the race: on the last lap the truck comes to the line while the car is too far away to see it arrive.</summary>
    void PressureTruck(float dt)
    {
        if (_state is not (State.Racing or State.Finished)) return;
        bool want = LastNormOn && _norms.Left == 1 && !MedalSaves;      // (a medal earned in this run keeps the gulag away: nothing to wait for)
        var car = new Vector2(_car.Pos.X, _car.Pos.Z);
        if (want && !_truck.Waiting && _truck.WaitingPlace is { } at && at.DistanceTo(car) > 150f) _truck.Wait();
        else if (!want && _truck.Waiting && !_norms.Finished && _truck.WaitingPlace is { } there && there.DistanceTo(car) > 150f) _truck.Reset();
        _truck.WaitTick(dt);
    }
}
