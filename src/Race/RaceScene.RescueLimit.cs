using System;
using System.Linq;
using CCCPRacing.Net;
using CCCPRacing.UI;
using Godot;

namespace CCCPRacing.Race;

/// <summary>
/// R (rescue) is limited to three a run in the Socialist Rally and in a LAN race (owner's order of 2026-12-06), and in a LAN race a wrecked car is not replaced: its driver is DNF
/// and watches the others (the spectator camera). Training and the school have no limit.
/// </summary>
public partial class RaceScene
{
    public const int RescueLimit = 3;
    int _rescuesUsed;
    double _lanRescueAsked = -1000;
    bool RescueCounted => _run is RunMode.Rally or RunMode.Lan;

    /// <summary>The player's R: true when it may go ahead (it is then counted); false after the message that none are left.</summary>
    bool TakeRescue()
    {
        if (!RescueCounted) return true;
        if (_rescuesUsed >= RescueLimit)
        {
            _hud.Show("NO RESCUES LEFT", $"{RescueLimit} A RUN. THE STATE IS NOT A TAXI", 2.5f, Hud.Red, Prio.Critical, plain: "NO RESCUES LEFT");
            return false;
        }
        _rescuesUsed++;
        return true;
    }

    string RescuesLeftText()
    {
        int left = Math.Max(0, RescueLimit - _rescuesUsed);
        return RescueCounted ? $"{left} RESCUE{(left == 1 ? "" : "S")} LEFT" : null;
    }

    // ---------------------------------------------------------------- the spectator camera of a LAN driver who is out (wrecked: DNF)

    long _specId;

    /// <summary>The own car is a wreck in a LAN race: it stays one (no replacement) and its driver is DNF.</summary>
    bool LanOut => InLanRace && _state == State.Racing && _health.Dead;

    /// <summary>The car the camera follows while out of the race: the chosen one while it runs, else the next one that does; null when no other car is running.</summary>
    RemoteCar LanSpectated()
    {
        if (!LanOut) { _hud.LanSpectate = null; return null; }
        var running = _remote.Values.Where(r => !r.Health.Dead).OrderBy(r => r.Slot).ToList();
        if (running.Count == 0) { _hud.LanSpectate = null; return null; }
        int at = running.FindIndex(r => r.Id == _specId);
        if (at < 0) at = 0;
        bool back = Input.IsKeyPressed(Key.Shift);
        if (Input.IsActionJustPressed("comments")) at = (at + (back ? running.Count - 1 : 1)) % running.Count;      // Tab: the next car, Shift+Tab the one before
        else if (Input.IsActionJustPressed("steer_right")) at = (at + 1) % running.Count;
        else if (Input.IsActionJustPressed("steer_left")) at = (at + running.Count - 1) % running.Count;
        _specId = running[at].Id;
        _hud.LanSpectate = running[at].Name.ToUpperInvariant();
        return running[at];
    }
}
