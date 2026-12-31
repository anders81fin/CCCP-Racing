using System;
using CCCPRacing.Car;
using CCCPRacing.Net;
using CCCPRacing.UI;
using Godot;

namespace CCCPRacing.Race;

/// <summary>
/// A false start in the LAN race: a car whose nose crosses the start line while the lights are running (before the green) idles for
/// LanFalseStartSeconds counted from the green light: no throttle, neutral, no repositioning. The host decides (it sees every car's nose);
/// a joined driver gets it as a Penalty car event (the ordered, resent stream of LanMotion.cs) and holds its own car, because its own
/// machine runs its physics. SOCIALIST COMPETITION has no start line and does not use this.
/// </summary>
public partial class RaceScene
{
    const float LanFalseStartSeconds = 3f;

    float _lanPenaltyLeft;      // joined driver: the race clock (seconds from the shared green light, LanRaceClock) when the idling ends; 0 = no penalty. Tied to the common start, not to the message's arrival
    bool _lanPenaltyHeldWas;

    /// <summary>Is the nose (the bumper, as in CheckFalseStart) past the line? Positive: past it, metres.</summary>
    float LanNoseOverLine(CarSim car)
    {
        Vector2 dir = _track.CenterDir(0), line = _track.Center[0];
        Vector2 nose = new(car.Forward.X * 2.11f, car.Forward.Z * 2.11f);
        return (new Vector2(car.Pos.X, car.Pos.Z) + nose - line).Dot(dir);
    }

    /// <summary>Host, every physics tick of a LAN round: detect the crossing, count the penalty from the green and hold the car.</summary>
    void LanFalseStartTick(float dt, bool racing)
    {
        foreach (var d in _lanDrivers.Values)
        {
            float over = LanNoseOverLine(d.Car);
            if (LanGridWaiting) { d.FalseStart = false; d.PenaltyLeft = 0; d.PrevNose = over; }      // the grid: a fresh round
            else if (_state == State.Countdown && !d.FalseStart)
            {
                if (d.PrevNose < 0 && over >= 0) LanFalseStart(d);
                d.PrevNose = over;
            }
            if (racing && d.PenaltyLeft > 0) d.PenaltyLeft = Math.Max(0f, d.PenaltyLeft - dt);
            if (d.PenaltyLeft > 0) { d.Car.Neutral = true; d.Car.ThrottleTarget = 0; d.PenaltyHeldWas = true; }
            else if (d.PenaltyHeldWas) { d.PenaltyHeldWas = false; d.Car.Neutral = false; }
        }
    }

    void LanFalseStart(LanDriver d)
    {
        d.FalseStart = true; d.PenaltyLeft = LanFalseStartSeconds;
        string name = _net.Players.TryGetValue(d.Id, out var p) ? p.Name : "?";
        LanLog($"false start: driver {d.Id} ({name}), idle {LanFalseStartSeconds:F0} s from the green light");
        if (d.Id == _net.MyId) { LanFalseStartAlert(); return; }
        d.Events.Penalty(LanFalseStartSeconds); d.NewEvent = true;
        _hud.Alert("FALSE START - " + name.ToUpperInvariant(), $"{LanFalseStartSeconds:0} S IDLE FROM THE GREEN LIGHT", 4f, Hud.Red);
    }

    void LanFalseStartAlert() => _hud.Alert($"FALSE START - {LanFalseStartSeconds:0} S PENALTY", "IDLE FROM THE GREEN LIGHT", 4f, Hud.Red, urgent: true);

    /// <summary>Joined driver: the host's ruling arrived.</summary>
    void LanPenaltyIn(float seconds)
    {
        _lanPenaltyLeft = seconds;
        LanFalseStartAlert();
    }

    /// <summary>Joined driver, after the host's controls were applied to the own car.</summary>
    void LanPenaltyHold(float dt)
    {
        if (_lanPenaltyLeft > 0 && LanRaceClock >= _lanPenaltyLeft) _lanPenaltyLeft = 0f;      // (the host counts its three seconds from the green light too, so a late message shortens nothing and lengthens nothing)
        if (_lanPenaltyLeft > 0) { _car.Neutral = true; _car.ThrottleTarget = 0; _lanPenaltyHeldWas = true; }
        else if (_lanPenaltyHeldWas) { _lanPenaltyHeldWas = false; _car.Neutral = false; }
    }
}
