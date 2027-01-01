using System;
using CCCPRacing.Car;
using CCCPRacing.Replay;
using Godot;

namespace CCCPRacing.Race;

/// <summary>
/// The ghost of a Stakhanov lap is the best lap driven on the fuel the lap STARTED with (owner, 2026-12-31: a Kolkhoz lap on the diesel raced the Sputnik's 0:36.83). One ghost file per fuel,
/// written when a lap that ran on one fuel only beats it; a fuel with no lap yet has no ghost. The all-fuel record (set 1, the board) is untouched.
/// A fuel ghost has NO world tape on purpose (decided 2026-12-31): nothing replays the ghost file on its own, and the replays of the Stakhanov laps (F2, F3, the leaderboard) come from the lap archive, which keeps each lap's world tape ("tape yes" in the log). Add a tape pair here only together with a screen that replays a fuel ghost.
/// </summary>
public partial class RaceScene
{
    readonly Ghost[] _fuelGhosts = new Ghost[FuelGrades.Count];

    /// <summary>The fuel the current lap started with (a change in the lap does not change the ghost), or -1 when it is no fuel of the ladder.</summary>
    int LapStartGrade => _lapFuels.Count > 0 ? _lapFuels[0].Grade : Training.GradeOf(_power) is FuelGrade g ? (int)g : -1;

    Ghost StakhanovFuelGhost => LapStartGrade is int g and >= 0 && g < _fuelGhosts.Length ? _fuelGhosts[g] : null;

    /// <summary>The best lap of the fuel in use (the BEST row and the record flag of the Stakhanov laps), -1 with none.</summary>
    float FuelBestLap() => Training.GradeOf(_power) is FuelGrade g && _fuelGhosts[(int)g] is { LapTime: > 0 } gh ? gh.LapTime : -1f;

    /// <summary>Is this finished lap a record of the fuel it started with (one fuel all the way, ranked, better than that fuel's ghost)?</summary>
    bool StakhanovFuelRecord(float time, bool fake)
    {
        if (fake || !_timer.LastLapRanked || time <= 0 || _lapFuels.Count != 1) return false;
        int g = _lapFuels[0].Grade;
        return g >= 0 && g < _fuelGhosts.Length && (_fuelGhosts[g] == null || _fuelGhosts[g].LapTime <= 0 || time < _fuelGhosts[g].LapTime);
    }

    /// <summary>The lap just finished: when it ran on one fuel all the way and is the best of that fuel, it becomes that fuel's ghost.</summary>
    void StakhanovFuelGhostLap(float time, bool fake)
    {
        if (_run != RunMode.Training || fake || NoRecords || !_timer.LastLapRanked || time <= 0 || _lapFuels.Count != 1) return;
        int g = _lapFuels[0].Grade;
        if (g < 0 || g >= _fuelGhosts.Length) return;
        if (_fuelGhosts[g] != null && _fuelGhosts[g].LapTime > 0 && time >= _fuelGhosts[g].LapTime) return;
        var ghost = _rec.CopyWithTime(time);
        ghost.Save(_records.StakhanovFuelGhostPath((FuelGrade)g));
        _records.WriteSignature();
        _fuelGhosts[g] = ghost;
    }
}
