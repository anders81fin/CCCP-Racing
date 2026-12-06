using CCCPRacing.Net;
using CCCPRacing.UI;
using Godot;

namespace CCCPRacing.Race;

/// <summary>
/// RECORD LAN RACES (LanRecordChoice): a switch on the lobby card, above SYNC LEADERBOARDS (RaceScene.LanBoards.cs, HudLanBoards.cs). The answer is kept in the machine's settings.cfg;
/// never switched on counts as OFF. With OFF no LAN recording, original-car ghost or journal is made and KEEP is never offered. Each machine decides for itself: nothing goes over the network.
/// </summary>
public partial class RaceScene
{
    bool? _lanRecordSaved;       // [lan] record_races; null: never answered (OFF)
    bool? _lanRecordFlag;        // --lan-record=yes|no (tests): this run only, never saved
    bool _lanRecordInit;

    string LanRecordPath => _records.Dir + "settings.cfg";
    /// <summary>This machine records its LAN rounds: the test flag, else the switch; never switched on: no.</summary>
    bool LanRecordOn => _lanRecordFlag ?? _lanRecordSaved ?? false;
    string LanRecordWhy => _lanRecordFlag.HasValue ? "test flag --lan-record" : _lanRecordSaved.HasValue ? "player choice" : "not switched on";

    void LoadLanRecord()
    {
        _lanRecordSaved = LanRecordChoice.ForSession(LanRecordPath);
        _lanRecordFlag = InstructionTrack == null ? LanRecordChoice.Override(OS.GetCmdlineUserArgs()) : null;
        if (!_lanRecordInit) GD.Print($"LAN record: {(LanRecordOn ? "on" : "off")} ({LanRecordWhy}; saved {LanRecordChoice.Label(_lanRecordSaved)})");
        _lanRecordInit = true;
    }

    /// <summary>The lobby switch: saved at once (a file that cannot be written: the choice holds for this run).</summary>
    void SetLanRecord(bool on)
    {
        if (_net != null && _net.State != LanSession.Phase.Lobby) return;
        if (_lanRecordSaved == on) return;
        bool saved = LanRecordChoice.Apply(LanRecordPath, on);
        _lanRecordSaved = on;
        GD.Print($"LAN record: lobby switch {(on ? "ON" : "OFF")}{(saved ? "" : " (NOT SAVED: THIS RUN ONLY)")}");
    }
}
